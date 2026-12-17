using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace GHelper.Streaming;

internal static class WakeOnLan
{


    internal static byte[] MagicPacket(string mac)
    {
        var normalized = mac.Replace(":", "").Replace("-", "").Trim();
        if (normalized.Length != 12 || normalized.Any(character => !char.IsAsciiHexDigit(character)))
            throw new FormatException("Enter a 12-digit hexadecimal MAC address.");
        var bytes = Convert.FromHexString(normalized);
        if ((bytes[0] & 1) != 0 || bytes.All(value => value == 0))
            throw new FormatException("Enter the wired adapter’s unicast MAC address.");
        byte[] packet = new byte[102];
        Array.Fill<byte>(packet, 255, 0, 6);
        for (int repeat = 0; repeat < 16; repeat++) bytes.CopyTo(packet, 6 + repeat * bytes.Length);
        return packet;
    }

    private static IEnumerable<(IPAddress Local, IPAddress Broadcast)> Interfaces(IPAddress host)
    {
        var target = host.GetAddressBytes();
        foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (adapter.OperationalStatus != OperationalStatus.Up ||
                adapter.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
            foreach (var address in adapter.GetIPProperties().UnicastAddresses)
            {
                if (address.Address.AddressFamily != AddressFamily.InterNetwork || address.PrefixLength is <= 0 or > 30) continue;
                var local = address.Address.GetAddressBytes();
                var mask = address.IPv4Mask.GetAddressBytes();
                if (!Enumerable.Range(0, 4).All(index => (local[index] & mask[index]) == (target[index] & mask[index]))) continue;
                yield return (address.Address, new IPAddress(Enumerable.Range(0, 4)
                    .Select(index => (byte)(local[index] | ~mask[index])).ToArray()));
            }
        }
    }

    private static async Task<IPAddress> ResolveLocal(string target, CancellationToken token)
    {
        var addresses = await Dns.GetHostAddressesAsync(target, AddressFamily.InterNetwork, token);
        return addresses.FirstOrDefault(address => Interfaces(address).Any()) ??
            throw new IOException("Wake-on-LAN needs a reachable local IPv4 subnet. VPN addresses may require a separate LAN relay.");
    }

    internal static async Task<string> DiscoverMacAsync(string host, CancellationToken token)
    {
        var address = await ResolveLocal(host, token);
        var local = Interfaces(address).First().Local;
        return await Task.Run(() =>
        {
            token.ThrowIfCancellationRequested();
            byte[] mac = new byte[6];
            uint count = (uint)mac.Length;
            if (SendARP(BitConverter.ToUInt32(address.GetAddressBytes()), BitConverter.ToUInt32(local.GetAddressBytes()), mac, ref count) != 0 || count != 6)
                throw new IOException("MAC discovery did not respond. Turn the PC on or enter its wired MAC address.");
            var value = Convert.ToHexString(mac);
            _ = MagicPacket(value);
            return value;
        }, token);
    }

    internal static async Task<bool> WakeAsync(RemoteHost host, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(host.WakeSeconds, 10, 120)));
        try
        {
            var ct = timeout.Token;
            if (await StreamingBackend.ProbeAsync(host.Address, ct) != null) return true;
            byte[] packet = MagicPacket(host.WakeMac ?? "");
            var address = await ResolveLocal(host.Address, ct);
            var route = Interfaces(address).FirstOrDefault();
            if (route.Local == null) throw new IOException("The local wake network is no longer available.");
            using var socket = new UdpClient(new IPEndPoint(route.Local, 0)) { EnableBroadcast = true };
            var endpoint = new IPEndPoint(route.Broadcast, 9);
            int attempts = Math.Clamp(host.WakeAttempts, 1, 5);
            for (int check = 0; ; check++)
            {
                if (check % 2 == 0 && check / 2 < attempts) await socket.SendAsync(packet, endpoint, ct);
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                if (await StreamingBackend.ProbeAsync(host.Address, ct) != null) return true;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return false; }
    }

    [DllImport("iphlpapi.dll", ExactSpelling = true)]
    private static extern uint SendARP(uint destination, uint source, [Out] byte[] mac, ref uint length);
}
