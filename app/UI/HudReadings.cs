namespace GHelper.UI;

internal enum HudMetric { Cpu, BatteryFlow, ConfiguredTdp, ApuPower, Fan, Gpu, Charge, Profile }
internal readonly record struct HudSample(string? Cpu, string? Gpu, string? Fan, decimal? BatteryWatts,
    int? TdpWatts, float? ApuWatts, int? Percent, string? Mode, TdpSource TdpSource = TdpSource.None)
{
    internal string Format(HudMetric metric)
    {
        string value = metric switch
        {
            HudMetric.Cpu => Cpu ?? "",
            HudMetric.Gpu => Gpu ?? "",
            HudMetric.Fan => Fan?.Replace("RPM", "", StringComparison.OrdinalIgnoreCase) ?? "",
            HudMetric.BatteryFlow when BatteryWatts is >= -250 and <= 250 =>
                BatteryWatts.Value.ToString("+0.#;-0.#;0") + "W",
            HudMetric.ConfiguredTdp when TdpWatts is > 0 and <= 500 =>
                TdpSource == TdpSource.Configured ? TdpWatts + "W target" : TdpWatts + "W",
            HudMetric.ApuPower when ApuWatts is > 0 and <= 500 => $"{ApuWatts:0.#}W",
            HudMetric.Charge when Percent is >= 0 and <= 100 => Percent + "%",
            HudMetric.Profile => Mode ?? "",
            _ => ""
        };
        return string.IsNullOrWhiteSpace(value) ? "\u2014" : value;
    }
}

internal sealed class HudReadings : Control
{
    internal const int Limit = 5;
    internal const string Key = "cosmic_hud_readings_v1";
    internal static HudMetric[] Parse(string? saved)
    {
        var fields = new List<HudMetric>(Limit);
        foreach (var name in (saved ?? "").Split(','))
        {
            if (Enum.TryParse<HudMetric>(name, out var metric) && Enum.IsDefined(metric) && !fields.Contains(metric))
                fields.Add(metric);
            if (fields.Count == Limit) break;
        }
        return fields.Count > 0 ? fields.ToArray() :
            [HudMetric.Cpu, HudMetric.BatteryFlow, HudMetric.ConfiguredTdp, HudMetric.ApuPower, HudMetric.Fan];
    }

    internal static string Describe(HudMetric field) => field switch
    {
        HudMetric.Cpu => "CPU temperature",
        HudMetric.BatteryFlow => "Battery flow (+ charge, - draw)",
        HudMetric.ConfiguredTdp => "Configured TDP limit",
        HudMetric.ApuPower => "Measured APU power",
        HudMetric.Fan => "CPU fan (RPM or %)",
        HudMetric.Gpu => "GPU temperature",
        HudMetric.Charge => "Battery level",
        _ => "Performance profile"
    };
    internal static string Short(HudMetric field) => field switch
    {
        HudMetric.Cpu => "CPU", HudMetric.Gpu => "GPU", HudMetric.Fan => "FAN",
        HudMetric.BatteryFlow => "BAT", HudMetric.ConfiguredTdp => "TDP",
        HudMetric.ApuPower => "APU", HudMetric.Charge => "LVL", _ => "MODE"
    };

    private HudMetric[] fields;
    private readonly string[] readings = new string[Limit];
    private readonly string[] captions = new string[Limit];
    private readonly string[] descriptions = new string[Limit];
    private HudSample? previous;
    private readonly int[] preferred = new int[Limit];
    private readonly int[] edges = new int[Limit+1];
    private const TextFormatFlags Measure = TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
    internal int CellWidth(int index) => edges[index+1]-edges[index];
    internal Color Accent = Color.Cyan;

    internal HudReadings(string? saved)
    {
        fields = Parse(saved);
        DoubleBuffered = true;
        ResizeRedraw = true;
        TabStop = false;
        AccessibleRole = AccessibleRole.StatusBar;
        Publish(default);
    }

    internal IEnumerable<string> Captions => captions.Take(fields.Length);
    internal bool WantsApu => fields.Contains(HudMetric.ApuPower);
    internal string LayoutKey => string.Join(",", fields);

    internal void Configure(string saved)
    {
        fields = Parse(saved);
        var original = previous ?? default;
        previous = null;
        Publish(original);
        Invalidate();
    }

    internal bool Publish(HudSample sample)
    {
        if (sample == previous) return false;
        bool previousLayout = previous.HasValue;
        previous = sample;
        bool changed = false;
        for (int i = 0; i < fields.Length; i++)
        {
            string next = sample.Format(fields[i]);
            if (previousLayout && readings[i] == next) continue;
            changed = true;
            readings[i] = next;
            preferred[i] = 0;
            captions[i] = $"{Short(fields[i])} {next}";
            descriptions[i] = $"{Describe(fields[i])} {next}";
        }
        if (!changed) return false;
        AccessibleName = string.Join(" | ", descriptions, 0, fields.Length);
        Invalidate();
        return true;
    }

    protected override void OnFontChanged(EventArgs e)
    {
        base.OnFontChanged(e);
        Array.Clear(preferred);
    }

    protected override void OnDpiChangedAfterParent(EventArgs e)
    {
        base.OnDpiChangedAfterParent(e);
        Array.Clear(preferred);
    }

    private void MeasureColumns(Graphics g)
    {
        int required = 0;
        int profile = -1;
        for (int i=0;i<fields.Length;i++)
        {
            if (preferred[i]==0)
                preferred[i] = TextRenderer.MeasureText(g,captions[i],Font,Size.Empty,Measure).Width+6;
            if (fields[i]==HudMetric.Profile) profile = i;
            else required += preferred[i];
        }
        // Long profile names may ellipsize, while signed watts and units stay together.
        int name = profile<0 ? 0 : Math.Min(preferred[profile],Math.Max(Width/fields.Length/2,Width-required));
        int total = required+name;
        int spare = Math.Max(0,Width-total);
        int used = 0;
        for(int i=0;i<fields.Length;i++)
        {
            used += i==profile ? name : preferred[i];
            edges[i+1] = total<=Width ? used+spare*(i+1)/fields.Length : (int)((long)used*Width/total);
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        MeasureColumns(e.Graphics);
        var flags = Measure |
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
        var color = SystemInformation.HighContrast ? SystemColors.WindowText : Accent;
        using var rule = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Color.FromArgb(82, color));
        for (int i = 0; i < fields.Length; i++)
        {
            int left = edges[i];
            int right = edges[i+1];
            if (i > 0) e.Graphics.DrawLine(rule, left, Height/4, left, Height*3/4);
            if (right-left < 14) continue;
            TextRenderer.DrawText(e.Graphics, captions[i], Font, new Rectangle(left+2,0,right-left-4,Height),
                SystemInformation.HighContrast ? SystemColors.WindowText :
                fields[i] is HudMetric.BatteryFlow or HudMetric.ApuPower ? color : ForeColor,
                flags | TextFormatFlags.HorizontalCenter);
        }
    }
}
