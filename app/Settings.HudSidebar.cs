using GHelper.UI;
using System.Text.Json;

namespace GHelper;

public partial class SettingsForm
{
    private const string SidebarLayoutKey = "cosmic_sidebar_layout";
    private sealed record SidebarEntry(HudPage Page, string Name, HudGlyph Icon, HudSidebarButton Button);
    private readonly List<SidebarEntry> sidebarEntries = [];
    private Action? arrangeSidebar;

    private void RestoreDefaultSidebarLayout() => SaveSidebarLayout(SidebarDefaults());

    private void SaveSidebarLayout(List<SidebarItem> items)
    {
        bool saved = CommitSidebarPreference(SidebarLayoutKey, JsonSerializer.Serialize(items));
        ApplySidebarLayout();
        if (!saved) ScreenNavigation.Message(this, "Sidebar order was not saved. The previous layout is active. Check storage and permissions.", "Sidebar");
    }

    private void EnableSidebarReordering(Panel rail)
    {
        SidebarEntry[] ordered = [];
        var menu = new ContextMenuStrip();
        var toggle = menu.Items.Add("Lock Sidebar Dragging");
        toggle.Click += (_, _) =>
        {
            if (!ToggleSidebarDragLock()) ScreenNavigation.Message(this, "The drag lock was not changed. Check storage and permissions.", "Sidebar");
        };
        menu.Opening += (_, _) => toggle.Text = sidebarDraggingLocked ? "Unlock Sidebar Dragging" : "Lock Sidebar Dragging";
        menu.Items.Add("Move Up", null, (_, _) => MoveSidebarFromMenu(-1));
        menu.Items.Add("Move Down", null, (_, _) => MoveSidebarFromMenu(1));
        menu.Items.Add("Show or Hide Optional Icons", null, (_, _) => EditSidebarLayout());
        menu.Items.Add("Restore Default Sidebar Layout", null, (_, _) => RestoreDefaultSidebarLayout());
        rail.ContextMenuStrip = menu;

        var timer = new System.Windows.Forms.Timer { Interval = 16 };
        SidebarEntry? moving = null;
        RButton? marker = null;
        int originalIndex = -1, insertionIndex = -1, grabOffset = 0;
        Point pointer = default;

        void MoveSidebarFromMenu(int direction)
        {
            var entry = sidebarEntries.FirstOrDefault(item => item.Button == menu.SourceControl);
            if (entry == null) return;
            int index = Array.IndexOf(ordered, entry);
            int target = index + direction;
            if (index < 0 || target < 0 || target >= ordered.Length) return;
            MoveSidebar(entry.Page, ordered[target].Page, direction > 0);
        }

        int[] positions = [];
        long lastFrame = 0;
        int[] Slots()
        {
            if (positions.Length != ordered.Length) positions = new int[ordered.Length];
            var slots = positions;
            int height = 0;
            foreach (var entry in ordered) height += entry.Button.Height;
            int gap = Math.Max(0, rail.ClientSize.Height - height);
            for (int i = 0, top = 0; i < ordered.Length; i++)
            {
                // Leave the two bottom slots in their original positions when the rail is taller than its icons.
                if (i == ordered.Length - 2) top += gap;
                slots[i] = top;
                top += ordered[i].Button.Height;
            }
            return slots;
        }

        void SetMarker(RButton? button, bool after = false)
        {
            if (marker == button && (marker == null || marker.HudInsertionAfter == after)) return;
            if (marker != null)
            {
                marker.HudInsertionAfter = null;
                marker.Invalidate();
            }
            marker = button;
            if (marker == null) return;
            marker.HudInsertionAfter = after;
            marker.Invalidate();
        }

        int ScrollDirection()
        {
            if (moving == null || !rail.ClientRectangle.Contains(pointer) || !rail.VerticalScroll.Visible) return 0;
            int edge = Math.Min(moving.Button.Height / 2, rail.ClientSize.Height / 4);
            int scroll = -rail.AutoScrollPosition.Y;
            if (pointer.Y < edge && scroll > 0) return -1;
            return pointer.Y >= rail.ClientSize.Height - edge && scroll < rail.AutoScrollMinSize.Height - rail.ClientSize.Height ? 1 : 0;
        }

        void Arrange(bool animate)
        {
            if (ordered.Length == 0) { timer.Stop(); return; }
            var slots = Slots();
            int scroll = rail.AutoScrollPosition.Y;
            int width = rail.ClientSize.Width;
            bool smooth = animate && !GHelper.Library.CosmicLibraryForm.ReduceMotion;
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            double elapsed = lastFrame == 0 ? 16 : System.Diagnostics.Stopwatch.GetElapsedTime(lastFrame, now).TotalMilliseconds;
            double fraction = 1 - Math.Pow(.68, Math.Clamp(elapsed, 1, 100) / 16);
            bool settling = false;
            for (int i = 0; i < ordered.Length; i++)
            {
                // Map the preview position to the source without rebuilding a list per event.
                int source = i;
                if (moving != null && insertionIndex >= 0)
                {
                    if (i == insertionIndex) source = originalIndex;
                    else if (i >= originalIndex && i < insertionIndex) source++;
                    else if (i > insertionIndex && i <= originalIndex) source--;
                }
                var button = ordered[source].Button;
                int top = slots[i] + scroll;
                if (moving?.Button == button)
                {
                    int min = Math.Min(0, top);
                    int max = Math.Max(min, rail.ClientSize.Height - button.Height);
                    top = Math.Clamp(pointer.Y - grabOffset, min, max);
                }
                else if (smooth && button.Top != top)
                {
                    int distance = top - button.Top;
                    int step = Math.Sign(distance) * Math.Max(1, (int)Math.Ceiling(Math.Abs(distance) * fraction));
                    top = button.Top + step;
                    settling |= step != distance;
                }
                if (button.Top != top || button.Width != width || button.Left != 0)
                    button.SetBounds(0, top, width, button.Height);
            }
            bool keepRunning = settling || ScrollDirection() != 0;
            lastFrame = keepRunning ? now : 0;
            timer.Enabled = keepRunning && rail.Visible;
        }

        void Preview(Point client)
        {
            pointer = client;
            int next = -1;
            if (rail.ClientRectangle.Contains(pointer))
            {
                var slots = Slots();
                int center = pointer.Y - rail.AutoScrollPosition.Y - grabOffset + moving!.Button.Height / 2;
                next = originalIndex;
                while (next > 0 && center <= slots[next - 1] + ordered[next - 1].Button.Height / 2) next--;
                while (next < ordered.Length - 1 && center >= slots[next + 1] + ordered[next + 1].Button.Height / 2) next++;
            }
            insertionIndex = next;
            SetMarker(next < 0 || next == originalIndex ? null : ordered[next].Button, next > originalIndex);
        }

        timer.Tick += (_, _) =>
        {
            if (moving != null && rail.ClientRectangle.Contains(pointer) && rail.VerticalScroll.Visible)
            {
                int edge = Math.Min(moving.Button.Height / 2, rail.ClientSize.Height / 4);
                int direction = ScrollDirection();
                if (direction != 0)
                {
                    int scroll = Math.Clamp(-rail.AutoScrollPosition.Y + direction * Math.Max(1, edge / 3), 0,
                        Math.Max(0, rail.AutoScrollMinSize.Height - rail.ClientSize.Height));
                    if (scroll != -rail.AutoScrollPosition.Y) rail.AutoScrollPosition = new Point(0, scroll);
                    Preview(pointer);
                }
            }
            Arrange(true);
        };

        arrangeSidebar = () =>
        {
            ordered = LoadSidebarLayout().Where(item => !item.Hidden)
                .Select(item => sidebarEntries.First(entry => entry.Page == item.Page)).ToArray();
            rail.AutoScrollMinSize = new Size(0, ordered.Sum(entry => entry.Button.Height));
            Arrange(false);
        };
        rail.VisibleChanged += (_, _) =>
        {
            if (!rail.Visible)
            {
                timer.Stop();
                moving?.Button.EndReorder?.Invoke(null);
            }
            else Arrange(false);
        };
        rail.SizeChanged += (_, _) => Arrange(false);
        rail.ClientSizeChanged += (_, _) => Arrange(false);
        rail.Scroll += (_, _) => Arrange(false);
        rail.DpiChangedAfterParent += (_, _) => arrangeSidebar();
        rail.Disposed += (_, _) => { timer.Dispose(); menu.Dispose(); };

        foreach (var entry in sidebarEntries)
        {
            var button = entry.Button;
            button.Dock = DockStyle.None;
            // Width follows the viewport, so these controls contribute only to the panel's vertical scroll extent.
            button.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            if (button.ContextMenuStrip == null) button.ContextMenuStrip = menu;
            button.CanReorder = () => !sidebarDraggingLocked && moving == null;
            button.BeginReorder = start =>
            {
                int index = Array.IndexOf(ordered, entry);
                if (index < 0) return;
                moving = entry;
                originalIndex = insertionIndex = index;
                pointer = rail.PointToClient(start);
                grabOffset = Math.Clamp(pointer.Y - button.Top, 0, button.Height - 1);
                button.HudDropHighlighted = true;
                button.BringToFront();
                button.Invalidate();
            };
            button.PreviewReorder = point =>
            {
                if (moving != entry) return;
                int before = insertionIndex;
                Preview(rail.PointToClient(point));
                // Pointer events can arrive faster than the layout timer. Follow the
                // pointer immediately, but settle adjacent tiles only once per tick.
                int upper = Math.Max(0, rail.ClientSize.Height - button.Height);
                int top = Math.Clamp(pointer.Y - grabOffset, 0, upper);
                if (button.Top != top) button.Top = top;
                if (before != insertionIndex || ScrollDirection() != 0)
                {
                    if (GHelper.Library.CosmicLibraryForm.ReduceMotion) Arrange(false);
                    else if (rail.Visible) timer.Start();
                }
            };
            button.EndReorder = point =>
            {
                if (moving != entry) return;
                if (point is { } drop) Preview(rail.PointToClient(drop));
                int target = point == null ? -1 : insertionIndex;
                int from = originalIndex;
                moving = null;
                SetMarker(null);
                button.HudDropHighlighted = false;
                button.Invalidate();
                if (target >= 0 && target != from) MoveSidebar(entry.Page, ordered[target].Page, target > from);
                else Arrange(true);
            };
        }
        ApplySidebarLayout();
    }

    private void MoveSidebar(HudPage source, HudPage destination, bool after)
    {
        if (source == destination) return;
        var items = LoadSidebarLayout();
        var moving = items.FirstOrDefault(item => item.Page == source);
        if (moving == null) return;
        items.Remove(moving);
        int target = items.FindIndex(item => item.Page == destination);
        if (target < 0) return;
        items.Insert(target + (after ? 1 : 0), moving);
        SaveSidebarLayout(items);
    }

    private static bool SidebarRequired(HudPage page) => page is HudPage.Home or HudPage.Quick or HudPage.Settings or
        HudPage.LibraryShortcut or HudPage.PowerMenu;

    private List<SidebarItem> SidebarDefaults() =>
        sidebarEntries.Select(entry => new SidebarItem(entry.Page, entry.Icon)).ToList();

    private List<SidebarItem> LoadSidebarLayout()
    {
        List<SidebarItem> saved = [];
        try
        {
            using var document = JsonDocument.Parse(AppConfig.GetString(SidebarLayoutKey, "[]") ?? "[]");
            if (document.RootElement.ValueKind == JsonValueKind.Array)
                foreach (var row in document.RootElement.EnumerateArray())
                {
                    if (row.ValueKind != JsonValueKind.Object || !row.TryGetProperty("Page", out _)) continue;
                    try { if (row.Deserialize<SidebarItem>() is { } item) saved.Add(item); }
                    catch (JsonException) { Logger.WriteLine("Unreadable sidebar entry skipped."); }
                }
        }
        catch (JsonException) { Logger.WriteLine("Invalid sidebar layout. Showing defaults."); }
        var defaults = SidebarDefaults().ToDictionary(item => item.Page);
        var accepted = new List<SidebarItem>();
        foreach (var item in MergeStreamingEntries(saved))
        {
            if (item == null || !defaults.Remove(item.Page, out var fallback)) continue;
            accepted.Add(item with
            {
                Icon = Enum.IsDefined(item.Icon) && item.Icon != HudGlyph.None ? item.Icon : fallback.Icon,
                Hidden = item.Hidden && !SidebarRequired(item.Page)
            });
        }
        return [.. accepted, .. defaults.Values];
    }

    private void ApplySidebarLayout()
    {
        if (sidebarEntries.FirstOrDefault()?.Button.Parent is not { } rail) return;
        var focused = sidebarEntries.FirstOrDefault(entry => entry.Button.ContainsFocus)?.Button;
        var buttons = sidebarEntries.ToDictionary(entry => entry.Page, entry => entry.Button);
        rail.SuspendLayout();
        try
        {
            int tabIndex = 0;
            foreach (var item in LoadSidebarLayout())
            {
                var button = buttons[item.Page];
                button.Visible = !item.Hidden;
                if (button.HudAppearance is { } appearance)
                    button.HudAppearance = appearance with { Icon = item.Icon };
                button.TabIndex = tabIndex++;
                button.BringToFront();
            }
        }
        finally { rail.ResumeLayout(true); }
        arrangeSidebar?.Invoke();
        if (focused != null && rail is ScrollableControl viewport)
        {
            var target = focused.Visible ? focused : buttons[HudPage.Home];
            target.Focus();
            viewport.ScrollControlIntoView(target);
        }
    }

    private void EditSidebarLayout()
    {
        using var dialog = new RForm { Text = "Customize sidebar", ClientSize = new Size(555, 425), Padding = new Padding(10) };
        var names = sidebarEntries.ToDictionary(entry => entry.Page, entry => entry.Name);
        var items = LoadSidebarLayout();
        var controls = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 105, Padding = new Padding(0, 5, 0, 0) };
        var list = new SidebarDestinationList(controls) { Dock = DockStyle.Fill, IntegralHeight = false, AccessibleName = "Sidebar destinations", AccessibleDescription = "A or Enter opens commands for the selected destination" };
        var icons = new RComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130, AccessibleName = "Selected destination icon" };
        icons.Items.AddRange(Enum.GetValues<HudGlyph>().Where(icon => icon != HudGlyph.None).Cast<object>().ToArray());
        bool rebuilding = false;
        Action? updateButtons = null;
        void Refresh(int index)
        {
            rebuilding = true;
            list.BeginUpdate();
            try
            {
                list.Items.Clear();
                foreach (var item in items) list.Items.Add(names[item.Page] + (item.Hidden ? " · Hidden" : ""));
                list.SelectedIndex = Math.Clamp(index, 0, items.Count - 1);
                icons.SelectedItem = items[list.SelectedIndex].Icon;
            }
            finally { list.EndUpdate(); rebuilding = false; }
            updateButtons?.Invoke();
        }

        void Move(int from, int to)
        {
            if (from < 0 || to < 0 || from >= items.Count || to >= items.Count || from == to) return;
            var item = items[from];
            items.RemoveAt(from);
            items.Insert(to, item);
            Refresh(to);
        }

        Button Action(string label, Action action)
        {
            var button = new RButton { Text = label, AutoSize = true, Height = 33 };
            button.Click += (_, _) => action();
            controls.Controls.Add(button);
            return button;
        }

        int dragging = -1;
        list.MouseDown += (_, e) => { if (e.Button == MouseButtons.Left) dragging = list.IndexFromPoint(e.Location); };
        list.MouseUp += (_, e) =>
        {
            int from = dragging;
            dragging = -1;
            if (e.Button == MouseButtons.Left) Move(from, list.IndexFromPoint(e.Location));
        };
        var up = Action("Move up", () => { Move(list.SelectedIndex, list.SelectedIndex - 1); list.Focus(); });
        var down = Action("Move down", () => { Move(list.SelectedIndex, list.SelectedIndex + 1); list.Focus(); });
        var visibility = Action("Show / hide", () =>
        {
            int index = list.SelectedIndex;
            if (index < 0 || SidebarRequired(items[index].Page)) return;
            items[index] = items[index] with { Hidden = !items[index].Hidden };
            Refresh(index);
        });
        controls.Controls.Add(icons);
        void SelectionChanged()
        {
            int index = list.SelectedIndex;
            up.Enabled = index > 0;
            down.Enabled = index >= 0 && index < items.Count - 1;
            visibility.Enabled = index >= 0 && !SidebarRequired(items[index].Page);
            if (index >= 0) icons.SelectedItem = items[index].Icon;
        }
        list.SelectedIndexChanged += (_, _) =>
        {
            if (rebuilding) return;
            rebuilding = true;
            try { SelectionChanged(); }
            finally { rebuilding = false; }
        };
        icons.SelectedIndexChanged += (_, _) =>
        {
            if (rebuilding || list.SelectedIndex < 0 || icons.SelectedItem is not HudGlyph icon) return;
            int index = list.SelectedIndex;
            items[index] = items[index] with { Icon = icon };
        };
        updateButtons = SelectionChanged;
        Action("Restore defaults", () => { items = SidebarDefaults(); Refresh(0); });
        Action("Save layout", () => dialog.DialogResult = DialogResult.OK);
        dialog.Controls.Add(list);
        dialog.Controls.Add(controls);
        Refresh(0);
        SelectionChanged();
        if (ScreenNavigation.Show(this, dialog) != DialogResult.OK) return;
        SaveSidebarLayout(items);
    }
}
