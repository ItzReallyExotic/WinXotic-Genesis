internal static class ChildHandles
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    internal static extern IntPtr GetStdHandle(int nStdHandle);
    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    internal static extern bool CloseHandle(IntPtr handle);
}
