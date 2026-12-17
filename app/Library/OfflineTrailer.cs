using System.Security.Cryptography;
using System.Text;

namespace GHelper.Library;

// A saved web link is independent of either local asset. Never pass one to the decoder.
internal readonly record struct OfflineTrailer(string? Path, bool Micro = false, string? Next = null)
{
    internal static bool Available(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !System.IO.Path.IsPathFullyQualified(path) ||
            !(path.Length>=3 && char.IsAsciiLetter(path[0]) && path[1]==':')) return false;
        try
        {
            if (new DriveInfo(path[..3]).DriveType == DriveType.Network) return false;
            var file = new FileInfo(path);
            return file.Exists && file.Length > 0 && !file.Attributes.HasFlag(FileAttributes.Offline);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return false;
        }
    }

    // A migration can deduplicate identical clips to one destination. Preserve both
    // assignments without replaying or retrying the same file under a second spelling.
    private static bool SameAsset(string left, string right) =>
        string.Equals(System.IO.Path.GetFullPath(left),System.IO.Path.GetFullPath(right),StringComparison.OrdinalIgnoreCase);

    internal OfflineTrailer Alternate(LibraryMetadata? data)
    {
        if (Path == null || Next != null) return default;
        var other = Micro ? data?.LocalVideo : data?.LocalMicroVideo;
        return Available(other) && !SameAsset(Path,other!)
            ? new(other,!Micro) : default;
    }

    internal static OfflineTrailer Resolve(LibraryMetadata? metadata, int mode, bool manual = false)
    {
        if (mode == 3 && !manual) return default;
        var full = Available(metadata?.LocalVideo) ? metadata!.LocalVideo : null;
        var micro = Available(metadata?.LocalMicroVideo) ? metadata!.LocalMicroVideo : null;
        return mode switch
        {
            2 when full != null && micro != null && SameAsset(full,micro) => new(full),
            1 when micro != null => new(micro, true),
            2 when micro != null => new(micro, true, full),
            _ when full != null => new(full),
            _ when micro != null => new(micro, true),
            _ => default
        };
    }

    internal static string Fingerprint(Uri source) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source.AbsoluteUri)));
}

// Local user attestations. A saved link, a successful search and the legacy bool are not permission.
internal sealed record TrailerPermission(string SourceHash, bool Micro, bool Rights, bool Platform)
{
    internal static bool YouTube(Uri source)
    {
        string host = source.IdnHost.TrimEnd('.');
        return new[] { "youtube.com", "youtu.be", "youtube-nocookie.com", "googlevideo.com" }
            .Any(domain => host.Equals(domain, StringComparison.OrdinalIgnoreCase) ||
                host.EndsWith("." + domain, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool Supported(Uri source)
    {
        if (!source.IsAbsoluteUri || source.Scheme != Uri.UriSchemeHttps || source.UserInfo.Length != 0) return false;
        string host = source.IdnHost.TrimEnd('.');
        if (host.Equals("googleapis.com", StringComparison.OrdinalIgnoreCase) ||
            host.EndsWith(".googleapis.com", StringComparison.OrdinalIgnoreCase)) return false;
        if (!YouTube(source)) return true;
        if (!source.IsDefaultPort) return false;
        string? id = source.Host switch
        {
            "youtu.be" => source.AbsolutePath.Trim('/'),
            "www.youtube.com" or "youtube.com" or "m.youtube.com" when source.AbsolutePath == "/watch" =>
                source.Query.TrimStart('?').Split('&').FirstOrDefault(item => item.StartsWith("v=",StringComparison.Ordinal))?[2..],
            "www.youtube.com" or "youtube.com" or "m.youtube.com" when source.AbsolutePath.StartsWith("/embed/",StringComparison.Ordinal) =>
                source.AbsolutePath[7..],
            _ => null
        };
        return id is { Length:11 } && id.All(c=>char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            && source.Query.TrimStart('?').Split('&').Count(item=>item.StartsWith("v=",StringComparison.Ordinal)) <= 1;
    }

    internal static bool Allows(TrailerPermission? approval, Uri source, bool micro) =>
        approval is { Rights:true } && approval.Micro == micro && Supported(source)
        && (!YouTube(source) || approval.Platform) && approval.SourceHash == OfflineTrailer.Fingerprint(source);
}
