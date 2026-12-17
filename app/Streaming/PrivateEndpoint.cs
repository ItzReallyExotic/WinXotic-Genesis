using System.Net;

namespace GHelper.Streaming;

// Validate every answer before choosing a paired identity or a numeric endpoint.
// Private addressing restricts routing. Sunshine pairing remains mandatory.
internal static class PrivateEndpoint
{
    private const string Refused = "Use a private LAN or VPN address for PC streaming. Check the saved host and DNS.";
    private static bool Allowed(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        if (bytes.Length == 16) return (bytes[0] & 0xfe) == 0xfc;
        return bytes[0] == 10 || bytes[0] == 172 && bytes[1] is >= 16 and <= 31 ||
            bytes[0] == 192 && bytes[1] == 168 || bytes[0] == 100 && bytes[1] is >= 64 and <= 127;
    }

    // IPAddress.TryParse accepts octal, hexadecimal, shortened IPv4 and scoped IPv6.
    // Reject ambiguous input before parsing can erase the spelling supplied by the user.
    internal static bool TryHost(string? value, out string host)
    {
        host = "";
        if (value == null || value.Any(char.IsControl) || value.Contains('%')) return false;
        string raw = value.Trim();
        if (raw.StartsWith('[') && (!raw.EndsWith(']') || !raw.Contains(':'))) return false;
        if (!RemoteSettings.TryAddress(raw, out var parsed)) return false;
        if (IPAddress.TryParse(parsed, out var ip))
        {
            if (ip.GetAddressBytes().Length == 4 && raw != ip.ToString()) return false;
            host = (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
        }
        else
        {
            if (parsed.All(c => char.IsAsciiDigit(c) || c == '.')) return false;
            host = parsed;
        }
        return true;
    }

    internal static string Require(string address)
    {
        if (!TryHost(address, out var parsed) || !IPAddress.TryParse(parsed, out var ip) || !Allowed(ip))
            throw new InvalidOperationException(Refused);
        return (ip.IsIPv4MappedToIPv6 ? ip.MapToIPv4() : ip).ToString();
    }

    internal static async Task<string> ResolveAsync(string address, CancellationToken token,
        Func<string, CancellationToken, Task<IPAddress[]>>? lookup = null)
    {
        token.ThrowIfCancellationRequested();
        if (!TryHost(address, out var host)) throw new InvalidOperationException(Refused);
        if (IPAddress.TryParse(host, out _)) return Require(host);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        try
        {
            lookup ??= Dns.GetHostAddressesAsync;
            var answers = await lookup(host, timeout.Token).WaitAsync(timeout.Token).ConfigureAwait(false);
            if (answers.Length == 0 || !answers.All(Allowed)) throw new InvalidOperationException(Refused);
            return Require(answers[0].ToString());
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested)
        {
            throw new TimeoutException("Private host name lookup timed out. Check the selected PC.");
        }
    }
}

// Keep the validated address and client identity together from catalog lookup to launch.
// Moonlight controls transport selection within a paired profile.
internal sealed record MoonlightTarget
{
    internal string Endpoint { get; }
    internal string Argument { get; }

    private MoonlightTarget(string endpoint, Guid? id)
    {
        Endpoint = PrivateEndpoint.Require(endpoint);
        Argument = id?.ToString("D").ToUpperInvariant() ?? Endpoint;
    }

    internal static MoonlightTarget Select(RemoteHost selected, string endpoint, IEnumerable<RemoteHost> registered)
    {
        string approved = PrivateEndpoint.Require(endpoint);
        if (!PrivateEndpoint.TryHost(selected.Address, out var saved) ||
            IPAddress.TryParse(saved, out _) && saved != approved)
            throw new InvalidOperationException("The selected PC no longer matches this address. Refresh the catalog.");
        bool Matches(RemoteHost host) =>
            PrivateEndpoint.TryHost(host.Address, out var address) &&
            (address == approved || string.Equals(address, saved, StringComparison.OrdinalIgnoreCase));
        if (selected.MoonlightId is not { } id || id == Guid.Empty) return new(approved, null);
        var entries = registered.ToArray();
        if (entries.Any(host => Matches(host) && host.MoonlightId != id))
            throw new InvalidOperationException("Another Moonlight PC now uses this address. Verify the saved host before connecting.");
        var profiles = entries.Where(host => host.MoonlightId == id).ToArray();
        if (profiles.Length == 0) return new(approved, null);
        if (!profiles.All(Matches))
            throw new InvalidOperationException("The paired PC address changed. Choose Use existing Moonlight PCs to refresh it.");
        return new(approved, id);
    }

    internal static bool HasConflict(RemoteHost incoming, IEnumerable<RemoteHost> entries) =>
        entries.Any(pc => (pc.MoonlightId == incoming.MoonlightId) !=
            string.Equals(pc.Address, incoming.Address, StringComparison.OrdinalIgnoreCase));

    internal static bool Merge(List<RemoteHost> saved, RemoteHost incoming)
    {
        if (incoming.MoonlightId is not { } id || id == Guid.Empty) return false;
        if (!PrivateEndpoint.TryHost(incoming.Address, out var candidate)) return false;
        if (IPAddress.TryParse(candidate, out _))
        {
            try { PrivateEndpoint.Require(candidate); }
            catch (InvalidOperationException) { return false; }
        }
        incoming = incoming with { Address = candidate };
        int byId = saved.FindIndex(pc => pc.MoonlightId == id);
        int byAddress = saved.FindIndex(pc => PrivateEndpoint.TryHost(pc.Address, out var key) && key.Equals(candidate, StringComparison.OrdinalIgnoreCase));
        if (byAddress >= 0 && saved[byAddress].MoonlightId is { } other && other != id) return false;
        if (byId >= 0)
        {
            if (byAddress >= 0 && byAddress != byId) return false;
            saved[byId] = saved[byId] with { Address = incoming.Address };
        }
        else if (byAddress >= 0) saved[byAddress] = saved[byAddress] with { MoonlightId = id };
        else if (saved.Count < 40) saved.Add(incoming);
        else return false;
        return true;
    }
}
