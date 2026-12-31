using NAudio.CoreAudioApi;
using NAudio.Wave;

namespace GHelper;

// Resolve the same four playback inputs as app assignments without applying
// a Windows process-wide policy to the player, mixer and voice assistant.
internal sealed class CinemaPort : IDisposable
{
    internal static int Index(string group)=>group switch{
        "System"=>0,"Game"=>1,"Chat"=>2,"Solo" or "Mic"=>-1,_=>3
    };
    internal static string? Unique(int index,IEnumerable<(string Id,string Adapter,string Name)> devices)
    {
        if(index is <0 or >3)return null;
        string? id=null;
        foreach(var d in devices){
            if(MixerSystemEndpoint.Identify(d.Adapter,d.Name)!=index)continue;
            if(id!=null)return null;
            id=d.Id;
        }
        return id;
    }
    private readonly MMDevice device;
    private readonly WasapiOut output;
    private volatile bool stopped;
    internal bool Stopped=>stopped;
    private CinemaPort(MMDevice device,MixerSend send)
    {
        this.device=device;
        output=new WasapiOut(device,AudioClientShareMode.Shared,true,40);
        try{
            using(var client=device.AudioClient)
                output.Init(new MixerOutput(send,client.MixFormat));
            output.PlaybackStopped+=(_,_)=>stopped=true;
            output.Play();
        }catch{output.Dispose();throw;}
    }
    internal static IDisposable? Open(int index,MixerSend send)
    {
        using var api=new MMDeviceEnumerator();
        var devices=new List<(string,string,string)>();
        foreach(var d in api.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))
            using(d)devices.Add((d.ID,d.DeviceFriendlyName,d.FriendlyName));
        var id=Unique(index,devices);
        if(id==null)return null;
        var device=api.GetDevice(id);
        try{return new CinemaPort(device,send);}
        catch{device.Dispose();throw;}
    }
    public void Dispose(){try{output.Dispose();}finally{device.Dispose();}}
}

// The video element is always silent. Its timeline clocks one separate stereo
// source. Never tap the Genesis process (it also owns the mixer outputs).
internal sealed class CinemaAudio : IDisposable
{
    private readonly object gate=new();
    private readonly FeedPair pair=new();
    internal FeedPair MeterPair=>pair;
    private readonly MixerSend portSend=new();
    private IDisposable? port;
    private string? assignment;
    private long retry;
    private float portGain;
    private bool throughSystem;
    private volatile float portPeak;
    private long portSample;
    private CreatorFeeds? router;
    private WasapiOut? local;
    private MMDevice? listener;
    private bool disposed,playing;
    private int epoch;
    private double position;
    private long stamp;
    private volatile bool failed;
    internal bool Failed=>failed;
    internal void ClearListener(){lock(gate)pair.ClearListener();}
    internal float Peak()
    {
        var meter=pair.Meter();
        return Math.Max(Math.Max(meter.L,meter.R),Environment.TickCount64-Volatile.Read(ref portSample)<100?portPeak:0);
    }

    internal CinemaAudio(string path)
    {
        AudioProducer.Start("Cinema audio",()=>Decode(path),ex=>{
            failed=true;
            Logger.WriteLine("Cinema audio decoder: "+ex.GetType().Name);
        });
    }

    private void Decode(string path)
    {
        using var reader=new MediaFoundationReader(path);
        var format=reader.WaveFormat;
        var input=new MixerInput(format);
        var block=new byte[format.BlockAlign*Math.Max(1,format.SampleRate/100)];
        int generation=-1;
        double cursor=0;
        while(true){
            int ticket;
            double now;
            lock(gate){
                if(disposed)return;
                long age=Environment.TickCount64-stamp;
                if(!playing || (!pair.Active && portGain==0) || age>200){Monitor.Wait(gate,50);continue;}
                ticket=epoch;
                now=position+age/1000d;
                if(ticket==generation && cursor>=now+.055 && cursor<now+.15){
                    Monitor.Wait(gate,5);continue;
                }
            }
            if(ticket!=generation || cursor<now-.12 || cursor>=now+.15){
                if(ticket!=generation && generation<0 && now<.05)cursor=0;
                else {reader.CurrentTime=TimeSpan.FromSeconds(now);cursor=now;}
                generation=ticket;
                input=new MixerInput(format);
            }
            int read=reader.Read(block,0,block.Length);
            lock(gate){
                if(disposed)return;
                if(ticket!=epoch)continue;
                if(read==0){Monitor.Wait(gate,30);continue;}
                input.Push(block.AsSpan(0,read),Publish);
                cursor+=(double)read/format.AverageBytesPerSecond;
            }
        }
    }
    private void Publish(ReadOnlySpan<float> pcm)
    {
        pair.Push(pcm);
        if(portGain==0)return;
        float peak=0;
        foreach(float sample in pcm)peak=Math.Max(peak,Math.Abs(sample));
        portPeak=peak*portGain;
        Volatile.Write(ref portSample,Environment.TickCount64);
        portSend.Push(pcm);
    }
    private void Flush()
    {
        pair.Set(default);
        portSend.Set(0);
        portGain=portPeak=0;
        epoch++;
    }
    private void ClosePort()
    {
        lock(gate)Flush();
        var old=port;port=null;
        try{old?.Dispose();}catch(Exception ex){Logger.WriteLine("Cinema port closed: "+ex.GetType().Name);}
    }
    internal void Assign(string group,Func<int,MixerSend,IDisposable?> open)
    {
        if(disposed)return;
        int index=CinemaPort.Index(group);
        if(group==assignment && port is not CinemaPort{Stopped:true} &&
            (port!=null || index<0 || Environment.TickCount64<retry))return;
        ClosePort();
        assignment=group;
        if(index<0)return;
        retry=Environment.TickCount64+10000;
        try{port=open(index,portSend);}
        catch(Exception ex){Logger.WriteLine("Cinema port unavailable: "+ex.GetType().Name);}
    }

    // All route changes happen on the UI thread. Unplug before attaching to
    // another renderer, so there is never a second copy in the listener.
    private void Detach()
    {
        lock(gate)Flush();
        router?.RemoveCinema(pair);
        router=null;
        var old=local;local=null;
        try{old?.Dispose();}
        catch(Exception ex){Logger.WriteLine("Cinema output closed: "+ex.GetType().Name);}
        try{listener?.Dispose();}
        catch(Exception ex){Logger.WriteLine("Cinema device closed: "+ex.GetType().Name);}
        listener=null;
    }
    internal void Update(CreatorFeeds? owner,Func<string?> physical,FeedGain gain,
        TimeSpan time,bool running,bool seek,float virtualGain=0,bool systemTap=false)
    {
        if(disposed)return;
        if(router!=owner || failed && (local!=null || router!=null))Detach();
        if(failed){if(port!=null)ClosePort();return;}
        if(owner!=null && router==null){
            owner.AddCinema(pair);router=owner;
        }
        if(owner==null && local==null && running){
            try{
                using var system=new MMDeviceEnumerator();
                var id=physical()??throw new InvalidOperationException("No physical listener");
                listener=system.GetDevice(id);
                if(!MixerMicrophone.Output(listener.FriendlyName,SettingsForm.EndpointKind(listener)))
                    throw new InvalidOperationException("Cinema needs a physical listener");
                local=new WasapiOut(listener,AudioClientShareMode.Shared,true,40);
                using(var client=listener.AudioClient)
                    local.Init(new MixerOutput(pair.Mix[5],client.MixFormat));
                local.PlaybackStopped+= (sender,_)=>{if(sender==local)failed=true;};
                local.Play();
            }catch(Exception ex){
                failed=true;Detach();
                Logger.WriteLine("Cinema listener: "+ex.GetType().Name);
                return;
            }
        }
        lock(gate){
            // System loopback already feeds every enabled bus. Suppress the
            // direct copy only when that exact virtual route is available.
            bool viaSystem=port!=null && assignment=="System" && systemTap;
            var next=viaSystem?default:owner==null?new FeedGain(0,0,Personal:gain.Personal):owner.CinemaGain(gain);
            float send=port!=null && running?virtualGain:0;
            long elapsed=Environment.TickCount64-stamp;
            if(seek || playing!=running || stamp!=0 && running &&
                (elapsed>200 || Math.Abs(time.TotalSeconds-position-elapsed/1000d)>.12) ||
                pair.Active!=(running && next!=default) || throughSystem!=viaSystem ||
                (portGain==0)!=(send==0)){
                Flush();
            }
            playing=running;
            position=time.TotalSeconds;
            stamp=Environment.TickCount64;
            pair.Set(running?next:default);
            throughSystem=viaSystem;
            portGain=send;
            portSend.Set(send);
            Monitor.Pulse(gate);
        }
    }
    public void Dispose()
    {
        lock(gate){if(disposed)return;disposed=true;Monitor.Pulse(gate);}
        ClosePort();
        Detach();
    }
}
