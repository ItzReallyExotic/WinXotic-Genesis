using GHelper.UI;

namespace GHelper.Mode;

// One authoritative TDP state for the fullscreen header, the side HUD and page status text.
// Hardware readback uses the existing ASUS ACPI and Ryzen SMU backends when they return a
// valid limit. Otherwise the configured target is reported and marked as a target.
internal static class TdpTelemetry
{
    private static readonly object Gate = new();
    private static long lastAcpiProbe;
    private static int? cachedAcpi;
    private static long lastSmuProbe;
    private static int? cachedSmu;
    private const long AcpiCacheMs = 1000;
    private const long SmuCacheMs = 15000;

    internal static Func<int?>? ConfiguredReaderOverride { get; set; }
    internal static Func<int?>? HardwareReaderOverride { get; set; }

    internal static TdpReading Read()
    {
        int? configured = ConfiguredReaderOverride?.Invoke() ?? ReadConfigured();
        int? hardware = HardwareReaderOverride?.Invoke() ?? ReadHardware();
        return TdpReading.Resolve(configured, hardware);
    }

    internal static int? ReadConfigured()
    {
        int configured = AppConfig.GetMode("limit_total");
        if (AppConfig.IsAlly() && Program.allyControl is { IsAutoTdpActive: true } ally)
        {
            int current = ally.CurrentTdpLimit;
            if (current > 0) return current;
        }
        return configured;
    }

    private static int? ReadHardware()
    {
        int? acpi = ReadAcpi();

        long now = Environment.TickCount64;
        lock (Gate)
        {
            if (now - lastSmuProbe < SmuCacheMs) return acpi ?? cachedSmu;
        }

        int? smu = ProbeSmu();
        lock (Gate)
        {
            cachedSmu = smu;
            lastSmuProbe = now;
        }
        return acpi ?? smu;
    }

    private static int? ReadAcpi()
    {
        long now = Environment.TickCount64;
        lock (Gate)
        {
            if (now - lastAcpiProbe < AcpiCacheMs) return cachedAcpi;
        }
        int? value = null;
        try
        {
            if (Program.acpi is { } acpi)
            {
                int raw = acpi.DeviceGet(AsusACPI.PPT_APUA3);
                if (raw is >= AsusACPI.MinTotal and <= 500) value = raw;
            }
        }
        catch (Exception ex)
        {
            Logger.WriteLine("TDP ACPI readback unavailable: " + ex.GetType().Name);
        }
        lock (Gate)
        {
            cachedAcpi = value;
            lastAcpiProbe = now;
        }
        return value;
    }

    private static int? ProbeSmu()
    {
        try
        {
            if (Program.modeControl is { } mode && mode.TryReadHardwareTdp(out int watts) && watts is > 0 and <= 500)
                return watts;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("TDP SMU readback unavailable: " + ex.GetType().Name);
        }
        return null;
    }
}
