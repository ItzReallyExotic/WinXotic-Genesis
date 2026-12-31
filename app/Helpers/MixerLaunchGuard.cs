namespace GHelper.Helpers;

// Check before creating the desktop mutex. Its mere presence changes the
// integrated mixer's listener policy. Never take a lease or change a profile.
internal static class MixerLaunchGuard
{
    internal const string TrayName=@"Local\WinXotic.Genesis.Tray.v1";

    internal static bool Forward(string name,bool background)
    {
        try{
            if(!Mutex.TryOpenExisting(name,out var owner))return false;
            using(owner){
                if(background)return true;
                // Older Genesis versions understand the general HUD signal.
                foreach(string suffix in new[]{".Mixer",".Hud"}){
                    if(!EventWaitHandle.TryOpenExisting(name+suffix,out var signal))continue;
                    using(signal)signal.Set();
                    break;
                }
                return true;
            }
        }catch(UnauthorizedAccessException){
            // A higher-integrity tray can still own the audio outputs.
            return true;
        }
    }

    internal static bool UseExisting(bool background)
    {
        // At sign-in, the two startup mechanisms have no defined ordering.
        // Give the scheduled tray time to reserve its session before autostart.
        int attempts=background?21:1;
        for(int i=0;i<attempts;i++){
            if(i!=0)Thread.Sleep(250);
            if(Forward(TrayName,background))return true;
        }
        return false;
    }
}
