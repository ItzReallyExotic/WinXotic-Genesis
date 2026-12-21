using GHelper.Helpers;
using Microsoft.Win32;
using System.Management;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace GHelper
{
    public class UpdatesController
    {
        public const int STATUS_PENDING = 0;
        public const int STATUS_NEW = 1;
        public const int STATUS_UPTODATE = -1;
        public const int STATUS_NOT_FOUND = 2;
        public const int STATUS_HIDDEN = 3;

        public struct DriverUpdate
        {
            public string categoryName;
            public string title;
            public string version;
            public string downloadUrl;
            public string sha256;
            public string size;
            public string? installed;
            public bool firmware;
            public string date;
            public string[] hardwares;
            public int status;
        }

        struct LocalDriver
        {
            public string matchId;
            public string version;
        }

        static readonly string[] SkipList = { "Armoury Crate & Aura Creator Installer", "MyASUS", "ASUS Smart Display Control", "Aura Wallpaper", "Virtual Pet", "Virtual Pet- Ultimate Edition", "Armoury Crate Control Interface", "Virtual Assistant" };

        static readonly HttpClient _httpClient = CreateHttpClient();

        static HttpClient CreateHttpClient()
        {
            var client = new HttpClient(new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All, AllowAutoRedirect = false });
            client.DefaultRequestHeaders.AcceptEncoding.ParseAdd("gzip, deflate, br");
            client.DefaultRequestHeaders.Add("User-Agent", "C# App");
            return client;
        }

        public async Task<List<DriverUpdate>> FetchUpdates(string url, CancellationToken token = default)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var endpoint) || endpoint.Scheme != "https" ||
                endpoint.Host != "rog.asus.com" || !endpoint.IsDefaultPort || endpoint.UserInfo.Length != 0)
                throw new InvalidDataException("Unexpected ASUS catalog address.");
            var json = await _httpClient.GetStringAsync(url, token);
            var data = JsonSerializer.Deserialize<JsonElement>(json);
            var result = data.GetProperty("Result");

            // fallback for bugged API
            if (result.ToString() == "" || result.GetProperty("Obj").GetArrayLength() == 0)
            {
                var urlFallback = url + "&tag=" + new Random().Next(10, 99);
                Logger.WriteLine(urlFallback);
                json = await _httpClient.GetStringAsync(urlFallback, token);
                data = JsonSerializer.Deserialize<JsonElement>(json);
            }

            var groups = data.GetProperty("Result").GetProperty("Obj");
            var updates = new List<DriverUpdate>();

            for (int i = 0; i < groups.GetArrayLength(); i++)
            {
                token.ThrowIfCancellationRequested();

                var categoryName = groups[i].GetProperty("Name").ToString();
                var files = groups[i].GetProperty("Files");

                for (int j = 0; j < files.GetArrayLength(); j++)
                {
                    var file = files[j];
                    var title = file.GetProperty("Title").ToString().Trim();
                    var version = file.GetProperty("Version").ToString().Trim().TrimStart('v', 'V');
                    if (title.Contains("Realtek LAN")) title += " " + Major(version);

                    if (!SkipList.Contains(title) && !title.Contains("Armoury Crate") && !title.Contains("EZ Flash", StringComparison.OrdinalIgnoreCase))
                    {
                        updates.Add(new DriverUpdate
                        {
                            categoryName = categoryName,
                            title = title,
                            version = version,
                            downloadUrl = file.GetProperty("DownloadUrl").GetProperty("Global").ToString(),
                            sha256 = file.TryGetProperty("sha256", out var hash) ? hash.ToString().Trim() : "",
                            size = file.TryGetProperty("FileSize", out var size) ? size.ToString() : "",
                            date = file.GetProperty("ReleaseDate").ToString(),
                            hardwares = file.TryGetProperty("HardwareInfoList", out var ids) ? ParseHardwares(ids) : [],

                            status = STATUS_NOT_FOUND,
                        });
                    }
                }
            }

            if (updates.Count == 0) throw new InvalidDataException("Empty ASUS catalog.");
            return updates.GroupBy(item => item.title, StringComparer.OrdinalIgnoreCase)
                .Select(group => group.OrderByDescending(item => Comparable(item.version))
                    .ThenByDescending(item => item.date).First()).ToList();
        }

        internal static Version? Comparable(string? value)
        {
            string text = (value ?? "").Trim().TrimStart('v', 'V');
            if (int.TryParse(text, out int single) && single >= 0) return new Version(single, 0, 0, 0);
            if (!Version.TryParse(text, out var v)) return null;
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build), Math.Max(0, v.Revision));
        }

        internal static int Compare(string? installed, string offered, bool firmware)
        {
            var active = Comparable(installed);
            var vendor = Comparable(offered);
            if (active == null || vendor == null) return STATUS_NOT_FOUND;
            if (firmware && (installed!.Contains('.') || offered.Contains('.')) &&
                installed.Count(c => c == '.') != offered.Count(c => c == '.')) return STATUS_NOT_FOUND;
            if (active >= vendor) return STATUS_UPTODATE;
            // Driver bundles may number releases differently from the active component.
            if (!firmware && active.Major != vendor.Major) return STATUS_NOT_FOUND;
            return STATUS_NEW;
        }

        public void ResolveStatus(List<DriverUpdate> updates, int type, string bios, CancellationToken token = default, string? model = null)
        {
            var inventory = type == 0 ? BuildInventory() : new List<LocalDriver>();
            if (type == 0 && inventory.Count == 0)
                throw new InvalidOperationException("Windows device inventory unavailable.");
            for (int n = 0; n < updates.Count; n++)
            {
                token.ThrowIfCancellationRequested();
                var u = updates[n];
                u.firmware = type == 1;
                if (u.firmware)
                {
                    u.installed = u.title.Contains("MCU", StringComparison.OrdinalIgnoreCase) ? McuFirmwareVersion(model)
                        : u.title.Contains("BIOS", StringComparison.OrdinalIgnoreCase) ? bios
                        : u.title.Contains("Firmware", StringComparison.OrdinalIgnoreCase) ? FirmwareVersion(u.title)
                        : null;
                }
                else if (u.title.Contains("MCU", StringComparison.OrdinalIgnoreCase) || u.hardwares.Length == 0)
                {
                    // The MCU appears again in the software feed, often with an older tool.
                    // Store apps and utilities without a device ID are not driver updates.
                    u.status = STATUS_HIDDEN;
                    updates[n] = u;
                    continue;
                }
                else
                {
                    var ids = u.hardwares.ToHashSet(StringComparer.OrdinalIgnoreCase);
                    var devices = inventory.Where(d => ids.Contains(d.matchId)).ToArray();
                    if (devices.Length == 0)
                    {
                        u.status = STATUS_HIDDEN;
                        updates[n] = u;
                        continue;
                    }
                    var active = devices.Select(d => d.version).Distinct().ToArray();
                    // Multiple components sharing a hardware ID are not one comparable version.
                    u.installed = active.Length == 1 ? active[0] : null;
                }
                u.status = Compare(u.installed, u.version, u.firmware);

                updates[n] = u;
            }
        }

        static string[] ParseHardwares(JsonElement hardwares)
        {
            if (hardwares.ValueKind != JsonValueKind.Array) return Array.Empty<string>();
            var list = new List<string>();
            for (int k = 0; k < hardwares.GetArrayLength(); k++)
                if (hardwares[k].TryGetProperty("hardwareid", out var id)) list.Add(id.ToString().Trim());
            return list.Where(id => !string.IsNullOrWhiteSpace(id)).ToArray();
        }

        static int Major(string version) => Comparable(version)?.Major ?? -1;

        List<LocalDriver> BuildInventory()
        {
            var list = new List<LocalDriver>();

            foreach (var deviceId in GetPresentDeviceIds())
            {
                if (CM_Locate_DevNodeW(out uint devInst, deviceId, 0) != 0) continue;

                var version = PropString(GetDevNodeProperty(devInst, DEVPKEY_Device_DriverVersion));
                if (version is not null)
                {

                    foreach (var hwid in PropList(GetDevNodeProperty(devInst, DEVPKEY_Device_HardwareIds)))
                        list.Add(new LocalDriver { matchId = hwid, version = version });
                }
            }
            return list;
        }

        internal static string? CurrentMcu(string? model, string? full, string? current)
        {
            // ASUS leaves FW version at the previous value after an MCU update.
            // Never compare a legacy field against a conflicting current reading.
            if (!string.IsNullOrWhiteSpace(full))
            {
                var parts = full.Trim().Split('.');
                if (parts.Length < 2 || (!string.IsNullOrEmpty(model) &&
                    !string.Equals(parts[^2], model, StringComparison.OrdinalIgnoreCase))) return null;
                if (Comparable(parts[^1]) == null || (!string.IsNullOrWhiteSpace(current) &&
                    Comparable(current) != Comparable(parts[^1]))) return null;
                return parts[^1];
            }
            if (!string.IsNullOrWhiteSpace(current)) return current.Trim();
            return null;
        }

        static string? McuFirmwareVersion(string? model)
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\ASUS\FWVersion\ROGMCUFW");
            return CurrentMcu(model, key?.GetValue("CurrentFullVersion")?.ToString(),
                key?.GetValue("CurrentVersion")?.ToString());
        }

        static string? FirmwareVersion(string title)
        {
            var key = title.Trim();
            if (key.Length < 2) return null;

            foreach (var deviceId in GetPresentDeviceIds())
            {
                if (!deviceId.StartsWith("UEFI\\RES", StringComparison.OrdinalIgnoreCase)) continue;
                if (CM_Locate_DevNodeW(out uint devInst, deviceId, 0) != 0) continue;

                var name = PropString(GetDevNodeProperty(devInst, DEVPKEY_Device_DeviceDesc));
                if (!string.Equals(name, key, StringComparison.OrdinalIgnoreCase)) continue;
                if (PropString(GetDevNodeProperty(devInst, DEVPKEY_Device_DriverProvider)) == "Microsoft") continue;

                var version = PropString(GetDevNodeProperty(devInst, DEVPKEY_Device_DriverVersion));

                return version;
            }
            return null;
        }

        public string GetSerialNumber()
        {
            try
            {
                using var searcher = new ManagementObjectSearcher("SELECT SerialNumber FROM Win32_BIOS");
                using var collection = searcher.Get();
                foreach (ManagementObject obj in collection)
                    using (obj) return obj["SerialNumber"]?.ToString()?.Trim() ?? string.Empty;
            }
            catch (Exception ex)
            {
                Logger.WriteLine(ex.ToString());
            }
            return string.Empty;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct DEVPROPKEY
        {
            public Guid fmtid;
            public uint pid;
        }

        static readonly DEVPROPKEY DEVPKEY_Device_DeviceDesc = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 2 };
        static readonly DEVPROPKEY DEVPKEY_Device_HardwareIds = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 3 };
        static readonly DEVPROPKEY DEVPKEY_Device_DriverVersion = new() { fmtid = new Guid("a8b865dd-2e3d-4094-ad97-e593a70c75d6"), pid = 3 };
        static readonly DEVPROPKEY DEVPKEY_Device_DriverProvider = new() { fmtid = new Guid("a8b865dd-2e3d-4094-ad97-e593a70c75d6"), pid = 9 };

        const uint CM_GETIDLIST_FILTER_PRESENT = 0x00000100;

        [DllImport("CfgMgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_List_SizeW(out uint pulLen, string? pszFilter, uint ulFlags);

        [DllImport("CfgMgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Get_Device_ID_ListW(string? pszFilter, char[] Buffer, uint BufferLen, uint ulFlags);

        [DllImport("CfgMgr32.dll", CharSet = CharSet.Unicode)]
        static extern int CM_Locate_DevNodeW(out uint pdnDevInst, string pDeviceID, uint ulFlags);

        [DllImport("CfgMgr32.dll")]
        static extern int CM_Get_DevNode_PropertyW(uint dnDevInst, in DEVPROPKEY PropertyKey, out uint PropertyType, byte[]? PropertyBuffer, ref uint PropertyBufferSize, uint ulFlags);

        static string[] GetPresentDeviceIds()
        {
            if (CM_Get_Device_ID_List_SizeW(out uint len, null, CM_GETIDLIST_FILTER_PRESENT) != 0 || len == 0) return Array.Empty<string>();
            var buffer = new char[len];
            if (CM_Get_Device_ID_ListW(null, buffer, len, CM_GETIDLIST_FILTER_PRESENT) != 0) return Array.Empty<string>();
            return new string(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
        }

        const int CR_BUFFER_SMALL = 0x1A;

        static byte[]? GetDevNodeProperty(uint devInst, DEVPROPKEY key)
        {
            var buffer = new byte[2048];
            uint size = (uint)buffer.Length;
            int cr = CM_Get_DevNode_PropertyW(devInst, key, out _, buffer, ref size, 0);
            if (cr == CR_BUFFER_SMALL)
            {
                buffer = new byte[size];
                cr = CM_Get_DevNode_PropertyW(devInst, key, out _, buffer, ref size, 0);
            }
            if (cr != 0 || size == 0) return null;
            return size == buffer.Length ? buffer : buffer[..(int)size];
        }

        static string? PropString(byte[]? buffer) => buffer is null ? null : Encoding.Unicode.GetString(buffer).TrimEnd('\0');

        static string[] PropList(byte[]? buffer) => buffer is null ? Array.Empty<string>() : Encoding.Unicode.GetString(buffer).Split('\0', StringSplitOptions.RemoveEmptyEntries);
    }
}
