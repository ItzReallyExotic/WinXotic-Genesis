using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;


namespace GHelper;

internal sealed class VoiceCleaner : IDisposable
{
    [DllImport("rnnoise.dll",CallingConvention=CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    private static extern IntPtr rnnoise_create(IntPtr model);
    [DllImport("rnnoise.dll",CallingConvention=CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    private static extern float rnnoise_process_frame(IntPtr state,[Out] float[] output,[In] float[] input);
    [DllImport("rnnoise.dll",CallingConvention=CallingConvention.Cdecl)]
    [DefaultDllImportSearchPaths(DllImportSearchPath.AssemblyDirectory)]
    private static extern void rnnoise_destroy(IntPtr state);

    private IntPtr native;
    private readonly float[] input=new float[480],output=new float[480];
    private readonly float[] pcm=new float[480];
    private int filled,hold;
    private float envelope=1;
    internal volatile bool Heavy;
    private volatile float beforePeak,afterPeak;
    private long lastFrame;
    private bool Fresh=>Environment.TickCount64-Volatile.Read(ref lastFrame)<=100;
    internal float Before=>Fresh?beforePeak:0;
    internal float After=>Fresh?afterPeak:0;
    internal VoiceCleaner()
    {
        native=rnnoise_create(IntPtr.Zero);
        if(native==IntPtr.Zero)throw new InvalidOperationException("Noise filter unavailable");
    }
    internal void Process(ISampleProvider mono,Action<float[]>? send)
    {
        if(mono.WaveFormat.SampleRate!=48000 || mono.WaveFormat.Channels!=1 || native==IntPtr.Zero)
            throw new InvalidOperationException();
        while(true)
        {
            int count=mono.Read(input,filled,480-filled);
            if(count==0)return;
            filled+=count;
            if(filled<480)continue;
            ProcessFrame(send);
        }
    }
    internal void AcceptStereo(ReadOnlySpan<float> stereo,Action<float[]>? send)
    {
        for(int i=0;i+1<stereo.Length;i+=2)
        {
            input[filled++]=(stereo[i]+stereo[i+1])*.5f;
            if(filled==480)ProcessFrame(send);
        }
    }
    private void ProcessFrame(Action<float[]>? send)
    {
        filled=0;
        float before=0,after=0;
        for(int i=0;i<480;i++)
        {
            before=Math.Max(before,Math.Abs(input[i]));
            input[i]=Math.Clamp(input[i],-1,1)*32767;
        }
        float speech=rnnoise_process_frame(native,output,input);
        // Light keeps the original Heavy curve. Stronger gating uses the same
        // denoiser and 10 ms frame, with a lower floor and shorter release.
        bool strong=Heavy;
        if(speech>=(strong?.68f:.55f) || (hold>0 && speech>=(strong?.38f:.32f)))hold=strong?13:18;
        else if(hold>0)hold--;
        // Gentle downward expansion also attenuates quiet tonal noise mistaken for speech.
        float power=0;
        foreach(float sample in output)power+=sample*sample;
        float rms=MathF.Sqrt(power/480)/32768;
        float target=strong
            ? (hold==0 ? .003f : Math.Clamp(rms/.018f,.07f,1f))
            : (hold==0 ? .045f : Math.Clamp(rms/.009f,.24f,1f));
        float next=envelope+(target-envelope)*(target>envelope ? .99f : strong ? .23f : .12f);
        for(int i=0;i<480;i++)
        {
            float gain=envelope+(next-envelope)*(i+1)/480f;
            pcm[i]=Math.Clamp(output[i]*gain/32768,-1,1);
            after=Math.Max(after,Math.Abs(pcm[i]));
        }
        envelope=next;
        beforePeak=Math.Max(before,Before*.86f);
        afterPeak=Math.Max(after,After*.86f);
        Volatile.Write(ref lastFrame,Environment.TickCount64);
        send?.Invoke(pcm);
    }
    public void Dispose()
    {
        var handle=Interlocked.Exchange(ref native,IntPtr.Zero);
        if(handle!=IntPtr.Zero)rnnoise_destroy(handle);
    }
}

internal sealed class MicStream : IDisposable
{
    internal readonly VoiceCleaner Cleaner=new();
    private WasapiOut? playback;
    private volatile bool stopped;
    internal volatile bool Failed;
    private MixerSend? monitor;
    private Thread? worker;
    internal void ListenLevel(float value)=>monitor?.Set(value);
    internal void Start(MMDevice mic,MMDevice? output,Action<float[]>? tap=null)
    {
        string id=mic.ID;
        Action<float[]>? write=tap;
        if(output!=null)
        {
            playback=new WasapiOut(output,AudioClientShareMode.Shared,true,50);
            monitor=new MixerSend();
            monitor.Set(.5f);
            using var client=output.AudioClient;
            playback.Init(new MixerOutput(monitor,client.MixFormat));
            playback.PlaybackStopped+=(_,_)=>Failed=true;
            var stereo=new float[960];
            write=mono=>{
                for(int i=0;i<mono.Length;i++)stereo[2*i]=stereo[2*i+1]=mono[i];
                monitor.Push(stereo);
            };
            playback.Play();
        }
        StereoSink process=stereo=>Cleaner.AcceptStereo(stereo,write);
        var ready=new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        worker=AudioProducer.Start("WinXotic microphone",()=>{
            try
            {
                using var api=new MMDeviceEnumerator();
                using var device=api.GetDevice(id);
                using var capture=device.AudioClient;
                var format=capture.MixFormat;
                var converter=new MixerInput(format);
                int frameBytes=format.BlockAlign;
                // Keep each WinXotic mic stream separate from default-session app controls.
                capture.Initialize(AudioClientShareMode.Shared,AudioClientStreamFlags.None,300000,0,format,Guid.NewGuid());
                var reader=capture.AudioCaptureClient;
                var raw=new byte[capture.BufferSize*frameBytes];
                if(stopped)return;
                capture.Start();
                ready.TrySetResult();
                while(!stopped && !Failed)
                {
                    for(int n=0;n<16 && !stopped && reader.GetNextPacketSize()>0;n++)
                    {
                        var packet=reader.GetBuffer(out int frames,out var flags);
                        int length=frames*frameBytes;
                        try
                        {
                            if(length>raw.Length)continue;
                            if((flags&AudioClientBufferFlags.Silent)!=0)Array.Clear(raw,0,length);
                            else Marshal.Copy(packet,raw,0,length);
                        }
                        finally{reader.ReleaseBuffer(frames);}
                        if(!stopped)converter.Push(raw.AsSpan(0,length),process);
                    }
                    Thread.Sleep(4);
                }
                capture.Stop();
            }
            finally{Cleaner.Dispose();}
        },ex=>{Failed=true;ready.TrySetException(ex);Cleaner.Dispose();});
        try{ready.Task.WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();}
        catch{Dispose();throw;}
    }
    public void Dispose()
    {
        if(stopped)return;
        stopped=true;
        if(worker==null)Cleaner.Dispose();
        else worker.Join(80);
        try {playback?.Dispose();}catch(Exception){ }
    }
}
