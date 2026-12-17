using Microsoft.Win32;
using System.Diagnostics;
using System.Globalization;

namespace GHelper.Streaming;

// Chiaki-ng v1.10.1 gui/src/settings.cpp and gui/include/settings.h.
// Qt's Windows native format uses the profile's "settings" subkey.
// Keep the known, nonsecret fields isolated from registration, PSN, and mappings.
internal static class PlayStationSettings
{
    internal const string Root = @"Software\Chiaki\Chiaki";
    internal static readonly string[] Resolutions = ["360p", "540p", "720p", "1080p"];
    internal static readonly string[] Codecs = ["h264", "h265", "h265_hdr"];
    internal static readonly string[] Decoders = ["auto", "none", "d3d11va", "dxva2", "vulkan"];
    internal static readonly string[] Renderers = ["vulkan", "opengl"];
    internal static readonly string[] FrameMixers = ["none", "oversample", "hermite", "linear", "cubic"];
    internal static readonly string[] Rumble = ["Off", "Very weak", "Weak", "Normal", "Strong", "Very Strong"];
    internal static readonly (string Name, string Resolution, int Bitrate)[] Presets =
    [
        ("Battery", "720p", 10000), ("Balanced", "1080p", 15000), ("Quality", "1080p", 28000),
        ("Maximum quality", "1080p", 40000), ("Remote internet", "720p", 8500)
    ];
    internal sealed record Settings(string Resolution, int Fps, int Bitrate, string Codec, string Decoder,
        string Renderer, bool VSync, bool Direct, bool ZeroCopy, string FrameMixer, int Volume,
        int Buffer, bool MicStartsMuted, string Haptics);

    internal static string ProfilePath(string chosen)
    {
        using var global = Registry.CurrentUser.OpenSubKey(Root + @"\settings");
        string profile = chosen.Length > 0 ? chosen : global?.GetValue("current_profile") as string ?? "";
        if (profile.Length > 0 && (!PlayStationBackend.ValidLabel(profile) || profile.IndexOfAny(['/', '\\']) >= 0))
            throw new ArgumentException("Use a valid Chiaki-ng profile name.");
        return (profile.Length == 0 ? Root : Root + "-" + profile) + @"\settings";
    }

    private static string Suffix(bool ps5, bool remote) => (remote ? "remote_" : "local_") + (ps5 ? "ps5" : "ps4");
    private static string CodecKey(bool ps5, bool remote) => ps5 ? "codec_" + Suffix(true, remote) : "codec_ps4";

    internal static Settings Read(RegistryKey key, bool ps5, bool remote)
    {
        string Text(string name, string[] options, string fallback) =>
            key.GetValue(name) is string value && options.Contains(value) ? value : fallback;
        int Number(string name, int fallback, int min, int max) =>
            int.TryParse(Convert.ToString(key.GetValue(name), CultureInfo.InvariantCulture), CultureInfo.InvariantCulture, out int value)
                ? Math.Clamp(value, min, max) : fallback;
        bool Flag(string name, bool fallback) => key.GetValue(name) switch
        {
            string value when bool.TryParse(value, out bool enabled) => enabled,
            int number => number != 0,
            _ => fallback
        };
        string suffix = Suffix(ps5, remote);
        return new Settings(Text("resolution_" + suffix, Resolutions, ps5 && !remote ? "1080p" : "720p"),
            Number("fps_" + suffix, 60, 30, 60) == 30 ? 30 : 60, Number("bitrate_" + suffix, 0, 0, 100000),
            ps5 ? Text(CodecKey(true, remote), Codecs, "h265") : "h264",
            Text("hw_decoder", Decoders, "auto"), Text("render_backend", Renderers, "vulkan"),
            Flag("vsync", false), Flag("direct_frame_mapping", true), Flag("use_zero_copy", true),
            Text("placebo_frame_mixer", FrameMixers, "none"), Number("audio_volume", 128, 0, 128),
            Number("audio_buffer_size", 0, 0, 65536), !Flag("start_mic_unmuted", false),
            Text("rumble_haptics_intensity", Rumble, "Normal"));
    }

    internal static Settings Preset(Settings current, int index, bool ps5)
    {
        var target = Presets[index];
        return current with
        {
            Resolution = !ps5 && target.Resolution == "1080p" ? "720p" : target.Resolution,
            Fps = 60, Bitrate = target.Bitrate, Codec = ps5 ? "h265" : "h264",
            Decoder = "auto", Direct = true, ZeroCopy = true
        };
    }

    internal static bool ClientRunning()
    {
        foreach (string name in new[] { "chiaki", "chiaki-ng" })
        {
            var processes = Process.GetProcessesByName(name);
            try { if (processes.Length > 0) return true; }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        return false;
    }

    internal static void Save(RegistryKey key, bool ps5, bool remote, Settings settings)
    {
        if (!Resolutions.Contains(settings.Resolution) || !Codecs.Contains(settings.Codec) ||
            !Decoders.Contains(settings.Decoder) || !Renderers.Contains(settings.Renderer) ||
            !FrameMixers.Contains(settings.FrameMixer) || !Rumble.Contains(settings.Haptics) ||
            settings.Fps is not (30 or 60) || settings.Bitrate is < 0 or > 100000 ||
            settings.Volume is < 0 or > 128 || settings.Buffer is < 0 or > 65536)
            throw new ArgumentException("One or more PlayStation settings are outside the supported range.");
        if (settings.Renderer == "opengl" && (settings.Codec == "h265_hdr" || settings.Decoder == "vulkan"))
            throw new ArgumentException("Choose SDR and a non-Vulkan decoder when using OpenGL.");
        // Qt QSettings' Windows registry backend stores scalar booleans as strings.
        string suffix = Suffix(ps5, remote);
        var values = new Dictionary<string, object>
        {
            ["resolution_" + suffix] = settings.Resolution, ["fps_" + suffix] = settings.Fps,
            ["bitrate_" + suffix] = settings.Bitrate, [CodecKey(ps5, remote)] = ps5 ? settings.Codec : "h264",
            ["hw_decoder"] = settings.Decoder, ["render_backend"] = settings.Renderer,
            ["vsync"] = Flag(settings.VSync), ["direct_frame_mapping"] = Flag(settings.Direct),
            ["use_zero_copy"] = Flag(settings.ZeroCopy), ["placebo_frame_mixer"] = settings.FrameMixer,
            ["audio_volume"] = settings.Volume, ["audio_buffer_size"] = settings.Buffer,
            ["start_mic_unmuted"] = Flag(!settings.MicStartsMuted), ["rumble_haptics_intensity"] = settings.Haptics
        };
        var before = values.Keys.ToDictionary(name => name, name => key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames));
        var kinds = before.Where(item => item.Value != null).ToDictionary(item => item.Key, item => key.GetValueKind(item.Key));
        var changed = new List<string>();
        try
        {
            foreach (var (name, value) in values)
            {
                if (Equals(before[name], value)) continue;
                key.SetValue(name, value, value is int ? RegistryValueKind.DWord : RegistryValueKind.String);
                changed.Add(name);
            }
            key.Flush();
        }
        catch
        {
            foreach (string name in changed)
            {
                if (before[name] is { } previous) key.SetValue(name, previous, kinds[name]);
                else key.DeleteValue(name, throwOnMissingValue: false);
            }
            throw;
        }
    }

    private static string Flag(bool value) => value ? "true" : "false";
}
