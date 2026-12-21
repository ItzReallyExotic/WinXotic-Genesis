namespace GHelper.Mode;

internal readonly record struct AllyLimits(int Sustained, int Slow, int Fast)
{
    internal static AllyLimits Load(int total, int slow, int fast, int min, int max)
    {
        total = Math.Clamp(total, min, max);
        slow = Math.Clamp(slow, total, max);
        return new(total, slow, Math.Clamp(fast, slow, max));
    }

    internal AllyLimits ChangeTotal(int watts) =>
        new(watts, Math.Max(watts, Slow), Math.Max(watts, Fast));

    internal Dictionary<string, int> ForProfile(int profile) => new()
    {
        [$"limit_total_{profile}"] = Sustained,
        [$"limit_slow_{profile}"] = Slow,
        [$"limit_fast_{profile}"] = Fast,
        [$"auto_apply_power_{profile}"] = 1
    };
}