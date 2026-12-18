using System.Diagnostics;
using System.Text;
using LLama;
using LLama.Abstractions;
using LLama.Common;
using LLama.Sampling;

namespace GHelper.Intelligence;

// Qwen3 chat template for LLamaSharp. The model expects ChatML markers.
public sealed class QwenHistoryTransform : IHistoryTransform
{
    public string HistoryToText(ChatHistory history)
    {
        var sb = new StringBuilder();
        foreach (var message in history.Messages)
        {
            string role = message.AuthorRole switch
            {
                AuthorRole.System => "system",
                AuthorRole.User => "user",
                AuthorRole.Assistant => "assistant",
                _ => "user"
            };
            sb.Append("<|im_start|>").Append(role).Append('\n').Append(message.Content).Append("<|im_end|>\n");
        }
        sb.Append("<|im_start|>assistant\n");
        return sb.ToString();
    }

    public ChatHistory TextToHistory(AuthorRole role, string text) => new([new ChatHistory.Message(role, text)]);
    public IHistoryTransform Clone() => new QwenHistoryTransform();
}

public sealed class LocalLlm : IDisposable
{
    public const string ModelFileName = "Qwen3-4B-Instruct-2507-Q4_K_M.gguf";
    public const string ModelSha256 = "3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597";
    private readonly SemaphoreSlim gate = new(1, 1);
    private LLamaWeights? weights;
    private LLamaContext? context;
    private ChatSession? session;
    private string status = "Not loaded";
    private string? lastError;
    private long loadMs;
    private bool disposed;
    private bool fallbackCpu;

    public bool IsLoaded => weights != null && context != null;
    public bool IsLoading { get; private set; }
    public string Status => status;
    public string? LastError => lastError;
    public long LoadMs => loadMs;
    public bool UseVulkan => IntelligenceSettings.Backend is "vulkan" or "auto";
    public string Backend => fallbackCpu ? "CPU fallback (llama.cpp)" : UseVulkan ? "Vulkan (llama.cpp)" : "CPU (llama.cpp)";
    public bool Suspend { get; set; }
    public ulong ModelSizeBytes => weights?.SizeInBytes ?? 0;
    public string ModelPath { get; } = ResolveModelPath();

    public static string ResolveModelPath()
    {
        string? env = Environment.GetEnvironmentVariable("WINXOTIC_INTELLIGENCE_MODEL");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        string bundled = Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", ModelFileName);
        if (File.Exists(bundled)) return bundled;
        string local = ModelProvisioner.DefaultModelPath;
        if (File.Exists(local)) return local;
        string dev = Path.Combine(Environment.CurrentDirectory, "app", "Intelligence", "Assets", ModelFileName);
        if (File.Exists(dev)) return dev;
        return local;
    }

    public async Task<bool> LoadAsync(CancellationToken token = default)
    {
        if (IsLoaded) return true;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (IsLoaded) return true;
            if (!File.Exists(ModelPath))
            {
                if (!IntelligenceSettings.AllowModelDownload) { status = "Model file missing"; lastError = ModelPath; return false; }
                IsLoading = true; status = "Downloading model"; lastError = null;
                try
                {
                    var progress = new Progress<double>(p => status = $"Downloading model {p * 100:0}%");
                    await ModelProvisioner.EnsureAsync(ModelPath, progress, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { status = "Model download cancelled"; throw; }
                catch (Exception ex) { status = "Model download failed"; lastError = ex.Message; return false; }
            }
            IsLoading = true; status = "Loading model"; lastError = null;
            var sw = Stopwatch.StartNew();
            var mp = new ModelParams(ModelPath)
            {
                ContextSize = (uint)IntelligenceSettings.ContextSize,
                GpuLayerCount = UseVulkan ? 99 : 0,
                Threads = Math.Clamp(Environment.ProcessorCount - 1, 2, 6),
                BatchSize = 256,
                UBatchSize = 256
            };
            var loaded = await Task.Run(() =>
            {
                try
                {
                    var w = LLamaWeights.LoadFromFile(mp);
                    var c = w.CreateContext(mp);
                    return (w, c, false);
                }
                catch when (UseVulkan)
                {
                    mp.GpuLayerCount = 0;
                    var w = LLamaWeights.LoadFromFile(mp);
                    var c = w.CreateContext(mp);
                    return (w, c, true);
                }
            }, token).ConfigureAwait(false);
            weights = loaded.w; context = loaded.c; fallbackCpu = loaded.Item3;
            var executor = new InteractiveExecutor(context);
            session = new ChatSession(executor).WithHistoryTransform(new QwenHistoryTransform());
            loadMs = sw.ElapsedMilliseconds;
            status = $"Ready ({Backend})";
            return true;
        }
        catch (Exception ex)
        {
            lastError = ex.Message; status = "Model unavailable";
            try { context?.Dispose(); } catch { }
            try { weights?.Dispose(); } catch { }
            context = null; weights = null; session = null;
            return false;
        }
        finally { IsLoading = false; gate.Release(); }
    }

    public async Task<string?> AskAsync(string systemPrompt, string userPrompt, CancellationToken token = default)
    {
        if (Suspend) return null;
        if (!await LoadAsync(token).ConfigureAwait(false)) return null;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (context == null) return null;
            token.ThrowIfCancellationRequested();
            // Run the whole inference loop on the thread pool. LLamaSharp resumes its own
            // awaits on the captured SynchronizationContext, so starting it on the UI thread
            // would move token generation onto the WinXotic message loop and freeze the UI.
            return await Task.Run(async () =>
            {
                context.NativeHandle.MemoryClear(true);
                var localSession = new ChatSession(new InteractiveExecutor(context)).WithHistoryTransform(new QwenHistoryTransform());
                localSession.AddSystemMessage(systemPrompt);
                var ip = new InferenceParams
                {
                    MaxTokens = IntelligenceSettings.MaxTokens,
                    AntiPrompts = ["<|im_end|>"],
                    SamplingPipeline = new DefaultSamplingPipeline { Temperature = 0.2f, TopP = 0.9f, RepeatPenalty = 1.08f }
                };
                var sb = new StringBuilder();
                await foreach (var tokenText in localSession.ChatAsync(new ChatHistory.Message(AuthorRole.User, userPrompt), ip, token))
                {
                    token.ThrowIfCancellationRequested();
                    sb.Append(tokenText);
                    if (sb.Length > 6000) break;
                }
                return sb.ToString().Trim();
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { lastError = ex.Message; return null; }
        finally { gate.Release(); }
    }

    public void Unload()
    {
        // Do not block the caller (for example the UI thread) behind an active inference.
        if (!gate.Wait(0))
        {
            _ = Task.Run(() =>
            {
                gate.Wait();
                try { UnloadCore(); }
                finally { gate.Release(); }
            });
            return;
        }
        try { UnloadCore(); }
        finally { gate.Release(); }
    }

    private void UnloadCore()
    {
        try { session = null; } catch { }
        try { context?.Dispose(); } catch { }
        try { weights?.Dispose(); } catch { }
        context = null; weights = null; session = null; fallbackCpu = false;
        status = "Not loaded";
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Unload();
        gate.Dispose();
    }
}
