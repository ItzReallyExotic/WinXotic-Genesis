namespace GHelper.UI;

internal enum TdpSource { None, Configured, HardwareVerified }

// A TDP reading is either a verified hardware limit or the configured profile target.
// Battery flow and measured APU power are separate metrics and never fill this value.
internal readonly record struct TdpReading(int? Watts, TdpSource Source)
{
    internal bool Available => Watts is > 0 and <= 500;
    internal static TdpReading Unavailable => new(null, TdpSource.None);

    // Nominal sustained targets for RC72LA only. Never mark these as readback.
    internal static int? AllyXProfileTarget(int mode, PowerLineStatus line) => mode switch
    {
        2 => 13, // Silent
        0 => 17, // Performance
        1 when line == PowerLineStatus.Online => 30,
        1 when line == PowerLineStatus.Offline => 25,
        _ => null
    };

    internal static TdpReading Resolve(int? configured, int? hardware)
    {
        if (hardware is > 0 and <= 500) return new(hardware, TdpSource.HardwareVerified);
        if (configured is > 0 and <= 500) return new(configured, TdpSource.Configured);
        return Unavailable;
    }
}
