using GHelper.Streaming;
using GHelper.UI;

namespace GHelper;

public partial class SettingsForm
{
    private Control? lastStreamingTile;

    private void InitializeExoticRemote()
    {
        (string Title, HudGlyph Icon, RemoteSection Section)[] tiles =
        [
            ("Exotic Remote - private PCs", HudGlyph.Streaming, RemoteSection.Overview),
            ("PC hosts and profiles", HudGlyph.Browser, RemoteSection.Hosts),
            ("Stream quality and video", HudGlyph.Display, RemoteSection.Video),
            ("Audio and input", HudGlyph.Media, RemoteSection.AudioInput),
            ("Network diagnostics", HudGlyph.Frames, RemoteSection.Network),
            ("Moonlight and Sunshine", HudGlyph.Tools, RemoteSection.Setup),
            ("Cloud gaming", HudGlyph.Browser, RemoteSection.Cloud)
        ];
        var games = new ExoticRemotePage(this, RemoteSection.Games);
        var launcher = games.EmbedLauncher(() => navigateHudPage?.Invoke(HudPage.Remote), HudPixels(315));
        launcher.Disposed += (_, _) => games.Dispose();
        AddHudSection(launcher, HudPage.Remote, HudGlyph.Streaming, "Exotic Remote", fullWidth: true);
        AddCosmicAction(HudPage.Remote, HudGlyph.Controller, "PlayStation - Chiaki-ng", () =>
        {
            using var page = new ExoticPlayStationPage(this);
            ScreenNavigation.Show(this, page);
        });
        var consoleStatus = CreateHudLabel("No PlayStation session.", 10, HudMuted);
        consoleStatus.Height = HudPixels(33);
        BackgroundActivity.StreamSession? console = null;
        void Request(bool reconnecting)
        {
            if (console?.Request(reconnecting) != true)
                consoleStatus.Text = "Check the Chiaki-ng session and reopen the HUD.";
            else consoleStatus.Text = reconnecting ? "Reconnect requested." : "Disconnect requested.";
        }
        var reconnect = CosmicControl("Reconnect PlayStation", () => Request(true));
        var disconnect = CosmicControl("Disconnect PlayStation stream", () => Request(false));
        consoleStatus.VisibleChanged += (_, _) =>
        {
            console = consoleStatus.Visible ? BackgroundActivity.CaptureStream(true) : null;
            reconnect.Enabled = console?.CanReconnect == true;
            disconnect.Enabled = console is { Pending: false };
            consoleStatus.Text = console == null ? "No PlayStation session." :
                console.Pending ? "Session change requested." : "Chiaki-ng process running - live metrics in client";
        };
        var boost = CosmicControl("CPU Boost", ToggleCosmicBoost);
        streamCpuBoost = boost;
        boost.VisibleChanged += (_, _) => { if (boost.Visible) RefreshCosmicBoost(); };
        AddHudSection(CosmicStack(consoleStatus, boost,
            CosmicControl("Fans + Power", () => FansToggle()), reconnect,
            CosmicControl("Stream settings · next connection", () =>
        {
            try
            {
                if (PlayStationBackend.Find() is not { } client || !PlayStationBackend.IsManaged(client))
                {
                    consoleStatus.Text = "Native settings require managed Chiaki-ng v1.10.1.";
                    return;
                }
                if (console?.SettingsProfile(client) is not { } profile)
                {
                    consoleStatus.Text = "Session or client changed. Reopen Streaming.";
                    return;
                }
                using var page = new PlayStationSettingsPage(profile);
                ScreenNavigation.Show(this, page);
            }
            catch (ArgumentException ex) { consoleStatus.Text = ex.Message; }
        }), disconnect), HudPage.Quick, HudGlyph.Controller, "PlayStation Streaming", HudFilter.System);
        AddStreamingPerformance();
        foreach (var tile in tiles)
            AddCosmicAction(HudPage.Remote, tile.Icon, tile.Title, () => OpenRemoteSection(this, tile.Section));
    }

    private void AddStreamingPerformance()
    {
        var state = CreateHudLabel("", 10, HudMuted);
        state.Height = HudPixels(48);
        var edit = RemoteSettings.Edit();
        var options = new ControllerComboBox { AccessibleName = "Streaming quality preset" };
        RButton StreamToggle(string name, Func<StreamOptions, bool> get, Func<StreamOptions, StreamOptions> change)
        {
            var toggle = CreateHudLink(name, name);
            toggle.Height = HudPixels(32);
            void SetCaption()
            {
                bool enabled = get(RemoteSettings.Options());
                toggle.Text = name + (enabled ? " · On" : " · Off");
                toggle.Activated = enabled;
            }
            toggle.Click += (_, _) =>
            {
                bool saved = RemoteSettings.SaveOptions(change(edit.Settings), edit);
                edit = RemoteSettings.Edit();
                if (!saved) state.Text = RemoteSettings.SaveNotice;
                SetCaption();
            };
            toggle.VisibleChanged += (_, _) => { if (toggle.Visible) SetCaption(); };
            SetCaption();
            return toggle;
        }

        BackgroundActivity.StreamSession? pc = null;
        var end = CosmicControl("Disconnect Moonlight", () =>
        {
            if (pc?.Request(false) == true) state.Text = "Disconnect requested.";
            else state.Text = "Use Moonlight’s disconnect shortcut.";
        });
        var panel = CosmicStack(state, options,
            StreamToggle("Match client refresh", setting => setting.MatchRefresh, setting => setting with { MatchRefresh = !setting.MatchRefresh }),
            StreamToggle("Stream statistics", setting => setting.Statistics, setting => setting with { Statistics = !setting.Statistics }),
            StreamToggle("Request host display mode", setting => setting.RequestHostDisplay, setting => setting with { RequestHostDisplay = !setting.RequestHostDisplay }),
            end, CosmicControl("Advanced streaming settings", () => OpenRemoteSection(this, RemoteSection.Video)));

        void Refresh()
        {
            if (!panel.Visible) return;
            edit = RemoteSettings.Edit();
            var setting = edit.Settings;
            options.SelectedIndex = Array.FindIndex(StreamOptions.Presets, preset =>
                preset.Width == setting.Width && preset.Height == setting.Height && preset.Fps == setting.Fps && preset.Mbps == setting.Mbps);
            var last = RemoteSettings.ReportFor(edit.Host);
            bool current = pc != null && pc == BackgroundActivity.CaptureStream(false);
            state.Text = (current ? "Streaming now. Quality changes apply next session." :
                $"Quality · {setting.Width}×{setting.Height} at {setting.Fps} FPS") +
                (last?.Decoder is { } decoder ? Environment.NewLine + "Last measured decoder · " + decoder : "");
            end.Enabled = current && pc is { Pending: false };
        }
        void ApplyPreset(int index)
        {
            var preset = StreamOptions.Presets[index];
            bool saved = RemoteSettings.SaveOptions(edit.Settings with
            { Width = preset.Width, Height = preset.Height, Fps = preset.Fps, Mbps = preset.Mbps }, edit);
            Refresh();
            if (!saved) state.Text = RemoteSettings.SaveNotice;
        }
        options.BindPreset(StreamOptions.Presets.Select(item => (object)item.Name).ToArray(), ApplyPreset);
        panel.VisibleChanged += (_, _) =>
        {
            pc = panel.Visible ? BackgroundActivity.CaptureStream(false) : null;
            Refresh();
        };
        AddHudSection(panel, HudPage.Quick, HudGlyph.Streaming, "Streaming", HudFilter.System);
    }
    internal void OpenRemoteSection(Form previous, RemoteSection section)
    {
        using var page = new ExoticRemotePage(this, section);
        ScreenNavigation.Show(previous, page);
    }
}
