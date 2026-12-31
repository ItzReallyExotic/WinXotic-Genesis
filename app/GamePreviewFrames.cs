using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using GHelper.Streaming;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.Imaging;

namespace GHelper;

// A single capture item binds the entire preview lifetime to one HWND. Retrying
// the frame pool cannot silently switch to a newly focused or reused window.
internal sealed class GamePreviewFrames : IDisposable
{
    private readonly nint window;
    private readonly Func<bool> valid;
    private readonly CancellationTokenSource stop = new();
    private readonly object gate = new();
    private Bitmap? pending;
    private long received;
    // Worker-owned buffers survive pool retries. Reopening a stalled pool must
    // not make the same stale pixels appear to be a fresh gameplay frame.
    private byte[]? previous, scratch;
    private int previousWidth;
    private bool disposed;
    [DllImport("user32.dll")] private static extern bool IsIconic(nint hwnd);
    private bool minimized;
    private long transitionUntil;

    internal GamePreviewFrames(nint window, Func<bool> valid)
    {
        this.window = window;
        minimized = IsIconic(window);
        this.valid = valid;
        _ = Task.Run(RunAsync);
    }

    // A minimized game may produce zero frames. Observe transitions on
    // both the consumer timer and the worker, including empty polls.
    private bool Settled()
    {
        lock(gate)
        {
            bool iconic=IsIconic(window);
            if(iconic!=minimized)
            {
                minimized=iconic;
                transitionUntil=Environment.TickCount64+350;
                pending?.Dispose();
                pending=null;
            }
            return Environment.TickCount64>=transitionUntil;
        }
    }

    // The caller owns the returned image. No frame is returned twice.
    internal Bitmap? TakeFrame()
    {
        lock (gate)
        {
            if(!Settled())return null;
            var image = pending;
            pending = null;
            if (!disposed && Environment.TickCount64 - received < 1500) return image;
            image?.Dispose();
            return null;
        }
    }

    private bool Current()
    {
        if (window == 0 || stop.IsCancellationRequested) return false;
        try { if (valid()) return !stop.IsCancellationRequested; }
        catch (Exception) { }
        // A lost route is terminal even if the next poll would pass. The UI
        // must explicitly bind a new session after restoring the source.
        Dispose();
        return false;
    }

    private async Task RunAsync()
    {
        var token = stop.Token;
        try
        {
            if (!Current() || !GraphicsCaptureSession.IsSupported()) return;
            GraphicsCaptureItem item;
            while(true){
                if(!Current())return;
                try{item=StreamBackdrop.CreateItem(window);break;}
                catch(Exception ex) when(ex is ExternalException or ArgumentException or InvalidOperationException){
                    await Task.Delay(1200,token).ConfigureAwait(false);
                }
            }
            void Closed(GraphicsCaptureItem sender, object args) => Dispose();
            item.Closed += Closed;
            try
            {
                int retry = 250;
                while (Current())
                {
                    try
                    {
                        if (await PumpAsync(item, token).ConfigureAwait(false)) retry = 250;
                    }
                    catch (Exception ex) when (ex is ExternalException or InvalidOperationException
                        or ArgumentException or OperationCanceledException)
                    {
                        // A resize, a stalled surface or device reset may invalidate the pool.
                    }
                    if (!Current()) break;
                    await Task.Delay(retry, token).ConfigureAwait(false);
                    retry = Math.Min(3000, retry * 2);
                }
            }
            finally { item.Closed -= Closed; }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { System.Diagnostics.Trace.WriteLine("Game preview unavailable: " + ex.GetType().Name); }
        finally
        {
            previous = scratch = null;
            Dispose();
            stop.Dispose();
        }
    }

    private async Task<bool> PumpAsync(GraphicsCaptureItem item, CancellationToken token)
    {
        var size = item.Size;
        long pixels = (long)size.Width * size.Height;
        if (size.Width < 64 || size.Height < 64 || pixels > 16_777_216) return false;
        using var device = StreamBackdrop.CreateDevice();
        using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device,
            DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, size);
        using var session = pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled = false;
        if (!Current()) return false;
        session.StartCapture();

        bool receivedSurface = false;
        long last = Environment.TickCount64;
        while (Current() && Environment.TickCount64 - last < 2500)
        {
            bool settled=Settled();
            long next = Environment.TickCount64 + 125;
            using (var frame = pool.TryGetNextFrame())
            {
                if (frame != null)
                {
                    if (frame.ContentSize.Width != size.Width || frame.ContentSize.Height != size.Height ||
                        frame.Surface.Description.Width != size.Width || frame.Surface.Description.Height != size.Height) break;
                    using var copyTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    copyTimeout.CancelAfter(1500);
                    using var copy = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface,
                        BitmapAlphaMode.Ignore).AsTask(copyTimeout.Token).ConfigureAwait(false);
                    if (!Current()) break;
                    int length = checked((int)pixels * 4);
                    if (scratch?.Length != length) scratch = new byte[length];
                    copy.CopyToBuffer(scratch.AsBuffer());
                    receivedSurface = true;
                    // Discard Windows minimize/restore animation surfaces.
                    // Keep the previous verified pixels until the game repaints.
                    if (settled && Settled() &&
                        ChangedContent(scratch, previousWidth == size.Width ? previous : null))
                    {
                        Publish(scratch, size.Width, size.Height);
                        (previous, scratch) = (scratch, previous);
                        previousWidth = size.Width;
                    }
                    last = Environment.TickCount64;
                }
            }
            int delay = (int)Math.Max(1, next - Environment.TickCount64);
            await Task.Delay(delay, token).ConfigureAwait(false);
        }
        return receivedSurface;
    }

    // Ignore alpha from BGRA surfaces. The RGB bytes alone drive the opaque
    // preview. Discard uniform placeholders and effectively black samples.
    internal static bool ChangedContent(ReadOnlySpan<byte> current, ReadOnlySpan<byte> prior)
    {
        if (current.Length < 8 || current.Length % 4 != 0 || current.SequenceEqual(prior)) return false;
        var pixels = MemoryMarshal.Cast<byte, uint>(current);
        var old = MemoryMarshal.Cast<byte, uint>(prior);
        bool changed = old.Length != pixels.Length;
        bool varied = false, nonblack = false;
        const uint rgb = 0x00ffffff;
        for (int i = 0; i < pixels.Length; i++)
        {
            uint value = pixels[i] & rgb;
            if (value != (pixels[0] & rgb)) varied = true;
            if ((value & 0x00fcfcfc) != 0) nonblack = true;
            if (!changed && value != (old[i] & rgb)) changed = true;
            if (changed && varied && nonblack) return true;
        }
        return false;
    }

    private void Publish(byte[] bytes, int width, int height)
    {
        var image = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        try
        {
            var bits = image.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.WriteOnly, image.PixelFormat);
            try { Marshal.Copy(bytes, 0, bits.Scan0, bytes.Length); }
            finally { image.UnlockBits(bits); }
            lock (gate)
            {
                if (disposed) { image.Dispose(); return; }
                pending?.Dispose();
                pending = image;
                received = Environment.TickCount64;
            }
        }
        catch { image.Dispose(); throw; }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            pending?.Dispose();
            pending = null;
            stop.Cancel();
        }
    }
}
