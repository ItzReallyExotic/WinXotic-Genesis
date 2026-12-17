using System.IO;
using System.Diagnostics;
using GHelper.Intelligence;
using LLama.Common;

internal static class LlmTests
{
    public static void Run()
    {
        var transform = new QwenHistoryTransform();
        var hist = new ChatHistory();
        hist.AddMessage(AuthorRole.System, "sys");
        hist.AddMessage(AuthorRole.User, "hi");
        string prompt = transform.HistoryToText(hist);
        bool templateOk = prompt.Contains("<|im_start|>system\nsys<|im_end|>") && prompt.EndsWith("<|im_start|>assistant\n");
        Console.WriteLine($"LLM templateOk={templateOk} path={LocalLlm.ResolveModelPath()} exists={File.Exists(LocalLlm.ResolveModelPath())}");

        using var llm = new LocalLlm();
        var sw = Stopwatch.StartNew();
        bool loaded = llm.LoadAsync().GetAwaiter().GetResult();
        sw.Stop();
        Console.WriteLine($"LLM loaded={loaded} loadMs={sw.ElapsedMilliseconds} status={llm.Status} error={llm.LastError} backend={llm.Backend} modelBytes={llm.ModelSizeBytes} memoryMB={Process.GetCurrentProcess().WorkingSet64/1048576}");
        if (!loaded) { Console.WriteLine("LLM FAIL load"); return; }

        string system = "You are WinXotic Intelligence, the native assistant inside WinXotic Genesis. Answer briefly and accurately. Do not invent actions or results.";
        var gen = Stopwatch.StartNew();
        string? reply = llm.AskAsync(system, "Reply with exactly: ATOMIC CORE ONLINE", CancellationToken.None).GetAwaiter().GetResult();
        gen.Stop();
        Console.WriteLine($"LLM reply='{reply?.Replace("\n", " ")}' genMs={gen.ElapsedMilliseconds}");

        var gen2 = Stopwatch.StartNew();
        string? reply2 = llm.AskAsync(system, "In one short sentence, what does WinXotic Intelligence do?", CancellationToken.None).GetAwaiter().GetResult();
        gen2.Stop();
        Console.WriteLine($"LLM reply2='{reply2?.Replace("\n", " ")}' genMs={gen2.ElapsedMilliseconds}");

        // Suspend behavior
        llm.Suspend = true;
        var suspended = llm.AskAsync(system, "Hello", CancellationToken.None).GetAwaiter().GetResult();
        llm.Suspend = false;
        Console.WriteLine($"LLM suspendReturnedNull={suspended == null}");

        // Cancellation
        var cts = new CancellationTokenSource(150);
        bool cancelled = false;
        try { llm.AskAsync(system, "Write a very long detailed essay about the history of personal computing.", cts.Token).GetAwaiter().GetResult(); }
        catch (OperationCanceledException) { cancelled = true; }
        Console.WriteLine($"LLM cancellationObserved={cancelled}");

        llm.Unload();
        Console.WriteLine($"LLM unloaded={!llm.IsLoaded} status={llm.Status} memoryMB={Process.GetCurrentProcess().WorkingSet64/1048576}");
        bool ok = templateOk && loaded && !string.IsNullOrWhiteSpace(reply) && reply.Contains("ATOMIC CORE ONLINE", StringComparison.OrdinalIgnoreCase)
            && !string.IsNullOrWhiteSpace(reply2) && suspended == null && !llm.IsLoaded;
        Console.WriteLine("LLM " + (ok ? "PASS" : "FAIL"));
    }
}
