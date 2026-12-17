using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace GHelper.Streaming;

internal static class StreamingDiscovery
{
    private const string Service = "_nvstream._tcp.local";
    private static readonly IPEndPoint Multicast = new(IPAddress.Parse("224.0.0.251"), 5353);

    internal static async Task<RemoteHost[]> ScanAsync(CancellationToken cancellation)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(2400);
        using var udp = new UdpClient(new IPEndPoint(IPAddress.Any, 0));
        udp.Ttl = 255;
        var found = new Dictionary<string, RemoteHost>();
        // A legacy unicast PTR query needs no listener permanently bound to the multicast port.
        byte[] query = [0x57, 0x58, 0, 0, 0, 1, 0, 0, 0, 0, 0, 0,
            9, (byte)'_', (byte)'n', (byte)'v', (byte)'s', (byte)'t', (byte)'r', (byte)'e', (byte)'a', (byte)'m',
            4, (byte)'_', (byte)'t', (byte)'c', (byte)'p', 5, (byte)'l', (byte)'o', (byte)'c', (byte)'a', (byte)'l',
            0, 0, 12, 0, 1];
        try
        {
            await udp.SendAsync(query, Multicast, timeout.Token).ConfigureAwait(false);
            while (found.Count < 32)
            {
                var result = await udp.ReceiveAsync(timeout.Token).ConfigureAwait(false);
                if (result.RemoteEndPoint.Port != 5353) continue;
                string address = result.RemoteEndPoint.Address.ToString();
                if (FindInstance(result.Buffer) is { } name) found.TryAdd(address, new(name, address));
            }
        }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested) { }
        return found.Values.OrderBy(item => item.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    internal static string? FindInstance(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < 12 || (packet[2] & 0xf8) != 0x80) return null;
        int questions = U16(packet, 4), answers = U16(packet, 6);
        if (questions > 16 || answers > 120) return null;
        int offset = 12;
        for (int n = 0; n < questions; n++)
        {
            if (ReadName(packet, ref offset) == null || offset > packet.Length - 4) return null;
            offset += 4;
        }
        for (int n = 0; n < answers; n++)
        {
            var owner = ReadName(packet, ref offset);
            if (owner == null || offset > packet.Length - 10) return null;
            int type = U16(packet, offset), recordClass = U16(packet, offset + 2);
            int length = U16(packet, offset + 8);
            uint ttl = BinaryPrimitives.ReadUInt32BigEndian(packet[(offset + 4)..]);
            offset += 10;
            if (length > packet.Length - offset) return null;
            int end = offset + length;
            if (type == 12 && (recordClass & 0x7fff) == 1 && ttl > 0 && owner.Equals(Service, StringComparison.OrdinalIgnoreCase))
            {
                var name = ReadName(packet, ref offset);
                string suffix = "." + Service;
                if (offset == end && name is { Length: > 0 } && name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    string title = name[..^suffix.Length].Trim();
                    if (title.Length is > 0 and <= 90 && !title.Any(char.IsControl)) return title;
                }
            }
            offset = end;
        }
        return null;
    }

    private static int U16(ReadOnlySpan<byte> packet, int offset) => BinaryPrimitives.ReadUInt16BigEndian(packet[offset..]);

    private static string? ReadName(ReadOnlySpan<byte> packet, ref int position)
    {
        var output = new StringBuilder();
        int cursor = position;
        bool jumped = false;
        for (int steps = 0; steps < 40 && cursor < packet.Length; steps++)
        {
            int length = packet[cursor++];
            if (length == 0)
            {
                if (!jumped) position = cursor;
                return output.ToString();
            }
            if ((length & 0xc0) == 0xc0)
            {
                if (cursor >= packet.Length) return null;
                int destination = (length & 0x3f) << 8 | packet[cursor++];
                if (destination >= cursor - 2) return null;
                if (!jumped) position = cursor;
                jumped = true;
                cursor = destination;
                continue;
            }
            if (length > 63 || cursor > packet.Length - length || output.Length + length > 254) return null;
            if (output.Length > 0) output.Append('.');
            output.Append(Encoding.UTF8.GetString(packet.Slice(cursor, length)));
            cursor += length;
        }
        return null;
    }
}
