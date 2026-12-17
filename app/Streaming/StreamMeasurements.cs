using System.Globalization;

namespace GHelper.Streaming;

internal sealed record StreamReport(string Address, int RequestedFps, int RequestedMbps, string? Codec,
    string? Decoder, double? Incoming, double? Rendered, double? Rtt, double? Variance,
    double? NetworkDrops, double? JitterDrops, double? DecodeMs, double? HostMs)
{
    public Guid? PairedId { get; init; }
    internal string Recommend()
    {
        if (Incoming is null || Rendered is null || NetworkDrops is null || JitterDrops is null)
            return "Run a stream with moving content to collect enough data for a recommendation.";
        if (NetworkDrops + JitterDrops >= 1 || Rtt > 28 || Variance > 8)
            return $"Network delivery varied. Try {Math.Min(RequestedMbps, Math.Max(10, RequestedMbps * 3 / 4))} Mbps and compare dropped frames.";
        if (Incoming < RequestedFps * .85)
            return "The host delivered fewer frames than requested. Start with Exotic Balanced at 60 FPS and retest during active gameplay.";
        if (Rendered < Incoming * .9 || DecodeMs > 750d / RequestedFps)
            return "The client did not keep pace. Use hardware decoding and compare again at 60 FPS.";
        return $"This sample supports keeping the {RequestedMbps} Mbps request on this network. Verify it in a busy game before increasing it.";
    }
}

internal sealed class StreamMeasurements
{
    private string? codec, decoder;
    private double? incoming, rendered, latency, variance, network, jitter, decode, host;

    internal void Accept(string? line)
    {
        if (string.IsNullOrWhiteSpace(line)) return;
        lock (this)
        {
            if (line.StartsWith("Video stream:", StringComparison.OrdinalIgnoreCase))
            {
                int start = line.IndexOf("Codec:", StringComparison.OrdinalIgnoreCase);
                if (start >= 0) codec = line[(start + 6)..].Trim().TrimEnd(')');
            }
            else if (line.Contains("Video stream is ", StringComparison.Ordinal) &&
                line.IndexOf("(format 0x", StringComparison.Ordinal) is >= 0 and var format &&
                int.TryParse(line.AsSpan(format + 10).TrimEnd(')'), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int mask))
                codec = (mask & 0xf00) != 0 ? "HEVC" : (mask & 0xf000) != 0 ? "AV1" : (mask & 0xf) != 0 ? "H.264" : null;
            else if (codec != null && line.Contains("Renderer 'D3D11VA' chosen", StringComparison.Ordinal))
                decoder = "D3D11VA";
            else if (line.StartsWith("Incoming frame rate from network:")) incoming = Number(line);
            else if (line.StartsWith("Rendering frame rate:")) rendered = Number(line);
            else if (line.StartsWith("Frames dropped by your network connection:")) network = Number(line);
            else if (line.StartsWith("Frames dropped due to network jitter:")) jitter = Number(line);
            else if (line.StartsWith("Average network latency:"))
            {
                latency = Number(line);
                int position = line.IndexOf("variance:", StringComparison.Ordinal);
                if (position >= 0) variance = Number(line[position..]);
            }
            else if (line.StartsWith("Average decoding time:")) decode = Number(line);
            else if (line.StartsWith("Average host processing latency:")) host = Number(line);
        }
    }

    private static double? Number(string line)
    {
        var value = line.AsSpan(line.IndexOf(':') + 1).TrimStart();
        int length = 0;
        while (length < value.Length && (char.IsAsciiDigit(value[length]) || value[length] == '.')) length++;
        return double.TryParse(value[..length], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var n) ? n : null;
    }

    internal StreamReport Report(string address, StreamOptions request)
    {
        lock (this)
            return new(address, request.Fps, request.Mbps, codec, decoder, incoming, rendered,
                latency, variance, network, jitter, decode, host);
    }
}
