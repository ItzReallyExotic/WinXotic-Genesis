using System.Diagnostics;
using System.Runtime.InteropServices;

namespace GHelper;

// Only inspect visible top-level main windows. Never sample pixels while
// discovering a game. Preview eligibility does not grant recording permission.
internal static class GameWindowDiscovery
{
    private delegate bool Callback(nint window,nint data);
    [DllImport("user32.dll")] private static extern bool EnumWindows(Callback callback,nint data);
    [DllImport("user32.dll")] private static extern bool IsWindowVisible(nint window);
    [DllImport("user32.dll")] private static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(nint window,out uint pid);

    internal static (LosslessScalingTarget? Game,string Label) Find(Func<LosslessScalingTarget,bool> allowed)
    {
        var windows=new List<nint>();
        if(!EnumWindows((window,_)=>{if(IsWindowVisible(window))windows.Add(window);return true;},0))
            return (null,"Unable to check game windows");
        var matches=new List<(LosslessScalingTarget Game,bool Minimized)>();
        foreach(var window in windows){
            if(GetWindowThreadProcessId(window,out uint pid)==0 || pid==0 || pid==Environment.ProcessId)continue;
            try{
                using var process=Process.GetProcessById((int)pid);
                if(process.MainWindowHandle!=window || process.MainModule?.FileName is not {} path)continue;
                var game=new LosslessScalingTarget(window,(int)pid,process.StartTime.ToFileTimeUtc(),path);
                if(allowed(game))matches.Add((game,IsIconic(window)));
            }catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or
                System.ComponentModel.Win32Exception or NotSupportedException){ }
        }
        return Choose(matches);
    }

    internal static (LosslessScalingTarget? Game,string Label) Choose(
        IReadOnlyList<(LosslessScalingTarget Game,bool Minimized)> matches)
    {
        if(matches.Count==0)return (null,"Waiting for a game routed to Game");
        if(matches.Count!=1)return (null,"Multiple games · Open the Hub over the game you want");
        var (game,minimized)=matches[0];
        var title=Path.GetFileNameWithoutExtension(game.Executable);
        return (game,minimized?title+" · Minimized":title);
    }
}
