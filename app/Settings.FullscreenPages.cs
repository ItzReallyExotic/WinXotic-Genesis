using GHelper.Ally;
using GHelper.Battery;
using GHelper.Display;
using GHelper.Input;
using GHelper.Library;
using GHelper.Mode;
using GHelper.Streaming;
using GHelper.UI;
using System.Diagnostics;
using System.Text.Json;
using System.Windows.Forms;

namespace GHelper;

// Genuine fullscreen-native feature pages for every ConsoleHome destination. Each page uses the
// ConsoleHome palette, typography, focus style and layout through FeaturePageView, and calls the
// same backend services as the traditional HUD. The side HUD is never embedded or reparented.
public partial class SettingsForm
{
    private const string IconCapture = "\uE722";
    private const string IconMedia = "\uE8B2";
    private const string IconStreaming = "\uE701";
    private const string IconSave = "\uE895";
    private const string IconShortcuts = "\uE8A7";
    private const string IconTools = "\uE90F";
    private const string IconSettings = "\uE713";
    private const string IconDisplay = "\uE7F4";
    private const string IconFrames = "\uE9D9";
    private const string IconGpu = "\uE950";
    private const string IconScaling = "\uE740";
    private const string IconBattery = "\uE83F";
    private const string IconController = "\uE7FC";
    private const string IconSun = "\uE706";
    private const string IconPower = "\uE945";
    private const string IconChip = "\uE950";
    private const string IconPlay = "\uE768";
    private const string IconOpen = "\uE8A7";
    private const string IconRefresh = "\uE72C";

    private static FeatureAction Act(string title, string icon, string hint, Action run, Func<string>? detail = null) =>
        new() { Title = title, Icon = icon, Hint = hint, Run = run, Detail = detail };

    private static FeatureToggle Toggle(string title, string icon, string hint, Func<bool> get, Action<bool> set,
        Func<bool>? enabled = null, string onText = "On", string offText = "Off") =>
        new() { Title = title, Icon = icon, Hint = hint, Get = get, Set = set, IsEnabled = enabled, OnText = onText, OffText = offText };

    private static FeatureChoice Choice(string title, string icon, string hint, Func<string[]> options,
        Func<int> getIndex, Action<int> setIndex, Func<bool>? enabled = null) =>
        new() { Title = title, Icon = icon, Hint = hint, Options = options, GetIndex = getIndex, SetIndex = setIndex, IsEnabled = enabled };

    private static FeatureSlider Slider(string title, string icon, string hint, int min, int max, int step,
        Func<int> get, Action<int> set, Func<int, string>? format = null, Func<bool>? enabled = null) =>
        new() { Title = title, Icon = icon, Hint = hint, Min = min, Max = max, Step = step, Get = get, Set = set, Format = format, IsEnabled = enabled };

    private static FeatureValue Value(string title, string icon, string hint, Func<string> get, Func<bool>? enabled = null) =>
        new() { Title = title, Icon = icon, Hint = hint, Get = get, IsEnabled = enabled };

    private void OpenNativeFeaturePage(ConsoleHome home, string key, string title)
    {
        if (home.IsDisposed || home.Disposing) return;
        try
        {
            if (key.Equals("page:Mixer", StringComparison.OrdinalIgnoreCase))
            {
                var mixer = CreateAudioMixer();
                home.OpenWorkspace("Audio Mixer", mixer, mixer.Dispose);
                ControllerNavigation.FocusFirst(mixer);
                return;
            }
            var page = BuildNativeFeaturePage(home, key, title);
            home.OpenFeaturePage(page);
        }
        catch (Exception ex)
        {
            Logger.Capture("Full-screen feature page", ex);
            if (!IsDisposed && !Disposing) ShowMessage("Could not open that fullscreen page. See WinXotic diagnostics.", "Full-screen Home");
        }
    }

    private FeaturePage BuildNativeFeaturePage(ConsoleHome home, string key, string title)
    {
        string id = (key ?? "").ToLowerInvariant();
        string name = (title ?? "").Trim();
        string lower = name.ToLowerInvariant();

        if (id == "page:capture" || lower.Contains("capture") || lower.Contains("screenshot")) return CapturePage();
        if (lower.Contains("lossless")) return LosslessPage();
        if (lower.Contains("library and media")) return MediaSettingsPage(home);
        if (id == "page:media" || lower == "media") return MediaPage();
        if (id == "page:syncd" || id == "page:syncsave" || lower.Contains("save sync") || lower.Contains("sync save") || lower.Contains("save sync")) return SaveSyncPage();
        if (id == "page:remote" || id == "page:playstation" || lower.Contains("streaming") || lower.Contains("playstation") || lower.Contains("remote")) return StreamingPage();
        if (id == "page:shortcuts" || (lower.Contains("shortcut") && !lower.Contains("lossless"))) return ShortcutsPage(home, key, title);
        if (id == "page:tools" || lower == "tools")
        {
            var groups = new FeaturePage { Title = "Tools", Subtitle = "Choose a category" };
            groups.Add(
                Act("Utilities", IconTools, "Lighting, hardware and diagnostics", () => OpenNativeFeaturePage(home,"page:utilities","Utilities")),
                Act("Browser", "\uE774", "Open web addresses", () => OpenNativeFeaturePage(home,"page:browser","Browser")),
                Act("Social", "\uE716", "Discord and Steam Friends", () => OpenNativeFeaturePage(home,"page:social","Social")),
                Act("Sync Save", "\uE895", "Manage saves and devices", () => OpenNativeFeaturePage(home,"page:syncsave","Sync Save")));
            return groups;
        }
        if (lower.Contains("anime matrix") || lower.Contains("rear light") || lower.Contains("utilities")) return ToolsPage();
        if (lower.Contains("afmf")) return AmdFeaturePage(AmdGraphicsFeatures.Afmf, "AFMF", "AMD Fluid Motion Frames");
        if (lower.Contains("rsr")) return AmdFeaturePage(AmdGraphicsFeatures.Rsr, "RSR", "Radeon Super Resolution");
        if (name.Equals("RIS", StringComparison.OrdinalIgnoreCase) || id.Contains("buttonris") || id.Contains(":ris")) return AmdFeaturePage(AmdGraphicsFeatures.Ris, "RIS", "Radeon Image Sharpening");
        if (lower.Contains("fps limit") || lower.Contains("frame limit") || id.Contains("framelimit")) return FpsLimitPage();
        if (lower.Contains("refresh")) return RefreshPage();
        if (lower.Contains("brightness") || lower.Contains("gamma") || lower.Contains("color")) return BrightnessPage();
        if (lower.Contains("display") || lower.Contains("resolution") || lower.Contains("hdr")) return DisplayPage();
        if (lower.Contains("boost")) return CpuBoostPage();
        if (lower.Contains("dynamic tdp") || lower.Contains("tdp")) return DynamicTdpPage();
        if (lower.Contains("overlay")) return OverlayPage();
        if (lower.Contains("gpu mode") || id.Contains("panelgpu")) return GpuModePage();
        if (lower.Contains("fan") || (lower.Contains("power") && !lower.Contains("save"))) return FansPowerPage();
        if (lower.Contains("keyboard") || lower.Contains("extra") || lower.Contains("lighting") || id.Contains("keyboard")) return LightingPage();
        if (lower.Contains("battery") || lower.Contains("charge")) return BatteryPage();
        if (lower.Contains("controller") || lower.Contains("peripheral") || lower.Contains("mapping")) return ControllerPage();
        if (lower.Contains("background activity") || id.Contains("background")) return BackgroundActivityPage();
        if (lower.Contains("startup")) return StartupPage();
        if (id == "page:settings" || lower == "settings" || lower.Contains("app & system") || lower.Contains("cosmic")) return SettingsPage();
        if (id == "page:social") return SocialPage();
        if (id == "page:browser") return BrowserPage();
        if (id == "page:home" || id == "page:smartlibrary" || id == "page:recompiled" || lower.Contains("library")) return LibraryPage();
        // Never show an empty placeholder: every remaining hardware category gets live status cards
        // and the relevant settings actions.
        return SettingsPage(name.Length > 0 ? name : "Controls");
    }

    private FeaturePage MediaSettingsPage(ConsoleHome home)
    {
        string status = "Library and media settings apply immediately.";
        var page = new FeaturePage
        {
            Title = "Library and media", Subtitle = "Trailers, media queue, metadata and HUD media widgets",
            Status = () => status
        };
        page.Add(
            Act("Trailer Settings", IconMedia, "Configure trailer acquisition and playback", () => LibraryTrailer.Configure(this, true, backgroundMedia)),
            Act("Media and metadata", IconMedia, "Configure media queue and metadata lookup", () => LibraryTrailer.Configure(this, queue: backgroundMedia)),
            Toggle("Rescan saved ROM folders on open", IconFolder(), "Scan saved ROM folders when the HUD opens", () => AppConfig.Is("cosmic_rescan_roms"),
                value => { AppConfig.Set("cosmic_rescan_roms", value ? 1 : 0); status = "ROM rescan setting updated."; }),
            Toggle("Show Spotify widget", IconMedia, "Show the Spotify media widget in the HUD", () => AppConfig.IsNotFalse("cosmic_spotify_widget"),
                value => { AppConfig.Set("cosmic_spotify_widget", value ? 1 : 0); QueueHudLayout(); status = "Spotify widget updated."; }),
            Act("Open media controls", IconMedia, "Open playback and volume controls", () =>
            {
                OpenNativeFeaturePage(home, "page:media", "Media");
            }));
        return page;
    }

    private FeaturePage StartupPage()
    {
        string status = "Startup settings use the existing Windows startup service.";
        var page = new FeaturePage
        {
            Title = "Startup", Subtitle = "Launch WinXotic with Windows",
            Status = () => status
        };
        page.Add(
            Toggle("Run WinXotic on Windows startup", IconPower, "Launch WinXotic when you sign in to Windows",
                () => { try { return Startup.IsScheduled(); } catch { return false; } },
                value =>
                {
                    try
                    {
                        if (value == Startup.IsScheduled()) return;
                        if (value) Startup.Schedule();
                        else Startup.UnSchedule();
                        AppConfig.Set("startup_mouse_control", value ? 1 : 0);
                        status = value ? "WinXotic will run at Windows startup." : "WinXotic removed from Windows startup.";
                    }
                    catch (Exception ex) { status = "Startup change failed: " + ex.Message; }
                }),
            Act("Windows startup apps", IconSettings, "Open Windows startup applications settings", () =>
            {
                OpenCosmicTarget("ms-settings:startupapps");
                status = "Opened Windows startup settings.";
            }),
            Act("Drivers & Firmware", IconTools, "Check this device for ASUS updates", () => ButtonUpdates_Click(this, EventArgs.Empty)),
            Act("WinXotic updates", IconRefresh, "Check for WinXotic updates", () => updateControl.Update()));
        return page;
    }

    private FeaturePage CapturePage()
    {
        string status = "Ready. Capture shortcuts are sent to Windows.";
        void Send(string message, Action action)
        {
            try { action(); status = message; }
            catch (Exception ex) { status = "Capture shortcut failed: " + ex.Message; }
        }
        var page = new FeaturePage
        {
            Title = "Capture", Subtitle = "Screenshots, recording and Xbox Game Bar",
            Status = () => status
        };
        page.Add(
            Act("Take a screenshot", IconCapture, "Send Win+Shift+S to open screen capture", () =>
                Send("Sent Win+Shift+S for a screenshot.", () => KeyboardHook.KeyKeyKeyPress(Keys.LWin, Keys.LShiftKey, Keys.S))),
            Act("Toggle game recording", IconCapture, "Send Win+Alt+R to start or stop recording", () =>
                Send("Sent Win+Alt+R to toggle game recording.", () => KeyboardHook.KeyKeyKeyPress(Keys.LWin, Keys.LMenu, Keys.R))),
            Act("Open Xbox Game Bar", IconFrames, "Send Win+G to open Game Bar", () =>
                Send("Sent Win+G to open Xbox Game Bar.", () => KeyboardHook.KeyKeyPress(Keys.LWin, Keys.G))));
        return page;
    }

    private FeaturePage MediaPage()
    {
        string status = "Media keys are ready.";
        void Key(string message, Keys key)
        {
            try { KeyboardHook.KeyPress(key); status = message; }
            catch (Exception ex) { status = "Media key failed: " + ex.Message; }
        }
        var page = new FeaturePage
        {
            Title = "Media", Subtitle = "Playback and system volume",
            Status = () => status
        };
        page.Add(
            Act("Play / Pause", IconMedia, "Toggle current media playback", () => Key("Sent Play / Pause.", Keys.MediaPlayPause)),
            Act("Next track", IconMedia, "Skip to the next track", () => Key("Sent Next track.", Keys.MediaNextTrack)),
            Act("Previous track", IconMedia, "Return to the previous track", () => Key("Sent Previous track.", Keys.MediaPreviousTrack)),
            Act("Mute / Unmute", IconMedia, "Toggle system audio mute", () => Key("Sent Mute / Unmute.", Keys.VolumeMute)),
            Act("Volume down", IconMedia, "Lower system volume", () => Key("Sent Volume down.", Keys.VolumeDown)),
            Act("Volume up", IconMedia, "Raise system volume", () => Key("Sent Volume up.", Keys.VolumeUp)),
            Act("Open Spotify", IconMedia, "Launch the Spotify application", () =>
            {
                OpenSpotify();
                status = "Requested Spotify.";
            }));
        return page;
    }

    private FeaturePage SaveSyncPage()
    {
        string status = "Save Sync uses the existing Syncthing service.";
        bool checking = false;
        void CheckDevices()
        {
            if (checking) return;
            checking = true;
            status = "Checking Syncthing devices...";
            _ = Task.Run(async () =>
            {
                try
                {
                    var (online, configured) = await ExoticSaveSync.DeviceStatusAsync(CancellationToken.None);
                    status = $"{online} connected of {configured} reported device(s).";
                }
                catch (Exception)
                {
                    status = "Syncthing status unavailable. Check the existing local service.";
                }
                finally { checking = false; }
            });
        }
        var page = new FeaturePage
        {
            Title = "Save Sync", Subtitle = "Automatic game save synchronization",
            Status = () => status
        };
        page.Add(
            Toggle("Automatic Save Sync", IconSave, "Enable automatic save synchronization", () => AppConfig.Is(ExoticSaveSync.Enabled),
                value => { AppConfig.Set(ExoticSaveSync.Enabled, value ? 1 : 0); status = value ? "Automatic Save Sync enabled." : "Automatic Save Sync disabled."; }),
            Toggle("Sync before launch", IconSave, "Synchronize saves before a game starts", () => AppConfig.IsNotFalse(ExoticSaveSync.Before),
                value => { AppConfig.Set(ExoticSaveSync.Before, value ? 1 : 0); status = value ? "Sync before launch enabled." : "Sync before launch disabled."; }),
            Toggle("Sync after closing", IconSave, "Synchronize saves after a game closes", () => AppConfig.IsNotFalse(ExoticSaveSync.After),
                value => { AppConfig.Set(ExoticSaveSync.After, value ? 1 : 0); status = value ? "Sync after closing enabled." : "Sync after closing disabled."; }),
            Toggle("Pause save synchronization", IconSave, "Temporarily stop background synchronization", () => AppConfig.Is(ExoticSaveSync.Paused),
                value => { AppConfig.Set(ExoticSaveSync.Paused, value ? 1 : 0); status = value ? "Save synchronization paused." : "Save synchronization resumed."; }),
            Act("Manage game saves and devices", IconSettings, "Open save configuration for library games", () =>
            {
                status = "Opened save management.";
                OpenSaveSyncManagement();
            }),
            Act("Check Syncthing devices", IconRefresh, "Report connected Syncthing devices", CheckDevices));
        return page;
    }

    private FeaturePage StreamingPage()
    {
        string status = "Streaming presets apply to the next session.";
        var page = new FeaturePage
        {
            Title = "Streaming", Subtitle = "Exotic Remote, Moonlight and PlayStation streaming",
            Status = () => status
        };
        page.Add(
            Act("Exotic Remote", IconStreaming, "Choose a PC, refresh the catalog and start streaming", () => OpenRemoteSection(this, RemoteSection.Games)),
            Act("PlayStation - Chiaki-ng", IconController, "Open the PlayStation streaming page", () =>
            {
                using var remote = new ExoticPlayStationPage(this);
                ScreenNavigation.Show(this, remote);
            }),
            Act("Exotic Remote - private PCs", IconStreaming, "Open the remote overview", () => OpenRemoteSection(this, RemoteSection.Overview)),
            Act("PC hosts and profiles", IconDisplay, "Manage paired PC hosts", () => OpenRemoteSection(this, RemoteSection.Hosts)),
            Act("Stream quality and video", IconDisplay, "Advanced video settings", () => OpenRemoteSection(this, RemoteSection.Video)),
            Act("Audio and input", IconMedia, "Audio and input settings", () => OpenRemoteSection(this, RemoteSection.AudioInput)),
            Act("Network diagnostics", IconFrames, "Inspect network diagnostics", () => OpenRemoteSection(this, RemoteSection.Network)),
            Act("Moonlight and Sunshine", IconTools, "Streaming setup instructions", () => OpenRemoteSection(this, RemoteSection.Setup)),
            Act("Cloud gaming", IconDisplay, "Cloud gaming options", () => OpenRemoteSection(this, RemoteSection.Cloud)));

        var presetNames = StreamOptions.Presets.Select(item => item.Name).Append("Custom").ToArray();
        page.Add(Choice("Quality preset", IconScaling, "Stream resolution, frame rate and bitrate", () => presetNames,
            () =>
            {
                try
                {
                    var current = RemoteSettings.Options();
                    int found = Array.FindIndex(StreamOptions.Presets, preset =>
                        preset.Width == current.Width && preset.Height == current.Height &&
                        preset.Fps == current.Fps && preset.Mbps == current.Mbps);
                    return found >= 0 ? found : presetNames.Length - 1;
                }
                catch { return presetNames.Length - 1; }
            },
            index =>
            {
                if (index < 0 || index >= StreamOptions.Presets.Length) return;
                try
                {
                    var edit = RemoteSettings.Edit();
                    var preset = StreamOptions.Presets[index];
                    bool saved = RemoteSettings.SaveOptions(edit.Settings with
                    { Width = preset.Width, Height = preset.Height, Fps = preset.Fps, Mbps = preset.Mbps }, edit);
                    status = saved ? $"Stream quality set to {preset.Name}." : RemoteSettings.SaveNotice;
                }
                catch (Exception ex) { status = "Could not save the stream preset: " + ex.Message; }
            }));
        FeatureToggle StreamToggle(string title, string hint, Func<StreamOptions, bool> get, Func<StreamOptions, StreamOptions> change) =>
            Toggle(title, IconStreaming, hint, () =>
            {
                try { return get(RemoteSettings.Options()); } catch { return false; }
            }, value =>
            {
                try
                {
                    var edit = RemoteSettings.Edit();
                    bool saved = RemoteSettings.SaveOptions(change(edit.Settings), edit);
                    status = saved ? title + (value ? " enabled." : " disabled.") : RemoteSettings.SaveNotice;
                }
                catch (Exception ex) { status = "Could not save the stream option: " + ex.Message; }
            });
        page.Add(
            StreamToggle("Match client refresh", "Follow the client display refresh", option => option.MatchRefresh, option => option with { MatchRefresh = !option.MatchRefresh }),
            StreamToggle("Stream statistics", "Show stream statistics", option => option.Statistics, option => option with { Statistics = !option.Statistics }),
            StreamToggle("Request host display mode", "Ask the host to change display mode", option => option.RequestHostDisplay, option => option with { RequestHostDisplay = !option.RequestHostDisplay }),
            Act("Open advanced remote settings", IconSettings, "Open the full remote settings page", () => OpenRemoteSection(this, RemoteSection.Video)));
        return page;
    }

    private List<CosmicShortcut> ReadShortcuts(out string? error)
    {
        error = null;
        try
        {
            return (JsonSerializer.Deserialize<List<CosmicShortcut>>(AppConfig.GetString("cosmic_shortcuts", "[]")) ?? [])
                .Where(item => item != null && !string.IsNullOrWhiteSpace(item.Path)).ToList();
        }
        catch (JsonException ex)
        {
            error = ex.Message;
            Logger.WriteLine("Invalid WinXotic shortcuts: " + ex.Message);
            return [];
        }
    }

    private FeaturePage ShortcutsPage(ConsoleHome home, string key, string title)
    {
        var entries = ReadShortcuts(out var error);
        string status = error == null ? "Application shortcuts launch directly." : "Shortcut list could not be read.";
        void Save() => AppConfig.Set("cosmic_shortcuts", JsonSerializer.Serialize(entries));
        void Reopen()
        {
            if (home.IsDisposed || !home.IsHandleCreated) return;
            try { home.BeginInvoke(() => OpenNativeFeaturePage(home, key, title)); } catch (InvalidOperationException) { }
        }
        var page = new FeaturePage
        {
            Title = "Shortcuts", Subtitle = "Application shortcuts and launchers",
            Status = () => status
        };
        page.Add(Act("Add application", IconShortcuts, "Add an executable to application shortcuts", () =>
        {
            using var picker = new OpenFileDialog
            {
                Filter = "Windows executables (*.exe)|*.exe", CheckFileExists = true, RestoreDirectory = true,
                InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles)
            };
            if (ScreenNavigation.Pick(this, picker) != DialogResult.OK) return;
            string path = picker.FileName;
            if (entries.Any(item => string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                status = "That shortcut already exists.";
                return;
            }
            entries.Add(new CosmicShortcut(path, null));
            try
            {
                Save();
                status = "Added " + Path.GetFileNameWithoutExtension(path) + ".";
                Reopen();
            }
            catch (Exception ex)
            {
                entries.RemoveAt(entries.Count - 1);
                status = "Could not save the shortcut: " + ex.Message;
            }
        }));
        foreach (var entry in entries.ToArray())
        {
            var shortcut = entry;
            string label = shortcut.ToString();
            var launch = Act(label, IconPlay, shortcut.Path, () =>
            {
                string claim = "shortcut:" + shortcut.Path;
                if (!LibraryLauncher.TryClaimLaunch(claim)) { status = "Launch already requested for " + label + "."; return; }
                bool releaseNow = false;
                try
                {
                    if (!File.Exists(shortcut.Path)) { status = "The selected executable is missing."; releaseNow = true; return; }
                    using var process = Process.Start(new ProcessStartInfo(shortcut.Path)
                    {
                        UseShellExecute = true,
                        WorkingDirectory = Path.GetDirectoryName(shortcut.Path) ?? ""
                    });
                    status = "Launched " + label + ".";
                    _ = Task.Delay(2000).ContinueWith(_ => LibraryLauncher.ReleaseLaunch(claim), TaskScheduler.Default);
                }
                catch (Exception ex) { status = "Could not launch " + label + ": " + ex.Message; releaseNow = true; }
                finally { if (releaseNow) LibraryLauncher.ReleaseLaunch(claim); }
            });
            launch.ShortcutPath = shortcut.Path;
            page.Add(launch);
            page.Add(Act("Remove " + label, "\uE74D", "Remove this shortcut from the list", () =>
            {
                entries.Remove(shortcut);
                try
                {
                    Save();
                    status = "Removed " + label + ".";
                    Reopen();
                }
                catch (Exception ex) { status = "Could not save the shortcut list: " + ex.Message; }
            }));
        }
        if (entries.Count == 0)
            page.Add(Value("No application shortcuts", IconShortcuts, "Use Add application to create one", () => "Empty"));
        return page;
    }

    private FeaturePage ToolsPage()
    {
        string status = "Hardware tools use the existing WinXotic services.";
        var page = new FeaturePage
        {
            Title = "Utilities", Subtitle = "Lighting, matrix, utilities and diagnostics",
            Status = () => status
        };
        page.Add(
            Act("AniMe Matrix / Slash lighting", IconFrames, "Open the matrix or slash lighting editor", () =>
            {
                ButtonMatrix_Click(this, EventArgs.Empty);
                status = "Opened matrix and slash lighting.";
            }),
            Act("Keyboard lighting color", IconSun, "Choose the keyboard backlight color", () =>
            {
                ButtonKeyboardColor_Click(this, EventArgs.Empty);
                status = "Opened keyboard color picker.";
            }),
            Act("Rear lighting color", IconSun, "Choose the rear lighting color", () =>
            {
                ButtonRearColor_Click(this, EventArgs.Empty);
                status = "Opened rear lighting color picker.";
            }),
            Act("Extra settings", IconSettings, "Open keyboard, Fn and lighting extras", () =>
            {
                ExtraToggle();
                status = "Opened extra settings.";
            }),
            Act("Customize sidebar", IconSettings, "Reorder or hide HUD sidebar destinations", () =>
            {
                EditSidebarLayout();
                status = "Opened sidebar customization.";
            }),
            Act("Restore default sidebar layout", IconRefresh, "Restore the default HUD sidebar order", () =>
            {
                RestoreDefaultSidebarLayout();
                status = "Sidebar layout restored.";
            }),
            Act("Health & diagnostics", IconTools, "Open WinXotic diagnostics", () => _ = OpenDiagnosticsAsync()),
            Act("Drivers & Firmware", IconTools, "Check this device for ASUS updates", () => ButtonUpdates_Click(this, EventArgs.Empty)),
            Act("WinXotic updates", IconRefresh, "Check for WinXotic updates", () => updateControl.Update()));
        if (comboMatrix != null && comboMatrix.Items.Count > 0)
        {
            var labels = comboMatrix.Items.Cast<object>().Select(item => item.ToString() ?? "").ToArray();
            page.Add(Choice("Matrix brightness", IconFrames, "Adjust matrix brightness", () => labels,
                () => Math.Clamp(AppConfig.Get("matrix_brightness", 0), 0, labels.Length - 1),
                index =>
                {
                    AppConfig.Set("matrix_brightness", Math.Clamp(index, 0, labels.Length - 1));
                    try { matrixControl.SetDevice(); } catch (Exception ex) { status = "Matrix brightness failed: " + ex.Message; }
                }));
        }
        return page;
    }

    private FeaturePage SettingsPage(string title = "Settings")
    {
        string status = "Settings apply immediately.";
        var page = new FeaturePage
        {
            Title = title, Subtitle = "Cosmic theme, HUD, media, updates and diagnostics",
            Status = () => status
        };
        page.Add(
            Choice("Accent color", IconSun, "Cosmic HUD accent palette", () =>
                ["Electric aqua", "Indigo", "Nebula purple", "Stellar pink", "Aurora green"],
                () => Math.Clamp(AppConfig.Get("cosmic_accent", 0), 0, 4),
                index =>
                {
                    AppConfig.Set("cosmic_accent", Math.Clamp(index, 0, 4));
                    ApplyHudTheme();
                    status = "Accent color updated.";
                }),
            Choice("HUD opacity", IconDisplay, "Side HUD transparency", () => ["85%", "90%", "94%", "97%", "100%"],
                () =>
                {
                    int[] levels = [85, 90, 94, 97, 100];
                    return Math.Max(0, Array.IndexOf(levels, AppConfig.Get("cosmic_opacity", 94)));
                },
                index =>
                {
                    int[] levels = [85, 90, 94, 97, 100];
                    AppConfig.Set("cosmic_opacity", levels[Math.Clamp(index, 0, levels.Length - 1)]);
                    ApplyCosmicHudLayers();
                    status = "HUD opacity updated.";
                }),
            Toggle("Always on top", IconDisplay, "Keep the side HUD above other windows", () => AppConfig.IsNotFalse(HudAlwaysOnTopKey),
                value => { AppConfig.Set(HudAlwaysOnTopKey, value ? 1 : 0); RefreshHudTopMost(); status = "HUD always-on-top updated."; }),
            Toggle("Limit hardware overlay to games", IconFrames, "Show the overlay only over games", () => AppConfig.IsOverlayGameOnly(),
                value => { if (value != AppConfig.IsOverlayGameOnly()) ToggleOverlayGameOnly(); status = "Overlay game-only updated."; }),
            Toggle("Anti-Cheat Compatibility Mode", IconSettings, "Pause overlay and background actions for anti-cheat safety", () => AppConfig.Is(AppConfig.AntiCheatMode),
                value =>
                {
                    AppConfig.Set(AppConfig.AntiCheatMode, value ? 1 : 0);
                    Program.allyControl?.UpdateFrameMonitoring();
                    if (value)
                    {
                        Program.hardwareOverlay?.StopOverlay();
                        QuickResumeSession.Current?.Resume();
                    }
                    else if (AppConfig.IsOverlay()) Program.hardwareOverlay?.StartOverlay();
                    VisualiseOverlay();
                    SetContextMenu();
                    status = value ? "Anti-Cheat Compatibility Mode enabled." : "Anti-Cheat Compatibility Mode disabled.";
                }),
            Toggle("Show Spotify widget", IconMedia, "Show the Spotify media widget in the HUD", () => AppConfig.IsNotFalse("cosmic_spotify_widget"),
                value => { AppConfig.Set("cosmic_spotify_widget", value ? 1 : 0); QueueHudLayout(); status = "Spotify widget updated."; }),
            Toggle("Rescan saved ROM folders on open", IconFolder(), "Scan saved ROM folders when the HUD opens", () => AppConfig.Is("cosmic_rescan_roms"),
                value => { AppConfig.Set("cosmic_rescan_roms", value ? 1 : 0); status = "ROM rescan setting updated."; }));

        // Lossless Scaling shortcut override as native choice.
        string[] losslessOptions = ["Follow Lossless Scaling", "Ctrl+Alt+F9", "Ctrl+Alt+L", "Ctrl+Shift+L"];
        page.Add(Choice("Lossless Scaling shortcut", IconScaling, "Shortcut used to toggle Lossless Scaling", () => losslessOptions,
            () =>
            {
                string current = AppConfig.GetString(LosslessScalingHotkey.OverrideSetting, "") ?? "";
                if (string.IsNullOrWhiteSpace(current)) return 0;
                for (int i = 1; i < losslessOptions.Length; i++)
                    if (string.Equals(losslessOptions[i], current.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)) return i;
                return 0;
            },
            index =>
            {
                try
                {
                    if (index <= 0)
                    {
                        LosslessScalingHotkey.TrySaveOverride(null);
                        status = "Lossless Scaling follows its own setting.";
                        return;
                    }
                    bool saved = LosslessScalingHotkey.TryParse(losslessOptions[index], out var chord) &&
                        LosslessScalingHotkey.TrySaveOverride(chord);
                    status = saved ? "Lossless Scaling shortcut saved." : "Not saved. The previous shortcut remains in effect.";
                }
                catch (Exception ex) { status = "Could not save the Lossless Scaling shortcut: " + ex.Message; }
            }));
        page.Add(
            Act("Trailer settings", IconMedia, "Configure trailer acquisition and playback", () =>
            {
                LibraryTrailer.Configure(this, true, backgroundMedia);
            }),
            Act("Media and metadata", IconMedia, "Configure media queue and metadata lookup", () =>
            {
                LibraryTrailer.Configure(this, queue: backgroundMedia);
            }),
            Act("Cosmic Live and appearance", IconSun, "Open the full visual appearance page", () =>
            {
                OpenCosmicAppearance();
                status = "Opened appearance settings.";
            }),
            Act("Customize sidebar", IconSettings, "Reorder or hide HUD sidebar destinations", () =>
            {
                EditSidebarLayout();
                status = "Opened sidebar customization.";
            }),
            Act("Restore default sidebar layout", IconRefresh, "Restore the default HUD sidebar order", () =>
            {
                RestoreDefaultSidebarLayout();
                status = "Sidebar layout restored.";
            }),
            Act("Health & diagnostics", IconTools, "Open WinXotic diagnostics", () => _ = OpenDiagnosticsAsync()),
            Act("Drivers & Firmware", IconTools, "Check this device for ASUS updates", () => ButtonUpdates_Click(this, EventArgs.Empty)),
            Act("WinXotic updates", IconRefresh, "Check for WinXotic updates", () => updateControl.Update()));
        return page;
    }

    private static string IconFolder() => "\uE8B7";

    private FeaturePage BrowserPage()
    {
        string status = "Open a web destination in the default browser.";
        var page = new FeaturePage
        {
            Title = "Browser", Subtitle = "Quick web destinations",
            Status = () => status
        };
        page.Add(Act("Open Steam", IconOpen, "steam://open/games", () =>
        {
            OpenCosmicTarget("steam://open/games");
            status = "Opened Steam.";
        }));
        page.Add(Act("Open Discord", IconOpen, "https://discord.com/app", () =>
        {
            OpenCosmicTarget("https://discord.com/app");
            status = "Opened Discord.";
        }));
        page.Add(Act("Open YouTube", IconOpen, "https://www.youtube.com/", () =>
        {
            OpenCosmicTarget("https://www.youtube.com/");
            status = "Opened YouTube.";
        }));
        return page;
    }

    private FeaturePage SocialPage()
    {
        string status = "Social applications open externally.";
        var page = new FeaturePage
        {
            Title = "Social", Subtitle = "Discord and Steam Friends",
            Status = () => status
        };
        page.Add(
            Act("Open Discord", IconOpen, "https://discord.com/app", () =>
            {
                OpenCosmicTarget("https://discord.com/app");
                status = "Opened Discord.";
            }),
            Act("Steam Friends", IconOpen, "steam://open/friends", () =>
            {
                OpenCosmicTarget("steam://open/friends");
                status = "Opened Steam Friends.";
            }));
        return page;
    }

    private FeaturePage LibraryPage()
    {
        var page = new FeaturePage
        {
            Title = "Library", Subtitle = "Game library and importers"
        };
        page.Add(
            Act("Browse the game library", IconController, "Open the fullscreen Genesis library", () => OpenFullscreenLibrary()),
            Act("Add game", IconOpen, "Import a local game executable", () => _ = OpenSharedImporterAsync(false)),
            Act("Add ROM", IconOpen, "Import ROM files", () => _ = OpenSharedImporterAsync(false, romOnly: true)),
            Act("Import existing recompilations", IconOpen, "Find installed recompilations", () => _ = OpenSharedImporterAsync(true)));
        return page;
    }

    private FeaturePage DisplayPage()
    {
        string status = "Display changes use the existing Windows display service.";
        string Device() => ScreenNative.FindLaptopScreen() ?? Screen.FromControl(this).DeviceName;
        IReadOnlyList<CosmicDisplayModes.Resolution> Resolutions() => CosmicDisplayModes.GetResolutions(Device(), out _);
        var page = new FeaturePage
        {
            Title = "Display", Subtitle = "Resolution, HDR and Windows display settings",
            Status = () => status
        };
        page.Add(Choice("Resolution", IconDisplay, "Change the internal display resolution", () =>
            Resolutions().Select(item => item.ToString()).ToArray(),
            () =>
            {
                var list = Resolutions();
                CosmicDisplayModes.GetResolutions(Device(), out var current);
                for (int i = 0; i < list.Count; i++)
                    if (list[i] == current) return i;
                return 0;
            },
            async index =>
            {
                var list = Resolutions();
                if (changingResolution || index < 0 || index >= list.Count) return;
                status = "Applying " + list[index] + "...";
                status = await ApplyCosmicResolution(Device(), list[index])
                    ? "Display resolution set to " + list[index] + "."
                    : "Could not confirm the resolution. Check Windows display settings.";
            },
            () => Resolutions().Count > 0));
        page.Add(
            Act("HDR / Auto HDR settings", IconSun, "Open Windows HDR display settings", () =>
            {
                OpenCosmicTarget("ms-settings:display-advancedgraphics-default");
                status = "Opened HDR settings.";
            }),
            Act("Windows display settings", IconDisplay, "Open the Windows display page", () =>
            {
                OpenCosmicTarget("ms-settings:display");
                status = "Opened Windows display settings.";
            }),
            Act("Graphics settings", IconGpu, "Open Windows graphics settings", () =>
            {
                OpenCosmicTarget("ms-settings:display-advancedgraphics");
                status = "Opened graphics settings.";
            }));
        return page;
    }

    private FeaturePage BrightnessPage()
    {
        string status = "Brightness and color use the existing display service.";
        LcdReading? Reading()
        {
            try { return LcdBrightness.Read(); } catch { return null; }
        }
        var visualModes = VisualControl.GetVisualModes();
        var visualArray = visualModes.ToArray();
        var temps = VisualControl.GetTemperatures();
        var tempArray = temps.ToArray();
        var gamuts = VisualControl.GetGamutModes();
        var gamutArray = gamuts.ToArray();

        var page = new FeaturePage
        {
            Title = "Brightness & Color", Subtitle = "Display brightness, visual mode, temperature and gamut",
            Status = () => status
        };
        page.Add(Slider("Brightness", IconSun, "Adjust the display brightness", 0, 100, 5,
            () =>
            {
                var reading = Reading();
                if (reading != null) return reading.Percent;
                try { return Math.Clamp(VisualControl.GetBrightness(), 0, 100); } catch { return 0; }
            },
            value =>
            {
                try
                {
                    var reading = Reading();
                    if (reading != null)
                    {
                        if (!LcdBrightness.Set(reading.Instance, Math.Clamp(value, 0, 100)))
                            status = "The display did not confirm the brightness change.";
                        else status = $"Brightness set to {value}%.";
                    }
                    else
                    {
                        VisualControl.SetBrightness(Math.Clamp(value, 0, 100));
                        status = $"Visual brightness set to {value}%.";
                    }
                }
                catch (Exception ex) { status = "Brightness change failed: " + ex.Message; }
            }, value => value + "%"));
        if (visualArray.Length > 0)
        {
            page.Add(Choice("Visual mode", IconDisplay, "Splendid display visual mode",
                () => visualArray.Select(item => item.Value).ToArray(),
                () =>
                {
                    int current = AppConfig.Get("visual", (int)VisualControl.GetDefaultVisualMode());
                    for (int i = 0; i < visualArray.Length; i++)
                        if ((int)visualArray[i].Key == current) return i;
                    return 0;
                },
                index =>
                {
                    try
                    {
                        var mode = visualArray[Math.Clamp(index, 0, visualArray.Length - 1)].Key;
                        int temp = AppConfig.Get("color_temp", VisualControl.DefaultColorTemp);
                        VisualControl.SetVisual(mode, temp);
                        status = "Visual mode set to " + visualArray[Math.Clamp(index, 0, visualArray.Length - 1)].Value + ".";
                    }
                    catch (Exception ex) { status = "Visual mode change failed: " + ex.Message; }
                }));
        }
        if (tempArray.Length > 0)
        {
            page.Add(Choice("Color temperature", IconSun, "White balance temperature",
                () => tempArray.Select(item => item.Value).ToArray(),
                () =>
                {
                    int current = AppConfig.Get("color_temp", VisualControl.DefaultColorTemp);
                    for (int i = 0; i < tempArray.Length; i++)
                        if (tempArray[i].Key == current) return i;
                    return 0;
                },
                index =>
                {
                    try
                    {
                        var pair = tempArray[Math.Clamp(index, 0, tempArray.Length - 1)];
                        var mode = (SplendidCommand)AppConfig.Get("visual", (int)VisualControl.GetDefaultVisualMode());
                        VisualControl.SetVisual(mode, pair.Key);
                        status = "Color temperature set to " + pair.Value + ".";
                    }
                    catch (Exception ex) { status = "Color temperature change failed: " + ex.Message; }
                }));
        }
        if (gamutArray.Length > 1)
        {
            page.Add(Choice("Color gamut", IconDisplay, "Splendid color gamut",
                () => gamutArray.Select(item => item.Value).ToArray(),
                () =>
                {
                    int current = AppConfig.Get("gamut", (int)VisualControl.GetDefaultGamut());
                    for (int i = 0; i < gamutArray.Length; i++)
                        if ((int)gamutArray[i].Key == current) return i;
                    return 0;
                },
                index =>
                {
                    try
                    {
                        var pair = gamutArray[Math.Clamp(index, 0, gamutArray.Length - 1)];
                        VisualControl.SetGamut((int)pair.Key);
                        status = "Color gamut set to " + pair.Value + ".";
                    }
                    catch (Exception ex) { status = "Color gamut change failed: " + ex.Message; }
                }));
        }
        return page;
    }

    private FeaturePage RefreshPage()
    {
        string status = "Refresh rate changes apply to the internal display.";
        string Device() => ScreenNative.FindLaptopScreen() ?? Screen.FromControl(this).DeviceName;
        var page = new FeaturePage
        {
            Title = "Refresh Rate", Subtitle = "Panel refresh rate and automatic switching",
            Status = () => status
        };
        page.Add(Choice("Refresh mode", IconDisplay, "Choose automatic, minimum or maximum refresh rate", () =>
            ["Automatic (AC / battery)", $"Fixed {ScreenControl.MIN_RATE} Hz", "Maximum refresh rate"],
            () =>
            {
                if (AppConfig.Is("screen_auto")) return 0;
                int rate = ScreenNative.GetRefreshRate(Device());
                return rate > 0 && rate <= ScreenControl.MIN_RATE ? 1 : 2;
            },
            index =>
            {
                try
                {
                    if (index == 0)
                    {
                        ScreenControl.SetAutoRefresh(1);
                        ScreenControl.AutoScreen();
                        status = "Automatic refresh switching enabled.";
                    }
                    else if (index == 1)
                    {
                        ScreenControl.SetAutoRefresh(0);
                        ScreenControl.SetScreen(ScreenControl.MIN_RATE, 0);
                        status = $"Refresh rate fixed at {ScreenControl.MIN_RATE} Hz.";
                    }
                    else
                    {
                        ScreenControl.SetAutoRefresh(0);
                        ScreenControl.SetScreen(ScreenControl.MAX_REFRESH, 1);
                        status = "Maximum refresh rate enabled.";
                    }
                }
                catch (Exception ex) { status = "Refresh change failed: " + ex.Message; }
            }));
        page.Add(
            Value("Current refresh rate", IconDisplay, "Measured panel refresh rate", () =>
            {
                int rate = ScreenNative.GetRefreshRate(Device());
                return rate > 0 ? rate + " Hz" : "Unavailable";
            }),
            Value("Maximum refresh rate", IconFrames, "Highest supported panel refresh rate", () =>
            {
                int rate = ScreenControl.GetMaxRate(Device());
                return rate > 0 ? rate + " Hz" : "Unavailable";
            }),
            Act("Windows display settings", IconDisplay, "Open the Windows display page", () =>
            {
                OpenCosmicTarget("ms-settings:display");
                status = "Opened Windows display settings.";
            }));
        return page;
    }

    private FeaturePage FpsLimitPage()
    {
        string[] options = ["Off", "30", "40", "45", "50", "60", "75", "90", "120"];
        string status = AppConfig.IsAlly() ? "FPS limit applies through the AMD driver." : "FPS limit requires a supported AMD handheld driver.";
        var page = new FeaturePage
        {
            Title = "FPS Limit", Subtitle = "Driver frame limiter and refresh synchronization",
            Status = () => status
        };
        page.Add(Choice("FPS limit", IconFrames, "Choose the driver frame limit", () => options,
            () =>
            {
                try
                {
                    int rate = allyControl.ReadFrameLimit();
                    for (int i = 1; i < options.Length; i++)
                        if (int.TryParse(options[i], out int value) && value == rate) return i;
                    return 0;
                }
                catch { return 0; }
            },
            index =>
            {
                if (!AppConfig.IsAlly())
                {
                    status = "FPS limit requires a supported AMD handheld driver.";
                    return;
                }
                int value = index <= 0 ? 240 : int.TryParse(options[Math.Clamp(index, 1, options.Length - 1)], out int parsed) ? parsed : 240;
                try
                {
                    if (!allyControl.TrySetFrameLimit(value))
                    {
                        status = "The AMD driver rejected the requested frame limit.";
                        return;
                    }
                    AppConfig.Set("cosmic_sync_refresh", 0);
                    RefreshCosmicFrameSync();
                    status = index <= 0 ? "FPS limit turned off." : $"FPS limit set to {options[index]}.";
                }
                catch (Exception ex) { status = "FPS limit change failed: " + ex.Message; }
            },
            () => AppConfig.IsAlly()));
        page.Add(
            Toggle("Sync limit to refresh rate", IconRefresh, "Match the frame limit to the active panel refresh rate", () => AppConfig.Is("cosmic_sync_refresh"),
                value =>
                {
                    try
                    {
                        if (!value)
                        {
                            AppConfig.Set("cosmic_sync_refresh", 0);
                            RefreshCosmicFrameSync();
                            status = "Refresh synchronization disabled.";
                            return;
                        }
                        int hz = ScreenNative.GetRefreshRate(ScreenNative.FindLaptopScreen() ?? Screen.FromControl(this).DeviceName);
                        if (!AppConfig.IsAlly() || !allyControl.SyncFrameLimit(hz))
                        {
                            AppConfig.Set("cosmic_sync_refresh", 0);
                            RefreshCosmicFrameSync();
                            status = "Synchronization requires an active internal display and a supported AMD frame limit from 30 to 120 Hz.";
                            return;
                        }
                        AppConfig.Set("cosmic_sync_refresh", 1);
                        RefreshCosmicFrameSync();
                        status = $"Frame limit synced to {hz} Hz.";
                    }
                    catch (Exception ex) { status = "FPS synchronization failed: " + ex.Message; }
                }, () => AppConfig.IsAlly()),
            Value("Active limit", IconFrames, "Current AMD driver frame limit", () =>
            {
                try
                {
                    int rate = allyControl.ReadFrameLimit();
                    return rate is >= 30 and <= 120 ? rate + " FPS" : "Off";
                }
                catch { return "Unavailable"; }
            }));
        return page;
    }

    private FeaturePage CpuBoostPage()
    {
        string status = "CPU Boost uses the existing Windows power service.";
        bool ToggleBoost(bool enable)
        {
            int current = PowerNative.GetEffectiveCPUBoost();
            if (current < 0) { status = "CPU Boost is unavailable on this device."; return false; }
            int wanted = enable ? Math.Clamp(AppConfig.GetMode("cosmic_previous_boost", 1), 1, 6) : 0;
            if (!WinXoticHealth.BoostResult(PowerNative.TrySetCPUBoost(wanted)))
            {
                status = "Windows could not confirm the requested CPU Boost mode. Check both power settings.";
                return false;
            }
            if (current > 0) AppConfig.SetMode("cosmic_previous_boost", current);
            AppConfig.SetMode("auto_boost", wanted);
            status = enable ? "CPU Boost enabled." : "CPU Boost disabled.";
            return true;
        }
        var page = new FeaturePage
        {
            Title = "CPU Boost", Subtitle = "Processor boost policy",
            Status = () => status
        };
        page.Add(
            Toggle("CPU Boost", IconChip, "Enable or disable processor boost", () => PowerNative.GetEffectiveCPUBoost() > 0,
                value => ToggleBoost(value), () => PowerNative.GetEffectiveCPUBoost() >= 0, "Enabled", "Disabled"),
            Value("Effective state", IconPower, "Current processor boost state", () =>
            {
                int state = PowerNative.GetEffectiveCPUBoost();
                return state < 0 ? "Unavailable" : state == 0 ? "Disabled" : "Enabled";
            }),
            Act("Windows power settings", IconSettings, "Open Windows power and sleep settings", () =>
            {
                OpenCosmicTarget("ms-settings:powersleep");
                status = "Opened Windows power settings.";
            }));
        return page;
    }

    private FeaturePage FansPowerPage()
    {
        string status = "Fan and power controls use the existing ACPI services.";
        var profiles = Modes.GetDictonary().ToArray();
        var page = new FeaturePage
        {
            Title = "Fans + Power", Subtitle = "Performance profiles, total power limit and fan tuning",
            Status = () => status
        };
        if (profiles.Length > 0)
        {
            page.Add(Choice("Performance profile", IconPower, "Apply a performance profile",
                () => profiles.Select(item => string.IsNullOrWhiteSpace(item.Value) ? "Profile " + item.Key : item.Value).ToArray(),
                () =>
                {
                    int current = Modes.GetCurrent();
                    for (int i = 0; i < profiles.Length; i++)
                        if (profiles[i].Key == current) return i;
                    return 0;
                },
                index =>
                {
                    var pair = profiles[Math.Clamp(index, 0, profiles.Length - 1)];
                    if (!Modes.GetDictonary().TryGetValue(pair.Key, out var name) || name != pair.Value)
                    {
                        status = "This profile changed. Reopen Fans + Power and choose again.";
                        return;
                    }
                                            Program.modeControl.SetPerformanceMode(pair.Key);
                        RefreshSensors(true);
                        status = "Performance profile set to " + pair.Value + ".";
                }));
        }
        page.Add(
            Slider("Total power limit", IconPower, "APU limit and battery draw target. Gameplay takes priority.", AsusACPI.MinTotal, AsusACPI.MaxTotal, 1,
                () => AppConfig.IsAlly() ? ModeControl.ReadAllyLimits().Sustained :
                    Math.Clamp(AppConfig.GetMode("limit_total", AsusACPI.DefaultTotal), AsusACPI.MinTotal, AsusACPI.MaxTotal),
                async value =>
                {
                    try
                    {
                        if (AppConfig.IsAlly())
                        {
                            int profile = Modes.GetCurrent();
                            var limits = ModeControl.ReadAllyLimits().ChangeTotal(value,ModeControl.AllyLimitsLinked);
                            string message = await Program.modeControl.ApplyAllyLimits(profile, limits);
                            if (message.Length > 0 && profile == Modes.GetCurrent()) status = message;
                            return;
                        }
                        AppConfig.SetMode("limit_total", value);
                        Program.modeControl.SetPower();
                        Program.modeControl.SetRyzenPower();
                        RefreshSensors(true);
                        status = $"Total power limit set to {value} W.";
                    }
                    catch (Exception ex) { status = "Power limit change failed: " + ex.Message; }
                }, value => value + " W"),
            Toggle("CPU Boost", IconChip, "Enable or disable processor boost", () => PowerNative.GetEffectiveCPUBoost() > 0,
                value =>
                {
                    try
                    {
                        int current = PowerNative.GetEffectiveCPUBoost();
                        if (current < 0) { status = "CPU Boost is unavailable on this device."; return; }
                        int wanted = value ? Math.Clamp(AppConfig.GetMode("cosmic_previous_boost", 1), 1, 6) : 0;
                        if (!WinXoticHealth.BoostResult(PowerNative.TrySetCPUBoost(wanted)))
                        {
                            status = "Windows could not confirm the requested CPU Boost mode.";
                            return;
                        }
                        if (current > 0) AppConfig.SetMode("cosmic_previous_boost", current);
                        AppConfig.SetMode("auto_boost", wanted);
                        status = value ? "CPU Boost enabled." : "CPU Boost disabled.";
                    }
                    catch (Exception ex) { status = "CPU Boost change failed: " + ex.Message; }
                }, () => PowerNative.GetEffectiveCPUBoost() >= 0, "Enabled", "Disabled"),
            Act("Fan curve editor", IconTools, "Open the fan curve and power tuning editor", () =>
            {
                status = "Opened fan curve editor.";
                FansToggle();
            }),
            Act("GPU power tuning", IconGpu, "Open GPU power and clock tuning", () =>
            {
                status = "Opened GPU tuning.";
                FansToggle(1);
            }),
            Value("Current profile", IconPower, "Active performance profile", () =>
            {
                try { return allyControl.IsAutoTdpActive ? "Pulse" : Modes.GetCurrentName(); } catch { return "Unavailable"; }
            }));
        return page;
    }

    private FeaturePage LosslessPage()
    {
        string status = "Lossless Scaling uses its own application and the existing shortcut service.";
        string[] options = ["Follow Lossless Scaling", "Ctrl+Alt+F9", "Ctrl+Alt+L", "Ctrl+Shift+L"];
        var page = new FeaturePage
        {
            Title = "Lossless Scaling", Subtitle = "Shortcut, target and compatibility controls",
            Status = () => status
        };
        page.Add(
            Value("Active shortcut", IconScaling, "Shortcut currently sent to Lossless Scaling", () =>
            {
                try { return LosslessScalingHotkey.Describe(LosslessScalingHotkey.Current); }
                catch { return "Unavailable"; }
            }),
            Act("Send Lossless Scaling shortcut", IconScaling, "Send the toggle shortcut to the game behind the HUD", () =>
            {
                status = "Sending the Lossless Scaling shortcut...";
                ButtonLosslessScaling_Click(this, EventArgs.Empty);
            }),
            Choice("Shortcut override", IconScaling, "Shortcut used to toggle Lossless Scaling", () => options,
                () =>
                {
                    string current = AppConfig.GetString(LosslessScalingHotkey.OverrideSetting, "") ?? "";
                    if (string.IsNullOrWhiteSpace(current)) return 0;
                    for (int i = 1; i < options.Length; i++)
                        if (string.Equals(options[i], current.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)) return i;
                    return 0;
                },
                index =>
                {
                    try
                    {
                        if (index <= 0)
                        {
                            LosslessScalingHotkey.TrySaveOverride(null);
                            status = "Lossless Scaling follows its own setting.";
                            return;
                        }
                        bool saved = LosslessScalingHotkey.TryParse(options[index], out var chord) &&
                            LosslessScalingHotkey.TrySaveOverride(chord);
                        status = saved ? "Lossless Scaling shortcut saved." : "Not saved. The previous shortcut remains in effect.";
                    }
                    catch (Exception ex) { status = "Could not save the shortcut: " + ex.Message; }
                }),
            Value("Anti-Cheat Compatibility Mode", IconSettings, "Pauses the Lossless Scaling shortcut when enabled", () =>
                AppConfig.Is(AppConfig.AntiCheatMode) ? "Enabled - shortcut paused" : "Disabled"),
            Value("Shortcut service", IconRefresh, "Existing target capture state", () =>
            {
                try
                {
                    var tool = LosslessScalingTarget.CaptureTool();
                    return tool == null ? "No running Lossless Scaling instance" : "Lossless Scaling is running";
                }
                catch { return "Unavailable"; }
            }));
        return page;
    }

    private FeaturePage AmdFeaturePage(int feature, string label, string description)
    {
        // FeaturePageView polls each field every 700 ms. Never run a driver
        // transaction in those callbacks or while painting the first frame.
        var pending = Task.Run(() => AmdDriverSession.Query().Read(feature));
        AmdDriverSession.State Current() => pending.IsCompletedSuccessfully ? pending.Result : default;
        string status = description + " uses the AMD ADLX bridge.";
        async void Change(bool value)
        {
            if (!Current().Supported) return;
            try
            {
                pending = Task.Run(() => AmdDriverSession.Change(feature, value));
                var result = await pending;
                status = result.Available && result.Supported && result.Enabled == value
                    ? label + (value ? " enabled." : " disabled.")
                    : "Could not verify the driver change. Reopen this page to check.";
                Interlocked.Increment(ref amdGraphicsRefreshGeneration);
                StartAmdGraphicsRefreshWorker();
            }
            catch (Exception ex)
            {
                Logger.Capture("Fullscreen AMD change", ex);
                status = "Driver unavailable.";
            }
        }
        var page = new FeaturePage
        {
            Title = label, Subtitle = description + " - AMD graphics feature",
            Status = () => pending.IsCompleted ? status : "Checking AMD driver…"
        };
        page.Add(
            Toggle("Enable " + label, IconScaling, description + " driver toggle",
                () => Current().Enabled, Change, () => Current().Supported, "ON", "OFF"),
            Value("Support", IconGpu, "Driver and bridge capability", () =>
                !pending.IsCompleted ? "Checking…" : !Current().Available ? "Bridge unavailable" :
                Current().Supported ? "Supported by the AMD driver" : "Unsupported on this driver or device"),
            Value("State", IconPower, "Current driver state", () =>
                !pending.IsCompleted ? "Checking…" : !Current().Available ? "Unavailable" :
                !Current().Supported ? "Unsupported" : Current().Enabled ? "ON" : "OFF"));
        return page;
    }

    private FeaturePage DynamicTdpPage()
    {
        string[] options = ["Follow FPS limit", "30", "40", "45", "50", "60", "75", "90", "120"];
        string status = AppConfig.IsAlly() ? "Pulse adapts to APU demand and uses the FPS target when available." : "Pulse requires a supported AMD handheld device.";
        var page = new FeaturePage
        {
            Title = "Pulse", Subtitle = "Automatic power adjustment for a target frame rate",
            Status = () => status
        };
        page.Add(
            Toggle("Pulse", IconFrames, "Adjust power automatically for the target frame rate", () => buttonAutoTDP.Activated,
                value =>
                {
                    if (!AppConfig.IsAlly()) { status = "Pulse requires a supported AMD handheld device."; return; }
                    try
                    {
                        if (buttonAutoTDP.Activated != value) allyControl.ToggleAutoTDP();
                        RefreshSensors(true);
                        status = allyControl.IsAutoTdpActive ? "Pulse enabled." : "Pulse disabled.";
                    }
                    catch (Exception ex) { status = "Pulse change failed: " + ex.Message; }
                }, () => AppConfig.IsAlly(), "Enabled", "Disabled"),
            Choice("Pulse battery budget", IconPower, "Whole-device target on battery. Gameplay takes priority.",
                () => PulseBudgets, () => PulseBudgetIndex, index =>
                {
                    SelectPulseBudget(index);
                    status = PulseBudgets[PulseBudgetIndex];
                }),
            Choice("Target FPS", IconFrames, "Frame rate Pulse should hold", () => options,
                () =>
                {
                    int target = AppConfig.Get("cosmic_target_fps", 0);
                    for (int i = 1; i < options.Length; i++)
                        if (int.TryParse(options[i], out int value) && value == target) return i;
                    return 0;
                },
                index =>
                {
                    int value = index <= 0 ? 0 : int.TryParse(options[Math.Clamp(index, 1, options.Length - 1)], out int parsed) ? parsed : 0;
                    AppConfig.Set("cosmic_target_fps", value);
                    status = value == 0 ? "Target FPS follows the FPS limit." : $"Pulse target set to {value} FPS.";
                }),
            Act("Reset game minimum", IconPower, "Relearn the active Pulse game's minimum for these settings",
                () => status = Program.allyControl?.ForgetPulseMinimum() ?? "Pulse unavailable."),
            Act("Open fan and power tuning", IconTools, "Open the full fan and power editor", () =>
            {
                FansToggle();
                status = "Opened fan and power tuning.";
            }));
        return page;
    }

    private FeaturePage OverlayPage()
    {
        string status = "Performance overlay uses the existing overlay service.";
        var page = new FeaturePage
        {
            Title = "Performance Overlay", Subtitle = "Hardware overlay and anti-cheat compatibility",
            Status = () => status
        };
        page.Add(
            Toggle("Performance overlay", IconFrames, "Show the performance overlay in games", () => AppConfig.IsOverlay(),
                value =>
                {
                    try
                    {
                        if (value != AppConfig.IsOverlay()) ToggleOverlay();
                        status = AppConfig.IsOverlay() ? "Performance overlay enabled." : "Performance overlay disabled.";
                    }
                    catch (Exception ex) { status = "Overlay change failed: " + ex.Message; }
                }),
            Toggle("Limit overlay to games", IconDisplay, "Show the overlay only when a game is active", () => AppConfig.IsOverlayGameOnly(),
                value =>
                {
                    if (value != AppConfig.IsOverlayGameOnly()) ToggleOverlayGameOnly();
                    status = "Overlay game-only setting updated.";
                }),
            Toggle("Anti-Cheat Compatibility Mode", IconSettings, "Pause the overlay for anti-cheat safety", () => AppConfig.Is(AppConfig.AntiCheatMode),
                value =>
                {
                    AppConfig.Set(AppConfig.AntiCheatMode, value ? 1 : 0);
                    Program.allyControl?.UpdateFrameMonitoring();
                    if (value)
                    {
                        Program.hardwareOverlay?.StopOverlay();
                        QuickResumeSession.Current?.Resume();
                    }
                    else if (AppConfig.IsOverlay()) Program.hardwareOverlay?.StartOverlay();
                    VisualiseOverlay();
                    SetContextMenu();
                    status = value ? "Anti-Cheat Compatibility Mode enabled." : "Anti-Cheat Compatibility Mode disabled.";
                }),
            Act("Overlay configuration", IconSettings, "Open overlay layout and readings configuration", () =>
            {
                ButtonOverlay_Click(this, EventArgs.Empty);
                status = "Opened overlay configuration.";
            }));
        return page;
    }

    private FeaturePage GpuModePage()
    {
        string status = "GPU mode changes use the existing GPU mode service.";
        var modes = new[] { AsusACPI.GPUModeEco, AsusACPI.GPUModeStandard, AsusACPI.GPUModeUltimate };
        string[] labels = ["Eco mode", "Standard mode", "Ultimate mode"];
        var page = new FeaturePage
        {
            Title = "GPU Mode", Subtitle = "Graphics power mode",
            Status = () => status
        };
        page.Add(
            Choice("GPU mode", IconGpu, "Select the graphics power mode", () => labels,
                () =>
                {
                    int current = AppConfig.Get("gpu_mode", AsusACPI.GPUModeStandard);
                    int index = Array.IndexOf(modes, current);
                    return index >= 0 ? index : 1;
                },
                index =>
                {
                    try
                    {
                        int mode = modes[Math.Clamp(index, 0, modes.Length - 1)];
                        gpuControl.SetGPUMode(mode);
                        status = labels[Math.Clamp(index, 0, labels.Length - 1)] + " requested.";
                    }
                    catch (Exception ex) { status = "GPU mode change failed: " + ex.Message; }
                }, () => !AppConfig.NoGpu()),
            Toggle("Automatic GPU mode", IconRefresh, "Let WinXotic choose the GPU mode automatically", () => AppConfig.Get("gpu_auto") == 1,
                value =>
                {
                    try
                    {
                        AppConfig.Set("gpu_auto", value ? 1 : 0);
                        VisualiseGPUMode();
                        gpuControl.AutoGPUMode(true);
                        status = value ? "Automatic GPU mode enabled." : "Automatic GPU mode disabled.";
                    }
                    catch (Exception ex) { status = "Automatic GPU mode change failed: " + ex.Message; }
                }, () => !AppConfig.NoGpu()),
            Value("Current GPU mode", IconGpu, "Stored GPU mode value", () =>
            {
                int current = AppConfig.Get("gpu_mode", AsusACPI.GPUModeStandard);
                int index = Array.IndexOf(modes, current);
                return index >= 0 ? labels[index] : "Unknown";
            }));
        return page;
    }

    private FeaturePage LightingPage()
    {
        string status = "Keyboard, rear lighting and matrix use the existing Aura service.";
        var page = new FeaturePage
        {
            Title = "Keyboard & Lighting", Subtitle = "Aura keyboard, rear lighting and AniMe Matrix",
            Status = () => status
        };
        page.Add(
            Act("Extra settings", IconSettings, "Open keyboard and lighting extras", () =>
            {
                ExtraToggle();
                status = "Opened extra settings.";
            }),
            Act("Keyboard lighting color", IconSun, "Choose the keyboard backlight color", () =>
            {
                ButtonKeyboardColor_Click(this, EventArgs.Empty);
                status = "Opened keyboard color picker.";
            }),
            Act("Rear lighting color", IconSun, "Choose the rear lighting color", () =>
            {
                ButtonRearColor_Click(this, EventArgs.Empty);
                status = "Opened rear lighting color picker.";
            }),
            Act("AniMe Matrix / Slash lighting", IconFrames, "Open matrix or slash lighting editor", () =>
            {
                ButtonMatrix_Click(this, EventArgs.Empty);
                status = "Opened matrix and slash lighting.";
            }));
        if (comboKeyboard != null && comboKeyboard.Items.Count > 0)
        {
            var auraLabels = comboKeyboard.Items.Cast<object>().Select(item => item.ToString() ?? "").ToArray();
            page.Add(Choice("Keyboard lighting mode", IconSun, "Aura lighting mode",
                () => auraLabels,
                () =>
                {
                    int current = AppConfig.Get("aura_mode", 0);
                    for (int i = 0; i < comboKeyboard.Items.Count; i++)
                    {
                        if (comboKeyboard.Items[i] is KeyValuePair<int, string> pair && pair.Key == current) return i;
                    }
                    return 0;
                },
                index =>
                {
                    if (index < 0 || index >= comboKeyboard.Items.Count) return;
                    if (comboKeyboard.Items[index] is KeyValuePair<int, string> pair)
                    {
                        AppConfig.Set("aura_mode", pair.Key);
                        SetAura();
                        status = "Keyboard lighting mode set to " + pair.Value + ".";
                    }
                }));
        }
        if (comboMatrix != null && comboMatrix.Items.Count > 0)
        {
            var labels = comboMatrix.Items.Cast<object>().Select(item => item.ToString() ?? "").ToArray();
            page.Add(Choice("Matrix brightness", IconFrames, "Adjust matrix brightness", () => labels,
                () => Math.Clamp(AppConfig.Get("matrix_brightness", 0), 0, labels.Length - 1),
                index =>
                {
                    AppConfig.Set("matrix_brightness", Math.Clamp(index, 0, labels.Length - 1));
                    try { matrixControl.SetDevice(); }
                    catch (Exception ex) { status = "Matrix brightness failed: " + ex.Message; }
                }));
        }
        return page;
    }

    private FeaturePage BatteryPage()
    {
        string status = "Battery settings use the existing battery service.";
        int[] ChargeOptions()
        {
            var supported = sliderBattery?.supportedValues;
            if (supported != null && supported.Count > 0) return supported.OrderBy(value => value).ToArray();
            return Enumerable.Range(8, 13).Select(index => index * 5).ToArray();
        }
        string[] runtimeLabels = ["Target playtime off", "Target 1 hour", "Target 2 hours", "Target 3 hours", "Target 4 hours", "Target 5 hours", "Target 6 hours"];
        var page = new FeaturePage
        {
            Title = "Battery", Subtitle = "Charge limit, power status and playtime target",
            Status = () => status
        };
        page.Add(
            Value("Battery status", IconBattery, "Current charge and power source", () =>
            {
                try
                {
                    var reading = HardwareControl.ReadBatteryDisplay();
                    if (reading.Absent) return "No battery detected";
                    string level = reading.Percent is int percent ? percent + "%" : "Unknown";
                    string source = reading.Line switch
                    {
                        PowerLineStatus.Online => reading.Charging ? "Charging" : "Plugged in",
                        PowerLineStatus.Offline => "Discharging",
                        _ => "Power source unknown"
                    };
                    return level + " - " + source;
                }
                catch { return "Battery measurements unavailable"; }
            }),
            Choice("Charge limit", IconBattery, "Maximum battery charge level", () =>
                ChargeOptions().Select(value => value + "%").ToArray(),
                () =>
                {
                    var values = ChargeOptions();
                    int current = BatteryControl.chargeFull ? 100 : AppConfig.Get("charge_limit", 100);
                    int best = 0;
                    for (int i = 1; i < values.Length; i++)
                        if (Math.Abs(values[i] - current) < Math.Abs(values[best] - current)) best = i;
                    return best;
                },
                index =>
                {
                    var values = ChargeOptions();
                    int limit = values[Math.Clamp(index, 0, values.Length - 1)];
                    try
                    {
                        BatteryControl.SetBatteryChargeLimit(limit);
                        status = $"Battery charge limit set to {limit}%.";
                    }
                    catch (Exception ex) { status = "Charge limit change failed: " + ex.Message; }
                }),
            Toggle("Full charge", IconBattery, "Charge to 100% and ignore the charge limit", () => BatteryControl.chargeFull,
                value =>
                {
                    try
                    {
                        if (value != BatteryControl.chargeFull) BatteryControl.ToggleBatteryLimitFull();
                        status = value ? "Full charge enabled." : "Charge limit restored.";
                    }
                    catch (Exception ex) { status = "Battery mode change failed: " + ex.Message; }
                }, onText: "100% charge", offText: "Charge limit active"),
            Choice("Target playtime", IconPower, "Battery runtime target used for power budget hints", () => runtimeLabels,
                () => Math.Clamp(AppConfig.Get("cosmic_battery_target_hours", 0), 0, runtimeLabels.Length - 1),
                index =>
                {
                    AppConfig.Set("cosmic_battery_target_hours", Math.Clamp(index, 0, runtimeLabels.Length - 1));
                    status = index == 0 ? "Target playtime off." : $"Target playtime set to {index} hour(s).";
                }),
            Act("Battery report", IconTools, "Generate the Windows battery report", () =>
            {
                BatteryControl.BatteryReport();
                status = "Battery report requested.";
            }),
            Act("Refresh battery health", IconRefresh, "Read the latest battery health values", () =>
            {
                _ = Task.Run(HardwareControl.RefreshBatteryHealth);
                status = "Battery health refresh requested.";
            }));
        return page;
    }

    private FeaturePage ControllerPage()
    {
        string status = "Controller controls use the existing handheld input service.";
        var modes = new[] { ControllerMode.Auto, ControllerMode.Gamepad, ControllerMode.Mouse, ControllerMode.Skip };
        string[] labels = ["Auto", "Gamepad", "Mouse", "Skip"];
        var page = new FeaturePage
        {
            Title = "Controller", Subtitle = "Controller mode, lighting and mappings",
            Status = () => status
        };
        page.Add(
            Choice("Controller mode", IconController, "Select how the built-in controller is presented", () => labels,
                () =>
                {
                    try
                    {
                        int index = Array.IndexOf(modes, allyControl.Mode);
                        return Math.Max(0, index);
                    }
                    catch { return 0; }
                },
                index =>
                {
                    if (!AppConfig.IsAlly()) { status = "Controller mode requires a supported handheld device."; return; }
                    try
                    {
                        var mode = modes[Math.Clamp(index, 0, modes.Length - 1)];
                        allyControl.SetControllerMode(mode);
                        status = "Controller mode set to " + labels[Math.Clamp(index, 0, labels.Length - 1)] + ".";
                    }
                    catch (Exception ex) { status = "Controller mode change failed: " + ex.Message; }
                }, () => AppConfig.IsAlly()),
            Act("Cycle controller lighting", IconSun, "Cycle the controller backlight brightness", () =>
            {
                try
                {
                    allyControl.ToggleBacklight();
                    status = "Controller lighting changed.";
                }
                catch (Exception ex) { status = "Controller lighting change failed: " + ex.Message; }
            }, () =>
            {
                try { return Math.Round(InputDispatcher.GetBacklight() * 33.33) + "% brightness"; }
                catch { return ""; }
            }),
            Act("Desktop mouse mode", IconController, "Switch the controller to desktop mouse mode", () =>
            {
                try
                {
                    allyControl.UseDesktopMouseMode();
                    status = "Desktop mouse mode enabled.";
                }
                catch (Exception ex) { status = "Controller mode change failed: " + ex.Message; }
            }),
            Act("Controller mapping", IconSettings, "Open controller button mapping", () =>
            {
                ButtonHandheld_Click(this, EventArgs.Empty);
                status = "Opened controller mapping.";
            }));
        return page;
    }

    private FeaturePage BackgroundActivityPage()
    {
        string status = "Background activity uses the existing service toggles.";
        var page = new FeaturePage
        {
            Title = "Background Activity", Subtitle = "Downloads, gaming priority and save sync pause",
            Status = () => status
        };
        foreach (var (name, label) in GamingPriority.Optional)
            page.Add(Toggle("Close " + label, IconTools, "Normal close on game start. Calls and playback may stop.",
                () => AppConfig.Is("game_close_" + name), value => AppConfig.Set("game_close_" + name, value ? 1 : 0)));
        page.Add(
            Toggle("Pause background downloads", IconTools, "Temporarily pause trailer and media downloads", () => AppConfig.Is("exotic_downloads_paused"),
                value => { AppConfig.Set("exotic_downloads_paused", value ? 1 : 0); status = value ? "Background downloads paused." : "Background downloads resumed."; }),
            Toggle("Gaming priority", IconPower, "Reduce background activity while a game runs", () => AppConfig.IsNotFalse("exotic_gaming_priority"),
                value => { AppConfig.Set("exotic_gaming_priority", value ? 1 : 0); status = value ? "Gaming priority enabled." : "Gaming priority disabled."; }),
            Toggle("Pause save synchronization", IconSave, "Temporarily stop background save synchronization", () => AppConfig.Is(ExoticSaveSync.Paused),
                value => { AppConfig.Set(ExoticSaveSync.Paused, value ? 1 : 0); status = value ? "Save synchronization paused." : "Save synchronization resumed."; }),
            Act("Open fan and power tuning", IconTools, "Open fan curve and power controls", () =>
            {
                FansToggle();
                status = "Opened fan and power tuning.";
            }));
        return page;
    }
}
