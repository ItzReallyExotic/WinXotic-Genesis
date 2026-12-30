using System.Runtime.InteropServices;

namespace GHelper;

internal static class MixerWorker
{
    [DllImport("ole32.dll")]
    private static extern int CoInitializeEx(IntPtr reserved, uint flags);
    [DllImport("ole32.dll")]
    private static extern void CoUninitialize();

    // Callers return only managed snapshots. Never await between COM setup and teardown.
    internal static Task<T> Run<T>(Func<T> scan) => Task.Run(() =>
    {
        Marshal.ThrowExceptionForHR(CoInitializeEx(IntPtr.Zero, 0)); // COINIT_MULTITHREADED
        try { return scan(); }
        finally { CoUninitialize(); } // Balance both S_OK and S_FALSE.
    });
    internal static Task Run(Action work) => Run(() => { work(); return true; });
}
