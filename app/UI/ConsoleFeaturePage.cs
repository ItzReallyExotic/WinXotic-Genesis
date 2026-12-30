using System.Drawing.Drawing2D;

namespace GHelper.UI;

// Fullscreen-native feature pages. They render with the same cyan/purple design system as the
// ConsoleHome dashboard and talk to the existing WinXotic services through delegates. No legacy
// HUD control is reparented, stretched or embedded.

internal abstract class FeatureItem
{
    internal string Title = "";
    internal string Icon = "\uE713";
    internal string Hint = "";
}

internal sealed class FeatureAction : FeatureItem
{
    internal string? ShortcutPath;
    internal Action Run = () => { };
    internal Func<string>? Detail;
}

internal sealed class FeatureToggle : FeatureItem
{
    internal Func<bool> Get = () => false;
    internal Action<bool> Set = _ => { };
    internal Func<bool>? IsEnabled;
    internal string OnText = "On";
    internal string OffText = "Off";
}

internal sealed class FeatureChoice : FeatureItem
{
    internal Func<string[]> Options = () => [];
    internal Func<int> GetIndex = () => 0;
    internal Action<int> SetIndex = _ => { };
    internal Func<bool>? IsEnabled;
}

internal sealed class FeatureSlider : FeatureItem
{
    internal int Min, Max, Step = 1;
    internal Func<int> Get = () => 0;
    internal Action<int> Set = _ => { };
    internal Func<int, string>? Format;
    internal Func<bool>? IsEnabled;
}

internal sealed class FeatureValue : FeatureItem
{
    internal Func<string> Get = () => "";
    internal Func<bool>? IsEnabled;
}

internal sealed class FeaturePage
{
    internal string Title = "";
    internal string Subtitle = "";
    internal List<FeatureItem> Items = [];
    internal Func<string>? Status;

    internal FeaturePage Add(params FeatureItem[] items)
    {
        Items.AddRange(items);
        return this;
    }
}

internal sealed class FeatureTile : Button, IDirectionalControl
{
    internal readonly FeatureItem Item;
    private readonly FeaturePageView owner;
    private bool hovered, sliderMouseDown;

    private Bitmap? shortcutIcon;
    internal FeatureTile(FeatureItem item, FeaturePageView owner)
    {
        Item = item;
        this.owner = owner;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        Cursor = Cursors.Hand;
        BackColor = Color.FromArgb(6, 10, 23);
        TabStop = true;
        AccessibleName = item.Title;
        AccessibleDescription = item.Hint;
        if (item is FeatureAction { ShortcutPath: { } path }) ShortcutIcon.Attach(this, path, image => shortcutIcon = image);
        RefreshState();
    }

    internal void RefreshState()
    {
        bool enabled = Item switch
        {
            FeatureAction => true,
            FeatureToggle toggle => toggle.IsEnabled?.Invoke() ?? true,
            FeatureChoice choice => choice.IsEnabled?.Invoke() ?? true,
            FeatureSlider slider => slider.IsEnabled?.Invoke() ?? true,
            FeatureValue value => value.IsEnabled?.Invoke() ?? true,
            _ => true
        };
        if (Enabled != enabled)
        {
            Enabled = enabled;
            TabStop = enabled;
        }
        AccessibleDescription = Description();
        Invalidate();
    }

    private string Description() => Item switch
    {
        FeatureAction action => action.Detail?.Invoke() ?? Item.Hint,
        FeatureToggle toggle => (toggle.Get() ? toggle.OnText : toggle.OffText) + (Item.Hint.Length > 0 ? " - " + Item.Hint : ""),
        FeatureChoice choice => CurrentOption(choice) + (Item.Hint.Length > 0 ? " - " + Item.Hint : ""),
        FeatureSlider slider => FormatSlider(slider, slider.Get()) + (Item.Hint.Length > 0 ? " - " + Item.Hint : ""),
        FeatureValue value => value.Get() + (Item.Hint.Length > 0 ? " - " + Item.Hint : ""),
        _ => Item.Hint
    };

    private static string[] OptionsOf(FeatureChoice choice)
    {
        try { return choice.Options(); }
        catch { return []; }
    }

    private static string CurrentOption(FeatureChoice choice)
    {
        var options = OptionsOf(choice);
        int index;
        try { index = choice.GetIndex(); }
        catch { return "Unavailable"; }
        if (options.Length == 0 || index < 0 || index >= options.Length) return "Unavailable";
        return options[index];
    }

    private static string FormatSlider(FeatureSlider slider, int value) =>
        slider.Format?.Invoke(value) ?? value.ToString();

    public bool Adjust(int direction)
    {
        if (!Enabled || direction is not (4 or 8)) return false;
        int delta = direction == 4 ? -1 : 1;
        try
        {
            if (Item is FeatureChoice choice)
            {
                var options = OptionsOf(choice);
                if (options.Length == 0) return true;
                int current = Math.Clamp(choice.GetIndex(), 0, options.Length - 1);
                int next = (current + delta + options.Length) % options.Length;
                choice.SetIndex(next);
                owner.RefreshAll();
                return true;
            }
            if (Item is FeatureSlider slider)
            {
                int step = Math.Max(1, slider.Step);
                int value = Math.Clamp(slider.Get() + delta * step, slider.Min, slider.Max);
                if (value != slider.Get()) slider.Set(value);
                owner.RefreshAll();
                return true;
            }
        }
        catch (Exception ex)
        {
            owner.ReportError(ex);
        }
        return false;
    }

    private void ActivateItem()
    {
        if (!Enabled) return;
        try
        {
            switch (Item)
            {
                case FeatureAction action:
                    action.Run();
                    break;
                case FeatureToggle toggle:
                    toggle.Set(!toggle.Get());
                    break;
                case FeatureChoice choice:
                {
                    var options = OptionsOf(choice);
                    if (options.Length == 0) break;
                    int current = Math.Clamp(choice.GetIndex(), 0, options.Length - 1);
                    choice.SetIndex((current + 1) % options.Length);
                    break;
                }
                case FeatureSlider slider:
                    slider.Set(Math.Clamp(slider.Get() + Math.Max(1, slider.Step), slider.Min, slider.Max));
                    break;
            }
        }
        catch (Exception ex)
        {
            owner.ReportError(ex);
        }
        owner.RefreshAll();
    }

    protected override void OnClick(EventArgs e)
    {
        if (sliderMouseDown)
        {
            sliderMouseDown = false;
            return;
        }
        ActivateItem();
    }

    protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hovered = true; Invalidate(); }
    protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hovered = false; Invalidate(); }
    protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); owner.EnsureVisible(this); Invalidate(); }
    protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left && Item is FeatureSlider slider && Enabled)
        {
            int trackLeft = (int)(18 * owner.Scale);
            int trackRight = Width - (int)(112 * owner.Scale);
            if (trackRight > trackLeft)
            {
                double ratio = Math.Clamp((e.X - trackLeft) / (double)(trackRight - trackLeft), 0, 1);
                int step = Math.Max(1, slider.Step);
                int raw = slider.Min + (int)Math.Round(ratio * (slider.Max - slider.Min));
                int value = Math.Clamp((int)Math.Round((raw - slider.Min) / (double)step) * step + slider.Min, slider.Min, slider.Max);
                try
                {
                    if (value != slider.Get()) slider.Set(value);
                }
                catch (Exception ex) { owner.ReportError(ex); }
                owner.RefreshAll();
                sliderMouseDown = true;
            }
        }
        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var bounds = ClientRectangle;
        if (bounds.Width < 6 || bounds.Height < 6) return;
        float s = owner.Scale;
        bool selected = Focused || hovered;
        Color accent = Focused ? Lilac : selected ? Ice : (TabIndex % 2 == 1 ? Lilac : Ice);
        var frame = new Rectangle(2, 2, Width - 5, Height - 5);
        using (var path = Rounded(frame, 12))
        using (var fill = new LinearGradientBrush(frame,
            Enabled ? (selected ? Color.FromArgb(5, 62, 84) : Color.FromArgb(14, 25, 44)) : Color.FromArgb(11, 16, 27),
            Enabled ? Color.FromArgb(7, 14, 30) : Color.FromArgb(8, 12, 22), 55))
            g.FillPath(fill, path);
        if (selected && Enabled)
        {
            using var glow = new Pen(Color.FromArgb(40, accent), 6);
            using var glowPath = Rounded(frame, 12);
            g.DrawPath(glow, glowPath);
        }
        using (var rim = new LinearGradientBrush(frame, selected && Enabled ? Color.White : Color.FromArgb(46, 68, 95),
            selected && Enabled ? accent : Color.FromArgb(46, 68, 95), 32f))
        using (var pen = new Pen(rim, selected ? 2 : 1))
        using (var outline = Rounded(frame, 12))
            g.DrawPath(pen, outline);

        Color textColor = Enabled ? Color.White : Color.FromArgb(120, 140, 160);
        Color valueColor = !Enabled ? Color.FromArgb(110, 128, 148) : accent;
        int iconBox = (int)(54 * s);
        if (shortcutIcon is { } image) g.DrawImage(image, (int)(14*s), (Height-iconBox)/2, iconBox, iconBox);
        else Write(g, Item.Icon, new Rectangle((int)(14 * s), 0, iconBox, Height),
            Math.Max(14, 26 * s), Enabled ? accent : Color.FromArgb(110, 128, 148), true, true);

        if (Item is FeatureSlider slider)
        {
            int left = (int)(76 * s);
            int right = (int)(104 * s);
            int value = slider.Get();
            Write(g, Item.Title, new Rectangle(left, (int)(8 * s), Width - left - right, (int)(30 * s)),
                Math.Max(12, 18 * s), textColor, false, false, true);
            int trackLeft = (int)(76 * s);
            int trackRight = Width - (int)(112 * s);
            int y = Height * 66 / 100;
            if (trackRight > trackLeft)
            {
                using var track = new Pen(Color.FromArgb(61, 82, 101), Math.Max(4, 10 * s))
                { StartCap = LineCap.Round, EndCap = LineCap.Round };
                g.DrawLine(track, trackLeft, y, trackRight, y);
                double ratio = slider.Max > slider.Min ? (value - slider.Min) / (double)(slider.Max - slider.Min) : 0;
                ratio = Math.Clamp(ratio, 0, 1);
                if (ratio > 0)
                {
                    using var fill = new Pen(Enabled ? accent : Color.FromArgb(110, 128, 148), track.Width)
                    { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    g.DrawLine(fill, trackLeft, y, trackLeft + (int)((trackRight - trackLeft) * ratio), y);
                }
                using var knob = new SolidBrush(Enabled ? Color.White : Color.FromArgb(150, 165, 185));
                float r = Math.Max(6, 9 * s);
                g.FillEllipse(knob, trackLeft + (int)((trackRight - trackLeft) * ratio) - r / 2, y - r / 2, r, r);
            }
            Write(g, FormatSlider(slider, value), new Rectangle(Width - (int)(102 * s), 0, (int)(90 * s), Height),
                Math.Max(12, 18 * s), valueColor, true, false, true);
            return;
        }

        int textLeft = (int)(70 * s);
        int rightInset = Item is FeatureAction ? (int)(38 * s) : (int)(20 * s);
        int textWidth = Math.Max(1, Width - textLeft - rightInset);
        Write(g, Item.Title, new Rectangle(textLeft, (int)(9 * s), textWidth, (int)(28 * s)),
            Math.Max(12, 18 * s), textColor, false, false, true);
        string detail = Description();
        if (detail.Length == 0) detail = Item.Hint;
        Color detailColor = Item is FeatureToggle toggle
            ? (toggle.Get() && Enabled ? Color.SpringGreen : Color.FromArgb(213, 225, 241))
            : Item is FeatureChoice ? valueColor
            : (Item is FeatureValue ? Color.FromArgb(213, 225, 241) : Color.FromArgb(170, 214, 236));
        if (!Enabled) detailColor = Color.FromArgb(110, 128, 148);
        Write(g, detail, new Rectangle(textLeft, Height / 2 + (int)(1 * s), textWidth, Height - Height / 2 - (int)(8 * s)),
            Math.Max(11, 15 * s), detailColor, false, false, false);

        if (Item is FeatureChoice && Enabled)
        {
            Write(g, "\uE76B", new Rectangle(Width - (int)(56 * s), Height / 2, (int)(22 * s), Height / 2 - (int)(8 * s)),
                Math.Max(11, 14 * s), accent, true, true);
            Write(g, "\uE76C", new Rectangle(Width - (int)(34 * s), Height / 2, (int)(22 * s), Height / 2 - (int)(8 * s)),
                Math.Max(11, 14 * s), accent, true, true);
        }
        else if (Item is FeatureAction)
        {
            Write(g, "\uE76C", new Rectangle(Width - (int)(34 * s), 0, (int)(22 * s), Height),
                Math.Max(11, 15 * s), selected ? Color.White : accent, true, true);
        }
        if (Item is FeatureToggle toggle2 && Enabled)
        {
            // A compact switch indicator on the title row.
            int sw = (int)(38 * s), sh = (int)(18 * s);
            var area = new Rectangle(Width - sw - (int)(14 * s), (int)(14 * s), sw, sh);
            bool on = toggle2.Get();
            using var bg = new SolidBrush(on ? Color.FromArgb(32, 174, 138) : Color.FromArgb(38, 50, 72));
            using var path = Rounded(area, sh / 2);
            g.FillPath(bg, path);
            using var knob = new SolidBrush(Color.White);
            int diameter = sh - 4;
            int x = on ? area.Right - diameter - 2 : area.Left + 2;
            g.FillEllipse(knob, x, area.Top + 2, diameter, diameter);
        }
    }

    private static readonly Color Ice = Color.FromArgb(72, 233, 249);
    private static readonly Color Lilac = Color.FromArgb(193, 121, 255);

    private static void Write(Graphics g, string text, Rectangle area, float px, Color color,
        bool centered = false, bool icon = false, bool bold = false)
    {
        using var font = new Font(icon ? "Segoe MDL2 Assets" : bold ? "Segoe UI Semibold" : "Segoe UI",
            Math.Max(8, px), FontStyle.Regular, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, text, font, area, color,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            (centered ? TextFormatFlags.HorizontalCenter : TextFormatFlags.Left));
    }

    internal static GraphicsPath Rounded(Rectangle b, int r)
    {
        int d = Math.Clamp(2 * r, 2, Math.Min(b.Width, b.Height));
        var path = new GraphicsPath();
        path.AddArc(b.X, b.Y, d, d, 180, 90);
        path.AddArc(b.Right - d, b.Y, d, d, 270, 90);
        path.AddArc(b.Right - d, b.Bottom - d, d, d, 0, 90);
        path.AddArc(b.X, b.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }
}

internal sealed class FeaturePageView : Panel, IDirectionalNavigator
{
    internal IReadOnlyList<FeatureTile> Tiles => tiles;
    private readonly FeaturePage page;
    private readonly List<FeatureTile> tiles = [];
    private readonly Panel host;
    private readonly System.Windows.Forms.Timer refresh;
    private string statusText = "";
    private bool disposed;

    internal new float Scale => Math.Max(.7f, Math.Min(1.25f, Math.Min(Width / 1434f, Height / 746f) * 1.15f));

    internal FeaturePageView(FeaturePage page)
    {
        this.page = page;
        SetStyle(ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer |
            ControlStyles.ResizeRedraw | ControlStyles.AllPaintingInWmPaint, true);
        BackColor = Color.FromArgb(6, 10, 23);
        AccessibleName = page.Title;
        AccessibleDescription = page.Subtitle;
        host = new Panel
        {
            BackColor = Color.FromArgb(6, 10, 23),
            AutoScroll = true,
            TabStop = false,
            Location = new Point(0, 42),
            Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right
        };
        HiddenScrollbars.Attach(host);
        host.Resize += (_, _) => LayoutTiles();
        Controls.Add(host);
        foreach (var item in page.Items)
        {
            var tile = new FeatureTile(item, this) { TabIndex = tiles.Count };
            tiles.Add(tile);
            host.Controls.Add(tile);
        }
        refresh = new System.Windows.Forms.Timer { Interval = 700 };
        refresh.Tick += (_, _) => RefreshAll();
        Resize += (_, _) => { host.Bounds = new Rectangle(0, 42, Math.Max(1, Width), Math.Max(1, Height - 42)); LayoutTiles(); Invalidate(); };
        HandleCreated += (_, _) => { LayoutTiles(); refresh.Start(); };
    }

    internal void RefreshAll()
    {
        if (disposed || IsDisposed) return;
        try { statusText = page.Status?.Invoke() ?? ""; }
        catch { statusText = ""; }
        foreach (var tile in tiles) tile.RefreshState();
        Invalidate(new Rectangle(0, 0, Width, 42));
    }

    internal void ReportError(Exception ex)
    {
        statusText = "Could not apply that change: " + ex.Message;
        Invalidate(new Rectangle(0, 0, Width, 42));
    }

    internal void FocusFirst()
    {
        var first = tiles.FirstOrDefault(tile => tile.Enabled && tile.Visible);
        if (first != null)
        {
            first.Focus();
            EnsureVisible(first);
        }
    }

    internal void EnsureVisible(FeatureTile tile)
    {
        if (disposed || host.IsDisposed) return;
        host.ScrollControlIntoView(tile);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var bg = new LinearGradientBrush(ClientRectangle, Color.FromArgb(12, 7, 36), Color.FromArgb(3, 10, 25), 55))
            g.FillRectangle(bg, ClientRectangle);
        float s = Scale;
        Write(g, page.Subtitle, new Rectangle(18, 6, Math.Max(1, Width - 36), 30), Math.Max(11, 15 * s),
            Color.FromArgb(169, 204, 234), false);
        if (statusText.Length > 0)
            Write(g, statusText, new Rectangle(18, 6, Math.Max(1, Width - 36), 30), Math.Max(11, 13 * s),
                Color.FromArgb(72, 233, 249), true);
    }

    private static void Write(Graphics g, string text, Rectangle area, float px, Color color, bool rightAligned)
    {
        using var font = new Font("Segoe UI", Math.Max(8, px), FontStyle.Regular, GraphicsUnit.Pixel);
        TextRenderer.DrawText(g, text, font, area, color,
            TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            (rightAligned ? TextFormatFlags.Right : TextFormatFlags.Left));
    }

    private void LayoutTiles()
    {
        if (disposed || host.IsDisposed || host.ClientSize.Width <= 0) return;
        float s = Scale;
        int pad = (int)(16 * s);
        int gap = (int)(12 * s);
        int fullWidth = Math.Max(120, host.ClientSize.Width - pad * 2);
        int halfWidth = Math.Max(100, (fullWidth - gap) / 2);
        int rowHeight = (int)(88 * s);
        int y = pad;
        int i = 0;
        while (i < tiles.Count)
        {
            var item = tiles[i].Item;
            bool full = item is FeatureSlider or FeatureChoice;
            if (full)
            {
                tiles[i].SetBounds(pad, y, fullWidth, rowHeight);
                y += rowHeight + gap;
                i++;
                continue;
            }
            bool pair = i + 1 < tiles.Count && tiles[i + 1].Item is not (FeatureSlider or FeatureChoice);
            tiles[i].SetBounds(pad, y, pair ? halfWidth : fullWidth, rowHeight);
            if (pair)
            {
                tiles[i + 1].SetBounds(pad + halfWidth + gap, y, halfWidth, rowHeight);
                i += 2;
            }
            else i++;
            y += rowHeight + gap;
        }
        host.AutoScrollMinSize = new Size(0, y + pad);
    }

    public bool Navigate(Control? focused, int direction)
    {
        if (disposed || direction is not (1 or 2 or 4 or 8)) return false;
        if (tiles.Count == 0) return true;
        var current = (focused as FeatureTile) ?? tiles.FirstOrDefault(tile => tile.ContainsFocus) ?? tiles.FirstOrDefault(t => t.Enabled);
        if (current == null) return true;
        if (direction is 4 or 8)
        {
            if (current.Adjust(direction)) return true;
            // Move inside the same visual row for non-adjustable cards.
            int row = RowOf(current);
            var rowTiles = RowTiles(row);
            int index = rowTiles.IndexOf(current);
            int next = index + (direction == 4 ? -1 : 1);
            if (index >= 0 && next >= 0 && next < rowTiles.Count) FocusTile(rowTiles[next]);
            return true;
        }
        int currentRow = RowOf(current);
        var rows = Rows();
        int targetRow = currentRow + (direction == 1 ? -1 : 1);
        if (targetRow < 0 || targetRow >= rows.Count) return true;
        int column = RowTiles(currentRow).IndexOf(current);
        var candidates = rows[targetRow];
        var target = candidates[Math.Clamp(column, 0, candidates.Count - 1)];
        FocusTile(target);
        return true;
    }

    private void FocusTile(FeatureTile tile)
    {
        if (!tile.Enabled) return;
        tile.Focus();
        EnsureVisible(tile);
    }

    private List<List<FeatureTile>> Rows()
    {
        var rows = new List<List<FeatureTile>>();
        int i = 0;
        while (i < tiles.Count)
        {
            bool full = tiles[i].Item is FeatureSlider or FeatureChoice;
            if (full || i + 1 >= tiles.Count || tiles[i + 1].Item is FeatureSlider or FeatureChoice)
            {
                rows.Add([tiles[i]]);
                i++;
            }
            else
            {
                rows.Add([tiles[i], tiles[i + 1]]);
                i += 2;
            }
        }
        return rows;
    }

    private int RowOf(FeatureTile tile)
    {
        var rows = Rows();
        for (int i = 0; i < rows.Count; i++)
            if (rows[i].Contains(tile)) return i;
        return 0;
    }

    private List<FeatureTile> RowTiles(int row)
    {
        var rows = Rows();
        return row >= 0 && row < rows.Count ? rows[row] : [];
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keys)
    {
        if (disposed || IsDisposed) return base.ProcessCmdKey(ref msg, keys);
        int direction = keys switch { Keys.Up => 1, Keys.Down => 2, Keys.Left => 4, Keys.Right => 8, _ => 0 };
        var focused = ScreenNavigation.FocusedWithin(this);
        if (direction != 0)
        {
            if (ControllerNavigation.Adjust(focused, direction)) return true;
            Navigate(focused, direction);
            return true;
        }
        if (keys is Keys.Enter or Keys.Space)
        {
            ControllerNavigation.Activate(focused, FindForm());
            return true;
        }
        return base.ProcessCmdKey(ref msg, keys);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing && !disposed)
        {
            disposed = true;
            refresh.Stop();
            refresh.Dispose();
        }
        base.Dispose(disposing);
    }
}
