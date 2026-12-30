using Microsoft.Win32;
using NAudio.CoreAudioApi;
using System.Diagnostics;

namespace GHelper;

/// <summary>
/// Local discovery only. Run on a worker when refreshing mixer connections.
/// A product name, process or audio endpoint is never proof of a control session.
/// </summary>
internal static class MixerInventory
{
    private sealed record Product(string Name, string[] InstallNames, string[] Processes, string[] DeviceNames);

    private static readonly Product[] Products =
    [
        new("BEACN", ["BEACN"], ["BEACN", "BEACN App", "BEACNApp"], ["BEACN"]),
        new("Elgato Wave Link", ["Wave Link", "WaveLink"], ["WaveLink", "Wave Link", "WaveLink3"], ["Wave Link", "WaveLink"]),
        new("Elgato Stream Deck", ["Stream Deck", "StreamDeck"], ["StreamDeck"], ["Stream Deck"]),
        new("SteelSeries Sonar", ["SteelSeries Sonar"], ["SteelSeriesSonar"], ["SteelSeries Sonar", "SteelSeries - Sonar"]),
        new("SteelSeries GG", ["SteelSeries GG"], ["SteelSeriesGG", "SteelSeriesGGClient"], []),
        new("GoXLR", ["GoXLR"], ["GoXLR App", "GoXLR", "goxlr-daemon"], ["GoXLR"]),
        new("Voicemeeter", ["Voicemeeter"], ["voicemeeter", "voicemeeter8", "voicemeeterpro", "voicemeeterx64", "voicemeeter8x64", "voicemeeterpro_x64"], ["Voicemeeter"]),
        new("VB-CABLE", ["VB-CABLE", "VB-Audio Virtual Cable"], [], ["VB-Audio Virtual Cable", "VB-Audio Cable"]),
        new("RØDE UNIFY", ["RØDE UNIFY", "RODE UNIFY"], ["RØDE UNIFY", "RODE UNIFY", "RodeUnify"], ["RØDE UNIFY", "RODE UNIFY"]),
        new("RØDECaster", ["RØDECaster", "RODECaster"], ["RØDECaster App", "RODECaster App"], ["RØDECaster", "RODECaster"]),
        new("MOTU CueMix", ["CueMix"], ["CueMix 5", "CueMix FX"], ["CueMix"]),
        new("Focusrite Control", ["Focusrite Control"], ["Focusrite Control", "Focusrite Control 2"], ["Focusrite Control"]),
        new("RME TotalMix", ["TotalMix"], ["TotalMixFX", "TotalMix"], ["TotalMix"])
    ];

    private static bool Matches(string name, string[] patterns) =>
        patterns.Any(pattern => name.Contains(pattern, StringComparison.OrdinalIgnoreCase));

    internal sealed record Output(string Id, string Name, int Volume, bool Muted)
    {
        public override string ToString() => $"{Name}   ·   {Volume}%{(Muted ? "   muted" : "")}";
    }

    // Reopen on the worker by immutable endpoint ID. Never target a replacement or a recording input.
    internal static Output Adjust(string id, int step)
    {
        using var system = new MMDeviceEnumerator();
        using var device = system.GetDevice(id);
        if (device.ID != id || device.State != DeviceState.Active || !ExternalOutput(device))
            throw new InvalidOperationException("Output unavailable");
        var volume = device.AudioEndpointVolume;
        if (step is -2 or 2)
            volume.MasterVolumeLevelScalar = Math.Clamp(volume.MasterVolumeLevelScalar + step / 100f, 0, 1);
        return Read(device);
    }

    private static bool ExternalOutput(MMDevice d)
    {
        if (d.DataFlow != DataFlow.Render) return false;
        string name = d.DeviceFriendlyName + " | " + d.FriendlyName;
        return !Matches(name, ["WinXotic", "VB-Audio", "Voicemeeter", "CABLE Input"]) &&
            Products.Any(p => Matches(name, p.DeviceNames));
    }

    private static Output Read(MMDevice d) => new(d.ID, d.FriendlyName,
        (int)Math.Round(100 * d.AudioEndpointVolume.MasterVolumeLevelScalar), d.AudioEndpointVolume.Mute);

    internal static string[] Scan(List<Output>? outputs = null)
    {
        var installed = new HashSet<Product>();
        var running = new HashSet<Product>();
        var endpoints = new Dictionary<Product, (int Playback, int Recording)>();
        var incomplete = new HashSet<string>();

        // Only read Windows uninstall display names. Never follow paths or run uninstall commands.
        foreach (var hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var apps = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                if (apps is null) continue;
                foreach (var key in apps.GetSubKeyNames())
                {
                    try
                    {
                        using var app = apps.OpenSubKey(key);
                        if (app?.GetValue("DisplayName", null, RegistryValueOptions.DoNotExpandEnvironmentNames) is not string name) continue;
                        foreach (var product in Products)
                            if (Matches(name, product.InstallNames)) installed.Add(product);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        incomplete.Add("installed apps");
                    }
                }
            }
            catch (Exception) { incomplete.Add("installed apps"); }
        }

        try
        {
            using var current = Process.GetCurrentProcess();
            int session = current.SessionId;
            foreach (var process in Process.GetProcesses())
            using (process)
            {
                try
                {
                    var name = process.ProcessName;
                    foreach (var product in Products)
                        if (product.Processes.Contains(name, StringComparer.OrdinalIgnoreCase) && process.SessionId == session)
                            running.Add(product);
                }
                catch (InvalidOperationException) { } // Process exited during enumeration.
                catch (System.ComponentModel.Win32Exception) { incomplete.Add("running apps"); }
            }
        }
        catch (Exception) { incomplete.Add("running apps"); }

        try
        {
            using var system = new MMDeviceEnumerator();
            foreach (var device in system.EnumerateAudioEndPoints(DataFlow.All, DeviceState.Active))
            using (device)
            {
                try
                {
                    // DeviceFriendlyName also identifies the driver behind renamed WinXotic routes.
                    string name = device.DeviceFriendlyName + " | " + device.FriendlyName;
                    var flow = device.DataFlow;
                    if (outputs != null && ExternalOutput(device))
                    {
                        try { outputs.Add(Read(device)); }
                        catch (Exception) { incomplete.Add("playback controls"); }
                    }
                    foreach (var product in Products)
                    {
                        if (!Matches(name, product.DeviceNames)) continue;
                        var counts = endpoints.GetValueOrDefault(product);
                        if (flow == DataFlow.Render) counts.Playback++;
                        else if (flow == DataFlow.Capture) counts.Recording++;
                        endpoints[product] = counts;
                    }
                }
                catch (Exception) { incomplete.Add("audio devices"); } // Hot unplug.
            }
        }
        catch (Exception) { incomplete.Add("audio devices"); }

        var lines = new List<string>();
        foreach (var product in Products)
        {
            var facts = new List<string>();
            if (installed.Contains(product)) facts.Add("installed");
            if (running.Contains(product)) facts.Add("running");
            if (endpoints.TryGetValue(product, out var counts))
            {
                if (counts.Playback > 0) facts.Add($"{counts.Playback} playback");
                if (counts.Recording > 0) facts.Add($"{counts.Recording} recording");
            }
            if (facts.Count > 0) lines.Add(product.Name + " · " + string.Join(" · ", facts));
        }
        if (incomplete.Count > 0) lines.Add("Partial scan · " + string.Join(", ", incomplete));
        return lines.ToArray();
    }
}
