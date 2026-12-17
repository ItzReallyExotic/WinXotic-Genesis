using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GHelper.UI;

/// <summary>
/// Keeps native WinForms scrollbars visually hidden without disabling AutoScroll.
/// Scrolling, wheel input, touch panning, keyboard navigation and ScrollControlIntoView
/// continue to use the normal ScrollableControl state and range.
/// </summary>
internal static class HiddenScrollbars
{
    private const int WM_NCCALCSIZE = 0x0083;
    private const int WM_NCPAINT = 0x0085;
    private const uint SWP_NOSIZE = 0x0001;
    private const uint SWP_NOMOVE = 0x0002;
    private const uint SWP_NOZORDER = 0x0004;
    private const uint SWP_NOACTIVATE = 0x0010;
    private const uint SWP_FRAMECHANGED = 0x0020;
    private static readonly ConditionalWeakTable<ScrollableControl, HiddenWindow> Windows = new();

    internal static void Attach(Control control)
    {
        if (control is not ScrollableControl scroll) return;
        if (scroll.IsHandleCreated) AttachHandle(scroll);
        scroll.HandleCreated += (_, _) => AttachHandle(scroll);
        scroll.HandleDestroyed += (_, _) => DetachHandle(scroll);
    }

    private static void AttachHandle(ScrollableControl control)
    {
        if (Windows.TryGetValue(control, out var existing) && existing.Handle == control.Handle) return;
        var window = new HiddenWindow(control);
        window.AssignHandle(control.Handle);
        Windows.AddOrUpdate(control, window);
        SetWindowPos(control.Handle, IntPtr.Zero, 0, 0, 0, 0,
            SWP_NOMOVE | SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_FRAMECHANGED);
    }

    private static void DetachHandle(ScrollableControl control)
    {
        if (!Windows.TryGetValue(control, out var window)) return;
        window.ReleaseHandle();
        Windows.Remove(control);
    }

    private sealed class HiddenWindow : NativeWindow
    {
        private readonly ScrollableControl control;

        internal HiddenWindow(ScrollableControl control) => this.control = control;

        protected override void WndProc(ref Message message)
        {
            if (control.AutoScroll && message.Msg is WM_NCCALCSIZE or WM_NCPAINT)
            {
                if (message.Msg == WM_NCPAINT)
                {
                    message.Result = IntPtr.Zero;
                    return;
                }
                if (message.WParam != IntPtr.Zero)
                {
                    var parameters = Marshal.PtrToStructure<NCCALCSIZE_PARAMS>(message.LParam);
                    parameters.rgrc0 = parameters.rgrc1;
                    Marshal.StructureToPtr(parameters, message.LParam, false);
                }
                else
                {
                    GetWindowRect(Handle, out RECT window);
                    Marshal.StructureToPtr(window, message.LParam, false);
                }
                message.Result = IntPtr.Zero;
                return;
            }
            base.WndProc(ref message);
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT
    {
        public int Left;
        public int Top;
        public int Right;
        public int Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NCCALCSIZE_PARAMS
    {
        public RECT rgrc0;
        public RECT rgrc1;
        public RECT rgrc2;
        public IntPtr lppos;
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(nint window, out RECT rectangle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y, int width, int height, uint flags);
}
