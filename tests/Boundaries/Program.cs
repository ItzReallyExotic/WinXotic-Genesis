using System.Net.WebSockets;
using System.Text;
using System.Diagnostics;
using System.Reflection;
using GHelper;
using GHelper.Intelligence;

static class Program
{
    static void Check(bool ok,string name)
    {
        if(!ok)throw new Exception(name);
        Console.WriteLine("PASS "+name);
    }

    [STAThread]
    static void Main(string[] args)
    {
        PipeChecks().GetAwaiter().GetResult();
        DeckChecks().GetAwaiter().GetResult();
        if(args.Length==0)return;
        var asm=Assembly.LoadFrom(Path.GetFullPath(args[0]));
        var chrome=asm.GetType("GHelper.MixerChrome",true)!;
        using var window=new Form{Size=new Size(1024,700),ShowInTaskbar=false,Opacity=0,
            StartPosition=FormStartPosition.Manual,Location=new Point(-20000,-20000)};
        var body=new Panel();window.Controls.Add(body);
        chrome.GetMethod("Attach",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,
            [window,body,"WinXotic Mixer",(Action)window.Close,null]);
        window.Show();Application.DoEvents();
        var header=window.Controls.Cast<Control>().Single(c=>c.AccessibleName=="Mixer title bar");
        Button Find(string name)=>header.Controls.OfType<Button>().Single(b=>b.AccessibleName==name);
        var close=Find("Close");var max=Find("Maximize");var min=Find("Minimize");
        Check(min.Right==max.Left && max.Right==close.Left && close.Right<=header.Width && body.Top>=header.Bottom,"caption order and layout");
        using var bmp=new Bitmap(header.Width,header.Height);
        header.DrawToBitmap(bmp,header.ClientRectangle);
        if(args.Length>1)bmp.Save(args[1],System.Drawing.Imaging.ImageFormat.Png);
        Check(bmp.GetPixel(min.Left-1,header.Height-1).ToArgb()==bmp.GetPixel(max.Left+1,header.Height-1).ToArgb(),"continuous title rule");
        var original=window.Bounds;
        max.PerformClick();Application.DoEvents();
        Check(Find("Restore")==max && window.Bounds==Screen.FromControl(window).WorkingArea,"maximize");
        max.PerformClick();Application.DoEvents();
        Check(window.Bounds==original,"restore bounds");
        min.PerformClick();Application.DoEvents();
        Check(window.WindowState==FormWindowState.Minimized,"minimize");
        window.WindowState=FormWindowState.Normal;Application.DoEvents();
        close.PerformClick();Application.DoEvents();
        Check(window.IsDisposed,"close");
    }

    static async Task PipeChecks()
    {
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var id="WinXotic.Test."+Guid.NewGuid().ToString("N");
        int calls=0;
        AxiomIpc.StartServer<string,string>(id,s=>{
            Interlocked.Increment(ref calls);
            if(s=="slow")Thread.Sleep(900);
            return s;
        },cts.Token);
        Check(AxiomIpc.Request<string,string>(id,"ok",2500)=="ok","private pipe round trip");
        var clock=Stopwatch.StartNew();
        Check(AxiomIpc.Request<string,string>(id,"slow",200,out bool attempted)==null &&
            attempted && clock.ElapsedMilliseconds<850,"reply timeout marked attempted");
        Check(AxiomIpc.Request<string,string>(id,new string('a',AxiomIpc.MaxBytes+1),500,out attempted)==null &&
            !attempted && calls==2,"oversized request refused before dispatch");
        using var partial=new MemoryStream("unfinished"u8.ToArray());
        try {await AxiomIpc.ReadFrame(partial,cts.Token);throw new Exception("partial");}
        catch(EndOfStreamException){Check(true,"incomplete frame refused");}
        Check(AxiomIpc.Request<string,string>(id,"again",2500)=="again","server continues after timeout");
        cts.Cancel();
    }

    static async Task DeckChecks()
    {
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        int calls=0;
        using var deck=new DeckBridge((op,n,_)=>Task.FromResult(op=="gain" && n==1 && ++calls==1));
        using(var client=new ClientWebSocket()){
            client.Options.Proxy=null;
            try{await client.ConnectAsync(new Uri(deck.Url),cts.Token);throw new Exception("missing auth accepted");}
            catch(WebSocketException){Check(calls==0,"no commands without session authorization");}
        }
        using var connected=new ClientWebSocket();
        connected.Options.Proxy=null;
        connected.Options.SetRequestHeader("Authorization",deck.Authorization);
        await connected.ConnectAsync(new Uri(deck.Url),cts.Token);
        await connected.SendAsync(Encoding.UTF8.GetBytes("""{"command":"gain","value":1}"""),WebSocketMessageType.Text,true,cts.Token);
        byte[] response=new byte[128];
        var result=await connected.ReceiveAsync(response,cts.Token);
        Check(calls==1 && Encoding.UTF8.GetString(response,0,result.Count)=="""{"ok":true}""","authenticated loopback command acknowledged once");
    }
}
namespace GHelper.Intelligence
{
    public sealed record ChatMessage;
    public sealed record OptimizationPlan;
    static class Logger { internal static void WriteLine(string message){} }
}
