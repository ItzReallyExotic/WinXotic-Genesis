using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Media.Core;
using Windows.Media.MediaProperties;

namespace GHelper.UI;

// Windows process loopback includes child processes. Reject any observed
// child, including launchers and browsers. This is an opt-in process-tree
// feature, not a guarantee that a short-lived child can never be heard.
internal sealed class GameRecorderAudio : IDisposable
{
    private readonly AppTap tap;
    private readonly Func<bool> valid;
    private readonly FeedPair feed=new(); // private queue, never connected to any renderer
    private readonly object lifetime=new();
    private volatile bool stopped, armed;
    internal bool Active=>!stopped;
    private long blocks;
    private const int BlockMs=20;
    internal AudioStreamDescriptor Descriptor {get;}=new(AudioEncodingProperties.CreatePcm(48000,2,16));

    internal static bool Isolated(int pid,Dictionary<int,int> parents)=>
        pid>0 && pid!=Environment.ProcessId && parents.ContainsKey(pid) && !parents.ContainsValue(pid);

    internal static async Task<GameRecorderAudio?> TryOpenAsync(int pid,Func<bool> valid)
    {
        if(pid<=0 || pid==Environment.ProcessId || !OperatingSystem.IsWindowsVersionAtLeast(10,0,20348))return null;
        AppTap? tap=null;
        try{
            if(!valid() || !Isolated(pid,MixerTrees.Parents()))return null;
            var opening=Task.Run(()=>AppTap.Create(pid));
            try{tap=await opening.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);}
            catch{
                _=opening.ContinueWith(t=>{
                    if(t.IsCompletedSuccessfully)t.Result.Dispose();
                    else _=t.Exception;
                },TaskScheduler.Default);
                return null;
            }
            if(!valid() || !Isolated(pid,MixerTrees.Parents()))return null;
            var audio=new GameRecorderAudio(tap,pid,valid);
            tap=null;
            return audio;
        }catch(Exception){return null;}
        finally{tap?.Dispose();}
    }

    private GameRecorderAudio(AppTap capture,int pid,Func<bool> valid)
    {
        tap=capture;
        this.valid=valid;
        AudioProducer.Start("WinXotic game recording audio",()=>{
            long check=0;
            bool listening=false;
            while(!stopped){
                if(Environment.TickCount64>=check){
                    if(!valid() || !Isolated(pid,MixerTrees.Parents())){Dispose();return;}
                    check=Environment.TickCount64+100;
                }
                tap.Drain(feed);
                if(armed && !listening){
                    // Discard pre-roll, including data queued during encoder setup.
                    lock(lifetime){
                        if(stopped)return;
                        feed.Set(new FeedGain(1,0));
                        listening=true;
                    }
                }
                Thread.Sleep(5);
            }
        },_=>Dispose());
    }

    internal static byte[] ReadPcm(FeedPair feed)
    {
        Span<float> samples=stackalloc float[48*BlockMs*2];
        samples.Clear();
        feed.Mix[0].Add(samples);
        var bytes=new byte[samples.Length*2];
        var pcm=MemoryMarshal.Cast<byte,short>(bytes.AsSpan());
        for(int i=0;i<samples.Length;i++){
            float value=float.IsFinite(samples[i])?samples[i]:0;
            pcm[i]=(short)Math.Clamp(value*32768f,-32768f,32767f);
        }
        return bytes;
    }

    internal async Task<MediaStreamSample?> NextAsync(Stopwatch clock,Func<bool> ending)
    {
        if(ending())return null;
        // The transcoder can request audio before the first video frame.
        // Do not wait on a video request the encoder has yet to issue.
        long index=Interlocked.Increment(ref blocks)-1;
        var start=TimeSpan.FromMilliseconds(index*BlockMs);
        if(clock.IsRunning){
            armed=true;
            while(!ending() && start>clock.Elapsed)
                await Task.Delay(Math.Clamp((int)(start-clock.Elapsed).TotalMilliseconds,1,BlockMs)).ConfigureAwait(false);
        }else if(index>0)await Task.Delay(BlockMs).ConfigureAwait(false);
        if(ending())return null;
        byte[] bytes=ReadPcm(feed);
        // A stale window or changed Game route must suppress even queued PCM.
        if(!stopped){
            try{if(!valid())Dispose();}
            catch(Exception){Dispose();}
        }
        if(stopped || !armed)Array.Clear(bytes);
        var sample=MediaStreamSample.CreateFromBuffer(bytes.AsBuffer(),start);
        sample.Duration=TimeSpan.FromMilliseconds(BlockMs);
        return sample;
    }

    public void Dispose()
    {
        lock(lifetime){
            if(stopped)return;
            stopped=true;
            feed.Set(default);
        }
        // AppTap uses an interlocked state. An in-flight Drain owns final
        // COM teardown, otherwise disposal is scheduled on its own MTA.
        tap.Dispose();
    }
}
