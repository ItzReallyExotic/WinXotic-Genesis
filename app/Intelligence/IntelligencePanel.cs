using System.Windows.Automation;
using GHelper.Intelligence;
using W = System.Windows;
using WC = System.Windows.Controls;
using WM = System.Windows.Media;
using WIn = System.Windows.Input;
using WTh = System.Windows.Threading;

namespace GHelper.Intelligence;

// Native WinXotic Intelligence interface. Used fullscreen inside Genesis and in a native
// window for the side hub and the WinXotic fullscreen Home. All instances share one service.
public sealed class IntelligencePanel : WC.UserControl
{
    private readonly IntelligenceService service;
    private readonly bool compact;
    private readonly WC.StackPanel historyPanel = new();
    private readonly WC.ScrollViewer scroll;
    private readonly WC.TextBox inputBox = new();
    private readonly WC.TextBlock placeholder = new();
    private readonly WC.TextBlock statusText = new();
    private readonly WC.TextBlock modelText = new();
    private readonly WC.TextBlock approvalText = new();
    private readonly WC.Border approvalBar;
    private readonly WC.Border settingsPanel;
    private readonly WC.Button micButton, voiceButton, settingsButton;
    private readonly AtomicCoreControl core;
    private bool attached, loadingSettings, historyLoaded;
    private string lastStatus = "", lastModel = "", lastMicContent = "", lastVoiceContent = "";
    private bool lastMicOn;
    private bool lastApproval;
    private static readonly WM.Brush MicOnBrush = FreezeBrush("#1B4A5C");
    private static readonly WM.Brush MicOffBrush = FreezeBrush("#121D30");
    private static WM.Brush FreezeBrush(string hex) { var b = (WM.SolidColorBrush)new WM.BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }
    private IntelligenceVisualState lastVisualState;
    private string lastVisualStatus = "";

    public event Action? CloseRequested;

    public IntelligencePanel(bool compact = false) : this(compact, IntelligenceService.Shared) { }

    internal IntelligencePanel(bool compact, IntelligenceService service)
    {
        this.service = service;
        this.compact = compact;
        Focusable = true;
        Background = Brush("#080D19");
        FontFamily = new WM.FontFamily("Segoe UI");
        var root = new WC.Grid { Margin = new W.Thickness(compact ? 16 : 28) };
        root.RowDefinitions.Add(new WC.RowDefinition { Height = W.GridLength.Auto });
        root.RowDefinitions.Add(new WC.RowDefinition { Height = new W.GridLength(1, W.GridUnitType.Star) });
        root.RowDefinitions.Add(new WC.RowDefinition { Height = W.GridLength.Auto });
        Content = root;

        // Header
        var header = new WC.Grid { Margin = new W.Thickness(0, 0, 0, compact ? 10 : 18) };
        header.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new W.GridLength(1, W.GridUnitType.Star) });
        header.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = W.GridLength.Auto });
        var titles = new WC.StackPanel();
        titles.Children.Add(Text("WINXOTIC GENESIS", compact ? 11 : 13, "#80E9FF", true));
        titles.Children.Add(Text("Axiom Intelligence", compact ? 22 : 36, "#F3FAFF", true));
        titles.Children.Add(Text("Powered by Axiom Intelligence", compact ? 10 : 12, "#B36BFF", true));
        if (!compact) titles.Children.Add(Text("Your gaming environment. Under your command.", 15, "#A8BBD2"));
        header.Children.Add(titles);
        var headerButtons = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, VerticalAlignment = W.VerticalAlignment.Top };
        settingsButton = Btn("Settings", ToggleSettings);
        settingsButton.Margin = new W.Thickness(0, 0, 8, 0);
        headerButtons.Children.Add(settingsButton);
        var close = Btn("Back", () => CloseRequested?.Invoke());
        headerButtons.Children.Add(close);
        WC.Grid.SetColumn(headerButtons, 1);
        header.Children.Add(headerButtons);
        root.Children.Add(header);

        // Main content
        var content = new WC.Grid();
        if (compact)
        {
            content.RowDefinitions.Add(new WC.RowDefinition { Height = W.GridLength.Auto });
            content.RowDefinitions.Add(new WC.RowDefinition { Height = new W.GridLength(1, W.GridUnitType.Star) });
        }
        else
        {
            content.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new W.GridLength(330) });
            content.ColumnDefinitions.Add(new WC.ColumnDefinition { Width = new W.GridLength(1, W.GridUnitType.Star) });
        }
        var left = new WC.StackPanel { Margin = compact ? new W.Thickness(0, 0, 0, 8) : new W.Thickness(0, 0, 26, 0) };
        core = new AtomicCoreControl { Width = compact ? 112 : 250, Height = compact ? 112 : 250, HorizontalAlignment = W.HorizontalAlignment.Center };
        left.Children.Add(core);
        statusText.FontSize = compact ? 13 : 16; statusText.Foreground = Brush("#80E9FF");
        statusText.HorizontalAlignment = W.HorizontalAlignment.Center; statusText.Margin = new W.Thickness(0, 4, 0, 2);
        statusText.TextWrapping = W.TextWrapping.Wrap; statusText.TextAlignment = W.TextAlignment.Center;
        left.Children.Add(statusText);
        modelText.FontSize = compact ? 11 : 12; modelText.Foreground = Brush("#A8BBD2");
        modelText.HorizontalAlignment = W.HorizontalAlignment.Center; modelText.TextWrapping = W.TextWrapping.Wrap;
        modelText.TextAlignment = W.TextAlignment.Center; modelText.Margin = new W.Thickness(0, 0, 0, 8);
        left.Children.Add(modelText);
        if (!compact)
        {
            left.Children.Add(Text("Suggested actions", 13, "#A8BBD2", true));
            var suggestions = new WC.WrapPanel { Margin = new W.Thickness(0, 6, 0, 0) };
            foreach (string suggestion in new[] { "Optimize my game", "Extend battery life", "Diagnose a problem", "Help me navigate WinXotic" })
            {
                var b = Btn(suggestion, () => _ = SendTextAsync(suggestion));
                b.Margin = new W.Thickness(0, 0, 6, 6); b.FontSize = 12; b.Padding = new W.Thickness(10, 6, 10, 6);
                suggestions.Children.Add(b);
            }
            left.Children.Add(suggestions);
        }
        approvalBar = new WC.Border
        {
            Background = Brush("#1A2238"), BorderBrush = Brush("#FFB84D"), BorderThickness = new W.Thickness(1),
            CornerRadius = new W.CornerRadius(10), Padding = new W.Thickness(12), Margin = new W.Thickness(0, 10, 0, 0),
            Visibility = W.Visibility.Collapsed
        };
        var approvalStack = new WC.StackPanel();
        approvalStack.Children.Add(Text("Approval required", 12, "#FFB84D", true));
        approvalText.FontSize = 12; approvalText.Foreground = Brush("#EAF6FF"); approvalText.TextWrapping = W.TextWrapping.Wrap;
        approvalText.Margin = new W.Thickness(0, 4, 0, 8);
        approvalStack.Children.Add(approvalText);
        var approvalButtons = new WC.StackPanel { Orientation = WC.Orientation.Horizontal };
        var approve = Btn("Approve", () => _ = ApproveAsync(), true); approve.Margin = new W.Thickness(0, 0, 8, 0);
        approvalButtons.Children.Add(approve);
        approvalButtons.Children.Add(Btn("Cancel", () => { service.CancelPending(); RefreshState(); }));
        approvalStack.Children.Add(approvalButtons);
        approvalBar.Child = approvalStack;
        left.Children.Add(approvalBar);
        content.Children.Add(left);
        if (compact) WC.Grid.SetRow(left, 0); else WC.Grid.SetColumn(left, 0);

        // Conversation + input
        var right = new WC.Grid();
        right.RowDefinitions.Add(new WC.RowDefinition { Height = new W.GridLength(1, W.GridUnitType.Star) });
        right.RowDefinitions.Add(new WC.RowDefinition { Height = W.GridLength.Auto });
        scroll = new WC.ScrollViewer
        {
            VerticalScrollBarVisibility = WC.ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = WC.ScrollBarVisibility.Disabled,
            Content = historyPanel, Padding = new W.Thickness(0, 0, 8, 0), Focusable = false
        };
        right.Children.Add(scroll);
        var inputArea = new WC.StackPanel { Margin = new W.Thickness(0, compact ? 8 : 14, 0, 0) };
        var inputGrid = new WC.Grid();
        inputBox.Background = Brush("#17253B"); inputBox.Foreground = Brush("#EAF6FF"); inputBox.BorderBrush = Brush("#26364D");
        inputBox.BorderThickness = new W.Thickness(1); inputBox.Padding = new W.Thickness(12, 10, 12, 10); inputBox.FontSize = compact ? 14 : 16;
        inputBox.CaretBrush = Brush("#80E9FF"); inputBox.MaxLength = 600;
        AutomationProperties.SetName(inputBox, "Ask WinXotic anything");
        inputBox.TextChanged += (_, _) => placeholder.Visibility = string.IsNullOrEmpty(inputBox.Text) ? W.Visibility.Visible : W.Visibility.Collapsed;
        inputBox.KeyDown += (_, e) => { if (e.Key == WIn.Key.Enter) { e.Handled = true; _ = SendAsync(); } };
        inputGrid.Children.Add(inputBox);
        placeholder.Text = "Ask WinXotic anything..."; placeholder.Foreground = Brush("#6F86A3"); placeholder.FontSize = compact ? 14 : 16;
        placeholder.Margin = new W.Thickness(14, 0, 0, 0); placeholder.VerticalAlignment = W.VerticalAlignment.Center;
        placeholder.IsHitTestVisible = false;
        inputGrid.Children.Add(placeholder);
        inputArea.Children.Add(inputGrid);
        var buttons = new WC.WrapPanel { Margin = new W.Thickness(0, 8, 0, 0) };
        buttons.Children.Add(Btn("Send", () => _ = SendAsync(), true));
        micButton = Btn("Talk", () => _ = ToggleTalkAsync());
        voiceButton = Btn("Voice on", ToggleVoice);
        buttons.Children.Add(micButton); buttons.Children.Add(voiceButton);
        buttons.Children.Add(Btn("Stop", () => { service.Stop(); RefreshState(); }));
        buttons.Children.Add(Btn("Undo", () => _ = SendTextAsync("undo", false)));
        foreach (WC.Button b in buttons.Children) b.Margin = new W.Thickness(0, 0, 6, 6);
        inputArea.Children.Add(buttons);
        WC.Grid.SetRow(inputArea, 1);
        right.Children.Add(inputArea);
        if (compact) WC.Grid.SetRow(right, 1); else WC.Grid.SetColumn(right, 1);
        content.Children.Add(right);
        WC.Grid.SetRow(content, 1);
        root.Children.Add(content);

        settingsPanel = BuildSettings();
        WC.Grid.SetRowSpan(settingsPanel, 3);
        WC.Panel.SetZIndex(settingsPanel, 20);
        root.Children.Add(settingsPanel);

        Loaded += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
        RefreshState();
    }

    private void Attach()
    {
        if (attached) return;
        attached = true;
        service.Initialize();
        service.MessageAdded += OnMessageAdded;
        service.Changed += OnServiceChanged;
        service.ConversationChanged += OnConversationChanged;
        IntelligenceState.Shared.Changed += OnStateChanged;
        service.AttachPanel();
        Dispatcher.BeginInvoke(new Action(WelcomeIfRequested), WTh.DispatcherPriority.ApplicationIdle);
        if (!historyLoaded)
        {
            historyLoaded = true;
            List<ChatMessage> copy;
            lock (service.History) copy = service.History.TakeLast(40).ToList();
            foreach (var message in copy) AddMessageVisual(message);
            ScrollToEnd();
        }
        RefreshState();
    }

    private void WelcomeIfRequested()
    {
        var now = DateTime.Now;
        if (!attached || !IsVisible || !IntelligenceSettings.Enabled || !IntelligenceSettings.Welcome ||
            IntelligenceSettings.Quiet || now.Hour is < 9 or >= 20 || service.IsBusy || service.ActiveConversation ||
            Form.ActiveForm is not (IntelligenceWindow or GHelper.Library.GenesisFullscreenForm)) return;
        string today = now.ToString("yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture);
        if (AppConfig.GetString("axiom_welcome_day","") == today) return;
        var selected = IntelligenceSettings.GamingContext ? service.Host?.SelectedGame : null;
        string line = !string.IsNullOrWhiteSpace(selected) ? $"Back to {selected}? I can help you get it ready." :
            Atmosphere.Active.Enabled && !Atmosphere.Active.Live ? $"Welcome back. The dashboard is set to {Atmosphere.Active.Name}." : "Welcome back. What are we playing today?";
        AppConfig.Set("axiom_welcome_day", today);
        AddMessageVisual(new ChatMessage("assistant", line, DateTimeOffset.Now));
        ScrollToEnd();
    }

    private void Detach()
    {
        if (!attached) return;
        attached = false;
        service.MessageAdded -= OnMessageAdded;
        service.Changed -= OnServiceChanged;
        service.ConversationChanged -= OnConversationChanged;
        IntelligenceState.Shared.Changed -= OnStateChanged;
        service.DetachPanel();
    }

    private void OnMessageAdded(ChatMessage message) => Dispatcher.BeginInvoke(new Action(() => { AddMessageVisual(message); ScrollToEnd(); RefreshState(); }));
    private void OnServiceChanged() => Dispatcher.BeginInvoke(new Action(RefreshState));
    private void OnStateChanged()
    {
        var s = IntelligenceState.Shared;
        var state = s.State; var status = s.Status;
        // Audio-only updates change neither the displayed state nor its status.
        if (state == lastVisualState && status == lastVisualStatus) return;
        lastVisualState = state; lastVisualStatus = status;
        Dispatcher.BeginInvoke(new Action(RefreshState));
    }
    private void OnConversationChanged() => Dispatcher.BeginInvoke(new Action(RefreshState));

    private void AddMessageVisual(ChatMessage message)
    {
        bool user = string.Equals(message.Role, "user", StringComparison.OrdinalIgnoreCase);
        var stack = new WC.StackPanel();
        string role = user ? "You" : "Axiom" + (message.Verified ? " · verified" : "");
        stack.Children.Add(Text(role, 11, user ? "#A8BBD2" : "#80E9FF", true));
        var body = new WC.TextBlock
        {
            Text = message.Text, FontSize = compact ? 13 : 15, Foreground = Brush("#EAF6FF"),
            TextWrapping = W.TextWrapping.Wrap, Margin = new W.Thickness(0, 3, 0, 0)
        };
        stack.Children.Add(body);
        var border = new WC.Border
        {
            Background = Brush(user ? "#17253B" : "#121D30"), BorderBrush = Brush("#26364D"),
            BorderThickness = new W.Thickness(1), CornerRadius = new W.CornerRadius(10),
            Padding = new W.Thickness(12, 9, 12, 9), Margin = new W.Thickness(0, 0, 0, 8), Child = stack
        };
        historyPanel.Children.Add(border);
        if (historyPanel.Children.Count > 120) historyPanel.Children.RemoveAt(0);
    }

    private void ScrollToEnd() => Dispatcher.BeginInvoke(new Action(() => scroll.ScrollToEnd()), WTh.DispatcherPriority.Background);

    private void RefreshState()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(RefreshState)); return; }
        var s = IntelligenceState.Shared;
        string conversation = service.MicrophoneEnabled ? $"{service.Conversation} · {service.ConversationStatus}" : "Microphone off";
        // Only touch WPF properties when their displayed value changed. Audio frames update the
        // shared state several times a second; assigning new brush/text objects every time forced
        // the whole Axiom window to remeasure and render during silent standby.
        string status = $"{s.State} · {service.Runtime} · {conversation}";
        if (status != lastStatus) { lastStatus = status; statusText.Text = status; }
        string voice = IntelligenceSettings.VoiceCommands ? "on" : "off";
        var agent = AxiomBridge.RemoteActive ? AxiomBridge.LatestSnapshot : null;
        string spoken = !IntelligenceSettings.SpokenResponses ? "off" :
            IntelligenceSettings.SpeechVolume == 0 ? "muted" : agent?.SpokenEnabled == false ? "paused" : "on";
        string model = $"Chat: {service.ChatStatus} · Commands {voice} · Replies {spoken} · Memory {service.Memory.Count} · Routines {service.Routines.Count}";
        string heard = service.LastTranscript != null && service.MicrophoneEnabled ? $" · Heard: \"{(service.LastTranscript.Length > 90 ? service.LastTranscript[..90] + "…" : service.LastTranscript)}\"" : "";
        string modelLine = model + heard;
        if (settingsModelText?.IsVisible == true && lastRuntimeChat != service.ChatStatus)
                RefreshRuntimeChat();
        if (modelLine != lastModel) { lastModel = modelLine; modelText.Text = modelLine; }
        if (voiceStatusText != null)
        {
            string recognition = AxiomBridge.RemoteActive ? agent?.SttReady switch
            {
                true => "Recognizer ready", false => "Recognizer idle", _ => "Checking recognizer"
            } : SpeechService.SharedRecognizer.Status;
            string engine = AxiomBridge.RemoteActive ? $"Replies {spoken}" : SpeechService.EngineStatus;
            string voiceStatus = $"{engine} · {recognition} · Voice: {NeuralVoiceCatalog.Get(IntelligenceSettings.VoiceName).Name} · Personality: {AxiomPersonalities.Get(IntelligenceSettings.Personality).Name}";
            if (voiceStatusText.Text != voiceStatus) voiceStatusText.Text = voiceStatus;
        }
        bool listening = service.IsConversationActive || service.IsListening;
        string micContent = IntelligenceSettings.HandsFree
            ? (listening ? "Stop listening" : "Start listening")
            : (service.IsListening ? "Stop talking" : "Talk");
        if (micContent != lastMicContent) { lastMicContent = micContent; micButton.Content = micContent; }
        bool micOn = service.MicrophoneEnabled;
        if (micOn != lastMicOn) { lastMicOn = micOn; micButton.Background = micOn ? MicOnBrush : MicOffBrush; }
        string voiceContent = IntelligenceSettings.SpokenResponses ? "Voice on" : "Voice off";
        if (voiceContent != lastVoiceContent) { lastVoiceContent = voiceContent; voiceButton.Content = voiceContent; }
        var plan = service.PendingPlan;
        bool approval = plan != null;
        if (approval != lastApproval) { lastApproval = approval; approvalBar.Visibility = approval ? W.Visibility.Visible : W.Visibility.Collapsed; }
        if (plan != null) approvalText.Text = plan.Summary + (plan.Conflicts.Length > 0 ? " " + string.Join(" ", plan.Conflicts) : "");
    }

    private async Task SendAsync()
    {
        string text = inputBox.Text.Trim();
        if (text.Length == 0) return;
        inputBox.Text = "";
        await SendTextAsync(text, true);
    }

    private async Task SendTextAsync(string text, bool speak = true)
    {
        try { await service.AskAsync(text, speak); }
        catch (Exception ex) { service.Add("assistant", "Request failed: " + ex.Message, "error", false); }
        RefreshState();
    }

    private async Task ToggleTalkAsync()
    {
        if (IntelligenceSettings.HandsFree)
        {
            // Persistent microphone enable/disable control for hands-free conversation.
            service.ToggleMicrophone();
            if (service.MicrophoneEnabled && service.Conversation == ConversationState.Error)
                service.Add("assistant", "No microphone is available, or voice input is off in Settings.", "voice", false);
            RefreshState();
            return;
        }
        if (!service.MicrophoneEnabled)
        {
            service.Add("assistant", "Microphone muted. Enable the microphone in Axiom settings to talk.", "voice", false);
            return;
        }
        if (service.IsListening)
        {
            await service.StopPushToTalkAsync();
            RefreshState();
            return;
        }
        if (!await service.StartPushToTalkAsync())
            service.Add("assistant", "Voice input is off or no microphone is available. Enable voice commands in Settings, or type your request.", "voice", false);
        RefreshState();
    }

    private void ToggleVoice()
    {
        IntelligenceSettings.SpokenResponses = !IntelligenceSettings.SpokenResponses;
        if (!IntelligenceSettings.SpokenResponses) service.Speech.Stop();
        SyncSpeechPreference();
        if (settingsPanel.Visibility == W.Visibility.Visible) LoadSettings();
        RefreshState();
    }

    private void SyncSpeechPreference()
    {
        AppConfig.Flush();
        if (AxiomBridge.RemoteActive) _ = Task.Run(() => AxiomBridge.Send("sync_settings"));
    }

    private async Task ApproveAsync()
    {
        await service.ApprovePendingAsync();
        RefreshState();
    }

    private void ToggleSettings()
    {
        settingsPanel.Visibility = settingsPanel.Visibility == W.Visibility.Visible ? W.Visibility.Collapsed : W.Visibility.Visible;
        if (settingsPanel.Visibility == W.Visibility.Visible) LoadSettings();
    }

    private readonly Dictionary<string, WC.CheckBox> settingChecks = new();
    private readonly Dictionary<string, WC.Slider> settingSliders = new();
    private WC.ComboBox? voiceCombo;
    private WC.ComboBox? personalityCombo;
    private WC.ComboBox? backendCombo, modelCombo, microphoneCombo;
    private void QueueSync()
    {
        settingsDelay?.Cancel();
        settingsDelay?.Dispose();
        settingsDelay = new CancellationTokenSource();
        _ = SyncSettingsAsync(settingsDelay.Token);
    }
    private static WC.ComboBox DeviceList(string label)
    {
        var combo = new WC.ComboBox { MinHeight = 38, MaxWidth=500, Margin = new W.Thickness(0,4,0,8),
            HorizontalAlignment=W.HorizontalAlignment.Left, MinWidth=280, Background=Brush("#EAF6FF"), Foreground=Brush("#080D19") };
        AutomationProperties.SetName(combo, label);
        return combo;
    }
    private WC.TextBlock? settingsModelText;
    private WC.TextBlock? voiceDescription;
    private WC.TextBlock? voiceStatusText;

    private WC.Border BuildSettings()
    {
        var panel = new WC.StackPanel();
        var head = new WC.DockPanel { Margin = new W.Thickness(0, 0, 0, 12) };
        var close = Btn("Close", () => settingsPanel.Visibility = W.Visibility.Collapsed);
        WC.DockPanel.SetDock(close, WC.Dock.Right); head.Children.Add(close);
        head.Children.Add(Text("Axiom · Companion Hub", 24, "#F3FAFF", true));
        var layout = new WC.DockPanel();
        WC.DockPanel.SetDock(head, WC.Dock.Top);
        layout.Children.Add(head);
        var general = new WC.StackPanel();
        var voicePage = new WC.StackPanel();
        var memoryPage = new WC.StackPanel();
        var runtimePage = new WC.StackPanel();
        var runtimeButtons = new WC.WrapPanel();
        var advanced = new WC.StackPanel();
        general.Children.Add(Text("Core", 12, "#80E9FF", true));
        AddCheck(general, "enabled", "Enable Axiom", () => IntelligenceSettings.Enabled, v => IntelligenceSettings.Enabled = v);
        AddCheck(general, "games", "Share selected game with Axiom chat", () => IntelligenceSettings.GamingContext, v => IntelligenceSettings.GamingContext = v);
        AddCheck(general, "welcome", "Welcome me in Axiom chat (text only, once per day, 9am–8pm)", () => IntelligenceSettings.Welcome, v => IntelligenceSettings.Welcome = v);
        AddCheck(general, "quiet", "Do not disturb · suppress greetings", () => IntelligenceSettings.Quiet, v => IntelligenceSettings.Quiet = v);
        AddSlider(memoryPage, "historydays", "Chat history retention", 0, 365, 1, () => IntelligenceSettings.HistoryDays, v => IntelligenceSettings.HistoryDays = v,
            v => v == 0 ? "Last 200 messages" : $"{v} days, up to 200 messages");
        AddCheck(memoryPage, "memory", "Persistent memory", () => IntelligenceSettings.MemoryEnabled, v => IntelligenceSettings.MemoryEnabled = v);
        AddCheck(memoryPage, "learn", "Learn names and preferences", () => IntelligenceSettings.LearnPreferences, v => IntelligenceSettings.LearnPreferences = v);
        AddCheck(advanced, "download", "Download model when missing", () => IntelligenceSettings.AllowModelDownload, v => IntelligenceSettings.AllowModelDownload = v);
        AddCheck(voicePage, "voice", "Voice commands", () => IntelligenceSettings.VoiceCommands, v => IntelligenceSettings.VoiceCommands = v);
        AddCheck(voicePage, "spoken", "Spoken responses", () => IntelligenceSettings.SpokenResponses, v => IntelligenceSettings.SpokenResponses = v);
        AddCheck(voicePage, "neural", "Use neural voice (Kokoro)", () => IntelligenceSettings.UseNeuralVoice, v => IntelligenceSettings.UseNeuralVoice = v);
        AddCheck(voicePage, "continuous", "Hands-free conversation (off = push-to-talk)", () => IntelligenceSettings.HandsFree, v => { IntelligenceSettings.HandsFree = v; service.RestartConversation(); });
        AddCheck(voicePage, "followups", "Listen for follow-ups after local chat until idle", () => IntelligenceSettings.ChatFollowups, v => { IntelligenceSettings.ChatFollowups = v; service.RestartConversation(); });
        AddCheck(voicePage, "wake", "Wake word “Axiom” (standby until named)", () => IntelligenceSettings.WakeWord, v => { IntelligenceSettings.WakeWord = v; if (service.IsConversationActive) service.RestartConversation(); });
        AddCheck(voicePage, "interrupt", "Interrupt Axiom by speaking", () => IntelligenceSettings.InterruptWhileSpeaking, v => IntelligenceSettings.InterruptWhileSpeaking = v);
        AddCheck(voicePage, "mic", "Microphone enabled", () => IntelligenceSettings.MicrophoneEnabled, v => { IntelligenceSettings.MicrophoneEnabled = v; service.SetMicrophoneEnabled(v); });
        AddCheck(advanced, "background", "Keep Axiom available in background (no WinXotic window needed)", () => IntelligenceSettings.BackgroundHost, v => { IntelligenceSettings.BackgroundHost = v; if (v && service.BackgroundHostSuppressed) service.ResumeBackgroundHost(); service.ApplyBackgroundSetting(); });
        AddCheck(advanced, "noise", "Noise suppression (speech band filter)", () => IntelligenceSettings.NoiseSuppression, v => IntelligenceSettings.NoiseSuppression = v);
        AddCheck(advanced, "fastvoice", "Prepare local voice and chat at next standby when memory permits", () => IntelligenceSettings.FastVoice, v => IntelligenceSettings.FastVoice = v);
        AddCheck(advanced, "adaptive", "Adaptive performance", () => IntelligenceSettings.AdaptivePerformance, v => IntelligenceSettings.AdaptivePerformance = v);
        AddCheck(general, "library", "Intelligent library management", () => IntelligenceSettings.LibraryManagement, v => IntelligenceSettings.LibraryManagement = v);
        AddCheck(advanced, "diagnostics", "Automatic diagnostics", () => IntelligenceSettings.AutomaticDiagnostics, v => IntelligenceSettings.AutomaticDiagnostics = v);
        AddCheck(general, "suspend", "Suspend AI while gaming", () => IntelligenceSettings.SuspendDuringGame, v => IntelligenceSettings.SuspendDuringGame = v);
        AddCheck(general, "motion", "Reduced motion", () => IntelligenceSettings.ReducedMotion, v => IntelligenceSettings.ReducedMotion = v);
        voicePage.Children.Add(Text("Voice and animation", 12, "#80E9FF", true));
        AddSlider(general, "intensity", "Animation intensity", 20, 150, 5, () => IntelligenceSettings.AnimationIntensityPercent, v => IntelligenceSettings.AnimationIntensityPercent = v, v => v + "%");
        AddSlider(advanced, "silence", "End-of-speech pause", 400, 3000, 100, () => IntelligenceSettings.EndOfSpeechSilenceMs, v => IntelligenceSettings.EndOfSpeechSilenceMs = v, v => v + " ms");
        AddSlider(advanced, "timeout", "Listening idle timeout", 5, 120, 5, () => IntelligenceSettings.ConversationTimeoutSeconds, v => IntelligenceSettings.ConversationTimeoutSeconds = v, v => v + " s");
        AddSlider(advanced, "micgain", "Microphone sensitivity", 0, 100, 5, () => IntelligenceSettings.MicSensitivity, v => IntelligenceSettings.MicSensitivity = v, v => v + "%");
        AddSlider(voicePage, "volume", "Speech volume", 0, 100, 5, () => IntelligenceSettings.SpeechVolume, v => IntelligenceSettings.SpeechVolume = v, v => v + "%");
        AddSlider(voicePage, "rate", "Speech speed", -5, 5, 1, () => IntelligenceSettings.SpeechRate, v => IntelligenceSettings.SpeechRate = v, v => (v >= 0 ? "+" : "") + v);
        var personalityRow = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new W.Thickness(0, 6, 0, 6) };
        personalityRow.Children.Add(Text("Personality", 14, "#EAF6FF"));
        personalityCombo = new WC.ComboBox { Width = 260, Margin = new W.Thickness(12, 0, 0, 0), Background = Brush("#EAF6FF"), Foreground = Brush("#080D19"), DisplayMemberPath = "Name" };
        foreach (var preset in AxiomPersonalities.Presets) personalityCombo.Items.Add(preset);
        personalityCombo.SelectionChanged += (_, _) => { if (!loadingSettings && personalityCombo.SelectedItem is PersonalityPreset preset) { IntelligenceSettings.Personality = preset.Id; QueueSync(); } };
        personalityRow.Children.Add(personalityCombo);
        panel.Children.Add(personalityRow);
        AddSlider(panel,"expression","Personality intensity",0,100,5,()=>IntelligenceSettings.Expression,v=>IntelligenceSettings.Expression=v,v=>v+"%");
        AddSlider(panel,"humor","Humor",0,100,5,()=>IntelligenceSettings.Humor,v=>IntelligenceSettings.Humor=v,v=>v+"%");
        AddSlider(panel,"sarcasm","Sarcasm",0,100,5,()=>IntelligenceSettings.Sarcasm,v=>IntelligenceSettings.Sarcasm=v,v=>v+"%");
        panel.Children.Add(Btn("Reset personality", () =>
        {
            IntelligenceSettings.Personality = AxiomPersonalities.DefaultId;
            IntelligenceSettings.Expression = 85;
            IntelligenceSettings.Humor = 75;
            IntelligenceSettings.Sarcasm = 35;
            LoadSettings(); QueueSync();
        }));
        var voiceRow = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new W.Thickness(0, 6, 0, 6) };
        voiceRow.Children.Add(Text("Voice", 14, "#EAF6FF"));
        voiceCombo = new WC.ComboBox { Width = 260, Margin = new W.Thickness(12, 0, 0, 0), Background = Brush("#EAF6FF"), Foreground = Brush("#080D19"), DisplayMemberPath = "Name" };
        foreach (var v in SpeechService.VoiceCatalog) voiceCombo.Items.Add(v);
        voiceCombo.SelectionChanged += (_, _) =>
        {
            if (loadingSettings || voiceCombo.SelectedItem is not VoiceDescriptor voice) return;
            IntelligenceSettings.VoiceName = voice.Id;
            if (voiceDescription != null) voiceDescription.Text = voice.Description + $" ({voice.Gender}, {voice.Accent})";
        };
        voiceRow.Children.Add(voiceCombo);
        voiceRow.Children.Add(Btn("Preview", () => _ = PreviewVoiceAsync()));
        voicePage.Children.Add(voiceRow);
        voiceDescription = Text("", 12, "#A8BBD2"); voiceDescription.Margin = new W.Thickness(0, 0, 0, 4);
        voicePage.Children.Add(voiceDescription);
        voiceStatusText = Text("", 12, "#A8BBD2"); voiceStatusText.Margin = new W.Thickness(0, 0, 0, 8);
        voicePage.Children.Add(voiceStatusText);
        voicePage.Children.Add(Text("Microphone fallback · Audio Mixer takes priority",14,"#80E9FF"));
        microphoneCombo = DeviceList("Microphone");
        microphoneCombo.SelectionChanged += (_,_) =>
        {
            if(loadingSettings || microphoneCombo.SelectedIndex < 0)return;
            IntelligenceSettings.MicrophoneEndpoint = (microphoneCombo.SelectedItem as MicrophoneCapture.MicChoice)?.Id ?? "";
            QueueSync();
        };
        voicePage.Children.Add(microphoneCombo);
        advanced.Children.Add(Text("Local model · downloads require internet once",14,"#80E9FF"));
        modelCombo=DeviceList("Local model");
        foreach(var item in new[]{"Automatic · installed models","Gemma 4 E4B · 4.98 GB","Qwen3 4B · 2.50 GB"})modelCombo.Items.Add(item);
        modelCombo.SelectionChanged += (_,_) =>
        {
            if(loadingSettings || modelCombo.SelectedIndex < 0)return;
            IntelligenceSettings.ModelChoice = modelCombo.SelectedIndex switch {1=>"gemma",2=>"qwen",_=>"auto"};
            service.UnloadModel();
            QueueSync();
            LoadSettings();
        };
        advanced.Children.Add(modelCombo);
        var backendRow = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new W.Thickness(0, 6, 0, 6) };
        backendRow.Children.Add(Text("Inference backend", 14, "#EAF6FF"));
        backendCombo = new WC.ComboBox { Width = 260, Margin = new W.Thickness(12, 0, 0, 0), Background = Brush("#EAF6FF"), Foreground = Brush("#080D19") };
        backendCombo.Items.Add("auto"); backendCombo.Items.Add("cpu"); backendCombo.Items.Add("vulkan");
        backendCombo.SelectionChanged += (_, _) => { if (!loadingSettings && backendCombo.SelectedItem is string name) { IntelligenceSettings.Backend = name; service.UnloadModel(); QueueSync(); } };
        backendRow.Children.Add(backendCombo);
        advanced.Children.Add(backendRow);
        runtimePage.Children.Add(new WC.Expander {Header="Advanced · Model, performance and listening",Content=advanced,
            Foreground=Brush("#80E9FF"), FontSize=16,Padding=new W.Thickness(8),Margin=new W.Thickness(0,10,0,10)});
        runtimePage.Children.Add(Text("Local model", 12, "#80E9FF", true));
        settingsModelText = Text("", 13, "#A8BBD2"); settingsModelText.TextWrapping = W.TextWrapping.Wrap; settingsModelText.Margin = new W.Thickness(0, 4, 0, 8);
        runtimePage.Children.Add(settingsModelText);
        static bool ConfirmClear(string target) => W.MessageBox.Show($"Clear {target} on this Ally?", "Axiom",
            W.MessageBoxButton.YesNo, W.MessageBoxImage.Warning, W.MessageBoxResult.No)==W.MessageBoxResult.Yes;
        var modelButtons = new WC.WrapPanel();
        runtimeButtons.Children.Add(Btn("Load model", () => _ = LoadModelAsync(), true));
        runtimeButtons.Children.Add(Btn("Unload model", () => { service.UnloadModel(); RefreshState(); }));
        modelButtons.Children.Add(Btn("Clear history", () => { if(ConfirmClear("conversation history")) { service.ClearHistory(); historyPanel.Children.Clear(); RefreshState(); } }));
        modelButtons.Children.Add(Btn("Clear learned profiles", () => { if(ConfirmClear("learned profiles")) { service.ClearProfiles(); RefreshState(); } }));
        var passphrase = new WC.PasswordBox { MaxLength = 256, MinHeight = 34, Padding = new W.Thickness(8),
            Background = Brush("#152A40"), Foreground = Brush("#EAF6FF"), Margin = new W.Thickness(0,4,0,6) };
        AutomationProperties.SetName(passphrase, "Memory transfer passphrase");
        var transferStatus = Text("Use a unique passphrase of 12 or more characters. Transfer active memories only. Keep the passphrase separately.", 12, "#A8BBD2");
        transferStatus.TextWrapping = W.TextWrapping.Wrap;
        memoryPage.Children.Add(Text("Portable memory", 12, "#80E9FF", true));
        memoryPage.Children.Add(transferStatus);
        memoryPage.Children.Add(passphrase);
        var memoryList = new WC.ComboBox { MinHeight = 34, MaxDropDownHeight = 200, DisplayMemberPath = "Text" };
        var correction = new WC.TextBox { MaxLength = 500, MinHeight = 36, TextWrapping = W.TextWrapping.Wrap };
        AutomationProperties.SetName(memoryList, "Saved memories");
        AutomationProperties.SetName(correction, "Correct selected memory");
        var provenance = Text("", 12, "#A8BBD2");
        void ReloadMemories()
        {
            memoryList.ItemsSource = service.Memory.All().OrderByDescending(e => e.Updated).ToList();
            memoryList.SelectedIndex = memoryList.Items.Count > 0 ? 0 : -1;
        }
        memoryList.SelectionChanged += (_, _) =>
        {
            var entry = memoryList.SelectedItem as MemoryEntry;
            correction.Text = entry?.Text ?? "";
            provenance.Text = entry == null ? "No saved entries." :
                $"{entry.Category} • {entry.Source} • {entry.Updated.LocalDateTime:d} • {(entry.Enabled ? "Enabled" : "Disabled")}";
        };
        var editor = new WC.StackPanel { Visibility = W.Visibility.Collapsed };
        editor.Children.Add(memoryList); editor.Children.Add(provenance); editor.Children.Add(correction);
        var edits = new WC.WrapPanel();
        void ChangeEntry(Func<MemoryEntry, bool> change)
        {
            if (memoryList.SelectedItem is not MemoryEntry item) return;
            try
            {
                bool changed = change(item);
                transferStatus.Text = changed ? "Memory updated." : "Entry unchanged. Check the text and reload.";
                ReloadMemories();
            }
            catch (Exception ex) { transferStatus.Text = "Update failed. " + ex.GetType().Name; }
        }
        edits.Children.Add(Btn("Correct", () => ChangeEntry(e => service.Memory.Correct(e.Id, correction.Text))));
        edits.Children.Add(Btn("Enable / disable", () => ChangeEntry(e => service.Memory.SetEnabled(e.Id, !e.Enabled))));
        edits.Children.Add(Btn("Delete entry", () => ChangeEntry(e =>
            W.MessageBox.Show("Delete this memory?", "Axiom", W.MessageBoxButton.YesNo,
                W.MessageBoxImage.Warning, W.MessageBoxResult.No) == W.MessageBoxResult.Yes && service.Memory.Delete(e.Id))));
        editor.Children.Add(edits);
        memoryPage.Children.Add(editor);
        modelButtons.Children.Add(Btn("Review memories", () =>
        {
            editor.Visibility = editor.IsVisible ? W.Visibility.Collapsed : W.Visibility.Visible;
            if (editor.IsVisible) { ReloadMemories(); memoryList.Focus(); }
            else { correction.Clear(); memoryList.ItemsSource = null; }
        }));
        string legacyPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence", "axiom-memory-export.axiom");
        if (File.Exists(legacyPath)) modelButtons.Children.Add(Btn("Restore old local export", () =>
        {
            try
            {
                if (W.MessageBox.Show("Merge the old account backup including aliases?", "Axiom",
                    W.MessageBoxButton.YesNo, W.MessageBoxImage.Question, W.MessageBoxResult.No) != W.MessageBoxResult.Yes) return;
                transferStatus.Text = $"Restored {service.Memory.ImportEncrypted(legacyPath)} local entries.";
                if (editor.IsVisible) ReloadMemories();
            }
            catch (Exception ex) { transferStatus.Text = "Local restore failed. " + ex.GetType().Name; }
        }));
        bool moving = false;
        async Task Transfer(bool export)
        {
            if (moving) return;
            moving = true;
            try
            {
                string phrase = passphrase.Password;
                passphrase.Clear();
                if (phrase.Length < 12 || string.IsNullOrWhiteSpace(phrase))
                {
                    transferStatus.Text = "Enter a passphrase of at least 12 characters.";
                    return;
                }
                Microsoft.Win32.FileDialog dialog = export
                    ? new Microsoft.Win32.SaveFileDialog { FileName = "Axiom memories", OverwritePrompt = true }
                    : new Microsoft.Win32.OpenFileDialog { CheckFileExists = true };
                dialog.Filter = "Axiom portable memory (*.axmem)|*.axmem";
                dialog.DefaultExt = ".axmem";
                if (dialog.ShowDialog(W.Window.GetWindow(this)) != true) return;
                var path = dialog.FileName;
                if (!path.EndsWith(".axmem", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException();
                transferStatus.Text = export ? "Encrypting…" : "Verifying archive…";
                if (export)
                {
                    await Task.Run(() => service.Memory.ExportPortable(path, phrase));
                    transferStatus.Text = "Encrypted export saved. Keep the passphrase separate.";
                }
                else
                {
                    int added = await Task.Run(() => service.Memory.ImportPortable(path, phrase));
                    if (editor.IsVisible) ReloadMemories();
                    transferStatus.Text = $"Added {added} memories. Existing entries were kept.";
                }
                RefreshState();
            }
            catch (System.Security.Cryptography.CryptographicException) { transferStatus.Text = "Wrong passphrase or damaged archive."; }
            catch (Exception ex) { transferStatus.Text = "Memory transfer failed. " + ex.GetType().Name; }
            finally { moving = false; }
        }
        modelButtons.Children.Add(Btn("Export memory", () => _ = Transfer(true)));
        modelButtons.Children.Add(Btn("Import memory", () => _ = Transfer(false)));
        modelButtons.Children.Add(Btn("Clear memory", () =>
        {
            if (W.MessageBox.Show("Delete all saved Axiom memories on this device?", "Clear saved memories",
                W.MessageBoxButton.YesNo, W.MessageBoxImage.Warning, W.MessageBoxResult.No) != W.MessageBoxResult.Yes) return;
            try { service.Memory.Clear(); ReloadMemories(); RefreshState(); }
            catch (Exception ex) { transferStatus.Text = "Could not clear memory. " + ex.GetType().Name; }
        }));
        runtimeButtons.Children.Add(Btn("Verify model", () => _ = VerifyModelAsync()));
        foreach (WC.Button b in modelButtons.Children) b.Margin = new W.Thickness(0, 0, 6, 6);
        memoryPage.Children.Add(modelButtons);
        runtimePage.Children.Add(Text("All core intelligence runs locally. Conversation history and learned profiles stay in %LOCALAPPDATA%\\WinXotic\\Intelligence. Disabling Intelligence does not disable normal WinXotic controls.", 12, "#A8BBD2"));
        foreach (WC.Button button in runtimeButtons.Children) button.Margin = new W.Thickness(0, 0, 6, 6);
        runtimePage.Children.Add(runtimeButtons);
        var tabs = new WC.WrapPanel { Margin = new W.Thickness(0, 0, 0, 12) };
        WC.DockPanel.SetDock(tabs, WC.Dock.Top);
        layout.Children.Add(tabs);
        var scroll = new WC.ScrollViewer { VerticalScrollBarVisibility = WC.ScrollBarVisibility.Auto, Content = panel, Focusable = false };
        layout.Children.Add(scroll);
        foreach (var (name, page) in new[] { ("Personality", panel), ("General", general), ("Voice", voicePage), ("Memory", memoryPage), ("Runtime", runtimePage) })
        {
            var tab = Btn(name, () =>
            {
                scroll.Content = page;
                scroll.ScrollToTop();
                foreach (WC.Button item in tabs.Children)
                    item.Background = Brush(item.Tag == page ? "#18536A" : "#122036");
            });
            tab.Tag = page;
            tab.MinHeight = 38;
            tab.Margin = new W.Thickness(0, 0, 5, 4);
            tab.Background = Brush(page == panel ? "#18536A" : "#122036");
            tabs.Children.Add(tab);
        }
        return new WC.Border
        {
            Background = Brush("#FF080D19"), BorderBrush = Brush("#26364D"), BorderThickness = new W.Thickness(1),
            CornerRadius = new W.CornerRadius(14), Padding = new W.Thickness(22), Visibility = W.Visibility.Collapsed, Child = layout
        };
    }

    private void AddCheck(WC.StackPanel panel, string key, string label, Func<bool> get, Action<bool> set)
    {
        var check = new WC.CheckBox { Content = label, Foreground = Brush("#EAF6FF"), FontSize = 14, Margin = new W.Thickness(0, 4, 0, 4) };
        void Change(bool value)
        {
            if (loadingSettings) return;
            set(value);
            if (key == "spoken")
            {
                if (!value) service.Speech.Stop();
                SyncSpeechPreference();
                RefreshState();
                return;
            }
            ApplySettingsChange();
        }
        check.Checked += (_, _) => Change(true);
        check.Unchecked += (_, _) => Change(false);
        settingChecks[key] = check;
        panel.Children.Add(check);
    }

    private void AddSlider(WC.StackPanel panel, string key, string label, double min, double max, double step, Func<int> get, Action<int> set, Func<int, string> format)
    {
        var row = new WC.StackPanel { Margin = new W.Thickness(0, 4, 0, 4) };
        var value = Text(format(get()), 13, "#80E9FF");
        var head = new WC.DockPanel();
        WC.DockPanel.SetDock(value, WC.Dock.Right); head.Children.Add(value);
        head.Children.Add(Text(label, 14, "#EAF6FF"));
        row.Children.Add(head);
        var slider = new WC.Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step, TickFrequency = step, IsSnapToTickEnabled = true, Margin = new W.Thickness(0, 4, 0, 0) };
        slider.ValueChanged += (_, _) =>
        {
            int v = (int)Math.Round(slider.Value);
            value.Text = format(v);
            if (!loadingSettings)
            {
                set(v);
                if (key is "expression" or "humor" or "sarcasm" or "timeout" or "silence" or "micgain" or "historydays" or "rate" or "volume")
                {
                    settingsDelay?.Cancel();
                    settingsDelay?.Dispose();
                    settingsDelay = new CancellationTokenSource();
                    _ = SyncSettingsAsync(settingsDelay.Token);
                }
                else ApplySettingsChange();
            }
        };
        settingSliders[key] = slider;
        row.Children.Add(slider);
        panel.Children.Add(row);
    }

    private CancellationTokenSource? settingsDelay;
    private async Task SyncSettingsAsync(CancellationToken token)
    {
        try
        {
            await Task.Delay(450,token);
            AppConfig.Flush();
            if (AxiomBridge.RemoteActive)
                await Task.Run(() => AxiomBridge.Send("apply_settings"),token);
            else if (service.IsConversationActive) service.RestartConversation();
        }
        catch(OperationCanceledException) { }
        catch(Exception ex) { Logger.Capture("Axiom settings sync",ex); }
    }

    private void ApplySettingsChange()
    {
        IntelligenceSettings.ApplyToState();
        if (!loadingSettings)
        {
            if (AxiomBridge.RemoteActive)
            {
                AppConfig.Flush();
                QueueSync();
            }
            else if (!IntelligenceSettings.Enabled || !IntelligenceSettings.VoiceCommands)
                service.StopConversation(IntelligenceSettings.Enabled ? "Voice commands are off" : "Axiom disabled");
            else if (!IntelligenceSettings.MicrophoneEnabled)
                service.StopConversation("Microphone muted");
            else if (service.BackgroundHostActive || service.IsConversationActive)
                service.StartConversation();
        }
        service.NotifyChanged();
        RefreshState();
    }

    private void LoadSettings()
    {
        loadingSettings = true;
        try
        {
            SetCheck("games",IntelligenceSettings.GamingContext);
            SetSlider("expression",IntelligenceSettings.Expression);
            SetSlider("humor",IntelligenceSettings.Humor);
            SetSlider("sarcasm",IntelligenceSettings.Sarcasm);
            if(modelCombo != null) modelCombo.SelectedIndex=IntelligenceSettings.ModelChoice switch {"gemma"=>1,"qwen"=>2,_=>0};
            if(microphoneCombo != null)
            {
                microphoneCombo.Items.Clear();
                microphoneCombo.Items.Add("Automatic · physical mic, no call audio");
                var input = IntelligenceSettings.MicrophoneEndpoint;
                int selected = 0;
                try
                {
                    foreach(var item in MicrophoneCapture.Inputs())
                    {
                        int index = microphoneCombo.Items.Add(item);
                        if(item.Id.Equals(input, StringComparison.OrdinalIgnoreCase)) selected = index;
                    }
                }
                catch(Exception ex){Logger.Capture("Axiom audio devices",ex);}
                if(selected == 0 && !string.IsNullOrEmpty(input))
                    selected = microphoneCombo.Items.Add(new MicrophoneCapture.MicChoice(input, "Saved mic unavailable · safe default only", -1));
                microphoneCombo.SelectedIndex = selected;
            }
            SetCheck("welcome", IntelligenceSettings.Welcome); SetCheck("quiet", IntelligenceSettings.Quiet);
            SetSlider("historydays", IntelligenceSettings.HistoryDays);
            SetCheck("enabled", IntelligenceSettings.Enabled); SetCheck("learn", IntelligenceSettings.LearnPreferences); SetCheck("memory", IntelligenceSettings.MemoryEnabled); SetCheck("download", IntelligenceSettings.AllowModelDownload); SetCheck("voice", IntelligenceSettings.VoiceCommands);
            SetCheck("spoken", IntelligenceSettings.SpokenResponses); SetCheck("neural", IntelligenceSettings.UseNeuralVoice);             SetCheck("continuous", IntelligenceSettings.HandsFree); SetCheck("followups", IntelligenceSettings.ChatFollowups); SetCheck("wake", IntelligenceSettings.WakeWord);
            SetCheck("interrupt", IntelligenceSettings.InterruptWhileSpeaking); SetCheck("mic", IntelligenceSettings.MicrophoneEnabled); SetCheck("background", IntelligenceSettings.BackgroundHost); SetCheck("noise", IntelligenceSettings.NoiseSuppression);
            SetCheck("adaptive", IntelligenceSettings.AdaptivePerformance); SetCheck("library", IntelligenceSettings.LibraryManagement);
            SetCheck("diagnostics", IntelligenceSettings.AutomaticDiagnostics); SetCheck("suspend", IntelligenceSettings.SuspendDuringGame);
            SetCheck("motion", IntelligenceSettings.ReducedMotion);
            SetSlider("intensity", IntelligenceSettings.AnimationIntensityPercent); SetSlider("volume", IntelligenceSettings.SpeechVolume);
            SetSlider("rate", IntelligenceSettings.SpeechRate); SetSlider("silence", IntelligenceSettings.EndOfSpeechSilenceMs); SetSlider("micgain", IntelligenceSettings.MicSensitivity); SetSlider("timeout", IntelligenceSettings.ConversationTimeoutSeconds);
            if (voiceCombo != null)
            {
                var current = NeuralVoiceCatalog.Get(IntelligenceSettings.VoiceName);
                voiceCombo.SelectedItem = voiceCombo.Items.Cast<VoiceDescriptor>().FirstOrDefault(v => v.Id == current.Id) ?? voiceCombo.Items.Cast<VoiceDescriptor>().FirstOrDefault();
                if (voiceDescription != null) voiceDescription.Text = current.Description + $" ({current.Gender}, {current.Accent})";
            }
            if (personalityCombo != null)
            {
                var current = AxiomPersonalities.Get(IntelligenceSettings.Personality);
                personalityCombo.SelectedItem = personalityCombo.Items.Cast<PersonalityPreset>().FirstOrDefault(p => p.Id == current.Id) ?? personalityCombo.Items.Cast<PersonalityPreset>().FirstOrDefault();
            }
            if (backendCombo != null)
            {
                string backend = (IntelligenceSettings.Backend ?? "auto").ToLowerInvariant();
                backendCombo.SelectedItem = backendCombo.Items.Contains(backend) ? backend : "auto";
            }
            RefreshRuntimeChat();
        }
        finally { loadingSettings = false; }
    }

    private void SetCheck(string key, bool value) { if (settingChecks.TryGetValue(key, out var c)) c.IsChecked = value; }
    private void SetSlider(string key, int value) { if (settingSliders.TryGetValue(key, out var s)) s.Value = value; }

    private string? lastRuntimeChat;
    private void RefreshRuntimeChat()
    {
        if (settingsModelText == null) return;
        lastRuntimeChat = service.ChatStatus;
        settingsModelText.Text = $"Local chat · {lastRuntimeChat}. Unloads after {IntelligenceSettings.AutoUnloadSeconds} s idle. Voice commands work independently.";
    }

    private async Task LoadModelAsync()
    {
        if (settingsModelText != null) settingsModelText.Text = "Loading local model...";
        bool ok = await service.LoadModelAsync();
        if (settingsModelText != null) settingsModelText.Text = ok ? $"Local chat · {service.ChatStatus}" : "Load failed · " + service.ChatStatus;
        RefreshState();
    }

    private async Task VerifyModelAsync()
    {
        if (settingsModelText != null) settingsModelText.Text = "Verifying model...";
        try
        {
            var result = await Task.Run(() =>
            {
                bool good = ModelProvisioner.Verify(service.Llm.ModelPath, out string hash);
                return (good, hash);
            });
            service.Add("assistant", result.good ? "Model checksum verified." : "Model checksum mismatch or file missing: " + result.hash, "model", result.good);
        }
        catch (Exception ex) { service.Add("assistant", "Model verification failed: " + ex.Message, "model", false); }
        RefreshState();
    }

    private async Task PreviewVoiceAsync()
    {
        if (voiceCombo?.SelectedItem is not VoiceDescriptor voice) return;
        if (voiceStatusText != null) voiceStatusText.Text = $"Generating preview with {voice.Name}...";
        var result = await service.Speech.PreviewVoiceAsync(voice.Id, "Hey! I am Axiom. This is how I sound when I help you with WinXotic Genesis.");
        if (voiceStatusText != null)
            voiceStatusText.Text = result.Played ? $"Preview played: {voice.Name}." : "Preview failed: " + (result.Error ?? "unknown error");
        RefreshState();
    }

    private static WC.TextBlock Text(string text, double size, string color, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = Brush(color), FontWeight = bold ? W.FontWeights.SemiBold : W.FontWeights.Normal,
        TextWrapping = W.TextWrapping.Wrap
    };

    private static WC.Button Btn(string label, Action action, bool accent = false)
    {
        var button = new WC.Button
        {
            Content = label, FontSize = 13, Padding = new W.Thickness(12, 7, 12, 7), Cursor = WIn.Cursors.Hand,
            Background = Brush(accent ? "#1B4A5C" : "#121D30"), Foreground = Brush(accent ? "#E8FFFF" : "#EAF6FF"),
            BorderBrush = Brush(accent ? "#80E9FF" : "#26364D"), BorderThickness = new W.Thickness(1)
        };
        button.Click += (_, _) => action();
        return button;
    }

    private static WM.Brush Brush(string hex) => new WM.SolidColorBrush((WM.Color)WM.ColorConverter.ConvertFromString(hex));
}
