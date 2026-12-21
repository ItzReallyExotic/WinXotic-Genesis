using System.Runtime.InteropServices;
using System.Text;
using System.IO;

internal static class FixtureDesktop
{
    [StructLayout(LayoutKind.Sequential, CharSet=CharSet.Unicode)]
    struct Startup
    {
        public int size;
        public string reserved, desktop, title;
        public int x,y,width,height,cx,cy,fill,flags;
        public short show, extra;
        public IntPtr data,input,output,error;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct ProcessInfo {public IntPtr process,thread; public int pid,tid;}
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr CreateDesktop(string name,IntPtr dev,IntPtr mode,int flags,int access,IntPtr security);
    [DllImport("user32.dll")] static extern bool CloseDesktop(IntPtr h);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool CreateProcess(string exe,StringBuilder args,IntPtr p,IntPtr t,bool inherit,int flags,IntPtr env,string cwd,ref Startup s,out ProcessInfo info);
    [DllImport("kernel32.dll")] static extern int WaitForSingleObject(IntPtr h,int ms);
    [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h,out int code);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
    public static int Run(string[] args)
    {
        if(AppConfig.Get("genesis_fixture",0)!=1 || AppConfig.IsNotFalse("intelligence_microphone_enabled") ||
            args.Length<2 || args[1] is not ("genesis-playback" or "genesis-windows")) throw new InvalidOperationException();
        var name="GenesisFixture"+Guid.NewGuid().ToString("N");
        IntPtr desktop=CreateDesktop(name,IntPtr.Zero,IntPtr.Zero,0,0xC3,IntPtr.Zero);
        if(desktop==IntPtr.Zero) throw new System.ComponentModel.Win32Exception();
        try
        {
            Environment.SetEnvironmentVariable("GENESIS_ISOLATED_DESKTOP","1");
            string exe=Environment.ProcessPath!;
            var command=new StringBuilder(string.Join(" ",args.Skip(1).Prepend(exe).Select(a=>"\""+a.Replace("\"","")+"\"")));
            var s=new Startup{size=Marshal.SizeOf<Startup>(),desktop=name};
            if(!CreateProcess(exe,command,IntPtr.Zero,IntPtr.Zero,false,0x08000000,IntPtr.Zero,AppContext.BaseDirectory,ref s,out var info))
                throw new System.ComponentModel.Win32Exception();
            try
            {
                if(WaitForSingleObject(info.process,540000)!=0 || !GetExitCodeProcess(info.process,out int code))
                    throw new Exception("Fixture timed out");
                Console.WriteLine(File.ReadAllText(Path.Combine(AppContext.BaseDirectory,"desktop-results.txt")));
                return code;
            }
            finally {CloseHandle(info.thread);CloseHandle(info.process);}
        }
        finally {CloseDesktop(desktop);}
    }
}
