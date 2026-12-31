namespace GHelper.UI;

internal interface IControllerChoice
{
    void Preview(int index);
    void Finish(bool accept);
}

// A focused control that consumes left/right to change its own value (choice, slider, switch).
internal interface IDirectionalControl
{
    bool Adjust(int direction);
}

// A region with explicit directional navigation (fullscreen feature pages, ConsoleHome regions).
internal interface IDirectionalNavigator
{
    bool Navigate(Control? focus, int direction);
}

// A list consuming vertical moves needs a way to reach its commands on any row.
internal sealed class SidebarDestinationList(Control commands) : ListBox
{
    internal bool FocusCommands() => SelectedIndex >= 0 && ControllerNavigation.FocusFirst(commands);
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData) =>
        (keyData == Keys.Enter && FocusCommands()) || base.ProcessCmdKey(ref msg, keyData);
}

internal sealed class HudReadingList(Control commands) : CheckedListBox
{
    internal bool FocusCommands() => SelectedIndex >= 0 && ControllerNavigation.FocusFirst(commands);
}

internal static class ControllerNavigation
{
    internal static int RepeatDirection(ushort input, int pressed, ref int held, ref long next)
    {
        int direction = input & 15;
        if ((direction & 3) == 3) direction &= ~3;
        if ((direction & 12) == 12) direction &= ~12;
        if (direction == 0) { held = 0; return 0; }
        if (held == 0 && (direction & pressed) == 0) return 0;
        int preferred = direction & held;
        if (preferred == 0) preferred = direction & pressed;
        int buttons = preferred == 0 ? direction : preferred;
        direction = buttons & -buttons;
        long now = Environment.TickCount64;
        if (direction == held && now < next) return 0;
        next = now + (direction == held ? 105 : 290);
        held = direction;
        return direction;
    }

    internal static bool Activate(Control? focus, Form? screen = null)
    {
        if (focus == null || focus.IsDisposed || !focus.Visible || !focus.Enabled) return false;
        switch (focus)
        {
            case TabControl { SelectedTab: { } page }: return FocusFirst(page);
            case BrowsePathField { ReadOnly: true } path: path.Browse(); return true;
            case IButtonControl button: button.PerformClick(); return true;
            case ComboBox { DroppedDown:true } combo when combo is IControllerChoice choice:
                choice.Finish(true);
                return true;
            case ComboBox combo: combo.DroppedDown = !combo.DroppedDown; return true;
            case CheckBox { AutoCheck: true } check:
                check.CheckState = check.CheckState switch
                {
                    CheckState.Unchecked => CheckState.Checked,
                    CheckState.Checked when check.ThreeState => CheckState.Indeterminate,
                    _ => CheckState.Unchecked
                };
                return true;
            case RadioButton { AutoCheck: true } radio: radio.Checked = true; return true;
            case CheckedListBox list when list.SelectedIndex >= 0:
                list.SetItemChecked(list.SelectedIndex, !list.GetItemChecked(list.SelectedIndex)); return true;
            case SidebarDestinationList destinations: return destinations.FocusCommands();
            case ListBox { SelectedIndex: >= 0 } when screen?.AcceptButton is { } accept:
                accept.PerformClick(); return true;
            default: return false;
        }
    }

    internal static bool Adjust(Control? focus, int direction)
    {
        if (focus is not { IsDisposed:false, Enabled:true, Visible:true } || direction is not (1 or 2 or 4 or 8))
            return false;
        int delta = direction is 1 or 4 ? -1 : 1;
        bool vertical = direction is 1 or 2;
        if (focus is IDirectionalControl directional && directional.Adjust(direction)) return true;
        // Keep A for checking the selected reading. Right enters the move controls
        // without walking to the bottom of the list and losing the selected row.
        if (direction == 8 && focus is HudReadingList readings) return readings.FocusCommands();
        if (!vertical && focus is TabControl tabs)
        {
            for (int i = tabs.SelectedIndex + delta; i >= 0 && i < tabs.TabCount; i += delta)
            {
                if (!tabs.TabPages[i].Enabled) continue;
                tabs.SelectedIndex = i;
                break;
            }
            return true;
        }
        if (focus is ComboBox { DroppedDown: true } expanded)
        {
            if (!vertical || expanded.Items.Count == 0) return true;
            int index = Math.Clamp(expanded.SelectedIndex + delta, 0, expanded.Items.Count - 1);
            if (expanded is IControllerChoice choice) choice.Preview(index);
            else expanded.SelectedIndex = index;
            return true;
        }
        if (focus is ListBox { Items.Count: > 0 } list && vertical)
        {
            int index = list.SelectedIndex + delta;
            if (index >= 0 && index < list.Items.Count)
            {
                list.SelectedIndex = index;
                return true;
            }
        }
        if (focus is Slider { Enabled: true } custom && !vertical)
        {
            custom.Nudge(delta);
            return true;
        }
        if (focus is TrackBar slider && !vertical)
        {
            slider.Value = Math.Clamp(slider.Value + delta * slider.SmallChange, slider.Minimum, slider.Maximum);
            return true;
        }
        if (!vertical && (focus as NumericUpDown ?? focus?.Parent as NumericUpDown) is { } number)
        {
            number.Value = Math.Clamp(number.Value + delta * number.Increment, number.Minimum, number.Maximum);
            return true;
        }
        return false;
    }

    internal static bool Move(Control scope, Control? focus, int direction, Control? preferredScope = null)
    {
        if (direction is 1 or 2 or 4 or 8 && scope is IDirectionalNavigator navigator)
            return navigator.Navigate(focus, direction);
        return Destination(scope, focus, direction, preferredScope) is { } nextControl && Focus(nextControl);
    }

    internal static Control? Destination(Control scope, Control? focus, int direction, Control? preferredScope = null)
    {
        if (direction is not (1 or 2 or 4 or 8)) return null;
        // During sidebar rearrangement the visual coordinates are still moving.
        // TabIndex is the committed order. Consume vertical edge presses inside the rail.
        if (direction is 1 or 2 && focus is HudSidebarButton { Parent: { } rail } && scope.Contains(focus))
        {
            var buttons = Candidates(rail).OfType<HudSidebarButton>().ToArray();
            int current = Array.IndexOf<Control>(buttons, focus);
            if (current >= 0)
            {
                int next = current + (direction == 1 ? -1 : 1);
                return next < 0 || next >= buttons.Length ? focus : buttons[next];
            }
        }
        var candidates = Candidates(scope).ToArray();
        if (candidates.Length == 0) return null;
        if (focus == null || focus.IsDisposed || !focus.Visible || !focus.Enabled || !scope.Contains(focus))
            return candidates.FirstOrDefault(item => preferredScope?.Contains(item) == true) ?? candidates[0];

        if (direction == 2 && focus is TabControl { SelectedTab: { } selected })
        {
            if (Candidates(selected).FirstOrDefault() is { } first) return first;
        }
        static Rectangle Bounds(Control control) => control.RectangleToScreen(
            control is TabControl { SelectedIndex: >= 0 } tabs ? tabs.GetTabRect(tabs.SelectedIndex) : control.ClientRectangle);
        Rectangle from = Bounds(focus);
        var origin = new Point(from.Left + from.Width / 2, from.Top + from.Height / 2);
        bool vertical = direction is 1 or 2;
        int sign = direction is 1 or 4 ? -1 : 1;
        Control? page = focus.Parent;
        while (page != null && page != scope && page is not TabPage) page = page.Parent;
        if (!vertical || page is not TabPage) page = null;
        Control? header = null;
        Control? best = null;
        double bestScore = double.PositiveInfinity;
        foreach (Control candidate in candidates)
        {
            if (candidate == focus || (candidate is not TabControl && candidate.Contains(focus))) continue;
            if (candidate is TabControl tabs && tabs.Contains(focus))
            {
                // An earlier, scrolled-out setting is still above the current field in page order.
                if (direction == 1) header = tabs;
                continue;
            }
            Rectangle rect = Bounds(candidate);
            var center = new Point(rect.Left + rect.Width / 2, rect.Top + rect.Height / 2);
            int along = sign * (vertical ? center.Y - origin.Y : center.X - origin.X);
            if (along <= 0) continue;
            if (!vertical)
            {
                int overlap = Math.Min(from.Bottom, rect.Bottom) - Math.Max(from.Top, rect.Top);
                if (overlap <= 0 || 2 * overlap < Math.Min(from.Height, rect.Height)) continue;
            }
            int cross = Math.Abs(vertical ? center.X - origin.X : center.Y - origin.Y);
            int gap = vertical
                ? Math.Max(0, Math.Max(from.Left - rect.Right, rect.Left - from.Right))
                : Math.Max(0, Math.Max(from.Top - rect.Bottom, rect.Top - from.Bottom));
            double score = along + gap * 3d + cross * .45;
            if (preferredScope?.Contains(focus) == true && !preferredScope.Contains(candidate))
                score += 240;
            if (page != null && best != null && page.Contains(candidate) != page.Contains(best))
            {
                if (!page.Contains(candidate)) continue;
            }
            else if (score >= bestScore) continue;
            bestScore = score;
            best = candidate;
        }
        if (header != null && (best == null || !header.Contains(best))) return header;
        return best;
    }

    internal static bool RestoreFocus(Control scope, Control? previous)
    {
        if (scope.IsDisposed || !scope.Visible || !scope.Enabled) return false;
        if (previous is { IsDisposed: false, CanFocus: true } && scope.Contains(previous) && Focus(previous)) return true;
        return FocusFirst(scope);
    }

    internal static Control? FirstCandidate(Control scope) => Candidates(scope).FirstOrDefault();
    internal static bool FocusFirst(Control scope) => FirstCandidate(scope) is { } first && Focus(first);

    private static IEnumerable<Control> Candidates(Control root)
    {
        foreach (Control child in root.Controls.Cast<Control>().OrderBy(control => control.TabIndex))
        {
            if (!child.Visible || !child.Enabled || child.IsDisposed || child.Width < 1 || child.Height < 1) continue;
            // A tab strip and the controls on its selected page are separate destinations.
            if (child is TabControl tabs)
            {
                if (tabs.TabStop && tabs.CanSelect) yield return tabs;
                if (tabs.SelectedTab is { Visible: true, Enabled: true } page)
                    foreach (var field in Candidates(page)) yield return field;
                continue;
            }
            if (child.TabStop && child.CanSelect && child is not (Panel or UserControl or Form))
            {
                yield return child;
                continue;
            }
            foreach (var leaf in Candidates(child)) yield return leaf;
        }
    }

    private static bool Focus(Control control)
    {
        if (!control.Focus()) return false;
        for (Control? parent = control.Parent; parent != null; parent = parent.Parent)
            if (parent is ScrollableControl { AutoScroll: true } scroll) scroll.ScrollControlIntoView(control);
        return true;
    }
}
