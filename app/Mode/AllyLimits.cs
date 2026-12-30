namespace GHelper.Mode;

internal readonly record struct AllyLimits(int Sustained, int Slow, int Fast)
{
    internal const string LockKey="power_limits_linked";
    internal static AllyLimits FromProfile(int profile,int setting,int total,int slow,int fast,int min,int max)
    {
        // Older built-in profiles ignored their boost values. Preserve the previously
        // applied target until a user makes the first independent edit.
        if(setting==1 || (setting<0 && profile is >=0 and <=2))slow=fast=total;
        return Load(total,slow,fast,min,max);
    }
    internal static AllyLimits Load(int total, int slow, int fast, int min, int max)
    {
        total = Math.Clamp(total, min, max);
        slow = Math.Clamp(slow, total, max);
        return new(total, slow, Math.Clamp(fast, slow, max));
    }

    // Move only the neighbours that would violate sustained <= slow <= fast.
    internal AllyLimits ChangeTotal(int watts,bool linked) => linked ? new(watts,watts,watts) :
        new(watts,Math.Max(watts,Slow),Math.Max(watts,Fast));
    internal AllyLimits ChangeSlow(int watts,bool linked) => linked ? new(watts,watts,watts) :
        new(Math.Min(Sustained,watts),watts,Math.Max(watts,Fast));
    internal AllyLimits ChangeFast(int watts,bool linked) => linked ? new(watts,watts,watts) :
        new(Math.Min(Sustained,watts),Math.Min(Slow,watts),watts);

    internal Dictionary<string, int> ForProfile(int profile,bool linked) => new()
    {
        [$"{LockKey}_{profile}"] = linked?1:0,
        [$"limit_total_{profile}"] = Sustained,
        [$"limit_slow_{profile}"] = Slow,
        [$"limit_fast_{profile}"] = Fast,
        [$"auto_apply_power_{profile}"] = 1
    };
}
