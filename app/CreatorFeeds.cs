using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using NAudio.Wasapi.CoreAudioApi.Interfaces;
using NAudio.Wave;
using System.Runtime.InteropServices;
using System.Diagnostics;

namespace GHelper;

// Windows process loopback includes descendants of the selected audio session PID.
// It deliberately has no whole-desktop fallback.
internal sealed class AppTap : IDisposable
{
    [StructLayout(LayoutKind.Explicit,Size=24)]
    private struct Activation
    {
        [FieldOffset(0)] public ushort Type;
        [FieldOffset(8)] public int Size;
        [FieldOffset(16)] public IntPtr Data;
    }
    [DllImport("Mmdevapi.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    private static extern int ActivateAudioInterfaceAsync(string path,ref Guid iid,ref Activation args,
        IActivateAudioInterfaceCompletionHandler handler,out IActivateAudioInterfaceAsyncOperation operation);
    [ComVisible(true),ClassInterface(ClassInterfaceType.None)]
    private sealed class Completion : IActivateAudioInterfaceCompletionHandler
    {
        internal readonly TaskCompletionSource<AudioClient> Result=new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation)
        {
            try
            {
                operation.GetActivateResult(out int hr,out object obj);
                Marshal.ThrowExceptionForHR(hr);
                Result.TrySetResult(new AudioClient((IAudioClient)obj));
            }
            catch(Exception ex){Result.TrySetException(ex);}
        }
    }
    internal static async Task<AppTap> Create(int pid)
    {
        var args=new Activation { Type=65,Size=12,Data=Marshal.AllocCoTaskMem(12) };
        var completion=new Completion();
        try
        {
            Marshal.Copy(new[]{1,pid,0},0,args.Data,3);
            var iid=typeof(IAudioClient).GUID;
            Marshal.ThrowExceptionForHR(ActivateAudioInterfaceAsync(@"VAD\Process_Loopback",ref iid,ref args,completion,out var op));
            var client=await completion.Result.Task.ConfigureAwait(false);
            GC.KeepAlive(op);
            try{return new AppTap(client);}
            catch{client.Dispose();throw;}
        }
        finally{Marshal.FreeCoTaskMem(args.Data);}
    }
    private readonly AudioClient client;
    private readonly AudioCaptureClient reader;
    private readonly byte[] buffer;
    private readonly MixerInput converter;
    private readonly int frameBytes;
    private int state; // 0 idle, 1 servicing this client, 2 closed
    internal AppTap(AudioClient client,WaveFormat? native=null)
    {
        this.client=client;
        var format=native??MixerBus.Format;
        converter=new MixerInput(format);
        frameBytes=format.BlockAlign;
        client.Initialize(AudioClientShareMode.Shared,AudioClientStreamFlags.Loopback|AudioClientStreamFlags.AutoConvertPcm,
            1000000,0,format,Guid.Empty);
        reader=client.AudioCaptureClient;
        buffer=new byte[(native==null?12000:Math.Max(client.BufferSize,4800))*frameBytes];
        client.Start();
    }
    // WASAPI calls stay on a dedicated producer, never in the DSP/render path.
    internal void Drain(FeedPair target)
    {
        if(Interlocked.CompareExchange(ref state,1,0)!=0)return;
        try
        {
            for(int n=0;n<32 && reader.GetNextPacketSize()>0;n++)
            {
                IntPtr p=reader.GetBuffer(out int frames,out var flags);
                int length=frames*frameBytes;
                try
                {
                    if(length>buffer.Length)continue;
                    if((flags&AudioClientBufferFlags.Silent)!=0)Array.Clear(buffer,0,length);
                    else Marshal.Copy(p,buffer,0,length);
                }
                finally{reader.ReleaseBuffer(frames);}
                converter.Push(buffer.AsSpan(0,length),target.Accept);
            }
        }
        finally
        {
            // Invalidation may race a driver call. In that case this producer
            // owns teardown when the driver returns, never the UI thread.
            if(Interlocked.CompareExchange(ref state,0,1)==2)Release();
        }
    }
    public void Dispose()
    {
        if(Interlocked.Exchange(ref state,2)==0)
            _=Task.Run(()=>AudioProducer.InMta(()=>{Release();return true;}));
    }
    private void Release()
    {
        try{client.Stop();}catch(Exception){}
        try{client.Dispose();}catch(Exception){}
    }
    internal static AppTap OpenSystem(string id)
    {
        // Resolve and activate in the producer's MTA, never carry an STA
        // endpoint wrapper into capture. A late open is retired without use.
        var open=Task.Run(()=>AudioProducer.InMta(()=>{
            using var api=new MMDeviceEnumerator();
            using var device=api.GetDevice(id);
            var client=device.AudioClient;
            try{return new AppTap(client,client.MixFormat);}
            catch{client.Dispose();throw;}
        }));
        try{return open.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();}
        catch
        {
            _=open.ContinueWith(t=>{
                if(t.IsCompletedSuccessfully)t.Result.Dispose();
                else _=t.Exception;
            },TaskScheduler.Default);
            throw;
        }
    }
}

internal readonly record struct FeedGain(float Live,float Vod,float Chat=0,float Vod2=0,float Vod3=0,float Personal=0);
internal sealed class FeedPair
{
    internal const int Buses=6;
    internal readonly MixerSend[] Mix=Enumerable.Range(0,Buses).Select(_=>new MixerSend()).ToArray();
    internal readonly StereoSink Accept;
    private long lastSample,peaks,power;
    internal FeedPair(){Accept=Push;}
    private static long Pack(float l,float r)=>((long)BitConverter.SingleToUInt32Bits(l)<<32)|BitConverter.SingleToUInt32Bits(r);
    internal (float L,float R,float RmsL,float RmsR) Meter()
    {
        if(Environment.TickCount64-Volatile.Read(ref lastSample)>100)return default;
        long peak=Volatile.Read(ref peaks),rms=Volatile.Read(ref power);
        return (BitConverter.Int32BitsToSingle((int)(peak>>32)),BitConverter.Int32BitsToSingle((int)peak),
            BitConverter.Int32BitsToSingle((int)(rms>>32)),BitConverter.Int32BitsToSingle((int)rms));
    }
    internal void Set(FeedGain gain)
    {
        ReadOnlySpan<float> values=[gain.Live,gain.Vod,gain.Chat,gain.Vod2,gain.Vod3,gain.Personal];
        for(int i=0;i<Buses;i++)Mix[i].Set(values[i]);
    }
    internal void Push(ReadOnlySpan<float> pcm)
    {
        int count=pcm.Length/2;
        if(count==0)return;
        float left=0,right=0,sumL=0,sumR=0;
        for(int n=0;n<count;n++)
        {
            float l=pcm[n*2],r=pcm[n*2+1];
            left=Math.Max(left,Math.Abs(l));right=Math.Max(right,Math.Abs(r));
            sumL+=l*l;sumR+=r*r;
        }
        Volatile.Write(ref peaks,Pack(left,right));
        Volatile.Write(ref power,Pack(MathF.Sqrt(sumL/count),MathF.Sqrt(sumR/count)));
        Volatile.Write(ref lastSample,Environment.TickCount64);
        foreach(var send in Mix)send.Push(pcm);
    }
}

// A standalone relay bypasses the matrix by design. It must never share a
// destination with an active mixer, including a mixer in the other process.
// The kernel releases the last handle on process exit, including a crash.
internal sealed class MixerOutputLease(string name)
{
    internal static readonly MixerOutputLease Shared=new(@"Local\WinXoticMixer.DedicatedOutputs");
    internal EventWaitHandle? TryAcquire()
    {
        var handle=new EventWaitHandle(false,EventResetMode.ManualReset,name,out bool first);
        if(first)return handle;
        handle.Dispose();
        return null;
    }
    internal bool TryAcquireRelay(string? outputId,out EventWaitHandle? lease)
    {
        lease=outputId==null?null:TryAcquire();
        return outputId==null || lease!=null;
    }
}

// PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE also captures children
// with other endpoint assignments. Resolve ancestry before opening taps.
internal static class MixerTrees
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    private struct Entry
    {
        public uint Size,Usage;
        public int Pid;
        public UIntPtr Heap;
        public uint Module,Threads;
        public int Parent,Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    private static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateToolhelp32Snapshot(uint flags,uint pid);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    private static extern bool Process32FirstW(Microsoft.Win32.SafeHandles.SafeFileHandle snapshot,ref Entry entry);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    private static extern bool Process32NextW(Microsoft.Win32.SafeHandles.SafeFileHandle snapshot,ref Entry entry);
    internal static Dictionary<int,int> Parents(HashSet<string>? assignedImages=null,HashSet<int>? observed=null)
    {
        using var snapshot=CreateToolhelp32Snapshot(2,0);
        var entry=new Entry{Size=(uint)Marshal.SizeOf<Entry>()};
        var map=new Dictionary<int,int>();
        if(snapshot.IsInvalid || !Process32FirstW(snapshot,ref entry))return map;
        do
        {
            map[entry.Pid]=entry.Parent;
            // Include assigned descendants before their first audio session.
            if(assignedImages?.Contains(entry.Name)==true)observed?.Add(entry.Pid);
        }while(Process32NextW(snapshot,ref entry));
        if(Marshal.GetLastWin32Error()!=18)map.Clear(); // ERROR_NO_MORE_FILES
        return map;
    }
    internal static void Resolve(Dictionary<int,int> parents,Dictionary<int,string> groups,HashSet<int> observed,
        HashSet<int> blocked,HashSet<int> duplicates)
    {
        if(parents.Count==0){blocked.UnionWith(groups.Keys);return;}
        var matching=new List<(int Parent,int Child)>();
        foreach(var pid in observed)
        {
            if(!parents.ContainsKey(pid)){if(groups.ContainsKey(pid))blocked.Add(pid);continue;}
            int cursor=pid;
            var seen=new HashSet<int>{pid};
            while(parents.TryGetValue(cursor,out cursor) && cursor>0)
            {
                if(!seen.Add(cursor)){blocked.UnionWith(seen.Where(groups.ContainsKey));break;}
                if(!groups.TryGetValue(cursor,out var group))continue;
                if(groups.TryGetValue(pid,out var child) && group==child)matching.Add((cursor,pid));
                else blocked.Add(cursor);
            }
        }
        foreach(var pair in matching)
            if(!blocked.Contains(pair.Parent))duplicates.Add(pair.Child);
    }
}

internal sealed class CreatorFeeds : IDisposable
{
    internal const string LiveDevice="Voicemeeter AUX Input",VodDevice="Voicemeeter VAIO3 Input",ChatDevice="CABLE Input";
    internal const string BananaVod="Voicemeeter Input";
    internal const string Vod2Device="Voicemeeter In 4",Vod3Device="Voicemeeter In 5";
    internal static bool IsPort(string friendlyName,string originalName)
    {
        bool Match(string name)=>string.Equals(friendlyName,name,StringComparison.OrdinalIgnoreCase) ||
            friendlyName.StartsWith(name+" (VB-Audio",StringComparison.OrdinalIgnoreCase);
        if(Match(originalName) || (originalName=="Voicemeeter In 3" && Match("WinXotic Apps - Browser + Music")))return true;
        string? alias=originalName switch
        {
            BananaVod=>"WinXotic System Sounds",
            "Voicemeeter In 1"=>"WinXotic Game",
            "Voicemeeter In 2"=>"WinXotic Chat",
            "Voicemeeter In 3"=>"WinXotic Apps",
            LiveDevice=>"WinXotic Audience",
            VodDevice=>"WinXotic VOD 1",
            Vod2Device=>"WinXotic VOD 2",
            Vod3Device=>"WinXotic VOD 3",
            _=>null
        };
        return alias!=null && Match(alias);
    }
    internal string VodEndpoint=>VodDevice;
    private const int PersonalBus=5;
    internal bool HasChat=>players[2]!=null;
    internal bool HasVod=>players[1]!=null;
    internal bool HasVod2=>players[3]!=null;
    internal bool HasVod3=>players[4]!=null;
    internal string? ListenerId { get; private set; }
    internal bool HasPersonal=>players[PersonalBus]!=null;
    private readonly MixerBus[] mixes=Enumerable.Range(0,FeedPair.Buses).Select(_=>new MixerBus()).ToArray();
    private readonly WasapiOut?[] players=new WasapiOut?[FeedPair.Buses];
    private MMDevice? listener;
    private readonly object listenerSync=new();
    // Prime a new device with silence. Only one render thread may consume the
    // Personal queue, even when the old and new devices run at different rates.
    private sealed class ListenerSource(CreatorFeeds owner,WasapiOut player) : ISampleProvider
    {
        public WaveFormat WaveFormat=>owner.mixes[PersonalBus].WaveFormat;
        public int Read(float[] samples,int offset,int count)
        {
            if(Volatile.Read(ref owner.players[PersonalBus])==player)
            {
                owner.mixes[PersonalBus].Read(samples,offset,count);
                // A switch may have retired this renderer during the read.
                if(Volatile.Read(ref owner.players[PersonalBus])==player)return count;
            }
            Array.Clear(samples,offset,count);
            return count;
        }
    }
    private readonly List<MMDevice> devices=[];
    private readonly HashSet<string> destinationsInUse=new(StringComparer.OrdinalIgnoreCase);
    private int conflict;
    internal bool OutputConflict=>Volatile.Read(ref conflict)!=0;
    // Keep draining the bounded sends while isolated. Recovery requires
    // deliberate reopening, never an automatic unmute on a quiet packet.
    internal sealed class GuardedOutput(CreatorFeeds owner,ISampleProvider source) : ISampleProvider
    {
        public WaveFormat WaveFormat=>source.WaveFormat;
        public int Read(float[] samples,int offset,int count)
        {
            int read=source.Read(samples,offset,count);
            if(owner.OutputConflict)Array.Clear(samples,offset,read);
            return read;
        }
    }
    internal void HoldOutputs()=>Interlocked.Exchange(ref conflict,1);
    private async Task WatchOutputs(string[] ids)
    {
        try
        {
            while(!disposed && !OutputConflict)
            {
                await Task.Delay(400).ConfigureAwait(false);
                if(disposed)return;
                using var system=new MMDeviceEnumerator();
                foreach(var role in new[]{Role.Multimedia,Role.Communications,Role.Console})
                {
                    if(!system.HasDefaultAudioEndpoint(DataFlow.Render,role))continue;
                    using var endpoint=system.GetDefaultAudioEndpoint(DataFlow.Render,role);
                    if(ids.Contains(endpoint.ID,StringComparer.OrdinalIgnoreCase)){HoldOutputs();return;}
                }
                foreach(var id in ids)
                {
                    using var device=system.GetDevice(id);
                    var sessions=device.AudioSessionManager.Sessions;
                    for(int i=0;i<sessions.Count;i++)
                    {
                        using var session=sessions[i];
                        if(CompetingSignal(session)){HoldOutputs();return;}
                    }
                }
            }
        }
        catch(Exception){if(!disposed)HoldOutputs();}
    }
    private (string Id,AppTap Capture,FeedPair Pair)? systemTap;
    private readonly Dictionary<int,(AppTap Capture,FeedPair Pair)> taps=[];
    private readonly object sync=new();
    private Thread? pump;
    private volatile bool disposed;
    private (AppTap Capture,FeedPair Pair)[] sources=[];
    private void PublishSources()
    {
        var next=taps.Values.ToList();
        if(systemTap is {} system)next.Add((system.Capture,system.Pair));
        Volatile.Write(ref sources,next.ToArray());
    }
    internal volatile bool ExclusiveBusy;
    private void Track(Exception ex)
    {
        if(ex.GetBaseException().HResult==unchecked((int)0x8889000A))ExclusiveBusy=true;
    }
    internal bool OwnsEndpoint(string? id)
    {
        lock(sync)return id!=null && (destinationsInUse.Contains(id) || listener?.ID==id || systemTap?.Id==id);
    }
    private EventWaitHandle? ownership;
    private long revision;
    internal long Version {get {lock(sync)return revision;}}
    internal (float L,float R,float RmsL,float RmsR) Meter(int pid)
    {
        if(pid==0)return microphone.Meter();
        if(!Monitor.TryEnter(sync))return default;
        try
        {
            if(pid==-1)return systemTap?.Pair.Meter()??default;
            return taps.TryGetValue(pid,out var tap)?tap.Pair.Meter():default;
        }
        finally{Monitor.Exit(sync);}
    }
    private FeedGain Available(FeedGain gain)=>gain with
    {
        Live=players[0]!=null?gain.Live:0,Vod=players[1]!=null?gain.Vod:0,
        Chat=HasChat?gain.Chat:0,Vod2=HasVod2?gain.Vod2:0,
        Vod3=HasVod3?gain.Vod3:0,Personal=HasPersonal?gain.Personal:0
    };
    // This input captures all audio on a dedicated virtual System endpoint.
    // Never fall back to a physical speaker, default device or mix destination.
    internal void AttachSystem(string endpointId,FeedGain gain)
    {
        lock(sync)
        {
            if(disposed || ownership==null)throw new InvalidOperationException("Mixer is closed");
            if(systemTap is {} active && active.Id==endpointId)
            {
                active.Pair.Set(Available(gain));
                return;
            }
            var device=devices.SingleOrDefault(d=>string.Equals(endpointId,d.ID,StringComparison.OrdinalIgnoreCase));
            if(device==null || device.State!=DeviceState.Active || device.DataFlow!=DataFlow.Render ||
                destinationsInUse.Contains(device.ID) || listener?.ID==device.ID ||
                !device.DeviceFriendlyName.StartsWith("VB-Audio Voicemeeter",StringComparison.OrdinalIgnoreCase) ||
                !IsPort(device.FriendlyName,BananaVod))
                throw new InvalidOperationException("Select a dedicated virtual System endpoint");
            var pair=new FeedPair();
            pair.Set(Available(gain));
            // Reuse the shared-mode loopback reader and the existing 10 ms
            // capture pump. MixerInput converts to 48 kHz stereo float.
            var capture=AppTap.OpenSystem(device.ID);
            try
            {
                DetachSystem();
                for(int bus=0;bus<mixes.Length;bus++)mixes[bus].AddMixerInput(pair.Mix[bus]);
                systemTap=(device.ID,capture,pair);
                PublishSources();
            }
            catch
            {
                for(int bus=0;bus<mixes.Length;bus++)mixes[bus].RemoveMixerInput(pair.Mix[bus]);
                capture.Dispose();
                throw;
            }
        }
    }
    internal void SystemLevel(FeedGain gain)
    {
        lock(sync)systemTap?.Pair.Set(Available(gain));
    }
    internal void DetachSystem()
    {
        lock(sync)
        {
            if(systemTap is not {} tap)return;
            systemTap=null;
            PublishSources();
            tap.Pair.Set(default);
            for(int bus=0;bus<mixes.Length;bus++)mixes[bus].RemoveMixerInput(tap.Pair.Mix[bus]);
            try{tap.Capture.Dispose();}catch(Exception){}
        }
    }
    internal void InvalidateRoutes(Func<int,FeedGain> next,FeedGain mic)
    {
        lock(sync)
        {
            revision++;
            foreach(var (pid,tap) in taps)tap.Pair.Set(Available(next(pid)));
            MicLevel(mic);
        }
    }
    internal void HoldTrees(HashSet<int> blocked)
    {
        lock(sync)
            foreach(int pid in blocked)
                if(taps.TryGetValue(pid,out var tap))
                    for(int bus=0;bus<PersonalBus;bus++)tap.Pair.Mix[bus].Set(0);
    }
    internal volatile bool Fault;
    private readonly FeedPair microphone=new();
    private readonly float[] stereo=new float[960];
    private bool headphones;
    private FeedGain micRequest;
    internal void MicLevel(FeedGain gain)
    {
        lock(listenerSync)
        {
            micRequest=gain;
            microphone.Set(Available(headphones?gain:gain with {Personal=0}));
        }
    }
    internal void Voice(float[] mono)
    {
        int frames=Math.Min(stereo.Length/2,mono.Length);
        for(int i=0;i<frames;i++)stereo[i*2]=stereo[i*2+1]=mono[i];
        microphone.Push(stereo.AsSpan(0,frames*2));
    }
    internal int Count { get {lock(sync)return taps.Count;} }
    // WASAPI loopback readers appear as active sessions on the render endpoint.
    // Membership alone cannot distinguish them from another audio producer.
    internal static bool CompetingSignal(AudioSessionControl session)
    {
        if(session.IsSystemSoundsSession || session.GetProcessID==Environment.ProcessId ||
            session.State!=AudioSessionState.AudioSessionStateActive)return false;
        return session.AudioMeterInformation.MasterPeakValue>0;
    }
    internal static bool CanMonitorMic(MMDevice device)
    {
        // Windows EndpointFormFactor.Headphones or Headset. Unknown devices fail closed.
        try{return device.DataFlow==DataFlow.Render &&
            Convert.ToInt32(device.Properties[PropertyKeys.PKEY_AudioEndpoint_FormFactor].Value) is 3 or 5;}
        catch(Exception){return false;}
    }
    internal bool SwitchListener(string id)
    {
        MMDevice? next=null;
        WasapiOut? replacement=null;
        try
        {
            using var system=new MMDeviceEnumerator();
            next=system.GetDevice(id);
            if(next.State!=DeviceState.Active || next.DataFlow!=DataFlow.Render)return false;
            string[] reserved=["WinXotic","VB-Audio","Voicemeeter","CABLE Input","Virtual Cable","Steam Streaming"];
            if(reserved.Any(s=>next.FriendlyName.Contains(s,StringComparison.OrdinalIgnoreCase) ||
                next.DeviceFriendlyName.Contains(s,StringComparison.OrdinalIgnoreCase)))return false;
            bool canMonitor=CanMonitorMic(next);
            var candidate=new WasapiOut(next,AudioClientShareMode.Shared,true,30);
            replacement=candidate;
            using(var client=next.AudioClient)candidate.Init(new MixerOutput(new ListenerSource(this,candidate),client.MixFormat));
            candidate.PlaybackStopped+=(_,_)=>{if(Volatile.Read(ref players[PersonalBus])==candidate)Fault=true;};
            candidate.Play();
            lock(sync)
            lock(listenerSync)
            {
                if(disposed || ownership==null || candidate.PlaybackState!=PlaybackState.Playing)return false;
                // Exclude the entire send (including its last-frame mute ramp)
                // from speaker renders. Never add it while speakers own the bus.
                if(headphones && !canMonitor)mixes[PersonalBus].RemoveMixerInput(microphone.Mix[PersonalBus]);
                replacement=players[PersonalBus];
                Volatile.Write(ref players[PersonalBus],candidate);
                if(!headphones && canMonitor)mixes[PersonalBus].AddMixerInput(microphone.Mix[PersonalBus]);
                headphones=canMonitor;
                MicLevel(micRequest);
                (listener,next)=(next,listener);
                ListenerId=id;
            }
            return true;
        }
        catch(Exception ex){Track(ex);return false;}
        finally
        {
            try{replacement?.Dispose();}catch(Exception){}
            try{next?.Dispose();}catch(Exception){}
        }
    }
    internal void Open(string? listeningId=null,bool personalOnly=false)
    {
        if(disposed || ownership!=null)throw new InvalidOperationException("Mixer cannot be reopened");
        ownership=MixerOutputLease.Shared.TryAcquire() ??
            throw new InvalidOperationException("Another mixer is using the outputs");
        using var system=new MMDeviceEnumerator();
        using var main=system.GetDefaultAudioEndpoint(DataFlow.Render,Role.Multimedia);
        foreach(var d in system.EnumerateAudioEndPoints(DataFlow.Render,DeviceState.Active))devices.Add(d);
        var defaults=new HashSet<string>(StringComparer.OrdinalIgnoreCase){main.ID};
        foreach(var role in new[]{Role.Console,Role.Communications})
            try{using var d=system.GetDefaultAudioEndpoint(DataFlow.Render,role);defaults.Add(d.ID);}
            catch(COMException){}
        bool IsOutput(MMDevice device,string name)=>IsPort(device.FriendlyName,name) &&
            device.DeviceFriendlyName.StartsWith("VB-Audio",StringComparison.OrdinalIgnoreCase);
        // Base VAIO stays available for System even without the optional VOD devices.
        string[] destinations=[LiveDevice,VodEndpoint,ChatDevice,Vod2Device,Vod3Device];
        for(int index=0;!personalOnly && index<destinations.Length;index++)
        {
            int bus=index;
            try
            {
                var name=destinations[bus];
                var device=devices.SingleOrDefault(d=>IsOutput(d,name));
                if(device==null)throw new InvalidOperationException("Missing virtual output");
                if(defaults.Contains(device.ID))throw new InvalidOperationException("Use dedicated outputs");
                var sessions=device.AudioSessionManager.Sessions;
                for(int i=0;i<sessions.Count;i++)
                {
                    using var s=sessions[i];
                    if(CompetingSignal(s))throw new InvalidOperationException("Output already in use");
                }
                var player=new WasapiOut(device,AudioClientShareMode.Shared,true,50);
                players[bus]=player;
                mixes[bus].AddMixerInput(microphone.Mix[bus]);
                using(var client=device.AudioClient)player.Init(new MixerOutput(new GuardedOutput(this,mixes[bus]),client.MixFormat));
                player.PlaybackStopped+=(_,_)=>{if(players[bus]==player)Fault=true;};
                player.Play();
                destinationsInUse.Add(device.ID);
            }
            catch(Exception ex)
            {
                Track(ex);
                if(bus==0)throw;
                // Missing or occupied optional buses never shift another send's index.
                var player=players[bus];
                players[bus]=null;
                try{player?.Dispose();}catch(Exception){}
            }
        }
        if(personalOnly)listeningId??=main.ID;
        if(listeningId!=null && !SwitchListener(listeningId))throw new InvalidOperationException("Listening device unavailable");
        pump=AudioProducer.Start("WinXotic audio capture",CaptureLoop,ex=>{Track(ex);Fault=true;});
        if(destinationsInUse.Count!=0)_=WatchOutputs(destinationsInUse.ToArray());
    }
    private void CaptureLoop()
    {
        while(!disposed)
        {
            var current=Volatile.Read(ref sources);
            try{foreach(var tap in current)tap.Capture.Drain(tap.Pair);}
            catch(Exception ex){Track(ex);Fault=true;return;}
            Thread.Sleep(current.Length==0?15:4);
        }
    }
    internal async Task Update(Dictionary<int,FeedGain> desired,long? version=null)
    {
        long expected;
        lock(sync)
        {
            if(disposed)return;
            expected=revision;
            if(version.HasValue && version.Value!=expected)return;
            foreach(var pid in taps.Keys.ToArray())
            {
                var old=taps[pid];
                if(desired.TryGetValue(pid,out var gain)){old.Pair.Set(Available(gain));continue;}
                old.Pair.Set(default);
                for(int j=0;j<mixes.Length;j++)mixes[j].RemoveMixerInput(old.Pair.Mix[j]);
                taps.Remove(pid);
                PublishSources();
                old.Capture.Dispose();
            }
        }
        foreach(var (pid,gain) in desired)
        {
            lock(sync){if(disposed)return;if(taps.ContainsKey(pid))continue;}
            var capture=await AppTap.Create(pid).ConfigureAwait(false);
            lock(sync)
            {
                if(disposed || revision!=expected){capture.Dispose();return;}
                var pair=new FeedPair();
                pair.Set(Available(gain));
                taps.Add(pid,(capture,pair));
                PublishSources();
                for(int j=0;j<mixes.Length;j++)mixes[j].AddMixerInput(pair.Mix[j]);
            }
        }
    }
    public void Dispose()
    {
        lock(sync)
        {
            if(disposed)return;
            disposed=true;
            Volatile.Write(ref sources,[]);
            DetachSystem();
            foreach(var tap in taps.Values){try{tap.Capture.Dispose();}catch(Exception){}}
            taps.Clear();
        }
        for(int j=0;j<players.Length;j++)
        {
            var player=players[j];
            Volatile.Write(ref players[j],null);
            try{player?.Dispose();}catch(Exception){}
        }
        listener?.Dispose();
        foreach(var d in devices)d.Dispose();
        ownership?.Dispose();
    }
}
