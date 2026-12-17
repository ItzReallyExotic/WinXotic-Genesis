namespace GHelper.Helpers;

internal readonly record struct GpuReading(bool Active, int? Usage, int? MemoryUsage, int? UsedMb)
{
    internal static bool ValidTemperature(float? temperature) => temperature is > 0 and < 125;

    // Disabled GPU sensors can retain old values. Preserve real zeroes on an active GPU.
    internal static GpuReading From(float? temperature, int? usage, int? memoryUsage, int? usedMb) =>
        ValidTemperature(temperature) ? new(true,
            usage is >= 0 and <= 100 ? usage : null,
            memoryUsage is >= 0 and <= 100 ? memoryUsage : null,
            usedMb is >= 0 ? usedMb : null) : default;
}
