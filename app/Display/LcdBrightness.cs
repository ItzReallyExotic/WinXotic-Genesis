using System.Management;

namespace GHelper.Display;

internal sealed record LcdReading(string Instance, int Percent);

internal static class LcdBrightness
{
    internal static LcdReading? Read()
    {
        try
        {
            using var query = new ManagementObjectSearcher(@"root\WMI",
                "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE");
            using var values = query.Get();
            LcdReading? result = null;
            foreach (ManagementObject value in values)
            {
                using (value)
                {
                    if (result != null || value["InstanceName"] is not string id || string.IsNullOrWhiteSpace(id) ||
                        value["CurrentBrightness"] is not byte percent || percent > 100) return null;
                    result = new(id, percent);
                }
            }
            return result;
        }
        catch (Exception ex)
        {
            Logger.WriteLine("Display brightness read unavailable: " + ex.GetType().Name);
            return null;
        }
    }

    internal static bool Set(string instance, int value)
    {
        if (value is < 0 or > 100 || string.IsNullOrWhiteSpace(instance)) return false;
        try
        {
            using var query = new ManagementObjectSearcher(@"root\WMI",
                "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE");
            using var methods = query.Get();
            foreach (ManagementObject display in methods)
            {
                using (display)
                {
                    if (!string.Equals(display["InstanceName"] as string, instance, StringComparison.OrdinalIgnoreCase)) continue;
                    return display.InvokeMethod("WmiSetBrightness", [1u, (byte)value]) is uint status && status == 0;
                }
            }
        }
        catch (Exception ex) { Logger.WriteLine("Display brightness update failed: " + ex.GetType().Name); }
        return false;
    }

    internal static async Task<(bool Confirmed, LcdReading? Current)> ChangeAsync(string instance, int value,
        Func<LcdReading?> read, Func<string, int, bool> write, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var current = read();
        if (current == null || current.Instance != instance || value is < 0 or > 100) return (false, current);
        if (current.Percent == value) return (true, current);
        token.ThrowIfCancellationRequested();
        bool accepted = write(instance, value);
        for (int i = 0; i < 5; i++)
        {
            if (i > 0) await Task.Delay(275, token).ConfigureAwait(false);
            current = read();
            if (!accepted || current == null || current.Instance != instance) break;
            if (current.Percent == value) return (true, current);
        }
        return (false, current);
    }
}
