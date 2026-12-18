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
    private readonly IntelligenceService service = IntelligenceService.Shared;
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

    public IntelligencePanel(bool compact = false)
    {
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
        string status = $"{s.State} · {conversation}";
        if (status != lastStatus) { lastStatus = status; statusText.Text = status; }
        string voice = IntelligenceSettings.VoiceCommands ? "on" : "off";
        string spoken = IntelligenceSettings.SpokenResponses ? "on" : "off";
        string model = $"Model: {service.Llm.Status} · Voice {voice} · Speech {spoken} · Memory {service.Memory.Count} · Routines {service.Routines.Count}";
        string heard = service.LastTranscript != null && service.MicrophoneEnabled ? $" · Heard: \"{(service.LastTranscript.Length > 90 ? service.LastTranscript[..90] + "…" : service.LastTranscript)}\"" : "";
        string modelLine = model + heard;
        if (modelLine != lastModel) { lastModel = modelLine; modelText.Text = modelLine; }
        if (voiceStatusText != null)
        {
            string voiceStatus = $"Speech engine: {SpeechService.EngineStatus} · Listening: {SpeechService.SharedRecognizer.Status} · Voice: {NeuralVoiceCatalog.Get(IntelligenceSettings.VoiceName).Name} · Personality: {AxiomPersonalities.Get(IntelligenceSettings.Personality).Name}";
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
        RefreshState();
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
    private WC.ComboBox? backendCombo;
    private WC.TextBlock? settingsModelText;
    private WC.TextBlock? voiceDescription;
    private WC.TextBlock? voiceStatusText;

    private WC.Border BuildSettings()
    {
        var panel = new WC.StackPanel();
        var head = new WC.DockPanel { Margin = new W.Thickness(0, 0, 0, 12) };
        var close = Btn("Close", () => settingsPanel.Visibility = W.Visibility.Collapsed);
        WC.DockPanel.SetDock(close, WC.Dock.Right); head.Children.Add(close);
        head.Children.Add(Text("Axiom settings", 24, "#F3FAFF", true));
        panel.Children.Add(head);
        panel.Children.Add(Text("Core", 12, "#80E9FF", true));
        AddCheck(panel, "enabled", "Enable Axiom", () => IntelligenceSettings.Enabled, v => IntelligenceSettings.Enabled = v);
        AddCheck(panel, "memory", "Persistent memory", () => IntelligenceSettings.MemoryEnabled, v => IntelligenceSettings.MemoryEnabled = v);
        AddCheck(panel, "download", "Download model when missing", () => IntelligenceSettings.AllowModelDownload, v => IntelligenceSettings.AllowModelDownload = v);
        AddCheck(panel, "voice", "Voice commands", () => IntelligenceSettings.VoiceCommands, v => IntelligenceSettings.VoiceCommands = v);
        AddCheck(panel, "spoken", "Spoken responses", () => IntelligenceSettings.SpokenResponses, v => IntelligenceSettings.SpokenResponses = v);
        AddCheck(panel, "neural", "Use neural voice (Kokoro)", () => IntelligenceSettings.UseNeuralVoice, v => IntelligenceSettings.UseNeuralVoice = v);
        AddCheck(panel, "continuous", "Hands-free conversation (off = push-to-talk)", () => IntelligenceSettings.HandsFree, v => IntelligenceSettings.HandsFree = v);
        AddCheck(panel, "wake", "Wake word “Axiom” (standby until named)", () => IntelligenceSettings.WakeWord, v => { IntelligenceSettings.WakeWord = v; if (service.IsConversationActive) service.RestartConversation(); });
        AddCheck(panel, "interrupt", "Interrupt Axiom by speaking", () => IntelligenceSettings.InterruptWhileSpeaking, v => IntelligenceSettings.InterruptWhileSpeaking = v);
        AddCheck(panel, "mic", "Microphone enabled", () => IntelligenceSettings.MicrophoneEnabled, v => { IntelligenceSettings.MicrophoneEnabled = v; service.SetMicrophoneEnabled(v); });
        AddCheck(panel, "background", "Keep Axiom available in background (no WinXotic window needed)", () => IntelligenceSettings.BackgroundHost, v => { IntelligenceSettings.BackgroundHost = v; if (v && service.BackgroundHostSuppressed) service.ResumeBackgroundHost(); service.ApplyBackgroundSetting(); });
        AddCheck(panel, "noise", "Noise suppression (speech band filter)", () => IntelligenceSettings.NoiseSuppression, v => IntelligenceSettings.NoiseSuppression = v);
        AddCheck(panel, "adaptive", "Adaptive performance", () => IntelligenceSettings.AdaptivePerformance, v => IntelligenceSettings.AdaptivePerformance = v);
        AddCheck(panel, "library", "Intelligent library management", () => IntelligenceSettings.LibraryManagement, v => IntelligenceSettings.LibraryManagement = v);
        AddCheck(panel, "diagnostics", "Automatic diagnostics", () => IntelligenceSettings.AutomaticDiagnostics, v => IntelligenceSettings.AutomaticDiagnostics = v);
        AddCheck(panel, "suspend", "Suspend AI while gaming", () => IntelligenceSettings.SuspendDuringGame, v => IntelligenceSettings.SuspendDuringGame = v);
        AddCheck(panel, "motion", "Reduced motion", () => IntelligenceSettings.ReducedMotion, v => IntelligenceSettings.ReducedMotion = v);
        panel.Children.Add(Text("Voice and animation", 12, "#80E9FF", true));
        AddSlider(panel, "intensity", "Animation intensity", 20, 150, 5, () => IntelligenceSettings.AnimationIntensityPercent, v => IntelligenceSettings.AnimationIntensityPercent = v, v => v + "%");
        AddSlider(panel, "silence", "End-of-speech pause", 400, 3000, 100, () => IntelligenceSettings.EndOfSpeechSilenceMs, v => IntelligenceSettings.EndOfSpeechSilenceMs = v, v => v + " ms");
        AddSlider(panel, "timeout", "End conversation after silence", 5, 120, 5, () => IntelligenceSettings.ConversationTimeoutSeconds, v => IntelligenceSettings.ConversationTimeoutSeconds = v, v => v + " s");
        AddSlider(panel, "micgain", "Microphone sensitivity", 0, 100, 5, () => IntelligenceSettings.MicSensitivity, v => IntelligenceSettings.MicSensitivity = v, v => v + "%");
        AddSlider(panel, "volume", "Speech volume", 0, 100, 5, () => IntelligenceSettings.SpeechVolume, v => IntelligenceSettings.SpeechVolume = v, v => v + "%");
        AddSlider(panel, "rate", "Speech speed", -5, 5, 1, () => IntelligenceSettings.SpeechRate, v => IntelligenceSettings.SpeechRate = v, v => (v >= 0 ? "+" : "") + v);
        var personalityRow = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new W.Thickness(0, 6, 0, 6) };
        personalityRow.Children.Add(Text("Personality", 14, "#EAF6FF"));
        personalityCombo = new WC.ComboBox { Width = 260, Margin = new W.Thickness(12, 0, 0, 0), Background = Brush("#EAF6FF"), Foreground = Brush("#080D19"), DisplayMemberPath = "Name" };
        foreach (var preset in AxiomPersonalities.Presets) personalityCombo.Items.Add(preset);
        personalityCombo.SelectionChanged += (_, _) => { if (!loadingSettings && personalityCombo.SelectedItem is PersonalityPreset preset) IntelligenceSettings.Personality = preset.Id; };
        personalityRow.Children.Add(personalityCombo);
        panel.Children.Add(personalityRow);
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
        panel.Children.Add(voiceRow);
        voiceDescription = Text("", 12, "#A8BBD2"); voiceDescription.Margin = new W.Thickness(0, 0, 0, 4);
        panel.Children.Add(voiceDescription);
        voiceStatusText = Text("", 12, "#A8BBD2"); voiceStatusText.Margin = new W.Thickness(0, 0, 0, 8);
        panel.Children.Add(voiceStatusText);
        var backendRow = new WC.StackPanel { Orientation = WC.Orientation.Horizontal, Margin = new W.Thickness(0, 6, 0, 6) };
        backendRow.Children.Add(Text("Inference backend", 14, "#EAF6FF"));
        backendCombo = new WC.ComboBox { Width = 260, Margin = new W.Thickness(12, 0, 0, 0), Background = Brush("#EAF6FF"), Foreground = Brush("#080D19") };
        backendCombo.Items.Add("auto"); backendCombo.Items.Add("cpu"); backendCombo.Items.Add("vulkan");
        backendCombo.SelectionChanged += (_, _) => { if (!loadingSettings && backendCombo.SelectedItem is string name) IntelligenceSettings.Backend = name; };
        backendRow.Children.Add(backendCombo);
        panel.Children.Add(backendRow);
        panel.Children.Add(Text("Local model", 12, "#80E9FF", true));
        settingsModelText = Text("", 13, "#A8BBD2"); settingsModelText.TextWrapping = W.TextWrapping.Wrap; settingsModelText.Margin = new W.Thickness(0, 4, 0, 8);
        panel.Children.Add(settingsModelText);
        var modelButtons = new WC.WrapPanel();
        modelButtons.Children.Add(Btn("Load model", () => _ = LoadModelAsync(), true));
        modelButtons.Children.Add(Btn("Unload model", () => { service.UnloadModel(); RefreshState(); }));
        modelButtons.Children.Add(Btn("Clear history", () => { service.ClearHistory(); historyPanel.Children.Clear(); RefreshState(); }));
        modelButtons.Children.Add(Btn("Clear learned profiles", () => { service.ClearProfiles(); RefreshState(); }));
        modelButtons.Children.Add(Btn("Export memory", () => { try { string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence", "axiom-memory-export.axiom"); service.Memory.ExportEncrypted(path); service.Add("assistant", "Encrypted memory export saved to " + path, "memory", true); } catch (Exception ex) { service.Add("assistant", "Memory export failed: " + ex.Message, "memory", false); } RefreshState(); }));
        modelButtons.Children.Add(Btn("Import memory", () => { try { string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Intelligence", "axiom-memory-export.axiom"); int n = service.Memory.ImportEncrypted(path); service.Add("assistant", $"Imported {n} memory entries.", "memory", true); } catch (Exception ex) { service.Add("assistant", "Memory import failed: " + ex.Message, "memory", false); } RefreshState(); }));
        modelButtons.Children.Add(Btn("Clear memory", () => { service.Memory.Clear(); RefreshState(); }));
        modelButtons.Children.Add(Btn("Verify model", () => _ = VerifyModelAsync()));
        foreach (WC.Button b in modelButtons.Children) b.Margin = new W.Thickness(0, 0, 6, 6);
        panel.Children.Add(modelButtons);
        panel.Children.Add(Text("All core intelligence runs locally. Conversation history and learned profiles stay in %LOCALAPPDATA%\\WinXotic\\Intelligence. Disabling Intelligence does not disable normal WinXotic controls.", 12, "#A8BBD2"));
        var scroll = new WC.ScrollViewer { VerticalScrollBarVisibility = WC.ScrollBarVisibility.Hidden, Content = panel, Focusable = false };
        return new WC.Border
        {
            Background = Brush("#F7080D19"), BorderBrush = Brush("#26364D"), BorderThickness = new W.Thickness(1),
            CornerRadius = new W.CornerRadius(14), Padding = new W.Thickness(22), Visibility = W.Visibility.Collapsed, Child = scroll
        };
    }

    private void AddCheck(WC.StackPanel panel, string key, string label, Func<bool> get, Action<bool> set)
    {
        var check = new WC.CheckBox { Content = label, Foreground = Brush("#EAF6FF"), FontSize = 14, Margin = new W.Thickness(0, 4, 0, 4) };
        check.Checked += (_, _) => { if (!loadingSettings) { set(true); ApplySettingsChange(); } };
        check.Unchecked += (_, _) => { if (!loadingSettings) { set(false); ApplySettingsChange(); } };
        settingChecks[key] = check;
        panel.Children.Add(check);
    }

    private void AddSlider(WC.StackPanel panel, string key, string label, double min, double max, double step, Func<int> get, Action<int> set, Func<int, string> format)
    {
        var row = new WC.StackPanel { Margin = new W.Thickness(0, 4, 0, 4) };
        var value = Text("", 13, "#80E9FF");
        var head = new WC.DockPanel();
        WC.DockPanel.SetDock(value, WC.Dock.Right); head.Children.Add(value);
        head.Children.Add(Text(label, 14, "#EAF6FF"));
        row.Children.Add(head);
        var slider = new WC.Slider { Minimum = min, Maximum = max, SmallChange = step, LargeChange = step, TickFrequency = step, IsSnapToTickEnabled = true, Margin = new W.Thickness(0, 4, 0, 0) };
        slider.ValueChanged += (_, _) =>
        {
            int v = (int)Math.Round(slider.Value);
            value.Text = format(v);
            if (!loadingSettings) { set(v); ApplySettingsChange(); }
        };
        settingSliders[key] = slider;
        row.Children.Add(slider);
        panel.Children.Add(row);
    }

    private void ApplySettingsChange()
    {
        IntelligenceSettings.ApplyToState();
        if (!loadingSettings)
        {
            if (!IntelligenceSettings.Enabled || !IntelligenceSettings.VoiceCommands)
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
            SetCheck("enabled", IntelligenceSettings.Enabled); SetCheck("memory", IntelligenceSettings.MemoryEnabled); SetCheck("download", IntelligenceSettings.AllowModelDownload); SetCheck("voice", IntelligenceSettings.VoiceCommands);
            SetCheck("spoken", IntelligenceSettings.SpokenResponses); SetCheck("neural", IntelligenceSettings.UseNeuralVoice);             SetCheck("continuous", IntelligenceSettings.HandsFree); SetCheck("wake", IntelligenceSettings.WakeWord);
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
            if (settingsModelText != null)
                settingsModelText.Text = $"Status: {service.Llm.Status}. Backend: {service.Llm.Backend}. Model: {Path.GetFileName(service.Llm.ModelPath)}. Load time: {service.Llm.LoadMs} ms. Loaded only on demand; unloads after {IntelligenceSettings.AutoUnloadSeconds} s idle. Speech: {SpeechService.EngineStatus}.";
        }
        finally { loadingSettings = false; }
    }

    private void SetCheck(string key, bool value) { if (settingChecks.TryGetValue(key, out var c)) c.IsChecked = value; }
    private void SetSlider(string key, int value) { if (settingSliders.TryGetValue(key, out var s)) s.Value = value; }

    private async Task LoadModelAsync()
    {
        if (settingsModelText != null) settingsModelText.Text = "Loading local model...";
        bool ok = await service.LoadModelAsync();
        if (settingsModelText != null) settingsModelText.Text = ok ? $"Model ready. Load time: {service.Llm.LoadMs} ms." : "Model unavailable: " + (service.Llm.LastError ?? service.Llm.Status);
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
