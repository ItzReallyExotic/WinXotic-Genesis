using System.Net.WebSockets;
using System.Text.Json;

namespace GHelper;

// Wave Link 3.x local Stream Deck protocol (unofficial).
// https://github.com/Agash/WaveLink.Client/blob/main/PROTOCOL.md
internal static class WaveLinkBridge
{
    internal static async Task<string> ProbeAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(2));
        var ct = timeout.Token;
        try
        {
            string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Packages", "Elgato.WaveLink_g54w8ztgkx496", "LocalState", "ws-info.json");
            if (!File.Exists(path)) return "";
            int port;
            await using (var file = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous))
            {
                long length = file.Length;
                if (length is < 1 or > 4096) return "Discovery unavailable";
                var bytes = new byte[(int)length];
                await file.ReadExactlyAsync(bytes, ct).ConfigureAwait(false);
                using var info = JsonDocument.Parse(bytes);
                if (info.RootElement.ValueKind != JsonValueKind.Object ||
                    !info.RootElement.TryGetProperty("port", out var value) ||
                    value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out port) ||
                    port is < 1024 or > 65535) return "Local API unavailable";
            }

            using var handler = new SocketsHttpHandler
            {
                AllowAutoRedirect = false,
                UseProxy = false,
                UseCookies = false
            };
            using var client = new HttpMessageInvoker(handler, disposeHandler: false);
            using var socket = new ClientWebSocket();
            // Required by the local Stream Deck RPC handshake. No device registration or subscriptions.
            socket.Options.SetRequestHeader("Origin", "streamdeck://");
            await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{port}/"), client, ct).ConfigureAwait(false);
            var buffer = new byte[256 * 1024];
            var app = await QueryAsync(socket, buffer, 1, "getApplicationInfo", ct).ConfigureAwait(false);
            if (!app.TryGetProperty("appID", out var id) || !id.ValueEquals("EWL"))
                return "Unrecognized API";
            var data = await QueryAsync(socket, buffer, 2, "getChannels", ct).ConfigureAwait(false);
            if (!data.TryGetProperty("channels", out var channels) || channels.ValueKind != JsonValueKind.Array)
                return "Channel list unavailable";
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", ct).ConfigureAwait(false);
            return $"Read-only · {channels.GetArrayLength()} channels";
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return "Timed out"; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WebSocketException
                                   or HttpRequestException or JsonException or InvalidOperationException
                                   or InvalidDataException)
        {
            token.ThrowIfCancellationRequested();
            return "Local API unavailable";
        }
    }

    private static async Task<JsonElement> QueryAsync(ClientWebSocket socket, byte[] buffer,
        int id, string method, CancellationToken token)
    {
        var request = JsonSerializer.SerializeToUtf8Bytes(new { jsonrpc = "2.0", id, method });
        await socket.SendAsync(request.AsMemory(), WebSocketMessageType.Text, true, token).ConfigureAwait(false);
        // Notifications may arrive before a response. Bound both message size and unrelated traffic.
        for (int index = 0; index < 32; index++)
        {
            int used = 0;
            while (true)
            {
                if (used == buffer.Length) throw new InvalidDataException();
                var part = await socket.ReceiveAsync(buffer.AsMemory(used), token).ConfigureAwait(false);
                if (part.MessageType != WebSocketMessageType.Text) throw new InvalidDataException();
                used += part.Count;
                if (part.EndOfMessage) break;
            }
            using var message = JsonDocument.Parse(buffer.AsMemory(0, used));
            var root = message.RootElement;
            if (!root.TryGetProperty("id", out var response) || response.ValueKind != JsonValueKind.Number ||
                !response.TryGetInt32(out int requestId) || requestId != id) continue;
            if (!root.TryGetProperty("jsonrpc", out var protocol) || !protocol.ValueEquals("2.0") ||
                root.TryGetProperty("error", out _) || !root.TryGetProperty("result", out var result) ||
                result.ValueKind != JsonValueKind.Object) throw new InvalidDataException();
            return result.Clone();
        }
        throw new InvalidDataException();
    }
}
