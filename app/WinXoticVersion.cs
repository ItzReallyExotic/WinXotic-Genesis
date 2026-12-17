using System.Reflection;

namespace GHelper;

internal static class WinXoticVersion
{
    private static readonly Assembly Build = typeof(WinXoticVersion).Assembly;
    internal static string Number { get; } = Build.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
        ?? Build.GetName().Version!.ToString(3);
    internal static string Display { get; } = $"WINXOTIC GENESIS v{Number}";
    internal static string Channel => Number.Contains("-dev", StringComparison.OrdinalIgnoreCase) ? "Development"
        : Number.Contains("-beta", StringComparison.OrdinalIgnoreCase) ? "Beta"
        : Number.Contains('-') ? "Prerelease" : "Stable";
}
