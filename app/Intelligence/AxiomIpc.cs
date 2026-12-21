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
    string Runtime = "STANDBY");

public sealed record AxiomAgentRequest(string Op, string? Text = null, bool? Flag = null, bool Speak = true);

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

    public static TResp? Request<TReq, TResp>(string pipe, TReq request, int timeoutMs) where TResp : class
    {
        try
        {
            using var client = new NamedPipeClientStream(".", pipe, PipeDirection.InOut, PipeOptions.CurrentUserOnly);
            client.Connect(Math.Max(50, timeoutMs));
            using var writer = new StreamWriter(client, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
            using var reader = new StreamReader(client, Encoding.UTF8, false, 4096, leaveOpen: true);
            writer.WriteLine(JsonSerializer.Serialize(request, JsonOptions));
            string? line = reader.ReadLine();
            if (string.IsNullOrWhiteSpace(line)) return null;
            return JsonSerializer.Deserialize<TResp>(line!, JsonOptions);
        }
        catch
        {
            return null;
        }
    }

    public static void StartServer<TReq, TResp>(string pipe, Func<TReq, TResp?> handler, CancellationToken token)
    {
        _ = Task.Run(async () =>
        {
            while (!token.IsCancellationRequested)
            {
                NamedPipeServerStream? server = null;
                try
                {
                    server = new NamedPipeServerStream(pipe, PipeDirection.InOut, NamedPipeServerStream.MaxAllowedServerInstances,
                        PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await server.WaitForConnectionAsync(token).ConfigureAwait(false);
                    var connected = server;
                    server = null;
                    _ = Task.Run(() => HandleConnection(connected, pipe, handler));
                }
                catch (OperationCanceledException)
                {
                    try { server?.Dispose(); } catch { }
                    break;
                }
                catch (Exception ex)
                {
                    try { server?.Dispose(); } catch { }
                    Logger.WriteLine($"Axiom IPC '{pipe}' server error: {ex.GetType().Name}");
                    try { await Task.Delay(300, token).ConfigureAwait(false); } catch { break; }
                }
            }
        });
    }

    private static void HandleConnection<TReq, TResp>(NamedPipeServerStream stream, string pipe, Func<TReq, TResp?> handler)
    {
        try
        {
            using (stream)
            {
                using var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, leaveOpen: true);
                using var writer = new StreamWriter(stream, new UTF8Encoding(false), 4096, leaveOpen: true) { AutoFlush = true };
                string? line = reader.ReadLine();
                if (string.IsNullOrWhiteSpace(line)) return;
                var request = JsonSerializer.Deserialize<TReq>(line!, JsonOptions);
                if (request == null) return;
                TResp? response = handler(request);
                if (response != null) writer.WriteLine(JsonSerializer.Serialize(response, JsonOptions));
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Axiom IPC '{pipe}' request failed: {ex.GetType().Name}");
        }
    }
}
