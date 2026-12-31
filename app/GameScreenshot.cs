using GHelper.Streaming;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.Imaging;

namespace GHelper;

internal static class GameScreenshot
{
    // Never fall back to the preview when a different process has focus.
    internal static LosslessScalingTarget? SelectAtPress(nint foreground,bool hub,
        LosslessScalingTarget? preview,Func<nint,LosslessScalingTarget?> inspect)
        => foreground==0 ? null : hub ? preview : inspect(foreground);

    // The caller pins the process, window and Game route before dispatching.
    // Never look up a replacement window or use a screen capture fallback.
    internal static async Task<string> SaveAsync(nint window, Func<bool> valid, string folder)
    {
        if (window == 0 || !valid() || !GraphicsCaptureSession.IsSupported())
            throw new InvalidOperationException("Game capture unavailable.");

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        var token = timeout.Token;
        var item = StreamBackdrop.CreateItem(window);
        void Closed(GraphicsCaptureItem sender, object args)
        {
            try { timeout.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        item.Closed += Closed;
        try
        {
            var size = item.Size;
            if (!valid() || size.Width < 64 || size.Height < 64)
                throw new InvalidOperationException("Game not visible.");
            using var device = StreamBackdrop.CreateDevice();
            using var pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device,
                DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, size);
            using var session = pool.CreateCaptureSession(item);
            session.IsCursorCaptureEnabled = false;
            RequireSource(valid, token);
            session.StartCapture();
            while (true)
            {
                RequireSource(valid, token);
                using var frame = pool.TryGetNextFrame();
                if (frame == null)
                {
                    await Task.Delay(32, token).ConfigureAwait(false);
                    continue;
                }
                if (frame.ContentSize.Width != size.Width || frame.ContentSize.Height != size.Height)
                    throw new InvalidOperationException("Game resized during capture.");
                using var copy = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface,
                    BitmapAlphaMode.Ignore).AsTask(token).ConfigureAwait(false);
                return await SaveFrameAsync(copy, valid, folder, token).ConfigureAwait(false);
            }
        }
        finally { item.Closed -= Closed; }
    }

    // Save exactly the verified full-resolution frame shown at click time.
    // No second session, foreground transition or screen-copy fallback.
    internal static string SavePreview(Bitmap frame,Func<bool> valid,string folder)
    {
        RequireSource(valid,default);
        if(!Path.IsPathFullyQualified(folder) || frame.Width<64 || frame.Height<64)
            throw new ArgumentException("Invalid game screenshot");
        Directory.CreateDirectory(folder);
        string path=Path.Combine(folder,$"WinXotic-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.png");
        string pending=path+".partial";
        bool created=false;
        try{
            using(var stream=new FileStream(pending,FileMode.CreateNew,FileAccess.Write,FileShare.None)){
                created=true;
                frame.Save(stream,System.Drawing.Imaging.ImageFormat.Png);
            }
            RequireSource(valid,default);
            File.Move(pending,path);
            created=false;
            return path;
        }finally{
            if(created)try{File.Delete(pending);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    private static void RequireSource(Func<bool> valid, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!valid()) throw new InvalidOperationException("Game source changed.");
    }

    // Keep incomplete files out of the gallery. Recheck ownership before
    // publishing so a closed game or route change discards the pending image.
    internal static async Task<string> SaveFrameAsync(SoftwareBitmap frame, Func<bool> valid,
        string folder, CancellationToken token)
    {
        RequireSource(valid, token);
        if (!Path.IsPathFullyQualified(folder))
            throw new ArgumentException("An absolute screenshot folder is required.", nameof(folder));
        Directory.CreateDirectory(folder);
        string path = Path.Combine(folder, $"WinXotic-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.png");
        string pending = path + ".partial";
        bool created = false;
        try
        {
            using (var file = new FileStream(pending, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                created = true;
                using var output = file.AsRandomAccessStream();
                var encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, output)
                    .AsTask(token).ConfigureAwait(false);
                encoder.SetSoftwareBitmap(frame);
                await encoder.FlushAsync().AsTask(token).ConfigureAwait(false);
            }
            RequireSource(valid, token);
            File.Move(pending, path);
            created = false;
            return path;
        }
        finally
        {
            if (created)
            {
                try { File.Delete(pending); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
