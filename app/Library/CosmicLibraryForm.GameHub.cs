using GHelper.UI;

namespace GHelper.Library;

internal sealed partial class CosmicLibraryForm
{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal string? InitialGamePath { get; init; }
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
    internal bool LaunchInitialGame { get; init; }
    private Control? consoleReturnFocus;
    private bool consoleFocusCaptured;
    private Action? consoleBack;

    private void ShowConsolePanel(string name, string message, params Button[] actions)
    {
        if (!consoleFocusCaptured)
        {
            consoleReturnFocus = FindFocusedControl(this);
            consoleFocusCaptured = true;
        }
        consoleBack = CloseConsolePanel;
        RestoreBrowsing(false);
        ClearConsoleBackdrop();
        trailer.Suspend();
        foreach (Control child in consolePrompt.Controls.Cast<Control>().ToArray()) child.Dispose();

        var stack = new TableLayoutPanel
        {
            ColumnCount = 2, RowCount = 4, BackColor = consolePrompt.BackColor,
            Padding = new Padding(LibraryPixels(22)), AccessibleName = name
        };
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LibraryPixels(96)));
        stack.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, LibraryPixels(96)));
        stack.RowStyles.Add(new RowStyle(SizeType.Absolute, LibraryPixels(68)));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 45));
        stack.RowStyles.Add(new RowStyle(SizeType.Percent, 52));
        var mark = new PictureBox
        {
            Image = WinXoticBrand.AppIcon.ToBitmap(), Width = LibraryPixels(72), Height = LibraryPixels(72),
            SizeMode = PictureBoxSizeMode.Zoom, AccessibleName = "WinXotic crown"
        };
        mark.Disposed += (_, _) => mark.Image?.Dispose();
        var heading = new CosmicHeading
        {
            Text = name, ForeColor = CosmicAccent, Dock = DockStyle.Fill, AutoEllipsis = true,
            Font = CosmicTypography.Heading(26)
        };
        heading.Disposed += (_, _) => heading.Font.Dispose();
        var body = new LibraryScrollSurfaces.Description
        {
            AccessibleName = name + " information", TabStop = false, Visible = !launching,
            Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, BorderStyle = BorderStyle.None, Dock = DockStyle.Fill,

            BackColor = consolePrompt.BackColor, ForeColor = Color.White, Font = CosmicTypography.Description,
            Text = message.ReplaceLineEndings(Environment.NewLine)
        };
        var row = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoScroll = true,
            AutoScrollMargin = new Size(0, actions.FirstOrDefault()?.Margin.Top ?? 0)
        };
        HiddenScrollbars.Attach(row);
        row.Controls.AddRange(actions);
        var pageHint = new Label
        {
            Text = "LB / RB   or   PgUp / PgDn    Scroll details",
            Visible = false, Dock = DockStyle.Fill, ForeColor = CosmicAccent,
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true
        };
        void UpdateHint(object? sender, EventArgs e)
        {
            if (!pageHint.IsDisposed && !body.IsDisposed) pageHint.Visible = body.CanPage;
        }
        body.SizeChanged += UpdateHint;
        body.VisibleChanged += UpdateHint;
        stack.Controls.Add(mark, 0, 0);
        stack.Controls.Add(pageHint, 1, 0);
        stack.Controls.Add(heading, 0, 1);
        stack.Controls.Add(body, 0, 2);
        stack.Controls.Add(row, 0, 3);
        stack.SetColumnSpan(heading, 2);
        stack.SetColumnSpan(body, 2);
        stack.SetColumnSpan(row, 2);
        void PositionContent()
        {
            int inset = LibraryPixels(24);
            int width = Math.Min(consolePrompt.ClientSize.Width - inset * 2,
                Math.Max(LibraryPixels(620), consolePrompt.ClientSize.Width * 5 / 8));
            stack.Bounds = new Rectangle(inset, inset, Math.Max(0, width),
                Math.Max(0, consolePrompt.ClientSize.Height - inset * 2));
        }
        consolePrompt.Controls.Add(stack);
        stack.HandleCreated += (_, _) => ScreenNavigation.SetSurfaceOpacity(stack, 174);
        ScreenNavigation.SetSurfaceOpacity(stack, 174);
        consolePrompt.SizeChanged += Reflow;
        stack.Disposed += (_, _) => consolePrompt.SizeChanged -= Reflow;
        void Reflow(object? sender, EventArgs args) => PositionContent();
        consolePrompt.Visible = true;
        PositionContent();
        consolePrompt.BringToFront();
        UpdateHint(null, EventArgs.Empty);
        actions.FirstOrDefault(button => button.Enabled)?.Focus();
    }

    private void MoveConsoleAction(int direction)
    {
        var focus = FindFocusedControl(consolePrompt);
        if (focus == null && ActiveControl is Button button && consolePrompt.Contains(button))
            focus = button;
        if (!ControllerNavigation.Adjust(focus, direction))
            ControllerNavigation.Move(consolePrompt, focus, direction);
    }

    private void ActivateConsoleAction()
    {
        // A mouse click on the description, or a disabled Watch button, may have
        // taken focus off the actions. Re-enter the panel without starting a game.
        if (FindFocusedControl(consolePrompt) is Button button && button.Enabled)
            ControllerNavigation.Activate(button);
        else ControllerNavigation.FocusFirst(consolePrompt);
    }

    private bool HandleConsoleKey(Keys keys)
    {
        switch (keys)
        {
            case Keys.PageUp:
            case Keys.PageDown:
                PageConsoleDescription(keys == Keys.PageDown);
                return true;
            case Keys.Enter:
                ActivateConsoleAction();
                return true;
            case Keys.Tab:
            case Keys.Shift | Keys.Tab:
                consolePrompt.SelectNextControl(FindFocusedControl(consolePrompt),
                    keys == Keys.Tab, true, true, true);
                return true;
        }
        int direction = keys switch { Keys.Left => 4, Keys.Right => 8, Keys.Up => 1, Keys.Down => 2, _ => 0 };
        if (direction == 0) return false;
        MoveConsoleAction(direction);
        return true;
    }

    private void PageConsoleDescription(bool forward)
    {
        if (!consolePrompt.Visible || launching) return;
        var stack = consolePrompt.Controls.OfType<TableLayoutPanel>().FirstOrDefault();
        stack?.Controls.OfType<LibraryScrollSurfaces.Description>().FirstOrDefault()?.Page(forward);
    }

    private bool HandleConsoleShoulders(ushort input, int pressed)
    {
        if ((input & 0x0300) == 0) return false;
        // Block chords from triggering a focused launch or power command while reading.
        if (input == pressed && pressed is 0x0100 or 0x0200)
            PageConsoleDescription(pressed == 0x0200);
        return true;
    }

    private void ClearConsoleBackdrop()
    {
        var background = consolePrompt.BackgroundImage;
        consolePrompt.BackgroundImage = null;
        background?.Dispose();
    }

    private static Control? FindFocusedControl(Control container)
    {
        if (container.Focused) return container;
        foreach (Control child in container.Controls)
            if (child.ContainsFocus) return FindFocusedControl(child);
        return null;
    }

    private void CloseConsolePanel()
    {
        consoleBack = null;
        consolePrompt.Hide();
        ClearConsoleBackdrop();
        foreach (Control child in consolePrompt.Controls.Cast<Control>().ToArray()) child.Dispose();
        var focus = consoleReturnFocus;
        consoleReturnFocus = null;
        consoleFocusCaptured = false;
        if (focus?.CanFocus == true) focus.Focus();
        else if (Current != null) Select(selected, true);
        RestoreBrowsing(true);
    }

    // Home passes a path for Details or Play. Ordinary browsing leaves it empty.
    private bool ShowRequestedDetails(bool matched)
    {
        if (!matched || LaunchInitialGame || string.IsNullOrWhiteSpace(InitialGamePath) ||
            launching || Current?.Path.Equals(InitialGamePath, StringComparison.OrdinalIgnoreCase) != true) return false;
        OpenGameHub();
        return true;
    }

    private void OpenGameHub()
    {
        if (Current is not { } game || launching) return;
        var state = library.Get(game.Path);

        bool StillSelected() => !closing && !launching && !IsDisposed &&
            Current?.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase) == true;
        Button launchButton = Button("Play game", async () =>
        {
            CloseConsolePanel();
            if (StillSelected()) await LaunchSelectedAsync();
        }, 0, primary: true);
        launchButton.Enabled = play.Enabled;
        Button videoButton = Button("Watch trailer", () =>
        {
            // Closing can change selection or release the panel while the queue finishes.
            if (!StillSelected() || TrailerFor(game).Path == null) { UpdateTrailerAction(); return; }
            CloseConsolePanel();
            if (!StillSelected()) return;
            trailersPaused = false;
            trailer.PlaySelected(TrailerFor(game), library.Get(game.Path).Metadata);
        }, 6);
        void UpdateVideo()
        {
            if (videoButton.IsDisposed) return;
            var plan = StillSelected() ? TrailerFor(game) : default;
            videoButton.Enabled = plan.Path != null;
            videoButton.Text = videoButton.AccessibleName = plan.Micro ? "Watch micro trailer" : "Watch trailer";
        }
        TrailerActionUpdated += UpdateVideo;
        videoButton.Disposed += (_, _) => TrailerActionUpdated -= UpdateVideo;
        UpdateVideo();
        ShowConsolePanel(game.Name, DescribeGame(game, state),
            launchButton, videoButton, Button("Media & micro trailers", () =>
            {
                CloseConsolePanel();
                ShowGameMenu(game, gameHub, Point.Empty);
            }, 6),
            Button("Save Sync", () =>
            {
                using var page = new SaveSyncPage(game.Path, game.Name);
                ScreenNavigation.Show(this, page);
            }, 4),
            Button(state.Favorite ? "Remove favorite" : "Add favorite", () =>
            {
                CloseConsolePanel();
                if (StillSelected()) ToggleFavorite();
            }, 3), Button("Back", CloseConsolePanel, 7));
    }
}
