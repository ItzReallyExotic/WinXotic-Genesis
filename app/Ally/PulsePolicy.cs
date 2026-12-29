namespace GHelper.Ally;

// Reduce the existing allowance only while measured frame delivery has margin.
// No RPM, brightness, boost, display or persistent profile changes.
internal sealed class BatteryBudget
{
    private int good, reduction, cooldown, previousLimit, previousBudget;
    internal void Reset() => good = reduction = cooldown = previousLimit = previousBudget = 0;

    internal int Apply(int allowance, int budget, decimal? draw, float fps, int goal,
        int? gpu, int? cpu, float? apu)
    {
        if (budget <= 0) { Reset(); return allowance; }
        if (previousBudget != budget || previousLimit != allowance)
        {
            Reset();
            previousBudget = budget;
            previousLimit = allowance;
        }
        if (draw is not (> 0 and < 200) || !float.IsFinite(fps) || fps < goal * .97 ||
            goal is < 30 or > 120 || gpu is >= 94 || cpu is >= 85)
        {
            if (reduction > 0) cooldown = 45;
            good = reduction = 0;
            return allowance;
        }
        if (cooldown > 0) { cooldown--; return allowance; }
        bool margin = fps >= goal * 1.07 || (fps >= goal * .995 && gpu is >= 0 and <= 82 && cpu is >= 0 and <= 70);
        if (margin && draw > budget && apu is > 0 and <= 100)
        {
            if (++good >= 5)
            {
                good = 0;
                reduction = Math.Min(Math.Max(0, allowance - 6), reduction + 1);
            }
        }
        else good = 0;
        return allowance - reduction;
    }
}

internal sealed class PulsePolicy
{
    internal const int StartWatts = 13;
    internal int Minimum { get; private set; }
    internal int Initial => Minimum > 0 ? Minimum : StartWatts;
    internal void LoadMinimum(int watts)
    {
        Reset();
        Minimum = watts is >= 8 and <= 30 ? watts : 0;
    }
    internal int Protect(int target, int ceiling) => Math.Min(ceiling, Math.Max(Minimum, target));
    private int high, low, quiet, cooldown, retry, settle, referenceWatts, missing;
    private float referenceFps;
    private int learned, count, priorGoal;
    private readonly int[] samples = new int[5];
    internal int Goal { get; private set; }
    internal string Status { get; private set; } = "Learning";
    internal void Reset()
    {
        high = low = quiet = cooldown = retry = settle = referenceWatts = missing = 0;
        learned = count = priorGoal = Goal = 0;
        Status = "Learning";
    }

    internal int Next(int watts, int ceiling, float? apu, int? cpu, int? gpu, float fps, int goal,
        float p95 = 0, int refresh = 60)
    {
        int floor = Math.Min(Math.Max(8, Minimum), ceiling);
        watts = Math.Clamp(watts, floor, ceiling);
        if (goal != priorGoal) { Reset(); priorGoal = goal; }
        bool measured = apu is > 0 and <= 100;
        bool busy = cpu is >= 65 and <= 100 || gpu is >= 90 and <= 100;
        bool constrained = measured && apu >= watts - 1;
        bool spare = measured && apu < watts - 2 && !busy;
        if (!float.IsFinite(fps) || fps is < 5 or > 500)
        {
            // A full power envelope alone says nothing about missed frames.
            Status = "No FPS · demand only";
            high = low = settle = referenceWatts = 0;
            if (++missing < 3) return watts;
            if (missing >= 15) learned = count = Goal = 0;
            if (missing >= 5 && watts > Math.Max(StartWatts, floor)) return watts - 1;
            if ((busy || constrained) && watts < StartWatts)
                return Math.Min(ceiling, StartWatts);
            if (spare || (cpu is >= 0 and < 15 && gpu is >= 0 and < 15 && !constrained))
            {
                if (++quiet >= 5) { quiet = 0; return Math.Max(floor, watts - 1); }
            }
            else quiet = 0;
            return watts;
        }
        quiet = missing = 0;
        if (goal is < 30 or > 120)
        {
            // Learn typical delivery at the low starting limit. Ignore isolated peaks.
            if (learned == 0)
            {
                Status = "Learning FPS";
                samples[count++] = (int)Math.Round(fps);
                if (count < samples.Length) return watts;
                Array.Sort(samples);
                learned = Math.Clamp(samples[2], 30, refresh is >= 30 and <= 120 ? refresh : 60);
            }
            goal = learned;
        }
        Goal = goal;
        bool uneven = p95 > 1350f / goal;
        bool behind = fps < goal * .95f;
        bool pressure = busy || constrained;
        Status = $"{fps:F0}/{goal} FPS" + (uneven ? " · uneven" : "");
        if (cooldown > 0) cooldown--;
        if (retry > 0) retry--;

        // Assess one change at a time. Reject a cut immediately on a pacing regression.
        if (referenceWatts > 0)
        {
            bool cut = watts < referenceWatts;
            if (cut && (behind || uneven))
            {
                cooldown = 45;
                int restore = referenceWatts;
                // A later combat spike should not permanently raise an established baseline.
                if (Minimum == 0) Minimum = Math.Min(restore, ceiling);
                referenceWatts = settle = 0;
                return Math.Min(ceiling, restore);
            }
            if (--settle > 0) return watts;
            int previous = referenceWatts;
            referenceWatts = 0;
            if (!cut && fps < referenceFps + Math.Max(1, referenceFps * .02f))
            {
                retry = 20;
                return Math.Clamp(previous, floor, ceiling);
            }
        }

        high = behind && pressure ? high + 1 : 0;
        low = !uneven && fps >= goal * .99f ? low + 1 : 0;
        bool raise = high >= 3 && watts < ceiling && retry == 0;
        bool trim = low >= 8 && cooldown == 0 && watts > floor;
        if (!raise && !trim) return watts;
        referenceWatts = watts;
        referenceFps = fps;
        high = low = 0;
        settle = raise ? 3 : 6;
        return watts + (raise ? 1 : -1);
    }
}
