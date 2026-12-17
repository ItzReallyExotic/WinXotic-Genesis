namespace GHelper;

// UI-thread owned. A successful display power request is not confirmation that the display went off.
internal sealed class ScreenOffSession : IDisposable
{
    private readonly CancellationTokenSource stop = new(TimeSpan.FromHours(3));
    private bool displayOff;
    internal CancellationToken Token => stop.Token;
    internal void Cancel() => stop.Cancel();
    internal void DisplayChanged(int state)
    {
        if (state == 0) displayOff = true;
        else if (displayOff && state is 1 or 2) Cancel();
    }

    internal async Task<bool> FinishAsync(bool succeeded, Func<bool> clear, Func<Task> prepare,
        Func<bool> suspend, Action undo)
    {
        bool Ready() => succeeded && displayOff && !stop.IsCancellationRequested && clear();
        if (!Ready()) return false;
        bool suspended = false;
        try
        {
            await prepare();
            if (Ready()) suspended = suspend();
            return suspended;
        }
        finally { if (!suspended) undo(); }
    }
    public void Dispose() => stop.Dispose();
}
