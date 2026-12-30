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
    private readonly int[] samples = new int[8];
    private int stableSeconds, misses, advice, transit, stableWatts;
    private float recent;
    internal int Suggested => advice;
    internal int Proven { get; private set; }
    internal bool Settling => settle != 0 || Goal == 0;
    internal string Decision { get; private set; } = "Starting";
    internal static int Sustainable(float fps)
    {
        foreach (int option in new[] { 120,90,75,60,50,45,40,30 })
            if (fps >= option) return option;
        return 0;
    }
    internal int Goal { get; private set; }
    internal string Status { get; private set; } = "Learning";
    internal void Reset()
    {
        high = low = quiet = cooldown = retry = settle = referenceWatts = missing = 0;
        learned = count = priorGoal = Goal = stableSeconds = stableWatts = misses = advice = transit = Proven = 0;
        recent = 0;
        Decision = "Learning";
        Status = "Learning";
    }

    internal int Next(int watts, int ceiling, float? apu, int? cpu, int? gpu, float fps, int goal,
        float p95 = 0, int refresh = 60)
    {
        int floor = Math.Min(Math.Max(8, Minimum), ceiling);
        watts = Math.Clamp(watts, floor, ceiling);
        if (goal != priorGoal) { Reset(); priorGoal = goal; }
        Decision = "Hold";
        bool measured = apu is > 0 and <= 100;
        bool busy = cpu is >= 65 and <= 100 || gpu is >= 90 and <= 100;
        bool constrained = measured && apu >= watts - 1;
        bool spare = measured && apu < watts - 2 && !busy;
        if (referenceWatts > watts && (!float.IsFinite(fps) || fps < 15 || p95 > 100))
        {
            int restore = referenceWatts;
            cooldown = 45;
            referenceWatts = settle = high = low = stableSeconds = 0;
            Status = Decision = "Restore after interrupted trial";
            return Math.Clamp(restore,floor,ceiling);
        }
        if (!float.IsFinite(fps) || fps is < 5 or > 500)
        {
            // A full power envelope alone says nothing about missed frames.
            Status = "No FPS · demand only";
            Decision = "No FPS";
            count = stableSeconds = misses = 0;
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
        // Discard stalls and isolated transitions. Never cut power on an unreliable frame stream.
        if (fps < 15 || p95 > 100 || (!busy && !constrained && gpu is >= 0 and < 20 && cpu is >= 0 and < 20))
        {
            count = high = low = stableSeconds = 0;
            Status = Decision = "Waiting for gameplay";
            if (++transit < 5 || fps < 15 || p95 > 100) return watts;
        }
        else transit = 0;
        quiet = missing = 0;
        if (goal is < 30 or > 120)
        {
            // Learn typical delivery at the low starting limit. Ignore isolated peaks.
            if (learned == 0)
            {
                Status = "Learning FPS";
                Decision = "Learning";
                int value = (int)Math.Round(fps);
                if (count > 0 && Math.Abs(samples[count - 1] - value) > Math.Max(8, value * .25)) count = 0;
                samples[count++] = value;
                if (count < samples.Length) return watts;
                Array.Sort(samples);
                learned = Math.Clamp((samples[3] + samples[4]) / 2, 30, refresh is >= 30 and <= 120 ? refresh : 60);
            }
            goal = learned;
        }
        Goal = goal;
        bool uneven = p95 > 1350f / goal;
        bool behind = fps < goal * .95f;
        bool pressure = busy || constrained;
        Status = $"{fps:F0}/{goal} FPS" + (uneven ? " · uneven" : "");
        recent = recent <= 0 ? fps : recent + .1f * (fps - recent);
        misses = behind ? misses + 1 : Math.Max(0, misses - 2);
        if (misses >= 60) advice = Sustainable(recent);
        if (misses == 0) advice = 0;
        if (watts != stableWatts || behind || uneven) { stableSeconds = 0; stableWatts = watts; }
        else if (++stableSeconds >= 30 && (Proven == 0 || watts < Proven)) Proven = watts;
        if (advice > 0 && advice < goal) Status += $" · Try {advice} FPS";
        if (cooldown > 0) cooldown--;
        if (retry > 0) retry--;

        // Assess one change at a time. Reject a cut immediately on a pacing regression.
        if (referenceWatts > 0)
        {
            bool cut = watts < referenceWatts;
            if (cut && (behind || uneven))
            {
                cooldown = 45;
                Decision = "Restore after dip";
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
                Decision = "No FPS gain";
                retry = 20;
                return Math.Clamp(previous, floor, ceiling);
            }
        }

        high = behind && pressure ? high + 1 : 0;
        low = !uneven && fps >= goal * .99f ? low + 1 : 0;
        bool raise = high >= 3 && watts < ceiling && retry == 0;
        bool trim = low >= 8 && cooldown == 0 && watts > floor;
        if (!raise && !trim) return watts;
        Decision = raise ? "Frame deficit" : "Stable trial";
        referenceWatts = watts;
        referenceFps = fps;
        high = low = 0;
        settle = raise ? 3 : 6;
        return watts + (raise ? 1 : -1);
    }
}
