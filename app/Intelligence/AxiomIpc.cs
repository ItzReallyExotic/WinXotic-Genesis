using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace GHelper.Intelligence;

// Snapshot of the independent Axiom agent state. The WinXotic interface mirrors this so the
// panel, tray and atomic icon show the real background assistant state, not a local copy.
public sealed record AxiomAgentSnapshot(
    bool Alive,
    int ProcessId,
    string Conversation,
    string ConversationStatus,
    string VisualState,
    string VisualStatus,
    double Level,
    double Peak,
    double Low,
    double Mid,
    double High,
    bool Listening,
    bool ConversationActive,
    bool MicrophoneEnabled,
    bool WakeWord,
    bool Suppressed,
    string WakeEngine,
    bool WakeEngineAvailable,
    string? LastTranscript,
    bool HasPendingPlan,
    string? PendingPlanSummary,
    bool HasPendingConfirmation,
    long MessageSeq,
    ChatMessage? LastMessage,
    string LlmStatus,
    long UptimeMs,
    string Mode,
    string Runtime = "STANDBY", string? ActiveInput = null,
    bool? SpokenEnabled = null, bool? LlmAvailable = null, bool? LlmLoaded = null,
    bool? LlmLoading = null, bool? SttReady = null, AxiomVoiceConsent? VoiceConsent = null,
    bool ConsentBlocked = false);

// Settings only. Do not include device names, audio, history or utterances.
public sealed record AxiomVoiceConsent(bool Enabled, bool VoiceCommands, bool Microphone,
    bool WakeWord, bool HandsFree, bool Background, bool Spoken, int Volume, bool SuspendDuringGame)
{
    internal bool AllowsWake => Enabled && VoiceCommands && Microphone && WakeWord && HandsFree && Background;
    internal bool AllowsSpeech => Enabled && Spoken && Volume > 0;
}

public sealed record AxiomAgentRequest(string Op, string? Text = null, bool? Flag = null, bool Speak = true,
    AxiomVoiceConsent? Expected = null);

public sealed record AxiomAgentResponse(bool Ok, string? Error = null, AxiomAgentSnapshot? Snapshot = null, ChatMessage? Reply = null);

// Requests from the independent Axiom agent to the WinXotic background host for controls that
// need the live WinXotic hardware and UI services (TDP, profile, brightness, controller, ...).
public sealed record AxiomHostRequest(string Op, string? A = null, string? B = null, int? N = null, OptimizationPlan? Plan = null);

public sealed record AxiomHostResponse(
    bool Ok = true,
    string Message = "",
    bool Success = false,
    bool Verified = false,
    string? Detail = null,
    string? Text = null,
    bool Confident = false,
    string? ConfirmGame = null,
    string? Error = null);

// Local, per-user named-pipe transport. CurrentUserOnly restricts both ends to the signed-in
// user. Requests are one JSON line in and one JSON line out.
public static class AxiomIpc
{
    public const string AgentPipe = "WinXotic.Axiom.Agent.v1";
    public const string HostPipe = "WinXotic.Axiom.Host.v1";
    public static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    internal const int MaxBytes = 256 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    // One bounded, newline-terminated document per direction. Never dispatch a partial frame.
    internal static async Task<string> ReadFrame(Stream stream, CancellationToken token)
    {
        byte[] chunk = new byte[4096];
        using var message = new MemoryStream();
        while (true)
        {
            int count = await stream.ReadAsync(chunk.AsMemory(), token).ConfigureAwait(false);
            if (count == 0) throw new EndOfStreamException();
            int end = Array.IndexOf(chunk, (byte)'\n', 0, count);
            int take = end < 0 ? count : end;
            if (message.Length + take > MaxBytes) throw new InvalidDataException("IPC message too large");
            message.Write(chunk, 0, take);
            if (end >= 0) return Utf8.GetString(message.GetBuffer(), 0, (int)message.Length).TrimEnd('\r');
        }
    }

    private static byte[] Frame<T>(T value)
    {
        var bytes = Utf8.GetBytes(JsonSerializer.Serialize(value, JsonOptions) + "\n");
        if (bytes.Length > MaxBytes + 1) throw new InvalidDataException("IPC message too large");
        return bytes;
    }

    public static TResp? Request<TReq, TResp>(string pipe, TReq request, int timeoutMs) where TResp : class =>
        Request<TReq,TResp>(pipe, request, timeoutMs, out _);

    internal static TResp? Request<TReq,TResp>(string pipe, TReq request, int timeoutMs, out bool attempted) where TResp : class
    {
        attempted = false;
        try
        {
            using var deadline = new CancellationTokenSource(Math.Max(50, timeoutMs));
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut,
                PipeOptions.CurrentUserOnly | PipeOptions.Asynchronous);
            var bytes = Frame(request);
            client.ConnectAsync(deadline.Token).GetAwaiter().GetResult();
            attempted = true;
            client.WriteAsync(bytes.AsMemory(), deadline.Token).AsTask().GetAwaiter().GetResult();
            string line = ReadFrame(client, deadline.Token).GetAwaiter().GetResult();
            return JsonSerializer.Deserialize<TResp>(line, JsonOptions);
        }
        catch { return null; }
    }

    public static void StartServer<TReq,TResp>(string pipe, Func<TReq,TResp?> handler, CancellationToken token)
    {
        _ = Task.Run(async () =>
        {
            var slots = new SemaphoreSlim(8, 8);
            while (!token.IsCancellationRequested)
            {
                try { await slots.WaitAsync(token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
                NamedPipeServerStream? server = null;
                try
                {
                    server = new NamedPipeServerStream(pipe, PipeDirection.InOut, 8,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    var connected = server;
                    _ = Task.Run(async () =>
                    {
                        using (connected)
                        try
                        {
                            using var io = CancellationTokenSource.CreateLinkedTokenSource(token);
                            io.CancelAfter(TimeSpan.FromSeconds(5));
                            string line = await ReadFrame(connected, io.Token).ConfigureAwait(false);
                            io.CancelAfter(Timeout.Infinite);
                            var request = JsonSerializer.Deserialize<TReq>(line, JsonOptions);
                            if (request == null || token.IsCancellationRequested) return;
                            var response = handler(request);
                            if (response == null) return;
                            using var write = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                            await connected.WriteAsync(Frame(response).AsMemory(), write.Token).ConfigureAwait(false);
                        }
                        catch (Exception ex) { Logger.WriteLine($"Axiom IPC request failed: {ex.GetType().Name}"); }
                        finally { slots.Release(); }
                    });
                }
                catch (Exception ex)
                {
                    server?.Dispose();
                    slots.Release();
                    if (token.IsCancellationRequested) break;
                    Logger.WriteLine($"Axiom IPC server error: {ex.GetType().Name}");
                    await Task.Delay(300).ConfigureAwait(false);
                }
            }
        });
    }
}
