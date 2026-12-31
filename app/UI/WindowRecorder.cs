using System.Diagnostics;
using System.Runtime.InteropServices;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.Imaging;
using Windows.Media.Core;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using GHelper.Streaming;

namespace GHelper.UI;

// The caller validates the game identity. There is no monitor, foreground
// lookup or alternate source. Optional audio must share the pinned window owner.
internal sealed class WindowRecorder(nint window,Func<bool> valid,int audioPid=0)
{
    private volatile bool stopping;
    private int samples;
    private volatile GameRecorderAudio? gameAudio;
    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(nint hwnd,out uint pid);

    // The synthetic encoder harness substitutes its generated audio owner.
    internal Func<nint,int,bool> OwnsWindow {private get;init;}=static (hwnd,pid)=>
        pid>0 && GetWindowThreadProcessId(hwnd,out uint owner)!=0 && owner==pid;

    private bool SourceValid()
    {
        if(stopping || window==0)return false;
        try{
            if((audioPid==0 || OwnsWindow(window,audioPid)) && valid())return !stopping;
        }catch(Exception){}
        Stop();
        return false;
    }
    internal bool AudioEnabled=>gameAudio?.Active==true;
    internal bool Started=>Volatile.Read(ref samples)>0;
    internal void Stop()
    {
        stopping=true;
        gameAudio?.Dispose();
    }

    internal async Task<string> RecordAsync(string directory)
    {
        if(!SourceValid() || !GraphicsCaptureSession.IsSupported())
            throw new InvalidOperationException("Game capture unavailable");
        var item=StreamBackdrop.CreateItem(window);
        var size=item.Size;
        if(!SourceValid() || size.Width<64 || size.Height<64)throw new InvalidOperationException("Game not visible");
        using var device=StreamBackdrop.CreateDevice();
        using var pool=Direct3D11CaptureFramePool.CreateFreeThreaded(device,DirectXPixelFormat.B8G8R8A8UIntNormalized,2,size);
        using var session=pool.CreateCaptureSession(item);
        session.IsCursorCaptureEnabled=false;
        uint w=(uint)size.Width,h=(uint)size.Height;
        var input=VideoEncodingProperties.CreateUncompressed(MediaEncodingSubtypes.Bgra8,w,h);
        input.FrameRate.Numerator=30;
        input.FrameRate.Denominator=1;
        using var audio=await GameRecorderAudio.TryOpenAsync(audioPid,SourceValid);
        gameAudio=audio;
        if(!SourceValid())throw new InvalidOperationException("Game capture cancelled");
        var video=new VideoStreamDescriptor(input);
        var stream=audio==null?new MediaStreamSource(video):new MediaStreamSource(video,audio.Descriptor);
        stream.BufferTime=TimeSpan.Zero;
        var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.HD1080p);
        profile.Audio=audio==null?null:AudioEncodingProperties.CreateAac(48000,2,192000);
        profile.Video.Bitrate=(uint)Math.Clamp((long)w*h*5,1_500_000,24_000_000);
        profile.Video.Width=w&~1u;
        profile.Video.Height=h&~1u;
        profile.Video.FrameRate.Numerator=30;
        profile.Video.FrameRate.Denominator=1;
        var clock=new Stopwatch();
        TimeSpan last=TimeSpan.Zero;
        Exception? failure=null;
        stream.Starting+=(_,args)=>args.Request.SetActualStartPosition(TimeSpan.Zero);
        async void Supply(MediaStreamSource sender,MediaStreamSourceSampleRequestedEventArgs args)
        {
            var request=args.Request;
            var deferral=request.GetDeferral();
            try{
                if(request.StreamDescriptor is AudioStreamDescriptor){
                    request.Sample=await audio!.NextAsync(clock,()=>stopping);
                    return;
                }
                long deadline=Environment.TickCount64+3000;
                long recheck=0;
                while(!stopping && Environment.TickCount64<deadline){
                    var wait=last.TotalMilliseconds+1000d/30-clock.Elapsed.TotalMilliseconds;
                    if(clock.IsRunning && wait>1)await Task.Delay((int)wait).ConfigureAwait(false);
                    if(stopping)break;
                    using var frame=pool.TryGetNextFrame();
                    if(frame==null){
                        // Idle windows emit few frames. Check the route periodically
                        // without reloading the process identity on every empty poll.
                        if(Environment.TickCount64>=recheck){
                            if(!SourceValid())break;
                            recheck=Environment.TickCount64+100;
                        }
                        await Task.Delay(8).ConfigureAwait(false);
                        continue;
                    }
                    if(frame.ContentSize.Width!=size.Width || frame.ContentSize.Height!=size.Height)break;
                    using var copy=await SoftwareBitmap.CreateCopyFromSurfaceAsync(frame.Surface,BitmapAlphaMode.Ignore);
                    var bytes=new Windows.Storage.Streams.Buffer(checked(w*h*4));
                    copy.CopyToBuffer(bytes);
                    if(!SourceValid())break;
                    last=clock.Elapsed;
                    if(!clock.IsRunning)clock.Start();
                    var sample=MediaStreamSample.CreateFromBuffer(bytes,last);
                    sample.Duration=TimeSpan.FromSeconds(1d/30);
                    request.Sample=sample;
                    Interlocked.Increment(ref samples);
                    return;
                }
                Stop();
                request.Sample=null;
            }catch(Exception ex){if(!stopping)failure=ex;Stop();}
            finally{deferral.Complete();}
        }
        void Closed(GraphicsCaptureItem _,object args)=>Stop();
        item.Closed+=Closed;
        stream.SampleRequested+=Supply;
        string path=Path.Combine(directory,$"WinXotic-{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.mp4");
        string pending=path+".partial";
        bool created=false;
        try{
            Directory.CreateDirectory(directory);
            var folder=await StorageFolder.GetFolderFromPathAsync(directory);
            var file=await folder.CreateFileAsync(Path.GetFileName(pending),CreationCollisionOption.FailIfExists);
            created=true;
            using(var output=await file.OpenAsync(FileAccessMode.ReadWrite)){
                var encoder=new MediaTranscoder{HardwareAccelerationEnabled=true};
                var job=await encoder.PrepareMediaStreamSourceTranscodeAsync(stream,output,profile);
                if(!job.CanTranscode || !SourceValid())throw new InvalidOperationException("Encoder or game unavailable");
                session.StartCapture();
                await job.TranscodeAsync();
            }
            if(failure!=null || samples<2)throw new InvalidOperationException("No usable game frames",failure);
            File.Move(pending,path);
            return path;
        }finally{
            Stop();
            item.Closed-=Closed;
            stream.SampleRequested-=Supply;
            try{if(created)File.Delete(pending);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }
}
