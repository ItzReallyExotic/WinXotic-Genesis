using GHelper.Helpers;

public static class TouchscreenHelper
{

    public static bool? GetStatus()
    {
        try
        {
            // Code 22 means explicitly disabled. Missing, failed or ambiguous probes
            // must never be interpreted as permission to enable a device.
            var code = ProcessHelper.RunCMD("powershell",
                "(Get-PnpDevice -PresentOnly -FriendlyName '*touch*screen*' -ErrorAction Stop).ConfigManagerErrorCode | ForEach-Object { [int]$_ }",
                timeoutMs: 6000);
            return code switch { "0" => true, "22" => false, _ => null };
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Can't get touchscreen status: {ex.Message}");
            return null;
        }
    }

    public static void ToggleTouchscreen(bool status)
    {
        try
        {
            ProcessHelper.RunCMD("powershell", (status ? "Enable-PnpDevice" : "Disable-PnpDevice") + " -InstanceId (Get-PnpDevice -PresentOnly -FriendlyName '*touch*screen*').InstanceId -Confirm:$false", timeoutMs: 10000);
        }
        catch (Exception ex)
        {
            Logger.WriteLine($"Can't toggle touchscreen: {ex.Message}");
        }

    }
}
