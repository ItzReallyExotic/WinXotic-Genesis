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
    private int high, low;
    internal void Reset() => high = low = 0;

    internal int Next(int watts, int ceiling, float? apu, int? cpu, int? gpu, float fps, int goal)
    {
        int floor = Math.Min(8, ceiling);
        watts = Math.Clamp(watts, floor, ceiling);
        bool game = float.IsFinite(fps) && fps > 0 && goal is >= 30 and <= 120;
        bool measured = apu is > 0 and <= 100;
        bool busy = cpu is >= 65 and <= 100 || gpu is >= 90 and <= 100;
        bool constrained = measured && apu >= watts - 1;
        bool needsMore = game ? fps < goal * .92 && (busy || constrained) :
            busy || constrained;
        bool spare = measured && apu < watts - 2 && !busy;
        bool needsLess = game ? fps >= goal * .98 && (spare || fps > goal * 1.08) :
            spare || (!measured && cpu is >= 0 and < 15 && gpu is >= 0 and < 15);
        high = needsMore ? high + 1 : 0;
        low = !needsMore && needsLess ? low + 1 : 0;
        if (high >= 2) { Reset(); return Math.Min(ceiling, watts + 2); }
        if (low >= 4) { Reset(); return Math.Max(floor, watts - 1); }
        return watts;
    }
}
