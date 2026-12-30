using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace WinXotic.Beacn;

// Mix Create only. Never open an associated interface, detach a driver
// or claim a Windows audio endpoint.
internal sealed class Usb : IDisposable
{
    private const string Hardware = @"USB\VID_33AE&PID_0007&MI_00";
    private const byte In = 0x83, Out = 0x03, Alternate = 1;
    private const uint PresentInterfaces = 0x12, TransferTimeout = 3;
    private readonly SafeFileHandle file;
    private readonly WinUsbHandle handle;
    private readonly int readSize;
    private byte? restoreAlternate;
    private readonly object readers = new(), writers = new();
    private int closing;
    public string Description { get; }

    private Usb(SafeFileHandle device, WinUsbHandle usb, int input, int output)
    {
        file = device;
        handle = usb;
        readSize = input;
        Description = $"BEACN Mix Create · 33AE:0007 MI_00 alt 1 · WinUSB interrupt IN 0x83 ({input} B), OUT 0x03 ({output} B)";
    }

    internal static string Inspect()
    {
        using var device = Connect(false);
        return device.Description;
    }

    public static Usb Open() => Connect(true);

    private static Usb Connect(bool transfers)
    {
        if (!OperatingSystem.IsWindows() || !Environment.Is64BitProcess)
            throw new PlatformNotSupportedException("Use the Windows x64 build.");
        var paths = FindPaths();
        if (paths.Count == 0)
            throw new FileNotFoundException("Mix Create MI_00 is unavailable. Check the connection and WinUSB binding.");
        if (paths.Count != 1)
            throw new IOException("Multiple Mix Create interfaces detected. Connect only one controller.");
        // WinUsb_Initialize requires an overlapped file even for synchronous
        // WinUSB calls. Inspect issues descriptor requests only.
        var device = CreateFileW(paths[0], 0xc0000000, transfers ? 0u : 3u, 0, 3, 0x40000000, 0);
        try
        {
            if (device.IsInvalid) throw Error();
            if (!WinUsb_Initialize(device, out var usb)) throw Error();
            byte? restore = null;
            try
            {
                var descriptor = new byte[18];
                if (!WinUsb_GetDescriptor(usb, 1, 0, 0, descriptor, 18, out uint length)) throw Error();
                if (length != 18 || !MatchesDevice(descriptor)) throw new InvalidDataException("Unexpected USB device descriptor.");
                if (!WinUsb_QueryInterfaceSettings(usb, Alternate, out var iface)) throw Error();
                if (!MatchesInterface(iface)) throw new InvalidDataException("Unexpected control interface descriptor.");
                var pipes = new PipeInfo[iface.Endpoints];
                for (byte i = 0; i < pipes.Length; i++)
                    if (!WinUsb_QueryPipe(usb, Alternate, i, out pipes[i])) throw Error();
                var (input, output) = ValidatePipes(pipes);
                if (transfers)
                {
                    if (!WinUsb_GetCurrentAlternateSetting(usb, out byte previous)) throw Error();
                    if (previous != Alternate)
                    {
                        if (!WinUsb_SetCurrentAlternateSetting(usb, Alternate)) throw Error();
                        restore = previous;
                    }
                    uint poll = 55, write = 1000;
                    if (!WinUsb_SetPipePolicy(usb, In, TransferTimeout, sizeof(uint), ref poll) ||
                        !WinUsb_SetPipePolicy(usb, Out, TransferTimeout, sizeof(uint), ref write))
                        throw Error();
                }
                return new Usb(device, usb, input, output) { restoreAlternate = restore };
            }
            catch
            {
                if (restore.HasValue) WinUsb_SetCurrentAlternateSetting(usb, restore.Value);
                usb.Dispose();
                throw;
            }
        }
        catch { device.Dispose(); throw; }
    }

    private static bool MatchesDevice(byte[] d) => d.Length == 18 && d[0] == 18 && d[1] == 1 &&
        BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(8)) == 0x33ae &&
        BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(10)) == 0x0007;

    private static bool MatchesInterface(InterfaceDescriptor d) =>
        d.Length == 9 && d.Type == 4 && d.Number == 0 && d.Alternate == Alternate &&
        d.Class == 0xff && d.Endpoints is >= 2 and <= 30;

    // beacn-lib 733603b823fbcbca2b48c8c0743984f2c2cb9da9.
    private static (int Input, int Output) ValidatePipes(PipeInfo[] pipes)
    {
        int input = 0, output = 0;
        foreach (var pipe in pipes)
        {
            if (pipe.Id != In && pipe.Id != Out) continue;
            if (pipe.Type != 3 || pipe.MaxPacket == 0 || (pipe.Id == In ? input : output) != 0)
                throw new InvalidDataException("Invalid or duplicate Mix Create interrupt pipe.");
            if (pipe.Id == In) input = pipe.MaxPacket;
            else output = pipe.MaxPacket;
        }
        if (input == 0 || output == 0)
            throw new InvalidDataException("Expected Mix Create interrupt endpoints 0x83 and 0x03.");
        return (input, output);
    }

    private static List<string> FindPaths()
    {
        var found = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var instances = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Enum\" + Hardware);
        if (instances == null) return new();
        foreach (string instance in instances.GetSubKeyNames())
        {
            using var key = instances.OpenSubKey(instance);
            if (!string.Equals(key?.GetValue("Service") as string, "WinUSB", StringComparison.OrdinalIgnoreCase)) continue;
            using var parameters = key!.OpenSubKey("Device Parameters");
            object? value = parameters?.GetValue("DeviceInterfaceGUIDs") ?? parameters?.GetValue("DeviceInterfaceGUID");
            string[] names = value switch { string[] many => many, string one => new[] { one }, _ => Array.Empty<string>() };
            foreach (string name in names)
            {
                if (!Guid.TryParse(name, out var guid) || guid == Guid.Empty) continue;
                string id = Hardware + "\\" + instance;
                nint set = SetupDiGetClassDevsW(ref guid, id, 0, PresentInterfaces);
                if (set == -1) throw Error();
                try
                {
                    for (uint index = 0; ; index++)
                    {
                        var item = new DeviceInterface { Size = Marshal.SizeOf<DeviceInterface>() };
                        if (!SetupDiEnumDeviceInterfaces(set, 0, ref guid, index, ref item))
                        {
                            if (Marshal.GetLastWin32Error() == 259) break; // ERROR_NO_MORE_ITEMS
                            throw Error();
                        }
                        if ((item.Flags & 1) == 0) continue;
                        var info = new DeviceInfo { Size = Marshal.SizeOf<DeviceInfo>() };
                        if (SetupDiGetDeviceInterfaceDetailW(set, ref item, 0, 0, out int size, ref info) ||
                            Marshal.GetLastWin32Error() != 122) throw Error();
                        if (size < 8 || size > 65536) throw new InvalidDataException("Invalid USB interface path size.");
                        nint detail = Marshal.AllocHGlobal(size);
                        try
                        {
                            Marshal.WriteInt32(detail, 8); // x64 SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize
                            if (!SetupDiGetDeviceInterfaceDetailW(set, ref item, detail, size, out _, ref info)) throw Error();
                            var actual = new StringBuilder(256);
                            if (!SetupDiGetDeviceInstanceIdW(set, ref info, actual, actual.Capacity, out _)) throw Error();
                            if (!id.Equals(actual.ToString(), StringComparison.OrdinalIgnoreCase)) continue;
                            // DevicePath starts after the DWORD, regardless of cbSize.
                            string path = Marshal.PtrToStringUni(detail + 4, (size - 4) / 2)!.Split('\0')[0];
                            if (path.StartsWith(@"\\?\usb#vid_33ae&pid_0007&mi_00#", StringComparison.OrdinalIgnoreCase))
                                found.Add(path);
                        }
                        finally { Marshal.FreeHGlobal(detail); }
                    }
                }
                finally { SetupDiDestroyDeviceInfoList(set); }
            }
        }
        return new(found);
    }

    public void Write(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (data.Length is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(data));
        lock (writers)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            if (!WinUsb_WritePipe(handle, Out, data, (uint)data.Length, out uint sent, 0)) throw Error();
            if (sent != data.Length) throw new IOException("Short Mix Create write.");
        }
    }

    public byte[] Read()
    {
        lock (readers)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref closing) != 0, this);
            byte[] data = new byte[readSize];
            if (!WinUsb_ReadPipe(handle, In, data, (uint)data.Length, out uint received, 0))
            {
                int code = Marshal.GetLastWin32Error();
                if (code is 121 or 1460) return Array.Empty<byte>();
                throw new Win32Exception(code);
            }
            return received == data.Length ? data : data.AsSpan(0, checked((int)received)).ToArray();
        }
    }

    public void Dispose()
    {
        // Reject new work, then drain the two finite synchronous transfers.
        // No flush, reset or vendor command is sent on shutdown.
        Interlocked.Exchange(ref closing, 1);
        lock (readers) lock (writers)
        {
            if (restoreAlternate.HasValue)
            {
                WinUsb_SetCurrentAlternateSetting(handle, restoreAlternate.Value);
                restoreAlternate = null;
            }
            handle.Dispose();
            file.Dispose();
        }
    }

    private static Win32Exception Error() => new(Marshal.GetLastWin32Error());
    private sealed class WinUsbHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public WinUsbHandle() : base(true) { }
        protected override bool ReleaseHandle() => WinUsb_Free(handle);
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInfo { public int Size; public Guid Class; public uint Instance; public nuint Reserved; }
    [StructLayout(LayoutKind.Sequential)]
    private struct DeviceInterface { public int Size; public Guid Class; public uint Flags; public nuint Reserved; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct InterfaceDescriptor { public byte Length, Type, Number, Alternate, Endpoints, Class, Subclass, Protocol, StringIndex; }
    [StructLayout(LayoutKind.Sequential)]
    private struct PipeInfo { public int Type; public byte Id; public ushort MaxPacket; public byte Interval; }

    private const string Setup = "setupapi.dll", WinUsb = "winusb.dll";
    [DllImport(Setup, ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint SetupDiGetClassDevsW(ref Guid guid, string id, nint parent, uint flags);
    [DllImport(Setup, SetLastError = true)]
    private static extern bool SetupDiEnumDeviceInterfaces(nint set, nint info, ref Guid guid, uint index, ref DeviceInterface item);
    [DllImport(Setup, ExactSpelling = true, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInterfaceDetailW(nint set, ref DeviceInterface item, nint detail, int length, out int required, ref DeviceInfo info);
    [DllImport(Setup, ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiGetDeviceInstanceIdW(nint set, ref DeviceInfo info, StringBuilder id, int capacity, out int required);
    [DllImport(Setup)]
    private static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, nint security, uint creation, uint flags, nint template);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_Initialize(SafeFileHandle file, out WinUsbHandle usb);
    [DllImport(WinUsb)]
    private static extern bool WinUsb_Free(nint handle);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_GetDescriptor(WinUsbHandle usb, byte type, byte index, ushort language, [Out] byte[] buffer, uint size, out uint length);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_QueryInterfaceSettings(WinUsbHandle usb, byte alternate, out InterfaceDescriptor descriptor);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_GetCurrentAlternateSetting(WinUsbHandle usb, out byte alternate);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_SetCurrentAlternateSetting(WinUsbHandle usb, byte alternate);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_QueryPipe(WinUsbHandle usb, byte alternate, byte index, out PipeInfo info);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_SetPipePolicy(WinUsbHandle usb, byte pipe, uint type, uint length, ref uint value);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_WritePipe(WinUsbHandle usb, byte pipe, byte[] buffer, uint size, out uint written, nint overlapped);
    [DllImport(WinUsb, SetLastError = true)]
    private static extern bool WinUsb_ReadPipe(WinUsbHandle usb, byte pipe, [Out] byte[] buffer, uint size, out uint received, nint overlapped);
}
