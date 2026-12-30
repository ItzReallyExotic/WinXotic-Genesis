namespace GHelper.Battery;

internal sealed class BatteryIntelligence
{
    private double? averageWatts;
    private long lastSample;

    internal void Reset()
    {
        averageWatts = null;
        lastSample = 0;
    }

    internal double? Observe(double? watts, long now)
    {
        if (watts is not (> 0 and <= 250))
        {
            Reset();
            return null;
        }

        long elapsed = now - lastSample;
        if (averageWatts is null || elapsed > 30_000)
            averageWatts = watts;
        else if (elapsed >= 1000)
            averageWatts += (watts.Value - averageWatts.Value) * (1 - Math.Exp(-elapsed / 20_000d));
        else
            return averageWatts;

        lastSample = now;
        return averageWatts;
    }

    internal static double? EnergyWh(decimal? milliWattHours) =>
        milliWattHours is > 0 and <= 300_000 ? (double)milliWattHours.Value / 1000 : null;

    internal static double? RuntimeMinutes(double? energy, double? watts) =>
        energy is > 0 && watts is >= 0.5 ? Math.Min(24 * 60, energy.Value / watts.Value * 60) : null;

    internal static double? HealthPercent(double? full, double? design) =>
        full is > 0 && design is > 0 ? full.Value / design.Value * 100 : null;

    internal static double? ChargingMinutes(double? remaining, double? full, double? watts, int limit)
    {
        if (remaining is not > 0 || full is not > 0 || limit is < 40 or > 100) return null;
        return RuntimeMinutes(full.Value * limit / 100 - remaining.Value, watts);
    }

    internal static double? Usable(double? remaining, double? full, int reserve)
    {
        if (remaining is not (> 0 and <= 300) || reserve is < 0 or > 50) return null;
        if (reserve == 0) return remaining;
        if (full is not (> 0 and <= 300) || remaining > full) return null;
        return Math.Max(0, remaining.Value - full.Value * reserve / 100);
    }

    internal static double? PowerBudget(double? energy, int hours) =>
        energy is > 0 && hours is >= 1 and <= 6 ? energy.Value / hours : null;
}

// Immutable handoff between the background sensor reader and display surfaces.
internal sealed record BatteryMeasurement(long Tick, decimal? Rate, decimal? Remaining, decimal? Full);
internal readonly record struct BatteryDisplay(bool Absent, int? Percent, decimal? Rate, decimal? Remaining,
    decimal? Full, PowerLineStatus Line, bool Charging, int? Seconds)
{
    internal static BatteryDisplay Resolve(byte flags, byte percent, byte line, int seconds,
        BatteryMeasurement? measurement, long now)
    {
        var power = line switch { 0 => PowerLineStatus.Offline, 1 => PowerLineStatus.Online, _ => PowerLineStatus.Unknown };
        // Unknown is 255 and would match every individual flag.
        bool known = flags != byte.MaxValue;
        if (known && (flags & (byte)BatteryChargeStatus.NoSystemBattery) != 0)
            return new(true, null, null, null, null, power, false, null);
        if (measurement == null || now - measurement.Tick is < 0 or > 7000) measurement = null;
        decimal? rate = measurement?.Rate is >= -250 and <= 250 ? measurement.Rate : null;
        decimal? full = measurement?.Full is > 0 and <= 300000 ? measurement.Full : null;
        decimal? remaining = measurement?.Remaining is >= 0 and <= 300000 ? measurement.Remaining : null;
        if (remaining > full) remaining = null;
        int? level = percent <= 100 ? percent : null;
        if (!level.HasValue && remaining.HasValue && full.HasValue)
            level = (int)Math.Round(100m * remaining.Value / full.Value);
        return new(false, level, rate, remaining, full, power,
            known && (flags & (byte)BatteryChargeStatus.Charging) != 0, seconds >= 0 ? seconds : null);
    }
}
