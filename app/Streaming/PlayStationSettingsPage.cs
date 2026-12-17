using GHelper.UI;
using Microsoft.Win32;
using static GHelper.Streaming.PlayStationSettings;

namespace GHelper.Streaming;

internal sealed class PlayStationSettingsPage : RForm
{
    private readonly TableLayoutPanel rows = new() { Dock = DockStyle.Fill, AutoScroll = true, ColumnCount = 2, Padding = new Padding(10) };
    private readonly Label status = new GHelper.UI.CosmicLabel() { Dock = DockStyle.Bottom, Height = 68, Padding = new Padding(10), AutoEllipsis = true };
    private readonly RComboBox scope = new() { DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly string path;
    private readonly RComboBox resolution, fps, codec, decoder, renderer, frameMixer, haptics, preset;
    private readonly NumericUpDown bitrate, volume, buffer;
    private readonly RButton vsync, direct, copy, mute, save;
    private bool loading;
    private bool PS5 => scope.SelectedIndex < 2;
    private bool Remote => scope.SelectedIndex is 1 or 3;

    internal PlayStationSettingsPage(string profile)
    {
        path = ProfilePath(profile);
        Text = "PlayStation stream settings";
        ClientSize = new Size(500, 640);
        HiddenScrollbars.Attach(rows);
        Controls.Add(rows);
        Controls.Add(status);
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 47));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 53));
        scope.Items.AddRange(["PS5 · LAN", "PS5 · Remote", "PS4 · LAN", "PS4 · Remote"]);
        Row("Profile settings", scope);
        preset = Choice("Quality preset", [.. Presets.Select(item => item.Name), "Custom"]);
        resolution = Choice("Resolution", Resolutions);
        fps = Choice("Frame rate", ["30", "60"]);
        bitrate = Number("Bitrate in kbps · 0 for auto", 100000, 500);
        codec = Choice("Codec", ["H.264", "HEVC", "HEVC HDR"]);
        decoder = Choice("Decoder request", ["Automatic hardware", "Software", "D3D11VA", "DXVA2", "Vulkan"]);
        renderer = Choice("Renderer", ["Vulkan", "OpenGL"]);
        vsync = Toggle("VSync");
        direct = Toggle("Direct frame mapping");
        copy = Toggle("Zero-copy request");
        frameMixer = Choice("Frame mixer", FrameMixers);
        volume = Number("Audio volume · 0 to 128", 128, 8);
        buffer = Number("Audio buffer · 0 for auto", 65536, 256);
        mute = Toggle("Start microphone muted");
        haptics = Choice("Controller rumble / haptics", Rumble);
        rows.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        rows.RowCount++;
        save = new RButton { Text = "Save for next connection", Height = 40, Dock = DockStyle.Bottom, Font = CosmicTypography.Command };
        Controls.Add(save);
        save.Click += (_, _) => SaveChanges();
        preset.SelectedIndexChanged += (_, _) =>
        {
            if (loading || preset.SelectedIndex < 0 || preset.SelectedIndex >= Presets.Length) return;
            int selected = preset.SelectedIndex;
            SetValues(Preset(GetValues(), selected, PS5));
            loading = true;
            preset.SelectedIndex = selected;
            loading = false;
        };
        scope.SelectedIndexChanged += (_, _) => LoadScope();
        scope.SelectedIndex = 0;
    }

    private void LoadScope()
    {
        try
        {
            using var settings = Registry.CurrentUser.OpenSubKey(path);
            if (settings == null) throw new IOException("Open or register the requested profile in Chiaki-ng first.");
            SetValues(Read(settings, PS5, Remote));
            status.Text = "These are requested settings. Reconnect to apply them. HDR requires compatible hardware, a display supporting HDR, and Vulkan.";
            save.Enabled = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            status.Text = ex.Message;
            save.Enabled = false;
        }
    }

    private void SetValues(Settings values)
    {
        loading = true;
        resolution.SelectedIndex = Array.IndexOf(Resolutions, values.Resolution);
        fps.SelectedIndex = values.Fps == 30 ? 0 : 1;
        bitrate.Value = values.Bitrate;
        codec.SelectedIndex = Array.IndexOf(Codecs, values.Codec);
        codec.Enabled = PS5;
        decoder.SelectedIndex = Array.IndexOf(Decoders, values.Decoder);
        renderer.SelectedIndex = Array.IndexOf(Renderers, values.Renderer);
        SetToggle(vsync, values.VSync);
        SetToggle(direct, values.Direct);
        SetToggle(copy, values.ZeroCopy);
        frameMixer.SelectedIndex = Array.IndexOf(FrameMixers, values.FrameMixer);
        volume.Value = values.Volume;
        buffer.Value = values.Buffer;
        SetToggle(mute, values.MicStartsMuted);
        haptics.SelectedIndex = Array.IndexOf(Rumble, values.Haptics);
        preset.SelectedIndex = Presets.Length;
        loading = false;
    }

    private Settings GetValues() => new(
        Resolutions[Math.Max(0, resolution.SelectedIndex)], fps.SelectedIndex == 0 ? 30 : 60, (int)bitrate.Value,
        Codecs[Math.Max(0, codec.SelectedIndex)], Decoders[Math.Max(0, decoder.SelectedIndex)],
        Renderers[Math.Max(0, renderer.SelectedIndex)], vsync.Activated, direct.Activated, copy.Activated,
        FrameMixers[Math.Max(0, frameMixer.SelectedIndex)], (int)volume.Value, (int)buffer.Value,
        mute.Activated, Rumble[Math.Max(0, haptics.SelectedIndex)]);

    private void SaveChanges()
    {
        try
        {
            if (ClientRunning()) throw new IOException("Disconnect and close Chiaki-ng before saving its profile. Then reconnect.");
            using var settings = Registry.CurrentUser.OpenSubKey(path, writable: true);
            if (settings == null) throw new IOException("The selected profile is unavailable.");
            var values = GetValues();
            Save(settings, PS5, Remote, values);
            status.Text = "Saved to Chiaki-ng. Changes take effect the next time you connect.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        { status.Text = ex.Message; }
    }

    private void Row(string label, Control input)
    {
        int index = rows.RowCount++;
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        rows.Controls.Add(new GHelper.UI.CosmicLabel { Text = label, TextAlign = ContentAlignment.MiddleLeft, Dock = DockStyle.Fill, AutoEllipsis = true }, 0, index);
        input.Dock = DockStyle.Fill;
        input.AccessibleName = label;
        rows.Controls.Add(input, 1, index);
    }

    private RComboBox Choice(string label, string[] values)
    {
        var input = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList };
        input.Items.AddRange(values);
        Row(label, input);
        return input;
    }

    private NumericUpDown Number(string label, int max, int increment)
    {
        var input = new NumericUpDown { Maximum = max, Increment = increment };
        Row(label, input);
        return input;
    }

    private RButton Toggle(string label)
    {
        var button = new RButton();
        button.Click += (_, _) => SetToggle(button, !button.Activated);
        Row(label, button);
        return button;
    }

    private static void SetToggle(RButton button, bool enabled)
    { button.Activated = enabled; button.Text = enabled ? "On" : "Off"; }
}
