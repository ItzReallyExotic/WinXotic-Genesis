using System.Runtime.InteropServices;

namespace GHelper;

internal static class AmdGraphicsFeatures
{
    internal const int Afmf = 1;
    internal const int Rsr = 2;
    internal const int Ris = 3;

    [DllImport("ExoticAdlxBridge.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ExoticAdlxGetFeatureState")]
    private static extern int GetFeatureState(int feature, out int supported, out int enabled);

    [DllImport("ExoticAdlxBridge.dll", CallingConvention = CallingConvention.Cdecl, EntryPoint = "ExoticAdlxSetFeatureState")]
    private static extern int SetFeatureState(int feature, int enabled);

    internal static bool TryGetState(int feature, out bool supported, out bool enabled)
    {
        supported = false;
        enabled = false;

        try
        {
            int result = GetFeatureState(feature, out int nativeSupported, out int nativeEnabled);
            supported = nativeSupported != 0;
            enabled = nativeEnabled != 0;
            // ADLX -1004 means this feature interface is not exposed by the driver;
            // treat that as a clean unsupported result instead of a bridge failure.
            return result == 0 || result == -1004;
        }
        catch (DllNotFoundException ex)
        {
            Logger.WriteLine("AMD graphics bridge is missing: " + ex.Message);
            return false;
        }
        catch (EntryPointNotFoundException ex)
        {
            Logger.WriteLine("AMD graphics bridge exports are missing: " + ex.Message);
            return false;
        }
        catch (BadImageFormatException ex)
        {
            Logger.WriteLine("AMD graphics bridge architecture mismatch: " + ex.Message);
            return false;
        }
    }

    internal static bool TrySetState(int feature, bool enabled)
    {
        try
        {
            return SetFeatureState(feature, enabled ? 1 : 0) == 0;
        }
        catch (DllNotFoundException ex)
        {
            Logger.WriteLine("AMD graphics bridge is missing: " + ex.Message);
            return false;
        }
        catch (EntryPointNotFoundException ex)
        {
            Logger.WriteLine("AMD graphics bridge exports are missing: " + ex.Message);
            return false;
        }
        catch (BadImageFormatException ex)
        {
            Logger.WriteLine("AMD graphics bridge architecture mismatch: " + ex.Message);
            return false;
        }
    }
}
