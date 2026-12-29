namespace GHelper.Ally;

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
