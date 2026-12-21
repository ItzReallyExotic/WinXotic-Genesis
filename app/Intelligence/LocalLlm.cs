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

public sealed class GemmaHistoryTransform : IHistoryTransform
{
    public static string Clean(string value) => value.Replace("<|", "< |").Replace("|>", "| >")
        .Replace("<bos>", "").Replace("<eos>", "");
    public string HistoryToText(ChatHistory history)
    {
        var text = new StringBuilder();
        foreach (var message in history.Messages)
        {
            var role = message.AuthorRole switch { AuthorRole.System => "system", AuthorRole.Assistant => "model", _ => "user" };
            text.Append("<|turn>").Append(role).Append('\n').Append(Clean(message.Content ?? "")).Append("<turn|>\n");
        }
        return text.Append("<|turn>model\n").ToString();
    }
    public ChatHistory TextToHistory(AuthorRole role, string text) => new([new ChatHistory.Message(role, text)]);
    public IHistoryTransform Clone() => new GemmaHistoryTransform();
}

public sealed class LocalLlm : IDisposable
{
    public const string ModelFileName = "Qwen3-4B-Instruct-2507-Q4_K_M.gguf";
    public const string ModelSha256 = "3605803b982cb64aead44f6c1b2ae36e3acdb41d8e46c8a94c6533bc4c67e597";
    private System.Threading.Timer? idle;
    private long lastUse;
    public long FirstContentMs { get; private set; }
    internal static bool PreferCompact(ulong free, bool lowBattery) => lowBattery || free is > 0 and < 6500000000UL;
    private static ulong Available()
    {
        try { return new Microsoft.VisualBasic.Devices.ComputerInfo().AvailablePhysicalMemory; }
        catch (Exception e) { Logger.WriteLine("Free memory unavailable: " + e.GetType().Name); return 0; }
    }
    private static bool LowBattery => SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline &&
        SystemInformation.PowerStatus.BatteryLifePercent is >= 0 and <= .25f;

    private void Touch()
    {
        lastUse = Environment.TickCount64;
        if (!disposed) idle ??= new System.Threading.Timer(ReleaseIdle, null, 15000, 15000);
    }
    private void ReleaseIdle(object? state)
    {
        if (disposed || !gate.Wait(0)) return;
        try
        {
            if (!IsLoaded) return;
            int seconds = IntelligenceSettings.AutoUnloadSeconds;
            if (LowBattery) seconds = Math.Min(45, seconds);
            if (Environment.TickCount64 - lastUse >= seconds * 1000L || Available() is > 0 and < 1200000000UL)
                UnloadCore();
        }
        catch (Exception ex) { Logger.WriteLine("Axiom idle cleanup: " + ex.GetType().Name); }
        finally { gate.Release(); }
    }

    private readonly SemaphoreSlim gate = new(1, 1);
    private LLamaWeights? weights;
    private LLamaContext? context;
    private ChatSession? session;
    private string status = "Not loaded";
    private string? lastError;
    private long loadMs;
    private volatile bool disposed;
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
    private string? loadedPath;
    private (string Path, long Size, DateTime Changed)? verifiedFile;
    // Overlap the first local checksum with the wake pause. Never download or allocate a model here.
    internal void PrepareLocalWeights()
    {
        if (disposed || Suspend || IsLoaded || Volatile.Read(ref preparing)!=0 || !gate.Wait(0)) return;
        _ = Task.Run(() =>
        {
            try
            {
                if (disposed || Suspend || LowBattery) return;
                string path = ResolveModelPath();
                if (ModelProvisioner.IsGemma(path) && File.Exists(path) && !VerifyWeights(path))
                    Logger.WriteLine("Axiom wake preflight: Gemma checksum mismatch");
            }
            catch (Exception ex) { Logger.WriteLine("Axiom wake preflight: " + ex.GetType().Name); }
            finally { gate.Release(); }
        });
    }

    private bool VerifyWeights(string path)
    {
        var info = new FileInfo(path);
        var stamp = (path,info.Length,info.LastWriteTimeUtc);
        if (verifiedFile == stamp) return true;
        if (!ModelProvisioner.Verify(path, out _)) return false;
        verifiedFile = stamp;
        return true;
    }
    public string ModelPath => loadedPath ?? ResolveModelPath();
    private IHistoryTransform Format() => ModelProvisioner.IsGemma(ModelPath) ? new GemmaHistoryTransform() : new QwenHistoryTransform();

    public static string ResolveModelPath()
    {
        string? env = Environment.GetEnvironmentVariable("WINXOTIC_INTELLIGENCE_MODEL");
        if (!string.IsNullOrWhiteSpace(env) && File.Exists(env)) return env;
        var gemma = Path.Combine(Path.GetDirectoryName(ModelProvisioner.DefaultModelPath)!, ModelProvisioner.GemmaName);
        var included = Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", ModelProvisioner.GemmaName);
        string legacy = Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", ModelFileName);
        if (IntelligenceSettings.ModelChoice == "auto" && (File.Exists(included) || File.Exists(gemma)) && PreferCompact(Available(), LowBattery))
        {
            if (File.Exists(legacy)) return legacy;
            if (File.Exists(ModelProvisioner.DefaultModelPath)) return ModelProvisioner.DefaultModelPath;
        }
        if (IntelligenceSettings.ModelChoice != "qwen")
        {
            if (File.Exists(included)) return included;
            if (File.Exists(gemma) || IntelligenceSettings.ModelChoice == "gemma") return gemma;
        }
        string bundled = Path.Combine(AppContext.BaseDirectory, "Intelligence", "Assets", ModelFileName);
        if (File.Exists(bundled)) return bundled;
        string local = ModelProvisioner.DefaultModelPath;
        if (File.Exists(local)) return local;
        string dev = Path.Combine(Environment.CurrentDirectory, "app", "Intelligence", "Assets", ModelFileName);
        if (File.Exists(dev)) return dev;
        return local;
    }

    internal static bool CanPrime(ulong free, bool low, bool suspended) =>
        !low && !suspended && free >= 7500000000UL;

    private int preparing;
    internal bool Preparing => Volatile.Read(ref preparing)!=0;
    internal async Task PrepareStandbyAsync(CancellationToken token)
    {
        if (Interlocked.Exchange(ref preparing,1)!=0) return;
        try
        {
            if (disposed || token.IsCancellationRequested || !IntelligenceSettings.FastVoice ||
                !CanPrime(Available(),LowBattery,Suspend) || !File.Exists(ResolveModelPath())) return;
            var voice = NeuralVoiceService.PrepareLocalAsync(token);
            try
            {
                if (!IsLoaded && await LoadCoreAsync(token, true).ConfigureAwait(false) && gate.Wait(0))
                {
                    try
                    {
                        if (context == null || Suspend || token.IsCancellationRequested || disposed) return;
                        // Compile decode kernels without generating or retaining a user turn.
                        var tokens = context.Tokenize("Axiom",true,false);
                        var batch = new LLama.Native.LLamaBatch();
                        for(int i=0;i<tokens.Length;i++) batch.Add(tokens[i],i,default(LLama.Native.LLamaSeqId),i==tokens.Length-1);
                        if(tokens.Length>0) context.Decode(batch);
                        context.NativeHandle.MemoryClear(true);
                        Touch();
                    }
                    finally { gate.Release(); }
                }
            }
            finally { await voice.ConfigureAwait(false); }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested) { }
        catch(Exception ex) { Logger.WriteLine("Axiom standby preparation: "+ex.GetType().Name); }
        finally { Volatile.Write(ref preparing,0); }
    }

    public Task<bool> LoadAsync(CancellationToken token = default) => LoadCoreAsync(token,false);

    private async Task<bool> LoadCoreAsync(CancellationToken token, bool localOnly)
    {
        if (disposed) return false;
        if (IsLoaded) return true;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed) return false;
            if (IsLoaded) return true;
            loadedPath = ResolveModelPath();
            if (Available() is > 0 and var free && free < (ModelProvisioner.IsGemma(ModelPath) ? 5900000000UL : 3200000000UL))
            {
                lastError = status = "Not enough free memory for local chat. Close a game or choose a smaller model.";
                return false;
            }
            if (!File.Exists(ModelPath))
            {
                if (localOnly || !IntelligenceSettings.AllowModelDownload) { status = "Model file missing"; lastError = ModelPath; return false; }
                IsLoading = true; status = "Downloading model"; lastError = null;
                try
                {
                    var progress = new Progress<double>(p => status = $"Downloading model {p * 100:0}%");
                    await ModelProvisioner.EnsureAsync(ModelPath, progress, token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) { status = "Model download cancelled"; throw; }
                catch (Exception ex) { status = "Model download failed"; lastError = ex.Message; return false; }
            }
            else if (ModelProvisioner.IsGemma(ModelPath) && !await Task.Run(() => VerifyWeights(ModelPath), token).ConfigureAwait(false))
            {
                lastError = "Gemma checksum mismatch"; status = "Model verification failed"; return false;
            }
            token.ThrowIfCancellationRequested();
            if (disposed || Suspend) return false;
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
            static (LLamaWeights w, LLamaContext c, bool fallbackUsed) Create(ModelParams parameters, bool fallback)
            {
                var w = LLamaWeights.LoadFromFile(parameters);
                try { return (w, w.CreateContext(parameters), fallback); }
                catch { w.Dispose(); throw; }
            }
            var loaded = await Task.Run(() =>
            {
                try
                {
                    return Create(mp, false);
                }
                catch when (UseVulkan)
                {
                    mp.GpuLayerCount = 0;
                    return Create(mp, true);
                }
            }, token).ConfigureAwait(false);
            if (token.IsCancellationRequested || disposed || Suspend)
            {
                loaded.c.Dispose();
                loaded.w.Dispose();
                return false;
            }
            weights = loaded.w; context = loaded.c; fallbackCpu = loaded.fallbackUsed;
            var executor = new InteractiveExecutor(context);
            session = new ChatSession(executor).WithHistoryTransform(Format());
            loadMs = sw.ElapsedMilliseconds;
            status = $"Ready ({Backend})";
            Touch();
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
        finally { if (!IsLoaded) loadedPath = null; IsLoading = false; gate.Release(); }
    }

    public async Task<string?> AskAsync(string systemPrompt, string userPrompt, CancellationToken token = default)
    {
        if (Suspend) return null;
        if (!await LoadAsync(token).ConfigureAwait(false)) return null;
        await gate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (disposed || context == null) return null;
            token.ThrowIfCancellationRequested();
            // Run the whole inference loop on the thread pool. LLamaSharp resumes its own
            // awaits on the captured SynchronizationContext, so starting it on the UI thread
            // would move token generation onto the WinXotic message loop and freeze the UI.
            return await Task.Run(async () =>
            {
                context.NativeHandle.MemoryClear(true);
                var localSession = new ChatSession(new InteractiveExecutor(context)).WithHistoryTransform(Format());
                localSession.AddSystemMessage(systemPrompt);
                var ip = new InferenceParams
                {
                    MaxTokens = IntelligenceSettings.MaxTokens,
                    AntiPrompts = ["<|im_end|>", "<turn|>", "<|turn>"],
                    SamplingPipeline = new DefaultSamplingPipeline { Temperature = IntelligenceSettings.Personality is "focused" or "quiet" ? 0.2f : 0.65f, TopP = 0.9f, RepeatPenalty = 1.08f }
                };
                var sb = new StringBuilder();
                long started = Environment.TickCount64;
                FirstContentMs = 0;
                await foreach (var tokenText in localSession.ChatAsync(new ChatHistory.Message(AuthorRole.User, userPrompt), ip, token))
                {
                    token.ThrowIfCancellationRequested();
                    if (FirstContentMs == 0 && !string.IsNullOrWhiteSpace(tokenText))
                        FirstContentMs = Environment.TickCount64 - started;
                    sb.Append(tokenText);
                    if (sb.Length > 6000) break;
                }
                string reply = sb.ToString().Split(["<|im_end|>", "<turn|>", "<|turn>", "<|im_start|>"], StringSplitOptions.None)[0].Trim();
                if (reply.Contains("<|channel>") || reply.Contains("<channel|>") || reply.Contains("<think>"))
                {
                    lastError = "Unexpected model channel"; return null;
                }
                return reply;
            }, token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { lastError = ex.Message; return null; }
        finally { if(IsLoaded) Touch(); gate.Release(); }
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
        idle?.Dispose();
        idle = null;
        try { session = null; } catch { }
        try { context?.Dispose(); } catch { }
        try { weights?.Dispose(); } catch { }
        context = null; weights = null; session = null; fallbackCpu = false;
        loadedPath = null;
        status = "Not loaded";
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        Unload();
        // A pending inference or the deferred unload still releases this semaphore.
        // No WaitHandle is allocated. Let the semaphore die with its final waiter.
    }
}
