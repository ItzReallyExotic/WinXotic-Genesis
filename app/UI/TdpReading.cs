namespace GHelper.UI;

internal enum TdpSource { None, Configured, HardwareVerified }

// A TDP reading is either a verified hardware limit or the configured profile target.
// Battery flow and measured APU power are separate metrics and never fill this value.
internal readonly record struct TdpReading(int? Watts, TdpSource Source)
{
    internal bool Available => Watts is > 0 and <= 500;
    internal static TdpReading Unavailable => new(null, TdpSource.None);

    internal static TdpReading Resolve(int? configured, int? hardware)
    {
        if (hardware is > 0 and <= 500) return new(hardware, TdpSource.HardwareVerified);
        if (configured is > 0 and <= 500) return new(configured, TdpSource.Configured);
        return Unavailable;
    }
}
