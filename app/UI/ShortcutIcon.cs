namespace GHelper.UI;

internal static class ShortcutIcon
{
    private static readonly SemaphoreSlim workers = new(2);

    internal static void Attach(Control tile, string path, Action<Bitmap> assign)
    {
        Bitmap? owned = null;
        bool started = false;
        tile.Disposed += (_, _) => owned?.Dispose();
        tile.VisibleChanged += Load;
        tile.HandleCreated += Load;

        async void Load(object? sender, EventArgs e)
        {
            if (started || !tile.Visible || !tile.IsHandleCreated || tile.IsDisposed) return;
            started = true;
            await workers.WaitAsync();
            try
            {
                if (tile.IsDisposed) return;
                var image = await Task.Run(() => Extract(path));
                if (image == null) return;
                if (tile.IsDisposed || tile.Disposing) { image.Dispose(); return; }
                owned = image;
                assign(image);
                tile.Invalidate();
            }
            finally { workers.Release(); }
        }
    }

    internal static Bitmap? Extract(string path)
    {
        try
        {
            if (!Path.IsPathFullyQualified(path) || path.StartsWith(@"\\") ||
                !string.Equals(Path.GetExtension(path), ".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(path)) return null;
            using var icon = Icon.ExtractIcon(path, 0, 64) ?? Icon.ExtractAssociatedIcon(path);
            return icon?.ToBitmap();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException
            or System.Runtime.InteropServices.ExternalException or NotSupportedException or OutOfMemoryException)
        { return null; }
    }
}
