using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;
using WinRT;

namespace GHelper.Streaming;

internal sealed class StreamBackdrop : ListBox
{
    private readonly System.Windows.Forms.Timer timer = new() { Interval = 50 };
    private Direct3D11CaptureFramePool? pool;
    private GraphicsCaptureSession? capture;
    private IDirect3DDevice? device;
    private Bitmap? image;
    private Windows.Storage.Streams.Buffer? pixels;
    private byte[]? bytes;
    private bool copying;
    private int generation;
    private nint source;

    internal StreamBackdrop()
    {
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
            ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        IntegralHeight = false;
        BorderStyle = BorderStyle.None;
        ItemHeight = 36;
        Font = UI.CosmicTypography.Command;
        SelectedIndexChanged += (_, _) => Invalidate();
        BackColor = Color.FromArgb(17, 19, 28);
        timer.Tick += async (_, _) => await UpdateFrame();
    }

    internal void Follow(nint window)
    {
        if (window == source) return;
        Stop();
        source = window;
        if (source != 0 && Visible && Enabled) timer.Start();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        UpdateActivity();
    }

    protected override void OnEnabledChanged(EventArgs e)
    {
        base.OnEnabledChanged(e);
        UpdateActivity();
    }

    private void UpdateActivity()
    {
        if (Visible && Enabled && source != 0) timer.Start();
        else ReleaseFrames();
    }

    internal void Stop()
    {
        source = 0;
        ReleaseFrames();
    }

    private void ReleaseFrames()
    {
        generation++;
        timer.Stop();
        capture?.Dispose();
        pool?.Dispose();
        device?.Dispose();
        capture = null;
        pool = null;
        device = null;
        image?.Dispose();
        image = null;
        pixels = null;
        bytes = null;
        if (!IsDisposed && !Disposing) Invalidate();
    }

    private async Task UpdateFrame()
    {
        if (copying || source == 0) return;
        if (FindForm()?.WindowState == FormWindowState.Minimized) return;
        copying = true;
        int token = generation;
        try
        {
            if (pool == null)
            {
                if (!GraphicsCaptureSession.IsSupported()) { Stop(); return; }
                var item = CreateItem(source);
                device = CreateDevice();
                pool = Direct3D11CaptureFramePool.CreateFreeThreaded(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, item.Size);
                capture = pool.CreateCaptureSession(item);
                if (Windows.Foundation.Metadata.ApiInformation.IsPropertyPresent(
                    "Windows.Graphics.Capture.GraphicsCaptureSession", "IsCursorCaptureEnabled"))
                    capture.IsCursorCaptureEnabled = false;
                capture.StartCapture();
            }

            var frame = pool.TryGetNextFrame();
            if (frame == null) return;
            var size = frame.ContentSize;
            SoftwareBitmap software;
            using (frame)
            {
                if (size.Width < 1 || size.Height < 1) return;
                if (frame.Surface.Description.Width == size.Width && frame.Surface.Description.Height == size.Height)
                    software = await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface, BitmapAlphaMode.Ignore);
                else
                    software = null!;
            }
            if (software == null)
            {
                if (token == generation)
                    pool?.Recreate(device, DirectXPixelFormat.B8G8R8A8UIntNormalized, 1, size);
                return;
            }
            using var copiedFrame = software;
            if (IsDisposed || token != generation) return;
            uint length = checked((uint)(size.Width * size.Height * 4));
            if (pixels?.Capacity != length)
            {
                pixels = new Windows.Storage.Streams.Buffer(length);
                bytes = new byte[length];
            }
            software.CopyToBuffer(pixels);
            if (image?.Size != new Size(size.Width, size.Height))
            {
                image?.Dispose();
                image = new Bitmap(size.Width, size.Height, System.Drawing.Imaging.PixelFormat.Format32bppRgb);
            }
            var data = image.LockBits(new Rectangle(Point.Empty, image.Size),
                System.Drawing.Imaging.ImageLockMode.WriteOnly, image.PixelFormat);
            try
            {
                using var reader = DataReader.FromBuffer(pixels);
                reader.ReadBytes(bytes);
                Marshal.Copy(bytes, 0, data.Scan0, (int)length);
            }
            finally { image.UnlockBits(data); }
            Invalidate();
        }
        catch (Exception ex) when (ex is ExternalException or InvalidOperationException or ArgumentException
            or UnauthorizedAccessException or NotSupportedException)
        {
            Logger.WriteLine($"Stream preview unavailable: {ex.Message}");
            Stop();
        }
        finally { copying = false; }
    }

    protected override void OnPaintBackground(PaintEventArgs e) { }

    protected override void OnPaint(PaintEventArgs e)
    {
        e.Graphics.Clear(BackColor);
        if (image != null && Width > 0 && Height > 0)
        {
            float scale = Math.Min((float)Width / image.Width, (float)Height / image.Height);
            float width = image.Width * scale, height = image.Height * scale;
            e.Graphics.DrawImage(image, (Width - width) / 2, (Height - height) / 2, width, height);
            using var scrim = new SolidBrush(Color.FromArgb(105, 10, 13, 22));
            e.Graphics.FillRectangle(scrim, ClientRectangle);
        }

        int inset = Math.Max(8, DeviceDpi / 8);
        for (int index = TopIndex; index >= 0 && index < Items.Count; index++)
        {
            Rectangle row = GetItemRectangle(index);
            if (row.Top >= ClientSize.Height) break;
            bool selected = index == SelectedIndex;
            row.Inflate(-5, -2);
            if (selected)
            {
                using var highlight = new SolidBrush(Color.FromArgb(180, 16, 55, 65));
                e.Graphics.FillRectangle(highlight, row);
                if (Focused) ControlPaint.DrawFocusRectangle(e.Graphics, row, Color.White, Color.FromArgb(16, 55, 65));
            }
            row.Inflate(-inset, 0);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[index]), Font, row,
                selected ? Color.FromArgb(121, 249, 247) : Color.White, TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
                TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    protected override void WndProc(ref Message message)
    {
        base.WndProc(ref message);
        // Native list navigation updates the scroll position and selection.
        if (message.Msg is 0x0007 or 0x0008 or 0x0115 or 0x020A) Invalidate();
    }
    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Stop();
            timer.Dispose();
        }
        base.Dispose(disposing);
    }

    private static GraphicsCaptureItem CreateItem(nint window)
    {
        var factory = GraphicsCaptureItem.As<ICaptureItemInterop>();
        Guid iid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
        Marshal.ThrowExceptionForHR(factory.CreateForWindow(window, in iid, out nint item));
        try { return MarshalInterface<GraphicsCaptureItem>.FromAbi(item); }
        finally { Marshal.Release(item); }
    }

    private static IDirect3DDevice CreateDevice()
    {
        Marshal.ThrowExceptionForHR(D3D11CreateDevice(0, 1, 0, 0x20, 0, 0, 7, out nint native, 0, 0));
        try
        {
            Guid iid = new("54EC77FA-1377-44E6-8C32-88FD5F44C84C");
            Marshal.ThrowExceptionForHR(Marshal.QueryInterface(native, in iid, out nint dxgi));
            try
            {
                Marshal.ThrowExceptionForHR(CreateDirect3D11DeviceFromDXGIDevice(dxgi, out nint result));
                try { return MarshalInterface<IDirect3DDevice>.FromAbi(result); }
                finally { Marshal.Release(result); }
            }
            finally { Marshal.Release(dxgi); }
        }
        finally { Marshal.Release(native); }
    }

    [ComImport, Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface ICaptureItemInterop
    {
        [PreserveSig] int CreateForWindow(nint window, in Guid iid, out nint result);
    }

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int D3D11CreateDevice(nint adapter, uint driverType, nint software, uint flags,
        nint featureLevels, uint count, uint sdkVersion, out nint device, nint featureLevel, nint context);

    [DllImport("d3d11.dll", ExactSpelling = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(nint device, out nint graphicsDevice);
}

