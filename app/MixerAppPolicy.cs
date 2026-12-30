using System.Diagnostics;
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;

namespace GHelper;

// Windows persists this preference by application identity. Only the render
// Console and Multimedia roles are touched. Never change global defaults.
internal static class MixerAppPolicy
{
    const string Prefix = @"\\?\SWD#MMDEVAPI#";
    const string Suffix = "#{e6327cad-dcec-4949-ae8a-991e976a79d2}";
    const int Render = 0, ConsoleRole = 0, MediaRole = 1;
    static readonly object Gate = new();

    internal static string? Get(int pid) => TryGet(pid, out var id) ? id : null;

    // True with null means Windows default. False means a safe restore
    // point could not be established, including dissimilar role overrides.
    internal static bool TryGet(int pid, out string? deviceId)
    {
        string? value = null;
        bool ok = Access(pid, (factory, process) => ReadBoth(factory, (uint)process.Id, out value));
        deviceId = ok ? value : null;
        return ok;
    }

    internal static bool Set(int pid, string? renderDeviceId) => Access(pid, (factory, process) =>
    {
        if (renderDeviceId != null)
        {
            using var devices = new MMDeviceEnumerator();
            using var device = devices.GetDevice(renderDeviceId);
            if (device.DataFlow != DataFlow.Render || device.State != DeviceState.Active ||
                !Same(device.ID, renderDeviceId)) return false;
        }
        if (!ReadBoth(factory, (uint)pid, out var original)) return false;
        if (Same(original, renderDeviceId)) return true;
        bool verified = false;
        try
        {
            verified = Write(factory, process, MediaRole, renderDeviceId) &&
                       Write(factory, process, ConsoleRole, renderDeviceId) &&
                       ReadBoth(factory, (uint)pid, out var actual) && Same(actual, renderDeviceId);
            return verified;
        }
        finally
        {
            if (!verified)
            {
                Write(factory, process, MediaRole, original);
                Write(factory, process, ConsoleRole, original);
            }
        }
    });

    static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    static bool ReadBoth(nint factory, uint pid, out string? id) =>
        Read(factory, pid, MediaRole, out id) && Read(factory, pid, ConsoleRole, out var other) && Same(id, other);

    static bool Read(nint factory, uint pid, int role, out string? id)
    {
        id = null;
        int hr = Method<GetEndpoint>(factory, 26)(factory, pid, Render, role, out var h);
        try
        {
            if (hr == unchecked((int)0x80070490)) return true; // ERROR_NOT_FOUND
            if (hr < 0) return false;
            if (h == 0) return true;
            var p = WindowsGetStringRawBuffer(h, out uint length);
            if (length == 0) return true;
            var raw = Marshal.PtrToStringUni(p, checked((int)length));
            if (raw == null || !raw.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) ||
                !raw.EndsWith(Suffix, StringComparison.OrdinalIgnoreCase)) return false;
            id = raw[Prefix.Length..^Suffix.Length];
            return id.Length > 0;
        }
        finally { if (h != 0) WindowsDeleteString(h); }
    }

    static bool Write(nint factory, Process process, int role, string? id)
    {
        nint h = id == null ? 0 : HString(Prefix + id + Suffix);
        try
        {
            return !process.HasExited && Method<SetEndpoint>(factory, 25)(factory, (uint)process.Id, Render, role, h) >= 0;
        }
        finally { if (h != 0) WindowsDeleteString(h); }
    }

    static bool Access(int pid, Func<nint, Process, bool> action)
    {
        if (pid <= 0 || !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 20348)) return false;
        lock (Gate)
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited) return false;
            int hr = RoInitialize(1);
            if (hr < 0 && hr != unchecked((int)0x80010106)) return false; // already STA
            nint name = 0, factory = 0;
            try
            {
                name = HString("Windows.Media.Internal.AudioPolicyConfig");
                Guid iid = OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
                    ? new("ab3d4648-e242-459f-b02f-541c70306324")
                    : new("2a59116d-6c4f-45e0-a74f-707e3fef9258");
                return RoGetActivationFactory(name, in iid, out factory) >= 0 && factory != 0 &&
                       !process.HasExited && action(factory, process);
            }
            finally
            {
                if (factory != 0) Marshal.Release(factory);
                if (name != 0) WindowsDeleteString(name);
                if (hr >= 0) RoUninitialize();
            }
        }
        catch (Exception ex) { Debug.WriteLine(ex); return false; }
    }

    static nint HString(string value)
    {
        Marshal.ThrowExceptionForHR(WindowsCreateString(value, (uint)value.Length, out var h));
        return h;
    }

    // EarTrumpet IAudioPolicyConfigFactoryVariantFor21H2 and Downlevel:
    // six IInspectable slots, nineteen policy methods, then Set and Get.
    static T Method<T>(nint factory, int slot) where T : Delegate =>
        Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(factory), slot * IntPtr.Size));
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int GetEndpoint(nint self, uint pid, int flow, int role, out nint id);
    [UnmanagedFunctionPointer(CallingConvention.StdCall)]
    delegate int SetEndpoint(nint self, uint pid, int flow, int role, nint id);
    [DllImport("combase.dll")] static extern int RoInitialize(int mode);
    [DllImport("combase.dll")] static extern void RoUninitialize();
    [DllImport("combase.dll")] static extern int RoGetActivationFactory(nint name, in Guid iid, out nint factory);
    [DllImport("combase.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern int WindowsCreateString(string s, uint length, out nint h);
    [DllImport("combase.dll")] static extern nint WindowsGetStringRawBuffer(nint h, out uint length);
    [DllImport("combase.dll")] static extern int WindowsDeleteString(nint h);
}
