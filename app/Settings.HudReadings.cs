using GHelper.UI;
using GHelper.Helpers;

namespace GHelper;

public partial class SettingsForm
{
    private HudReadings? hudReadings;
    private volatile bool sampleHudApu;

    private void InitializeHudReadings(Panel main)
    {
        var row = new HudReadings(AppConfig.GetString(HudReadings.Key, ""))
        {
            Dock = DockStyle.Top, Height = HudPixels(28), Font = CosmicTypography.Body,
            Cursor = Cursors.Hand, Name = "hudReadings"
        };
        hudReadings = row;
        row.Click += LabelCPUFan_Click;
        row.VisibleChanged += (_, _) =>
        {
            sampleHudApu = row.Visible && row.WantsApu;
        };
        main.Controls.Add(row);
        // Keep the original mode text and accessibility updates. Sensor output uses one row.
        labelCPUFan.Visible = false;
        AddCosmicAction(HudPage.Settings, HudGlyph.Frames, "Configure HUD readings", EditHudReadings);
    }

    private void PublishHudReadings(float? measuredApu, TdpReading tdp)
    {
        if (hudReadings is not { IsDisposed: false } row) return;
        static string? Temp(float? reading) => reading is > 0 and < 150 ? TempHelper.FormatTemp(reading.Value) : null;
        var battery = HardwareControl.ReadBatteryDisplay();
        var snapshot = new HudSample(Temp(HardwareControl.cpuTemp), Temp(HardwareControl.gpuTemp), HardwareControl.cpuFan,
            battery.Rate, tdp.Watts, measuredApu, battery.Percent, labelPerf.Text, tdp.Source);
        // The row is the shared telemetry state. Keep it current while it is hidden so the
        // fullscreen header receives the same readings and never a stale or empty TDP cell.
        if (row.Publish(snapshot))
        {
            consoleHome?.Publish(row.Captions);
            toolTip.SetToolTip(row, row.AccessibleName + Environment.NewLine + "Click to switch fan units. Customize in Settings.");
        }
    }

    private void EditHudReadings()
    {
        if (hudReadings is not { } row) return;
        using var page = new RForm { Text = "HUD readings", ClientSize = new Size(430,385) };
        var chosen = HudReadings.Parse(row.LayoutKey);
        var fields = chosen.Concat(Enum.GetValues<HudMetric>().Except(chosen)).ToList();
        var actions = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Bottom };
        var choices = new HudReadingList(actions) { Dock = DockStyle.Fill, CheckOnClick = true, AccessibleName = "HUD reading order" };
        foreach (var field in fields) choices.Items.Add(HudReadings.Describe(field), chosen.Contains(field));
        choices.SelectedIndex = 0;
        var help = new Label { Dock = DockStyle.Top, Height = 70, Text =
            "Choose up to five. A toggles a reading. Right opens move controls. BAT is battery flow. TDP is the limit. APU is measured power. A dash means unavailable." };
        void MoveField(int direction)
        {
            int index = choices.SelectedIndex;
            int next = index + direction;
            if (index < 0 || next < 0 || next >= fields.Count) return;
            var field = fields[index];
            bool enabled = choices.GetItemChecked(index);
            fields.RemoveAt(index);
            fields.Insert(next, field);
            choices.Items.RemoveAt(index);
            choices.Items.Insert(next, HudReadings.Describe(field));
            choices.SetItemChecked(next, enabled);
            choices.SelectedIndex = next;
            choices.Focus();
        }
        void ActionButton(string text, Action action)
        {
            var button = new RButton { Text = text, AutoSize = true };
            button.Click += (_, _) => action();
            actions.Controls.Add(button);
        }
        ActionButton("Move up", () => MoveField(-1));
        ActionButton("Move down", () => MoveField(1));
        ActionButton("Save", () =>
        {
            if (choices.CheckedIndices.Count is < 1 or > HudReadings.Limit)
            {
                help.Text = "Select between one and five readings before saving.";
                choices.Focus();
                return;
            }
            page.DialogResult = DialogResult.OK;
        });
        ActionButton("Cancel", () => page.DialogResult = DialogResult.Cancel);
        page.Controls.AddRange([choices, help, actions]);
        if (ScreenNavigation.Show(this, page) != DialogResult.OK) return;
        string key = string.Join(",", choices.CheckedIndices.Cast<int>().Select(index => fields[index]));
        try { AppConfig.CommitStrings(new Dictionary<string,string> { [HudReadings.Key] = key }); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            WinXoticHealth.Failure("Settings", ex);
            ShowMessage("The HUD layout could not be saved. Check settings storage and try again.", "HUD readings");
            return;
        }
        row.Configure(key);
        toolTip.SetToolTip(row, row.AccessibleName + Environment.NewLine + "Click to switch fan units. Customize in Settings.");
        sampleHudApu = row.Visible && row.WantsApu;
        RefreshSensors(true);
    }
}
