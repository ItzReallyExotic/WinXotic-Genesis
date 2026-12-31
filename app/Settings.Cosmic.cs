using GHelper.Mode;
using GHelper.Intelligence;
using GHelper.UI;
using GHelper.Display;
using GHelper.Library;
using System.Diagnostics;
using System.Text.Json;

namespace GHelper;

public partial class SettingsForm
{
    private WindowRecorder? recording;
    private string? recordingImage;
    private string recordingMessage="Game only · Video without audio";
    private const string GameSoundSetting="capture_game_audio_opt_in";
    private LosslessScalingTarget? previewGame;
    private Task<(LosslessScalingTarget? Game,string Label)>? backgroundSearch;

    private LosslessScalingTarget? ForegroundGame()
    {
        if(AppConfig.Is(AppConfig.AntiCheatMode) ||
            LosslessScalingTarget.Inspect(returnWindow) is not {} target || target.Pid!=returnOwner)return null;
        try{return IsGameRoute(target)?target:null;}
        catch(Exception){return null;}
    }

    private LosslessScalingTarget? GameSource()
    {
        if(AppConfig.Is(AppConfig.AntiCheatMode))return null;
        if(captureStudio is {Pinned:not 0} panel){
            if(previewGame is {} pinned && pinned.Window==panel.Pinned && pinned.IsCurrent && IsGameRoute(pinned))
                return pinned;
            return null;
        }
        return ForegroundGame();
    }

    private (nint Window,string Label) DetectCaptureGame()
    {
        if(AppConfig.Is(AppConfig.AntiCheatMode))return (0,"Game capture unavailable in compatibility mode");
        if(ForegroundGame() is {} current){
            backgroundSearch=null;
            previewGame=current;
            return (current.Window,Path.GetFileNameWithoutExtension(current.Executable));
        }
        if(backgroundSearch==null){
            backgroundSearch=Task.Run(()=>GameWindowDiscovery.Find(IsGameRoute));
            return (0,"Looking for games…");
        }
        if(!backgroundSearch.IsCompleted)return (0,"Looking for games…");
        var result=backgroundSearch;
        backgroundSearch=null;
        var (game,label)=result.GetAwaiter().GetResult();
        if(game is not {} found){
            backgroundSearch=Task.Run(()=>GameWindowDiscovery.Find(IsGameRoute));
            return (0,label);
        }
        if(!found.IsPreviewCurrent || !IsGameRoute(found))return (0,"Game changed · Checking again…");
        previewGame=found;
        return (found.Window,Path.GetFileNameWithoutExtension(found.Executable));
    }

    private bool savingGameShot;
    private Action PrepareGameShot(Action<string>? report=null)
    {
        var foreground=HudGetForegroundWindow();
        HudGetWindowThreadProcessId(foreground,out uint owner);
        // An external foreground window always wins, including a refusal if
        // it is not eligible. Never redirect a running recorder or its preview.
        bool hub=owner==Environment.ProcessId;
        var selected=hub?(captureStudio is {Pinned:not 0}?previewGame:ForegroundGame()):null;
        var candidate=GameScreenshot.SelectAtPress(foreground,hub,selected,LosslessScalingTarget.Inspect);
        return ()=>SaveGameShot(candidate,report);
    }

    private async void SaveGameShot(LosslessScalingTarget? candidate,Action<string>? report)
    {
        if(savingGameShot)return;
        savingGameShot=true;
        void Notify(string text,bool saved=false)
        {
            report?.Invoke(text);
            if(captureStudio is {IsDisposed:false} panel)panel.ScreenshotNotice(text,saved);
        }
        try{
            var panel=captureStudio;
            if(candidate is not {} game || !game.IsPreviewCurrent || !IsGameRoute(game) ||
                AppConfig.Is(AppConfig.AntiCheatMode)){
                Logger.WriteLine("Game screenshot refused: no verified pinned game");
                Notify("Wait for a game routed to Game");
                return;
            }
            var pictures=Environment.GetFolderPath(Environment.SpecialFolder.MyPictures,Environment.SpecialFolderOption.DoNotVerify);
            if(!Path.IsPathFullyQualified(pictures)){Notify("Check your Pictures folder");return;}
            string folder=Path.Combine(pictures,"WinXotic","Screenshots");
            bool Valid()=>game.IsPreviewCurrent && !AppConfig.Is(AppConfig.AntiCheatMode) && IsGameRoute(game);
            bool live=false;
            using var frame=previewGame==game?panel?.CopyFrame(game.Window,out live):null;
            if(frame==null && !game.IsCurrent){
                Logger.WriteLine("Game screenshot refused: minimized without available frame");
                Notify("No frame yet · Restore the game");
                return;
            }
            Notify("Saving game screenshot…");
            if(frame!=null)await Task.Run(()=>GameScreenshot.SavePreview(frame,Valid,folder));
            else await Task.Run(()=>GameScreenshot.SaveAsync(game.Window,()=>game.IsCurrent && Valid(),folder));
            bool cached=frame!=null && !live;
            Logger.WriteLine("Game screenshot saved · last frame="+cached);
            Notify(cached?"Saved last frame · Pictures / WinXotic / Screenshots":"Saved to Pictures / WinXotic / Screenshots",true);
        }catch(Exception ex){
            Logger.WriteLine("Game screenshot unavailable: "+ex.GetType().Name);
            Notify(ex is IOException or UnauthorizedAccessException
                ?"Check Pictures access and free space":"Restore the game and retry capture");
        }finally{savingGameShot=false;}
    }

    private async void ToggleGameCapture()
    {
        if(recording!=null){recording.Stop();return;}
        var candidate=GameSource();
        if(candidate is not {} game || !game.IsCurrent ||
            (captureStudio is {Pinned:not 0} studio && studio.Pinned!=game.Window)){
            recordingMessage="Open the Hub over a game routed to Game";
            captureStudio?.ScreenshotNotice("Restore a game routed to Game to record",false);
            return;
        }
        int lost=0;
        bool Valid()
        {
            if(Volatile.Read(ref lost)!=0)return false;
            try{
                if(game.IsCurrent && !AppConfig.Is(AppConfig.AntiCheatMode) && IsGameRoute(game))
                    return Volatile.Read(ref lost)==0;
            }catch(Exception){}
            Interlocked.Exchange(ref lost,1);
            return false;
        }
        previewGame=game;
        var recorder=new WindowRecorder(game.Window,Valid,
            captureStudio?.IncludeAudio==true?game.Pid:0);
        recordingImage=game.Executable.ToUpperInvariant();
        recording=recorder;
        recordingMessage="Starting game capture";
        captureStudio?.Recording(()=>recorder.Started,()=>recorder.AudioEnabled);
        captureStudio?.Pin(game.Window);
        try{
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos),"Captures");
            var task=Task.Run(()=>recorder.RecordAsync(folder));
            HideAll();
            await task;
            recordingMessage=lost!=0?"Source changed · Saved in Videos / Captures":"Saved in Videos / Captures";
        }catch(Exception ex){
            Logger.WriteLine("Game recording unavailable: "+ex.GetType().Name);
            recordingMessage="Game recording unavailable";
        }finally{
            recording=null;
            recordingImage=null;
            if(captureStudio is {IsDisposed:false} panel){
                panel.Recording(null);
                panel.Pin(0);
                panel.Message(recordingMessage);
            }
        }
    }

    private CheckBox? cosmicFrameSync;
    private RButton? cosmicRis;
    private Label? cosmicBattery;
    private Label? cosmicBatteryRuntime;
    private readonly Battery.BatteryIntelligence cosmicBatteryEstimate = new();
    private GenesisFullscreenForm? fullscreenLibrary;
    private Action? returnToPerformance;
    private Action? refreshHomeGames;
    private RecentTrailerShelf? recentShelf;

    internal void RefreshCosmicFrameSync()
    {
        if (InvokeRequired)
        {
            BeginInvoke(RefreshCosmicFrameSync);
            return;
        }
        if (cosmicFrameSync != null) cosmicFrameSync.Checked = AppConfig.Is("cosmic_sync_refresh");
    }

    private void SyncCosmicDisplayRefresh()
    {
        if (IsDisposed || changingResolution || !AppConfig.IsAlly() || !AppConfig.Is("cosmic_sync_refresh")) return;
        allyControl.SyncFrameLimit(ScreenNative.GetRefreshRate(ScreenNative.FindLaptopScreen()));
    }
    private sealed record CosmicShortcut(string Path, int? Profile, string? Title = null)
    {
        public override string ToString() => string.IsNullOrWhiteSpace(Title) ? System.IO.Path.GetFileNameWithoutExtension(Path) : Title;
    }

    private void InitializeCosmicPages()
    {
        InitializeExoticRemote();
        AddCosmicAction(HudPage.Recompiled, HudGlyph.Controller, "Import existing recompilations", async () => await OpenSharedImporterAsync(true));
        AddCosmicAction(HudPage.Recompiled, HudGlyph.Home, "Browse the game library", () => OpenFullscreenLibrary());
        AddCosmicAction(HudPage.Home, HudGlyph.Home, "Full-screen Home", async () => await OpenConsoleHomeAsync());
        // The required sidebar library shortcut remains available on every page.
        AddCosmicAction(HudPage.Home, HudGlyph.Home, "Open Steam Library", () => OpenCosmicTarget("steam://open/games"));
        AddCosmicAction(HudPage.Home, HudGlyph.Controller, "Add ROM", async () => await OpenSharedImporterAsync(recompiledOnly: false, romOnly: true));
        AddCosmicAction(HudPage.Home, HudGlyph.Shortcuts, "Smart Library", async () => await OpenSharedImporterAsync(false));
        AddGameShelf(HudPage.Home);
        AddGameShelf(HudPage.Recompiled);
        AddShortcutGrid();

        RButton VoiceOption(string title,string key)
        {
            var toggle=ActivityToggle(title,key,true);
            toggle.Click+=(_,_)=>IntelligenceService.Shared.RestartConversation();
            toggle.VisibleChanged+=(_,_)=>{
                bool enabled=AppConfig.IsNotFalse(key);
                toggle.Activated=enabled;
                toggle.Text=title+(enabled?" · On":" · Off");
            };
            return toggle;
        }
        var voiceStatus=CosmicControl("Open Axiom",OpenIntelligence);
        var statusTimer=new System.Windows.Forms.Timer{Interval=500};
        void ShowStatus()
        {
            string text="Axiom · "+AxiomTrayStatus();
            if(voiceStatus.Text!=text)voiceStatus.Text=voiceStatus.AccessibleName=text;
        }
        statusTimer.Tick+=(_,_)=>ShowStatus();
        voiceStatus.VisibleChanged+=(_,_)=>{
            statusTimer.Enabled=voiceStatus.Visible;
            if(voiceStatus.Visible)ShowStatus();
        };
        voiceStatus.Disposed+=(_,_)=>statusTimer.Dispose();
        AddHudSection(CosmicStack(
            voiceStatus,
            VoiceOption("Hands-free conversation","intelligence_continuous_conversation"),
            VoiceOption("Listen for Hey Axiom","intelligence_wake_word"),
            VoiceOption("Listen in background","intelligence_background_host"),
            VoiceOption("Spoken replies","intelligence_spoken_responses")),
            HudPage.Settings,HudGlyph.Settings,"Axiom voice",fullWidth:true,area:SettingsArea.Sound);
        var follow=CreateHudLink("","Sync Personal and Windows volume");
        follow.Height=HudPixels(32);
        void RefreshFollow()
        {
            follow.Activated=MixerProfileStore.User.Read("wx_follow_master","1")=="1";
            follow.Text="Sync with Windows · "+(follow.Activated?"On":"Off");
        }
        RefreshFollow();
        follow.Click+=(_,_)=>{
            try{
                MixerProfileStore.User.Write("wx_follow_master",follow.Activated?"0":"1");
                RefreshFollow();
                CheckSystemPort();
            }catch(Exception){follow.Text="Volume preference unavailable · Retry";}
        };
        AddHudSection(CosmicStack(
            follow,
            CosmicControl("Personal Mix and devices",()=>navigateHudPage?.Invoke(HudPage.Mixer))),
            HudPage.Settings,HudGlyph.Mixer,"Audio mixer",fullWidth:true,area:SettingsArea.Sound);
        AddCosmicAction(HudPage.Settings, HudGlyph.Controller, "Game tools · X", OpenGameTools,area:SettingsArea.Play);
        AddCosmicAction(HudPage.Settings, HudGlyph.Controller, "Pause offline games in menu", ToggleMenuPause,area:SettingsArea.Play);
        captureStudio=new CaptureStudio(()=>(previewGame=GameSource())?.Window??0,
            ()=>PrepareGameShot()(),
            ToggleGameCapture,
            ()=>{HideAll();KeyboardHook.KeyKeyPress(Keys.LWin,Keys.G);},
            savedAudio:AppConfig.Is(GameSoundSetting),
            saveAudio:on=>{AppConfig.Set(GameSoundSetting,on?1:0);AppConfig.Flush();})
            {Dock=DockStyle.Fill,Visible=false,DetectGame=DetectCaptureGame,PrepareScreenshot=()=>PrepareGameShot()};
        bool PreviewAllowed(LosslessScalingTarget game)=>game.IsPreviewCurrent &&
            !AppConfig.Is(AppConfig.AntiCheatMode) && IsGameRoute(game);
        captureStudio.CanPreview=()=>previewGame is {} game && game.Window==captureStudio.Pinned && PreviewAllowed(game);
        captureStudio.OpenPreview=window=>{
            if(previewGame is not {} game || game.Window!=window || !PreviewAllowed(game))
                throw new InvalidOperationException("Game unavailable");
            var frames=new GamePreviewFrames(window,()=>PreviewAllowed(game));
            return (frames,frames.TakeFrame);
        };
        captureStudio.Disposed+=(_,_)=>recording?.Stop();
        hudViewport!.Controls.Add(captureStudio);
        AddCosmicAction(HudPage.Social, HudGlyph.Social, "Open Discord", () => OpenCosmicTarget("https://discord.com/app"));
        AddCosmicAction(HudPage.Social, HudGlyph.Controller, "Steam Friends", () => OpenCosmicTarget("steam://open/friends"));
        AddMoviePlayer();
        AddHudSection(CreateAudioMixer(true), HudPage.Mixer, HudGlyph.Mixer, "Audio Mixer", fullWidth: true);
        AddHudSection(CosmicStack(CosmicControl("Open Spotify",OpenSpotify)),HudPage.Media,HudGlyph.Media,"Spotify");

        var address = new TextBox { PlaceholderText = "https://example.com", AccessibleName = "Web address" };
        AddHudSection(CosmicStack(address, CosmicControl("Open in browser", () =>
        {
            string input = address.Text.Trim();
            if (!input.Contains("://", StringComparison.Ordinal))
                input = "https://" + input;
            if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || uri.Host.Length == 0 ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                ShowMessage("Enter a valid HTTP or HTTPS address.", "Browser");
                return;
            }
            OpenCosmicTarget(uri.AbsoluteUri);
        })), HudPage.Tools, HudGlyph.Browser, "Web address");

        var accent = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Cosmic accent" };
        accent.Items.AddRange(["Electric aqua", "Indigo", "Nebula purple", "Stellar pink", "Aurora green"]);
        accent.SelectedIndex = Math.Clamp(AppConfig.Get("cosmic_accent", 0), 0, accent.Items.Count - 1);
        accent.SelectedIndexChanged += (_, _) =>
        {
            AppConfig.Set("cosmic_accent", accent.SelectedIndex);
            ApplyHudTheme();
        };
        var opacity = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "HUD opacity" };
        opacity.Items.AddRange(["85%", "90%", "94%", "97%", "100%"]);
        int[] levels = [85, 90, 94, 97, 100];
        opacity.SelectedIndex = Math.Max(0, Array.IndexOf(levels, AppConfig.Get("cosmic_opacity", 94)));
        opacity.SelectedIndexChanged += (_, _) =>
        {
            int value = levels[opacity.SelectedIndex];
            AppConfig.Set("cosmic_opacity", value);
            ApplyCosmicHudLayers();
        };
        AddHudSection(CosmicStack(CreateHudLabel("Accent color", 9, HudMuted), accent,
            CreateHudLabel("HUD opacity", 9, HudMuted), opacity, CosmicControl("Cosmic Live & Appearance", OpenCosmicAppearance)),
            HudPage.Settings, HudGlyph.Sun, "Cosmic theme",area:SettingsArea.Look);
        AddHudSection(CosmicStack(
            ActivityToggle("Pause background downloads", "exotic_downloads_paused"),
            ActivityToggle("Gaming priority", "exotic_gaming_priority", defaultOn: true),
            ActivityToggle("Pause save synchronization", ExoticSaveSync.Paused),
            CosmicStack(GamingPriority.Optional.Select(item => ActivityToggle("Close " + item.Label + " on game start", "game_close_" + item.Name)).ToArray())),
            HudPage.Quick, HudGlyph.Tools, "Background Activity", HudFilter.System);
        AddHudSection(CosmicStack(
            ActivityToggle("Automatic Save Sync", ExoticSaveSync.Enabled),
            ActivityToggle("Sync before launch", ExoticSaveSync.Before, defaultOn: true),
            ActivityToggle("Sync after closing", ExoticSaveSync.After, defaultOn: true),
            CosmicControl("Manage game saves and devices", OpenSaveSyncManagement)),
            HudPage.SyncSave, HudGlyph.Streaming, "Save Sync");
        var lossless = new TextBox { PlaceholderText = "Example: Ctrl+Alt+F9", AccessibleName = "Lossless Scaling shortcut override",
            Text = AppConfig.GetString(LosslessScalingHotkey.OverrideSetting, "") };
        var losslessStatus = CreateHudLabel("", 9, HudMuted);
        losslessStatus.Height = HudPixels(34);
        void ShowLosslessShortcut() =>
            losslessStatus.Text = LosslessScalingHotkey.Describe(LosslessScalingHotkey.Current);
        void CommitLossless(LosslessScalingHotkey.Chord? chord)
        {
            if (!LosslessScalingHotkey.TrySaveOverride(chord))
            {
                losslessStatus.Text = "Not saved. The previous shortcut remains in effect.";
                return;
            }
            lossless.Text = chord?.Label ?? "";
            ShowLosslessShortcut();
        }
        var saveLossless = CosmicControl("Save shortcut override", () =>
        {
            if (!LosslessScalingHotkey.TryParse(lossless.Text.Trim(), out var chord))
            {
                losslessStatus.Text = "Enter a shortcut such as Ctrl+Alt+F9.";
                return;
            }
            CommitLossless(chord);
        });
        var detectLossless = CosmicControl("Follow Lossless Scaling", () => CommitLossless(null));
        AddHudSection(CosmicStack(losslessStatus, lossless, saveLossless, detectLossless),
            HudPage.Settings, HudGlyph.Scale, "Lossless Scaling shortcut",area:SettingsArea.Advanced);
        ShowLosslessShortcut();
        AddCosmicAction(HudPage.Settings, HudGlyph.Tools, "Health & Diagnostics", async () => await OpenDiagnosticsAsync(),area:SettingsArea.Advanced);
        AddCosmicAction(HudPage.Settings, HudGlyph.Tools, "Drivers & Firmware", () => ButtonUpdates_Click(this, EventArgs.Empty),area:SettingsArea.System);
        var updates = CosmicControl("WinXotic updates", () => updateControl.Update());
        updates.Dock = DockStyle.Top;
        panelVersion.Controls.Add(updates);
        AddCosmicSettings();

    }

    internal void ReturnToPerformance() => returnToPerformance?.Invoke();

    internal void OpenFullscreenLibrary(bool showStartup = false, string? selectedGame = null, bool launchSelectedGame = false)
    {
        if (IsDisposed || Disposing || !IsHandleCreated) return;
        AttachIntelligence();
        if (fullscreenLibrary is { IsDisposed: false } existing)
        {
            if (existing.Visible) existing.Activate();
            return;
        }
        if (ScreenNavigation.HasChildRoute(this)) return;
        GenesisFullscreenForm? form = null;
        long libraryStarted = Environment.TickCount64;
        try
        {
            form = new GenesisFullscreenForm(new GameLibrary(), Screen.FromControl(this).Bounds,
                profile => Program.modeControl.BorrowProfile(profile),
                () =>
                {
                    if (IsDisposed || Disposing) return;
                    Show();
                    ShowAll();
                }, showStartup, cosmicLive, backgroundMedia) { InitialGamePath = selectedGame, LaunchInitialGame = launchSelectedGame };
            fullscreenLibrary = form;
            ScreenNavigation.OpenFullscreen(this, form);
            Logger.WriteLine($"Transition Library open requested in {Environment.TickCount64 - libraryStarted} ms");
            form.FormClosed += (_, _) =>
            {
                if (ReferenceEquals(fullscreenLibrary, form)) fullscreenLibrary = null;
                if (!IsDisposed && IsHandleCreated) BeginInvoke(() =>
                {
                    if (IsDisposed || Disposing) return;
                    UpdateCosmicLiveActivity();
                    refreshHomeGames?.Invoke();
                });
            };
            UpdateCosmicLiveActivity();
        }
        catch (Exception ex)
        {
            Logger.Capture("Open fullscreen library failed", ex);
            WinXoticHealth.Report("Game Library", "Degraded", WinXoticHealth.Cause(ex));
            if (ReferenceEquals(fullscreenLibrary, form)) fullscreenLibrary = null;
            try { form?.Dispose(); } catch { }
            ShowMessage("The fullscreen library could not open. " + ex.Message, "Game Library");
        }
    }

    private readonly Dictionary<HudPage, (Control Surface, Func<int,int> Fit)> shelfLayouts = [];

    private void AddGameShelf(HudPage page)
    {
        bool recompiled = page == HudPage.Recompiled;
        const int columns = RouteLayout.HomeColumns;
        int batchSize = 9;
        int start = 0;
        var covers = new TableLayoutPanel
        {
            Height = 0, Dock = DockStyle.Top,
            ColumnCount = columns, GrowStyle = TableLayoutPanelGrowStyle.AddRows
        };
        for (int index = 0; index < columns; index++)
            covers.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / columns));

        var empty = CreateHudLabel(recompiled ? "Looking for installed recompilations…" : "Games appear here after you play them.", 10, HudMuted);
        empty.Height = HudPixels(30);
        var pager = new Panel { Height = HudPixels(30), Visible = false };
        var previous = CreateHudLink("Previous", "Previous games");
        var nextPage = CreateHudLink("Next", "Next games");
        previous.Dock = DockStyle.Left;
        nextPage.Dock = DockStyle.Right;
        previous.Width = nextPage.Width = HudPixels(100);
        var number = CreateHudLabel("", 9, HudMuted);
        number.Dock = DockStyle.Fill;
        number.TextAlign = ContentAlignment.MiddleCenter;
        pager.Controls.AddRange([number, previous, nextPage]);
        var section = CosmicStack(covers, empty, pager);
        var viewport = hudViewport!;
        (LibraryGame Game, DateTimeOffset Played, bool InLibrary)[] recent = [];
        var checkedCovers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var clips = new Dictionary<string, (string Path, string? Full)>(StringComparer.OrdinalIgnoreCase);
        var previews = recompiled ? null : new RecentTrailerShelf(viewport, () =>
            section.Visible && hudPage == page && !ScreenNavigation.HasChildRoute(this)
            && WindowState != FormWindowState.Minimized && AppConfig.IsNotFalse("genesis_shelf_loops"));
        if (previews != null) recentShelf = previews;
        var coverTiles = new Dictionary<string, PictureBox>(StringComparer.OrdinalIgnoreCase);
        var artworkLookup = new SemaphoreSlim(1);
        CancellationTokenSource? artwork = null;

        int shelfHeight = 0;

        bool changingRows = false;
        void ScrollRow(int direction, int? target = null)
        {
            if (recompiled || changingRows || artwork == null || !section.Visible || section.IsDisposed) return;
            int current = target ?? Array.FindIndex(covers.Controls.Cast<Control>().ToArray(), c => c.ContainsFocus);
            int next = RouteLayout.ScrollHome(start, recent.Length, direction);
            int focusIndex = next == start && direction > 0 ? current % columns : current;
            if (next == start && current == focusIndex) return;
            changingRows = true;
            try
            {
                if (start != next)
                {
                    start = next;
                    LoadPage(true);
                }
                if (focusIndex >= 0 && covers.Controls.Count > 0)
                {
                    var destination = covers.Controls[Math.Min(focusIndex, covers.Controls.Count - 1)];
                    destination.Controls.OfType<Button>().FirstOrDefault()?.Focus();
                    UpdateRecentAudioFocus();
                }
            }
            finally { changingRows = false; }
        }
        void Wheel(object? sender, MouseEventArgs args)
        {
            if (recompiled || args.Delta == 0) return;
            if (args is HandledMouseEventArgs handled) handled.Handled = true;
            ScrollRow(-Math.Sign(args.Delta));
        }
        if (!recompiled) {
            covers.MouseWheel += Wheel;
            previews!.ScrollRows = direction => ScrollRow(direction);
        }
        previous.Click += (_, _) => ShowPage(start - batchSize);
        nextPage.Click += (_, _) => ShowPage(start + batchSize);

        void ShowPage(int offset)
        {
            if (artwork == null || offset < 0 || offset >= recent.Length) return;
            start = offset;
            LoadPage();
        }

        void LoadPage(bool scrolling = false)
        {
            if (artwork == null) return;
            var token = artwork.Token;
            if (start >= recent.Length) start = 0;
            pager.Visible = recompiled && recent.Length > batchSize;
            previous.Enabled = start > 0;
            nextPage.Enabled = start + batchSize < recent.Length;
            number.Text = $"{start / batchSize + 1} / {(recent.Length + batchSize - 1) / batchSize}";
            covers.SuspendLayout();
            try
            {
                // Move one row at a time, retaining overlapping video hosts.
                var positions = recompiled
                    ? Enumerable.Range(start, Math.Min(batchSize, recent.Length - start)).ToArray()
                    : RouteLayout.HomeWindow(start, recent.Length, batchSize);
                var window = positions.Select(i => recent[i]).ToArray();
                var retained = new Dictionary<int,Control>();
                foreach (Control old in covers.Controls.Cast<Control>().ToArray())
                {
                    if (scrolling && old.Tag is int position && positions.Contains(position))
                        retained.Add(position,old);
                    else old.Dispose();
                }
                covers.RowStyles.Clear();
                covers.RowCount = 0;
                coverTiles.Clear();
                for (int index = 0; index < window.Length; index++)
                {
                    var item = window[index];
                    var game = item.Game;
                    if (index % columns == 0)
                        covers.RowStyles.Add(new RowStyle(SizeType.Absolute, HudPixels(156)));
                    if (retained.TryGetValue(positions[index],out var existing))
                    {
                        covers.Controls.SetChildIndex(existing,index);
                        coverTiles[game.Path] = existing.Controls.OfType<PictureBox>().First();
                        continue;
                    }
                    var tile = new Panel
                    {
                        Tag = positions[index], Dock = DockStyle.Fill, Height = HudPixels(150), Margin = new Padding(HudPixels(recompiled ? 3 : 2)),
                        Padding = new Padding(HudPixels(recompiled ? 4 : 1)), BackColor = HudBackground
                    };
                    var image = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
                        AccessibleName = game.Name + " cover", Cursor = Cursors.Hand };
                    void OpenGame()
                    {
                        if (IsDisposed || Disposing) return;
                        _ = LaunchLibraryGameFromSideHubAsync(game);
                    }
                    image.Paint += (_, args) =>
                    {
                        if (image.Image == null)
                            TextRenderer.DrawText(args.Graphics, game.Name, CosmicTypography.Command, image.ClientRectangle,
                                HudMuted, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    };
                    int? pressY = null;
                    image.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) pressY = Cursor.Position.Y; };
                    image.MouseUp += (_, e) => {
                        if (e.Button != MouseButtons.Left || pressY is not int first) return;
                        pressY = null;
                        int distance = first - Cursor.Position.Y;
                        if (!recompiled && Math.Abs(distance) >= HudPixels(22)) ScrollRow(Math.Sign(distance));
                        else if (image.ClientRectangle.Contains(e.Location)) OpenGame();
                    };
                    var button = CosmicControl(game.Name, OpenGame);
                    button.Dock = DockStyle.Bottom;
                    button.AutoEllipsis = true;

                    tile.Controls.Add(image);
                    tile.Controls.Add(button);
                    image.Disposed += (_, _) => image.Image?.Dispose();
                    covers.Controls.Add(tile);
                    covers.Controls.SetChildIndex(tile,index);
                    Action? editCover = null;
                    if (item.InLibrary)
                    {
                        void ManageCover(object? sender, MouseEventArgs args)
                        {
                            if (args.Button != MouseButtons.Right) return;
                            using var editor = new CosmicArtworkDialog(game.Path, game.Name);
                            if (ScreenNavigation.Show(this, editor) == DialogResult.OK && editor.GameTitle.Length > 0)
                                new GameLibrary().UpdateTitle(game.Path, editor.GameTitle);
                            refreshHomeGames?.Invoke();
                        }
                        editCover = () => ManageCover(image, new MouseEventArgs(MouseButtons.Right, 1, 0, 0, 0));
                        image.MouseUp += ManageCover;
                        button.MouseUp += ManageCover;
                    }
                    if (previews != null && clips.TryGetValue(game.Path, out var clip))
                    {
                        previews.Add(image, clip.Path, OpenGame, editCover, clip.Full);
                        button.Leave += (_, _) => previews.Leave(image);
                    }
                    coverTiles[game.Path] = image;
                    _ = LoadRecentCoverAsync(game, image, checkedCovers, artworkLookup, token, fetch: !recompiled);
                }
            }
            finally
            {
                // Keep the grid within the sidebar even when the last row is incomplete.
                int rows = covers.RowStyles.Count;
                if (!recompiled && shelfHeight > 0 && rows > 0)
                {
                    for (int i=0; i<rows; i++) covers.RowStyles[i].Height = shelfHeight / rows + (i < shelfHeight % rows ? 1 : 0);
                    covers.Height = shelfHeight;
                }
                else covers.Height = rows * HudPixels(156);
                covers.ResumeLayout();
            }
            QueueHudLayout();
        }

        void CancelArtwork()
        {
            var old = Interlocked.Exchange(ref artwork, null);
            if (old == null) return;
            try { old.Cancel(); }
            finally { old.Dispose(); }
        }

        async void RefreshShelf()
        {
            if (section.IsDisposed || section.Disposing || !section.Visible || hudPage != page) return;
            CancelArtwork();
            artwork = new CancellationTokenSource();
            var token = artwork.Token;
            var library = new GameLibrary();
            var resolved = new Dictionary<string, (string Path, string? Full)>(StringComparer.OrdinalIgnoreCase);
            var artworkSources = new Dictionary<string, ImportedGame>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, (LibraryGame Game, DateTimeOffset Played, bool InLibrary)> played;
            try
            {
                // Library state, Steam play history, and recompiled discovery can be slow:
                // build the snapshot off the UI thread so page switches stay responsive.
                played = await Task.Run(() =>
                {
                    var games = library.Games().ToArray();
                    var known = games.DistinctBy(game => game.ImportIdentity, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(game => game.ImportIdentity, StringComparer.OrdinalIgnoreCase);
                    var states = library.States();
                    var map = new Dictionary<string, (LibraryGame Game, DateTimeOffset Played, bool InLibrary)>(StringComparer.OrdinalIgnoreCase);
                    foreach (var game in games)
                    {
                        if (states.TryGetValue(game.Path, out var state) && state.LastPlayed.HasValue)
                            map[game.ImportIdentity] = (game, state.LastPlayed.Value, true);
                    }
                    if (recompiled)
                    {
                        var candidates = RecompiledGameDiscovery.ScanDefault(token).ToArray();
                        token.ThrowIfCancellationRequested();
                        foreach (var item in candidates) artworkSources.TryAdd(item.Game.Path, item);
                        var recognized = artworkSources.Keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
                        var imported = library.Import(candidates.Select(item => item.Game));
                        foreach (var game in imported)
                            library.Save(game.Path, library.Get(game.Path) with { Platform = "Recompiled" });
                        map.Clear();
                        var updatedStates = library.States();
                        foreach (var game in library.Games())
                        {
                            var state = updatedStates.GetValueOrDefault(game.Path) ?? new LibraryGameState();
                            if (File.Exists(game.Path) && (recognized.Contains(game.Path) ||
                                state.Platform.Equals("Recompiled", StringComparison.OrdinalIgnoreCase)))
                                map[game.ImportIdentity] = (game, state.LastPlayed ?? DateTimeOffset.MinValue, true);
                        }
                    }
                    else
                    {
                        var steam = LibraryImport.ScanSteam(token).Where(item => item.LastPlayed.HasValue).ToArray();
                        token.ThrowIfCancellationRequested();
                        foreach (var item in steam)
                        {
                            string key = item.Game.ImportIdentity;
                            var stamp = item.LastPlayed!.Value;
                            if (map.TryGetValue(key, out var existing) && existing.Played >= stamp) continue;
                            bool inLibrary = known.TryGetValue(key, out var game);
                            map[key] = (game ?? item.Game, stamp, inLibrary);
                        }
                    }
                    if (previews != null)
                        foreach (var row in map.Values)
                        {
                            token.ThrowIfCancellationRequested();
                            if (states.TryGetValue(row.Game.Path, out var stored) &&
                                OfflineTrailer.Resolve(stored.Metadata, 1).Path is { } path)
                            {
                                var full = stored.Metadata?.LocalVideo;
                                resolved[row.Game.Path] = (path, full != path && OfflineTrailer.Available(full) ? full : null);
                            }
                        }
                    return map;
                }, token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                Logger.Capture("Game shelf discovery failed", ex);
                WinXoticHealth.Report("Game shelf", "Degraded", WinXoticHealth.Cause(ex));
                return;
            }
            if (token.IsCancellationRequested || section.IsDisposed) return;
            if (!section.IsHandleCreated) return;
            try
            {
                await section.InvokeAsync(() =>
                {
                    if (token.IsCancellationRequested || section.IsDisposed) return;
                    var snapshot = played.Values.OrderByDescending(item => item.Played)
                        .ThenBy(item => item.Game.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
                    // Snapshot reads recreate the action arrays. Compare their contents so
                    // returning from a child route does not tear down unchanged live hosts.
                    if (!recompiled && snapshot.Length == recent.Length && covers.Controls.Count > 0 &&
                        resolved.Count == clips.Count && resolved.All(kv => clips.TryGetValue(kv.Key, out var old) && old == kv.Value) &&
                        snapshot.Zip(recent).All(pair => pair.First.InLibrary == pair.Second.InLibrary &&
                            pair.First.Game with { Actions = pair.Second.Game.Actions } == pair.Second.Game &&
                            (pair.First.Game.Actions ?? []).SequenceEqual(pair.Second.Game.Actions ?? [])))
                    {
                        recent = snapshot;
                        foreach (var row in RouteLayout.HomeWindow(start, recent.Length, batchSize).Select(i => recent[i]))
                            if (coverTiles.TryGetValue(row.Game.Path, out var image) && image.Image == null)
                                _ = LoadRecentCoverAsync(row.Game, image, checkedCovers, artworkLookup, token);
                        previews?.Queue();
                        return;
                    }
                    recent = snapshot;
                    section.SuspendLayout();
                    covers.SuspendLayout();
                    try
                    {


                        clips = resolved;

                        covers.Visible = recent.Length > 0;
                        if (recompiled) empty.Text = "No installed recompilations found. Import an existing folder above.";
                        empty.Visible = recent.Length == 0;
                        LoadPage();
                    }
                    finally
                    {
                        covers.ResumeLayout();
                        section.ResumeLayout();
                    }
                    QueueHudLayout();
                }, token);
                if (recompiled && !token.IsCancellationRequested)
                {
                    QueueRecompMedia(recent.Select(row => row.Game), library);
                    refreshRecompArtwork = path =>
                    {
                        if (token.IsCancellationRequested || !coverTiles.TryGetValue(path, out var target) || target.IsDisposed) return;
                        var item = recent.FirstOrDefault(row => row.Game.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
                        if (item.Game != null) _ = LoadRecentCoverAsync(item.Game, target, checkedCovers, artworkLookup, token, fetch: false);
                    };
                    var artworkUpdates = new Progress<string>(refreshRecompArtwork);
                    await RecompArtwork.PopulateAsync(recent.Select(item => item.Game).ToArray(), artworkSources, artworkUpdates, token);
                }

            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (InvalidOperationException) when (section.IsDisposed || !section.IsHandleCreated) { }
            catch (Exception ex) { Logger.Capture("Shelf refresh", ex); }
        }
        refreshHomeGames += RefreshShelf;
        section.VisibleChanged += (_, _) =>
        {
            if (section.Visible)
            {
                // Paint the retained tiles first. Avoid catalog locks during the visibility cascade.
                if (section.IsHandleCreated) section.BeginInvoke((Action)RefreshShelf);
                else RefreshShelf();
            }
            else
            {
                CancelArtwork();
                if (recompiled) refreshRecompArtwork = null;
                previews?.LeavePage();
            }
        };
        var previousShelfFocus = moveRecentGameFocus;
        moveRecentGameFocus = (focused, direction) =>
        {
            if (hudPage != page || focused is not Button || focused.Parent is not { } tile || tile.Parent != covers)
                return previousShelfFocus?.Invoke(focused, direction) == true;

            int index = covers.Controls.GetChildIndex(tile);
            int next = index + columns * direction;
            if (!recompiled && (next < 0 || index / columns == (covers.Controls.Count - 1) / columns && direction > 0))
            {
                if (direction < 0 && start == 0) return false;
                ScrollRow(direction, index);
                return true;
            }
            if (direction > 0 && index / columns == (covers.Controls.Count - 1) / columns)
            {
                if (start + batchSize >= recent.Length) return false;
                ShowPage(start + batchSize);
                next = index % columns;
            }
            else if (next < 0)
            {
                if (start == 0) return false;
                ShowPage(start - batchSize);
                next += batchSize;
            }
            if (covers.IsDisposed || covers.Controls.Count == 0 || next < 0) return false;
            var destination = covers.Controls[Math.Min(next, covers.Controls.Count - 1)];
            destination.Controls.OfType<Button>().FirstOrDefault()?.Focus();
            return true;
        };
        section.Disposed += (_, _) => { refreshHomeGames -= RefreshShelf; CancelArtwork(); previews?.Dispose(); };
        AddHudSection(section, page, HudGlyph.Controller, recompiled ? "Installed recompilations" : "Recently played", fullWidth: true);
        var surface = section.Parent!;
        shelfLayouts[page] = (surface, available =>
        {
            int rows = covers.RowStyles.Count;
            if (rows == 0) return 0;
            int chrome = surface.Padding.Vertical + (pager.Visible ? pager.Height : 0);
            if (!recompiled)
            {
                var grid = RouteLayout.HomeGrid(available, chrome, ClientSize.Width, DeviceDpi);
                int height = grid.Height;
                if (batchSize != grid.Capacity)
                {
                    batchSize = grid.Capacity;
                    LoadPage(true);
                    rows = covers.RowStyles.Count;
                }
                if (height != shelfHeight || covers.Height != height || covers.RowStyles.Cast<RowStyle>().Sum(r=>r.Height) != height)
                {
                    shelfHeight = height;
                    covers.SuspendLayout();
                    for (int i=0; i<rows; i++) covers.RowStyles[i].Height = height / rows + (i < height % rows ? 1 : 0);
                    covers.Height = height;
                    covers.ResumeLayout(true);
                    previews?.Queue();
                }
                return chrome + height;
            }
            int rowHeight = RouteLayout.ShelfRow(available, chrome, rows, HudPixels(65), HudPixels(156));
            if (covers.Height != rowHeight * rows)
            {
                covers.SuspendLayout();
                foreach (RowStyle style in covers.RowStyles) style.Height = rowHeight;
                covers.Height = rows * rowHeight;
                covers.ResumeLayout(true);
                previews?.Queue();
            }
            return chrome + rows * rowHeight;
        });
    }

    private static async Task LoadRecentCoverAsync(LibraryGame game, PictureBox target, HashSet<string> checkedCovers,
        SemaphoreSlim artworkLookup, CancellationToken token, bool fetch = true)
    {
        try
        {
            var image = await CosmicArtwork.ReadThumbnailAsync(game.Path, CosmicArtwork.Kind.Cover, 240, token);
            if (image == null && game.SteamIdentity is int id)
                image = await Task.Run(() =>
                {
                    token.ThrowIfCancellationRequested();
                    var steam = LibraryImport.FindSteamRoot();
                    if (steam == null) return null;
                    var cache = Path.Combine(steam, "appcache", "librarycache");
                    var local = Path.Combine(cache, id.ToString(), "library_600x900.jpg");
                    if (!File.Exists(local)) local = Path.Combine(cache, id + "_library_600x900.jpg");
                    if (!File.Exists(local)) return null;
                    using var source = Image.FromFile(local);
                    return new Bitmap(source, 160, Math.Max(1, source.Height * 160 / source.Width));
                }, token);
            if (fetch && image == null && AppConfig.IsNotFalse("cosmic_metadata_auto"))
            {
                await artworkLookup.WaitAsync(token);
                try
                {
                    if (!checkedCovers.Contains(game.Path))
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(TimeSpan.FromSeconds(12));
                        try
                        {
                            await CosmicLibraryForm.FillArtworkAsync(game, timeout.Token, CosmicArtwork.Kind.Cover);
                            checkedCovers.Add(game.Path);
                        }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested) { checkedCovers.Add(game.Path); }
                    }
                    image = await CosmicArtwork.ReadThumbnailAsync(game.Path, CosmicArtwork.Kind.Cover, 240, token);
                }
                finally { artworkLookup.Release(); }
            }
            if (image == null) return;
            try
            {
                if (target.IsDisposed || token.IsCancellationRequested || !target.IsHandleCreated) return;
                await target.InvokeAsync(() =>
                {
                    if (target.IsDisposed || token.IsCancellationRequested) return;
                    var previous = target.Image;
                    target.Image = image;
                    previous?.Dispose();
                    image = null;
                }, token);
            }
            finally { image?.Dispose(); }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or HttpRequestException or JsonException)
        {
            Logger.WriteLine("Home cover unavailable: " + ex.Message);
        }
    }
    private void OpenSaveSyncManagement()
    {
        using var page = new RForm { Text = "Sync Save", ClientSize = new Size(480, 420) };
        using var lifetime = new CancellationTokenSource();
        var games = new ListBox { Dock = DockStyle.Fill, AccessibleName = "Games available for save sync", DisplayMember = nameof(LibraryGame.Name) };
        var health = CreateHudLabel("Check the existing Syncthing connection on demand.", 9, HudMuted);
        health.Dock = DockStyle.Bottom;
        health.Height = HudPixels(45);
        var configure = CosmicControl("Configure selected game", () =>
        {
            if (games.SelectedItem is not LibraryGame game) return;
            using var details = new SaveSyncPage(game.Path, game.Name);
            ScreenNavigation.Show(page, details);
        });
        configure.Dock = DockStyle.Bottom;
        bool checking = false;
        var check = CosmicControl("Check Syncthing devices", async () =>
        {
            if (checking) return;
            checking = true;
            var token = lifetime.Token;
            try
            {
                var (online, configured) = await ExoticSaveSync.DeviceStatusAsync(token);
                if (!page.IsDisposed) health.Text = $"{online} connected of {configured} reported device(s).";
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) when (ex is IOException or HttpRequestException or System.Text.Json.JsonException or System.Xml.XmlException or UnauthorizedAccessException or OperationCanceledException)
            {
                if (!page.IsDisposed) health.Text = "Syncthing status unavailable. Check the existing local service.";
            }
            finally { checking = false; }
        });
        check.Dock = DockStyle.Bottom;
        games.Items.AddRange(new GameLibrary().Games().OrderBy(game => game.Name, StringComparer.CurrentCultureIgnoreCase).Cast<object>().ToArray());
        if (games.Items.Count > 0) games.SelectedIndex = 0;
        else configure.Enabled = false;
        page.Controls.Add(games);
        page.Controls.Add(health);
        page.Controls.Add(configure);
        page.Controls.Add(check);
        try { ScreenNavigation.Show(this, page); }
        finally { lifetime.Cancel(); }
    }
    private async Task OpenSharedImporterAsync(bool recompiledOnly, bool romOnly = false)
    {
        using var dialog = new LibraryImportForm(recompiledOnly, romOnly);
        var result = await ScreenNavigation.ShowAsync(this, dialog);
        if (IsDisposed || Disposing) return;
        if (dialog.CommittedRoms.Count > 0)
        {
            LibraryMediaQueue.EnqueueHudGames(dialog.CommittedRoms.Select(game => game.Path));
            refreshHomeGames?.Invoke();
        }
        if (result != DialogResult.OK) return;
        var requested = dialog.Selected;
        var library = new GameLibrary();
        var existing = library.Games().ToArray();
        var unique = await Task.Run(() => RomDuplicates.SkipCopies(requested, existing, CancellationToken.None));
        if (IsDisposed || Disposing) return;
        var selected = unique.GroupBy(item => item.Game.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
        var imported = library.Import(selected.Values.Select(row => row.Game));
        foreach (var game in imported)
        {
            var item = selected[game.Path];
            library.Save(game.Path, library.Get(game.Path) with
                { Platform = item.Platform, Metadata = item.Metadata, LastPlayed = item.LastPlayed });
            try
            {
                if (item.Artwork != null)
                    foreach (var (kind, file) in item.Artwork)
                        await CosmicArtwork.SaveAsync(game.Path, kind, file, CancellationToken.None, replace: false);
                if (item.TrailerFile is { } trailerFile && !OfflineTrailer.Available(library.Get(game.Path).Metadata?.LocalVideo))
                {
                    var before = library.Get(game.Path).Metadata;
                    string target = await Task.Run(() => TrailerDownload.ImportLocalAsync(game.Path, trailerFile, CancellationToken.None));
                    library.AssignTrailer(game.Path, before, target, false);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or HttpRequestException or InvalidOperationException or InvalidDataException)
            {
                Logger.WriteLine("Imported media unavailable: " + ex.GetType().Name);
            }
            if (item.Platform.Equals("Recompiled", StringComparison.OrdinalIgnoreCase))
                await RecompArtwork.PopulateLocalAsync(game, item.Artwork, CancellationToken.None);
            LibraryMediaQueue.EnqueueHudGame(game.Path);
        }
        refreshHomeGames?.Invoke();
        if (!IsDisposed && !Disposing) ShowMessage($"Imported {imported.Count} game(s). Existing game entries were kept.", dialog.Text);
    }
    private void InitializePerformanceGroups()
    {
        cosmicBattery = CreateHudLabel("", 11, HudText);
        cosmicBattery.Font.Dispose();
        cosmicBattery.Font = CosmicTypography.Instrument;
        cosmicBattery.Height = HudPixels(27);
        cosmicBatteryRuntime = CreateHudLabel("", 9, HudMuted);
        cosmicBatteryRuntime.Height = HudPixels(117);
        var runtimeTarget = new ControllerComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Target battery playtime" };
        string[] targets = ["Target playtime off", "Target 1 hour", "Target 2 hours", "Target 3 hours", "Target 4 hours", "Target 5 hours", "Target 6 hours"];
        runtimeTarget.Items.AddRange(targets);
        runtimeTarget.SelectedIndex = Math.Clamp(AppConfig.Get("cosmic_battery_target_hours", 0), 0, targets.Length - 1);
        runtimeTarget.SelectionChangeCommitted += (_, _) =>
        {
            AppConfig.Set("cosmic_battery_target_hours", runtimeTarget.SelectedIndex);
            RefreshCosmicBattery();
        };
        panelBattery.Padding = Padding.Empty;
        var reserve = new ControllerComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Battery reserve" };
        reserve.Items.AddRange(new object[] { "Reserve 0%", "Reserve 5%", "Reserve 10%", "Reserve 15%", "Reserve 20%" });
        reserve.SelectedIndex = Math.Clamp(AppConfig.Get("runtime_reserve",10)/5, 0,4);
        reserve.SelectionChangeCommitted += (_,_) => { AppConfig.Set("runtime_reserve",reserve.SelectedIndex*5); RefreshCosmicBattery(); };
        var batteryDetails = CosmicStack(cosmicBatteryRuntime, runtimeTarget, reserve,
            ActivityToggle("Pulse · use playtime target", "pulse_runtime_enabled"),panelBattery);
        var batteryToggle = CosmicExpansion("Battery details", batteryDetails);
        bool batteryHealthLoaded = false;
        batteryToggle.Click += async (_, _) =>
        {
            if (!batteryDetails.Visible || batteryHealthLoaded) return;
            batteryHealthLoaded = true;
            await Task.Run(HardwareControl.RefreshBatteryHealth);
            if (!IsDisposed) RefreshCosmicBattery();
        };
        AddHudSection(CosmicStack(cosmicBattery, batteryToggle, batteryDetails), HudPage.Quick,
            HudGlyph.Battery, "Battery", HudFilter.Battery);
        RefreshCosmicBattery();

        if (AppConfig.IsAlly())
        {
            buttonBacklight.Text = "Controller Lighting";
            buttonController.AccessibleName = "Open controller mapping";
            var mouse = CosmicControl("Desktop mouse mode", () => allyControl.UseDesktopMouseMode());
            foreach (var button in new[] { buttonController, buttonControllerMode, buttonBacklight })
            {
                button.Height = HudPixels(30);
                button.Image = null;
            }
            var inputs = CosmicStack(buttonControllerMode, mouse, buttonBacklight, buttonController);
            var expansion = CosmicExpansion("Controller settings", inputs);
            AddHudSection(CosmicStack(expansion, inputs), HudPage.Quick, HudGlyph.Controller,
                "Controller", HudFilter.Controller);
            tableLayoutAlly.Visible = false;
        }

    }

    private RButton CosmicExpansion(string title, Control content)
    {
        bool expanded = false;
        content.Visible = false;
        var toggle = CreateHudLink(title + " ▾", title);
        toggle.Height = HudPixels(29);
        toggle.AccessibleDescription = "Collapsed";
        toggle.Click += (_, _) =>
        {
            expanded = !expanded;
            content.Visible = expanded;
            toggle.Text = title + (expanded ? " ▴" : " ▾");
            toggle.AccessibleDescription = expanded ? "Expanded" : "Collapsed";
            QueueHudLayout();
        };
        return toggle;
    }

    private void RefreshCosmicBattery()
    {
        if (cosmicBattery == null) return;
        var status = HardwareControl.ReadBatteryDisplay();
        if (status.Absent)
        {
            cosmicBatteryEstimate.Reset();
            cosmicBattery.Text = "No battery detected";
            cosmicBatteryRuntime!.Text = "";
            UpdateHudTelemetry("Battery --", "Power --", false);
            return;
        }
        string level = status.Percent is int percent ? $"{percent}%" : "Unknown";
        string source = status.Line switch
        {
            PowerLineStatus.Online => status.Charging ? "Charging" : "Plugged in",
            PowerLineStatus.Offline => "Discharging",
            _ => "Power source unknown"
        };
        cosmicBattery.Text = $"{level} · {source}";
        var rate = status.Rate;
        var remaining = Battery.BatteryIntelligence.EnergyWh(status.Remaining);
        var full = Battery.BatteryIntelligence.EnergyWh(status.Full);
        bool onBattery = status.Line == PowerLineStatus.Offline;
        double? watts = onBattery && rate is < 0 and >= -250 ? (double)-rate.Value : null;
        double? smoothed = cosmicBatteryEstimate.Observe(watts, Environment.TickCount64);
        double? minutes = Battery.BatteryIntelligence.RuntimeMinutes(remaining, smoothed);
        var usable = Battery.BatteryIntelligence.Usable(remaining, full, AppConfig.Get("runtime_reserve",10));
        double? budget = Battery.BatteryIntelligence.PowerBudget(usable, AppConfig.Get("cosmic_battery_target_hours", 0));
        bool charging = status.Charging;
        string compactBattery;
        if (minutes.HasValue)
        {
            int roundedMinutes = Math.Max(0, (int)Math.Round(minutes.Value));
            compactBattery = $"Battery {level} · {roundedMinutes / 60} h {roundedMinutes % 60:D2} m";
        }
        else if (onBattery && status.Seconds is int seconds)
            compactBattery = $"Battery {level} · {Math.Max(1, seconds / 60)} min";
        else if (charging) compactBattery = $"Battery {level} · Charging";
        else if (status.Line == PowerLineStatus.Online) compactBattery = $"Battery {level} · Plugged in";
        else compactBattery = $"Battery {level}";
        string compactPower;
        if (watts.HasValue) compactPower = $"Device {watts.Value:F1} W";
        else if (status.Line == PowerLineStatus.Online && rate is > 0 and <= 250)
            compactPower = $"Power charging {rate.Value:F1} W";
        else if (status.Line == PowerLineStatus.Online) compactPower = "Power plugged in";
        else compactPower = "Power --";
        UpdateHudTelemetry(compactBattery, compactPower, charging);
        if (onBattery && Program.allyControl is { ActiveBudget: > 0 } managed)
        {
            var profile = managed.IsAutoTdpActive ? "Pulse" : Modes.GetCurrentName();
            string detail = !watts.HasValue ? "Draw unavailable" : watts > managed.ActiveBudget + .5
                ? "Above target · Gameplay priority" : "On target";
            labelPerf.Text = $"{profile} · Device target {managed.ActiveBudget} W · {detail}";
            panelPerformance.AccessibleName = labelPerf.Text;
        }
        else if (Program.allyControl?.IsAutoTdpActive == true) labelPerf.Text = "Pulse · " + Program.allyControl.PulseStatus;
        var lines = new List<string>(9);
        var design = Battery.BatteryIntelligence.EnergyWh(HardwareControl.designCapacity);
        var health = Battery.BatteryIntelligence.HealthPercent(full, design);
        int configuredTdp = AppConfig.IsAlly() ? AppConfig.GetMode("limit_total") : -1;
        if (watts.HasValue) lines.Add($"System draw {watts:F1} W (battery)");
        if (HardwareControl.cpuPower is > 0 || HardwareControl.gpuPower is > 0)
            lines.Add($"APU draw {((HardwareControl.cpuPower ?? 0) + (HardwareControl.gpuPower ?? 0)):F1} W (CPU + GPU, not system total)");
        if (!watts.HasValue && status.Line == PowerLineStatus.Online && rate is > 0 and <= 250)
        {
            lines.Add($"Battery charging {rate:F1} W");
            int limit = Battery.BatteryControl.chargeFull ? 100 : AppConfig.Get("charge_limit", 100);
            if (Battery.BatteryIntelligence.ChargingMinutes(remaining, full, (double)rate.Value, limit) is double minutesToLimit)
                lines.Add($"About {Math.Ceiling(minutesToLimit):F0} min to {limit}% at current rate");
        }
        if (remaining.HasValue && full.HasValue) lines.Add($"Battery energy {remaining:F1} / {full:F1} Wh");
        if (minutes.HasValue)
        {
            int rounded = (int)Math.Round(minutes.Value);
            lines.Add($"Estimated {rounded / 60} h {rounded % 60:D2} min at recent draw");
        }
        else if (onBattery && status.Seconds is int seconds)
            lines.Add($"Windows estimate {seconds / 60} min");
        if (design.HasValue && health.HasValue)
            lines.Add($"Design {design:F1} Wh · health {health:F0}%");
        if (Program.allyControl is { ActiveBudget: > 0 } control)
            lines.Add($"Device target {control.ActiveBudget} W · gameplay takes priority");
        else if (configuredTdp > 0) lines.Add($"Configured profile TDP {configuredTdp} W");
        if (budget.HasValue && onBattery)
        {
            lines.Add($"After reserve · {budget:F1} W total");
            if (Ally.SessionReport.Overhead is double overhead) lines.Add($"Other hardware ~{overhead:F1} W");
            if (Battery.BatteryIntelligence.RuntimeMinutes(usable,smoothed) is double available)
                lines.Add($"{available:F0} min to reserve at recent draw");
            if (smoothed.HasValue)
                lines.Add(smoothed <= budget ? "On pace at recent draw" : "Recent draw exceeds target budget");
        }
        cosmicBatteryRuntime!.Text = lines.Count > 0 ? string.Join(Environment.NewLine, lines) : "Battery measurements unavailable";
    }

    private void UpdateHudTelemetry(string batteryText, string powerText, bool charging)
    {
        if (hudTelemetryBattery != null && !hudTelemetryBattery.IsDisposed)
        {
            hudTelemetryBattery.Text = batteryText;
            hudTelemetryBattery.ForeColor = charging ? CosmicAccent : HudMuted;
        }
        if (hudTelemetryPower != null && !hudTelemetryPower.IsDisposed)
        {
            hudTelemetryPower.Text = powerText;
            hudTelemetryPower.ForeColor = powerText.EndsWith("--", StringComparison.Ordinal) ? HudMuted : HudText;
        }
    }

    private static readonly string[] PulseBudgets = ["No battery budget", .. Enumerable.Range(12, 24).Select(w => $"Device target · {w} W")];
    private static int PulseBudgetIndex => Math.Max(0, Ally.AllyControl.BudgetWatts - 11);
    private static void SelectPulseBudget(int index) =>
        AppConfig.Set(Ally.AllyControl.BudgetKey, index is >= 1 and <= 24 ? index + 11 : 0);

    private Panel CreateCosmicTdpControls()
    {
        int[] rates = [30, 40, 45, 50, 60, 75, 90, 120];
        var target = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Pulse target FPS" };
        target.Items.Add("Auto · FPS limit or learn");
        target.Items.AddRange(rates.Cast<object>().ToArray());
        target.SelectedIndex = Array.IndexOf(rates, AppConfig.Get("cosmic_target_fps", 0)) + 1;
        target.SelectedIndexChanged += (_, _) =>
            AppConfig.Set("cosmic_target_fps", target.SelectedItem is int value ? value : 0);
        buttonAutoTDP.Text = "Pulse";
        buttonAutoTDP.Height = HudPixels(28);
        var watts = new ControllerComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "Pulse battery budget" };
        watts.Items.AddRange(PulseBudgets);
        watts.SelectedIndex = PulseBudgetIndex;
        watts.SelectedIndexChanged += (_, _) => SelectPulseBudget(watts.SelectedIndex);
        watts.VisibleChanged += (_, _) => { if (watts.Visible) watts.SelectedIndex = PulseBudgetIndex; };
        return CosmicStack(buttonAutoTDP, target, watts, CosmicControl("Reset game minimum", () =>
        {
            if (Program.allyControl != null) Program.toast.RunToast(Program.allyControl.ForgetPulseMinimum());
        }));
    }

    private void InitializeCosmicFrameControls()
    {
        int[] rates = [30, 40, 45, 50, 60, 75, 90, 120];
        var limit = new ControllerComboBox { DropDownStyle = ComboBoxStyle.DropDownList, AccessibleName = "FPS limit" };
        limit.Items.Add("Off");
        limit.Items.AddRange(rates.Cast<object>().ToArray());
        limit.SelectedIndex = 0;
        limit.DropDown += (_, _) => limit.SelectedIndex = Array.IndexOf(rates, allyControl.ReadFrameLimit()) + 1;
        var sync = new CheckBox { Text = "Sync limit to refresh rate", Checked = AppConfig.Is("cosmic_sync_refresh"),
            Height = HudPixels(30), AutoSize = false };
        cosmicFrameSync = sync;
        limit.SelectionChangeCommitted += (_, _) =>
        {
            int value = limit.SelectedItem is int fps ? fps : 240;
            if (!allyControl.TrySetFrameLimit(value))
            {
                ShowMessage("The AMD driver rejected the requested frame limit.", "FPS limit");
                limit.SelectedIndex = Array.IndexOf(rates, allyControl.ReadFrameLimit()) + 1;
                return;
            }
            sync.Checked = false;
        };
        sync.CheckedChanged += (_, _) =>
        {
            AppConfig.Set("cosmic_sync_refresh", sync.Checked ? 1 : 0);
            if (!sync.Checked) return;
            int hz = ScreenNative.GetRefreshRate(ScreenNative.FindLaptopScreen());
            if (!allyControl.SyncFrameLimit(hz))
            {
                sync.Checked = false;
                ShowMessage("Synchronization requires an active internal display and a supported AMD frame limit from 30 to 120 Hz.", "FPS synchronization");
            }
        };
        AddHudSection(CosmicStack(limit, sync), HudPage.Quick, HudGlyph.Frames, "FPS Limit", HudFilter.Frames);
    }

    private void AddShortcutGrid()
    {
        const int capacity = 9;
        int start = 0;
        bool removing = false;
        string? snapshot = null;
        var grid = new TableLayoutPanel { ColumnCount = 3, Height = 0 };
        for (int i = 0; i < 3; i++) grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3));
        var add = CreateHudLink("＋ Add application", "Add application");
        var remove = CreateHudLink("Remove shortcut", "Remove shortcut");
        var actions = new TableLayoutPanel { Height = HudPixels(42), ColumnCount = 2, RowCount = 1 };
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        actions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        actions.Controls.Add(add, 0, 0);
        actions.Controls.Add(remove, 1, 0);
        var pager = new Panel { Height = HudPixels(34) };
        var prev = CreateHudLink("Previous", "Previous shortcuts");
        var next = CreateHudLink("Next", "Next shortcuts");
        prev.Dock = DockStyle.Left;
        next.Dock = DockStyle.Right;
        prev.Width = next.Width = HudPixels(95);
        var status = CreateHudLabel("", 9, HudMuted);
        status.TextAlign = ContentAlignment.MiddleCenter;
        status.Dock = DockStyle.Fill;
        pager.Controls.AddRange([status, prev, next]);
        var section = CosmicStack(actions, grid, pager);
        void Save(List<CosmicShortcut> items)
        {
            try { AppConfig.Set("cosmic_shortcuts", JsonSerializer.Serialize(items)); }
            catch (Exception ex) { ShowMessage(ex.Message, "Could not save shortcuts"); }
        }
        void Render()
        {
            var items = ReadShortcuts(out var error);
            snapshot = AppConfig.GetString("cosmic_shortcuts", "[]");
            start = Math.Clamp(start, 0, Math.Max(0, (items.Count-1)/capacity * capacity));
            prev.Visible = next.Visible = items.Count > capacity;
            prev.Enabled = start > 0;
            next.Enabled = start + capacity < items.Count;
            remove.Enabled = items.Count > 0;
            remove.Activated = removing;
            remove.Text = removing ? "Cancel removal" : "Remove shortcut";
            add.Enabled = error == null && !removing;
            status.Text = error != null ? "Could not read shortcuts" : items.Count == 0 ? "Add an app for one-press launch" :
                removing ? "Select to unlink" : $"{start / capacity + 1} / {(items.Count + capacity - 1) / capacity}";
            pager.Visible = removing || items.Count == 0 || items.Count > capacity;
            grid.SuspendLayout();
            foreach (var old in grid.Controls.Cast<Control>().ToArray()) old.Dispose();
            grid.RowStyles.Clear();
            int rows = (Math.Min(capacity, items.Count - start) + 2) / 3;
            grid.RowCount = rows;
            for (int i = 0; i < rows; i++) grid.RowStyles.Add(new RowStyle(SizeType.Absolute, HudPixels(96)));
            grid.Height = rows * HudPixels(96);
            grid.Visible = rows > 0;
            foreach (var item in items.Skip(start).Take(capacity))
            {
                string name = item.ToString();
                if (string.IsNullOrWhiteSpace(name)) name = "Application";
                var tile = CreateHudLink((removing ? "− " : "") + name, (removing ? "Remove " : "Launch ") + name);
                tile.ShortcutTile = true;
                tile.UseMnemonic = false;
                tile.AccessibleDescription = item.Path;
                ShortcutIcon.Attach(tile, item.Path, image => tile.ShortcutImage = image);
                tile.Click += async (_, _) =>
                {
                    if (removing)
                    {
                        var current = ReadShortcuts(out var failure);
                        if (failure == null && current.Remove(item)) Save(current);
                        removing = false;
                        Render();
                        add.Focus();
                        return;
                    }
                    await LaunchSideHubShortcutAsync(item.Path, item.Profile, name, false);
                };
                int index = grid.Controls.Count;
                grid.Controls.Add(tile, index % 3, index / 3);
            }
            grid.ResumeLayout(true);
            QueueHudLayout();
        }
        add.Click += (_, _) =>
        {
            using var picker = new OpenFileDialog { Filter = "Windows executables (*.exe)|*.exe",
                CheckFileExists = true, RestoreDirectory = true, InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles) };
            if (ScreenNavigation.Pick(this, picker) != DialogResult.OK) return;
            var items = ReadShortcuts(out var error);
            if (error != null) { ShowMessage(error, "Could not read shortcuts"); return; }
            int index = items.FindIndex(x => string.Equals(x.Path, picker.FileName, StringComparison.OrdinalIgnoreCase));
            if (index < 0)
            {
                index = items.Count;
                items.Add(new CosmicShortcut(picker.FileName, null));
                Save(items);
            }
            start = index / capacity * capacity;
            Render();
            if (grid.Controls.Count > index - start) grid.Controls[index - start].Focus();
        };
        remove.Click += (_, _) => { removing = !removing; Render(); };
        prev.Click += (_, _) => { start -= capacity; Render(); };
        next.Click += (_, _) => { start += capacity; Render(); };
        section.VisibleChanged += (_, _) =>
        {
            if (!section.Visible) { if (removing) snapshot = null; removing = false; return; }
            if (snapshot == null || snapshot != AppConfig.GetString("cosmic_shortcuts", "[]")) Render();
        };
        AddHudSection(section, HudPage.Shortcuts, HudGlyph.Shortcuts, "Application Shortcuts", fullWidth: true);
    }

    private Panel CosmicStack(params Control[] controls)
    {
        var panel = new Panel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Dock = DockStyle.Top };
        foreach (var control in controls.Reverse())
        {
            control.Dock = DockStyle.Top;
            panel.Controls.Add(control);
        }
        return panel;
    }

    private RButton CosmicControl(string label, Action action)
    {
        var button = CreateHudLink(label, label);
        button.Height = HudPixels(30);
        button.Click += (_, _) => action();
        return button;
    }

    private RButton ActivityToggle(string title, string key, bool defaultOn = false)
    {
        bool Enabled() => defaultOn ? AppConfig.IsNotFalse(key) : AppConfig.Is(key);
        string Caption() => title + (Enabled() ? " · On" : " · Off");
        var button = CreateHudLink(Caption(), title);
        button.Height = HudPixels(32);
        button.Click += (_, _) =>
        {
            AppConfig.Set(key, Enabled() ? 0 : 1);
            button.Text = Caption();
            button.Activated = Enabled();
        };
        button.Activated = Enabled();
        return button;
    }
    private void AddCosmicAction(HudPage page, HudGlyph icon, string label, Action action, HudFilter filter = HudFilter.All, bool fullWidth = false, SettingsArea area=SettingsArea.Advanced)
    {
        var button = new RButton { Text = label, AccessibleName = label, UseVisualStyleBackColor = false };
        button.Click += (_, _) => action();
        if (page == HudPage.Remote) button.Enter += (_, _) => lastStreamingTile = button;
        AddHudAction(button, filter, icon, page: page, fullWidth: fullWidth,area:area);
    }

    private void OpenCosmicTarget(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex)
        {
            ShowMessage(ex.Message, "Could not open");
        }
    }

    private ContextMenuStrip CreateCosmicPowerMenu()
    {
        var menu = new ContextMenuStrip(components);
        menu.Items.Add("Hide HUD", null, (_, _) => HideAll());
        menu.Items.Add("Lock Windows", null, (_, _) => NativeMethods.LockScreen());
        menu.Items.Add("Finish downloads with screen off", null, async (_, _) => await FinishDownloadsWithScreenOffAsync());
        menu.Items.Add("Quick Resume…", null, (_, _) => OpenManagedSleepSettings());
        void Power(string label, PowerChoice choice) => menu.Items.Add(label,null,async (_,_) =>
        {
            try { await DirectPower.Run(choice); }
            catch(Exception ex) { Program.toast.RunToast(ex.Message); }
        });
        Power("Sleep", PowerChoice.Sleep);
        Power("Hibernate", PowerChoice.Hibernate);
        Power("Restart", PowerChoice.Restart);
        Power("Shut down", PowerChoice.Shutdown);
        return menu;
    }

}
