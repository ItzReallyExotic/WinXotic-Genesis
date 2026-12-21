using System.Diagnostics;

namespace GHelper;

// Only the short-lived child enters ADLX. This keeps native driver faults and
// indefinite driver waits outside the tray, UI, and independent voice agent.
internal static class AmdDriverSession
{
    private const int Marker = 0x5200;
    private static readonly object Gate = new();
    private static long retryAfter;
    internal readonly record struct State(bool Available, bool Supported, bool Enabled);
    internal readonly record struct Snapshot(int Bits)
    {
        internal State Read(int feature)
        {
            if (feature is < 1 or > 3) throw new ArgumentOutOfRangeException(nameof(feature));
            int value = (Bits >> ((feature - 1) * 2)) & 3;
            return new(value != 0, value >= 2, value == 3);
        }
    }

    [System.Runtime.InteropServices.DllImport("ExoticAdlxBridge.dll", CallingConvention =
        System.Runtime.InteropServices.CallingConvention.Cdecl, EntryPoint = "ExoticAdlxTransaction")]
    private static extern int Transaction(int feature, int target);

    internal static int RunWorker(string command)
    {
        try
        {
            if (command == "read") return Transaction(0, 0);
            if (command.Length != 2 || command[0] is < '1' or > '3' ||
                command[1] is not ('0' or '1' or 't')) return 2;
            return Transaction(command[0] - '0', command[1] == 't' ? 2 : command[1] - '0');
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return 7;
        }
    }

    internal static Snapshot Query() => Request("read");
    internal static State Change(int feature, bool? target = null) =>
        Request(feature.ToString(System.Globalization.CultureInfo.InvariantCulture) +
            (target == null ? "t" : target.Value ? "1" : "0")).Read(feature);

    private static Snapshot Request(string command)
    {
        lock (Gate)
        {
            if (Environment.TickCount64 < retryAfter) return default;
            try
            {
                var start = new ProcessStartInfo(Environment.ProcessPath!, "--genesis-adlx " + command)
                {
                    WorkingDirectory = AppContext.BaseDirectory, UseShellExecute = false, CreateNoWindow = true
                };
                using var child = Process.Start(start) ?? throw new InvalidOperationException("No ADLX worker");
                if (!child.WaitForExit(6000))
                {
                    if (!child.HasExited) child.Kill();
                    child.WaitForExit(1000);
                    throw new TimeoutException();
                }
                int code = child.ExitCode;
                if ((code & ~63) == Marker) return new(code & 63);
                Logger.WriteLine($"AMD worker {command} returned 0x{code:X8}. No automatic replay.");
                if (code is >= 2 and <= 5) return default;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException
                or IOException or TimeoutException or UnauthorizedAccessException)
            {
                Logger.WriteLine($"AMD worker {command} unavailable: {ex.GetType().Name}");
            }
            retryAfter = Environment.TickCount64 + 30000;
            return default;
        }
    }
}
