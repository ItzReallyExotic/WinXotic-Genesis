using NAudio.Wave;
using System.Buffers.Binary;
using System.Runtime.InteropServices;

namespace GHelper;

internal static class MixerMute
{
    internal static bool Silent(int mask,int row,bool routed,bool endpointMuted=false)
        => endpointMuted || !routed || (mask & (1<<row))!=0;
    internal static bool BlockFilter(int mask,int relayMask)
        => (mask&63)==63 || (mask&relayMask)!=0;
}

internal static class AudioProducer
{
    [DllImport("ole32.dll")] private static extern int CoInitializeEx(IntPtr reserved,uint flags);
    [DllImport("ole32.dll")] private static extern void CoUninitialize();
    internal static T InMta<T>(Func<T> work)
    {
        Marshal.ThrowExceptionForHR(CoInitializeEx(IntPtr.Zero,0));
        try{return work();}finally{CoUninitialize();}
    }
    internal static Thread Start(string name,Action work,Action<Exception> failure)
    {
        var thread=new Thread(()=>{
            try
            {
                Marshal.ThrowExceptionForHR(CoInitializeEx(IntPtr.Zero,0));
                try{work();}finally{CoUninitialize();}
            }
            catch(Exception ex){failure(ex);}
        }){IsBackground=true,Name=name};
        thread.Start();
        return thread;
    }
}

// One producer and one consumer per send. Publication follows the sample writes.
// Control changes use one atomic word. A mute boundary discards queued audio
// even if mute and unmute arrive between two render calls.
internal sealed class MixerSend : ISampleProvider
{
    internal bool ImmediateMonitorStart;
    internal const int RampFrames=336; // 7 ms at 48 kHz
    private const int Capacity=8192,Mask=Capacity-1;
    private readonly float[] audio=new float[Capacity*2];
    private readonly uint[] epochs=new uint[Capacity];
    private long write,read,request;
    internal float RequestedGain=>BitConverter.Int32BitsToSingle((int)Volatile.Read(ref request));
    private uint epoch;
    private float level,target,step,lastLeft,lastRight;
    private int remaining;
    public WaveFormat WaveFormat=>MixerBus.Format;
    internal void Set(float value)
    {
        value=float.IsFinite(value)?Math.Clamp(value,0,1):0;
        long old,next;
        do
        {
            old=Volatile.Read(ref request);
            float previous=BitConverter.Int32BitsToSingle((int)old);
            if(previous==value)return;
            uint boundary=(uint)(old>>32);
            if(value==0)boundary++;
            next=((long)boundary<<32)|BitConverter.SingleToUInt32Bits(value);
        }while(Interlocked.CompareExchange(ref request,next,old)!=old);
    }
    internal void Push(ReadOnlySpan<float> src)
    {
        long plan=Volatile.Read(ref request);
        if((int)plan==0)return;
        long end=write;
        int frames=Math.Min(src.Length/2,Capacity-(int)(end-Volatile.Read(ref read)));
        for(int i=0;i<frames;i++,end++)
        {
            int p=(int)end&Mask;
            audio[p*2]=src[i*2];audio[p*2+1]=src[i*2+1];
            epochs[p]=(uint)(plan>>32);
        }
        Volatile.Write(ref write,end);
    }
    public int Read(float[] buffer,int offset,int count)
    {
        var samples=buffer.AsSpan(offset,count);
        samples.Clear();Add(samples);
        return count;
    }
    internal void Add(Span<float> mix)
    {
        long plan=Volatile.Read(ref request);
        float desired=BitConverter.Int32BitsToSingle((int)plan);
        uint generation=(uint)(plan>>32);
        long start=read,end=Volatile.Read(ref write);
        if(generation!=epoch)
        {
            epoch=generation;
            if(desired>0){level=target=0;remaining=0;}
        }
        if(desired!=target)
        {
            target=desired;
            // Only a newly selected mic listener starts at the live send gain.
            // Fader changes and every outbound bus retain their normal ramp.
            if(ImmediateMonitorStart && level==0 && desired>0){level=target;remaining=0;}
            else{remaining=RampFrames;step=(target-level)/RampFrames;}
        }
        if(desired==0)
        {
            Volatile.Write(ref read,end);
            // Silence this send on the first render after mute. Other sends
            // may already have added samples to the shared destination.
            level=target=lastLeft=lastRight=0;
            remaining=0;
            return;
        }
        while(start<end && epochs[(int)start&Mask]!=generation)start++;
        int n=Math.Min(mix.Length/2,(int)(end-start));
        for(int i=0;i<n;i++,start++)
        {
            int p=((int)start&Mask)*2;
            if(remaining>0)level=--remaining==0?target:level+step;
            lastLeft=audio[p];lastRight=audio[p+1];
            mix[i*2]+=lastLeft*level;mix[i*2+1]+=lastRight*level;
        }
        if(n<mix.Length/2)lastLeft=lastRight=0;
        Volatile.Write(ref read,start);
    }
}

// Copy on the control thread only. Render sees a complete immutable list.
internal sealed class MixerBus : ISampleProvider
{
    internal static readonly WaveFormat Format=WaveFormat.CreateIeeeFloatWaveFormat(48000,2);
    public WaveFormat WaveFormat=>Format;
    private MixerSend[] inputs=[];
    private int reading;
    internal void AddMixerInput(MixerSend input)=>Volatile.Write(ref inputs,[..inputs,input]);
    internal void RemoveMixerInput(MixerSend input)=>Volatile.Write(ref inputs,Array.FindAll(inputs,item=>item!=input));
    public int Read(float[] samples,int offset,int count)
    {
        var span=samples.AsSpan(offset,count);
        span.Clear();
        // During A/B device replacement the retiring renderer can still be
        // finishing a block. Never block a driver or consume a queue twice.
        if(Interlocked.Exchange(ref reading,1)!=0)return count;
        try{foreach(var send in Volatile.Read(ref inputs))send.Add(span);}
        finally{Volatile.Write(ref reading,0);}
        return count;
    }
}

// Streaming polyphase low-pass conversion. Coefficients and history are
// allocated at configuration. Integer phase avoids drift across packet sizes.
internal sealed class StereoRate
{
    private const int Taps=32,Phases=256;
    private readonly int input,output;
    private readonly float[] history=new float[Taps*2];
    private readonly float[]? kernel;
    private int phase,head;
    internal StereoRate(int sourceHz,int destinationHz)
    {
        if(sourceHz is < 8000 or > 384000 || destinationHz is < 8000 or > 384000)
            throw new NotSupportedException("Unsupported audio sample rate");
        input=sourceHz;output=destinationHz;phase=output;
        if(input==output)return;
        kernel=new float[Taps*Phases];
        double cutoff=Math.Min(1,(double)output/input)*.95;
        for(int p=0;p<Phases;p++)
        {
            double sum=0;
            for(int i=0;i<Taps;i++)
            {
                double x=i-15+p/(double)Phases;
                double w=.42+.5*Math.Cos(Math.PI*x/16)+.08*Math.Cos(Math.PI*x/8);
                double k=w*(x==0?cutoff:Math.Sin(Math.PI*x*cutoff)/(Math.PI*x));
                kernel[p*Taps+i]=(float)k;sum+=k;
            }
            for(int i=0;i<Taps;i++)kernel[p*Taps+i]/=(float)sum;
        }
    }
    internal int Needed(int frames)=>frames<=0?0:(int)((phase+(long)(frames-1)*input)/output);
    internal int Convert(ReadOnlySpan<float> src,Span<float> dst)
    {
        if(kernel==null){src.CopyTo(dst);return src.Length;}
        int n=0,j=0;
        while(j+1<dst.Length)
        {
            while(phase>=output)
            {
                if(n>=src.Length)return j;
                head=(head-1)&(Taps-1);
                history[head*2]=src[n++];history[head*2+1]=src[n++];
                phase-=output;
            }
            float l=0,r=0;
            int k=phase*Phases/output*Taps;
            for(int i=0;i<Taps;i++)
            {
                int h=((head+i)&(Taps-1))*2;
                float scale=kernel[k+i];
                l+=history[h]*scale;r+=history[h+1]*scale;
            }
            dst[j++]=l;dst[j++]=r;phase+=input;
        }
        return j;
    }
}

internal sealed class MixerCodec
{
    private readonly int width,channels;
    private readonly bool ieee;
    private readonly float[] left,right;
    internal readonly int FrameBytes;
    internal MixerCodec(WaveFormat format)
    {
        channels=format.Channels;width=format.BitsPerSample/8;
        var enc=format.Encoding;
        if(format is WaveFormatExtensible ext)
            enc=ext.SubFormat==new Guid("00000003-0000-0010-8000-00aa00389b71")?WaveFormatEncoding.IeeeFloat:
                ext.SubFormat==new Guid("00000001-0000-0010-8000-00aa00389b71")?WaveFormatEncoding.Pcm:WaveFormatEncoding.Extensible;
        ieee=enc==WaveFormatEncoding.IeeeFloat;
        FrameBytes=width*channels;
        if(channels is < 1 or > 32 || format.BlockAlign!=FrameBytes || format.BitsPerSample!=width*8 ||
            (ieee?width is not (4 or 8):enc!=WaveFormatEncoding.Pcm || width is <1 or >4))
            throw new NotSupportedException("Unsupported shared endpoint format");
        left=new float[channels];right=new float[channels];
        // Standard Windows order FL FR FC LFE BL BR SL SR. Retain every
        // surround pair and reserve headroom for correlated channels.
        for(int c=0;c<channels;c++)
        {
            if(channels==1)left[c]=right[c]=1;
            else if(c==0)left[c]=1;
            else if(c==1)right[c]=1;
            else if(channels==4){if(c==2)left[c]=.7071f;else right[c]=.7071f;}
            else if(c==2)left[c]=right[c]=.7071f;
            else if(c==3 && channels>=6)left[c]=right[c]=.25f;
            else if((c&1)==(channels==5?1:0))left[c]=.7071f;
            else right[c]=.7071f;
        }
        float scale=Math.Max(left.Sum(),right.Sum());
        for(int i=0;i<channels;i++){left[i]/=scale;right[i]/=scale;}
    }
    private float Sample(ReadOnlySpan<byte> b)
    {
        if(ieee)
        {
            float f=width==4?BinaryPrimitives.ReadSingleLittleEndian(b):(float)BinaryPrimitives.ReadDoubleLittleEndian(b);
            return float.IsFinite(f)?Math.Clamp(f,-1,1):0;
        }
        return width switch
        {
            1=>(b[0]-128)/128f,
            2=>BinaryPrimitives.ReadInt16LittleEndian(b)/32768f,
            3=>((b[0]<<8)|(b[1]<<16)|(b[2]<<24))/2147483648f,
            _=>BinaryPrimitives.ReadInt32LittleEndian(b)/2147483648f
        };
    }
    internal void Decode(ReadOnlySpan<byte> src,Span<float> dst)
    {
        int at=0;
        for(int p=0;p<src.Length;)
        {
            float l=0,r=0;
            for(int c=0;c<channels;c++,p+=width)
            {
                float f=Sample(src[p..]);
                l+=left[c]*f;r+=right[c]*f;
            }
            dst[at++]=l;dst[at++]=r;
        }
    }
    private void Put(Span<byte> b,float value)
    {
        float v=float.IsFinite(value)?Math.Clamp(value,-1f,1f):0;
        if(ieee)
        {
            if(width==4)BinaryPrimitives.WriteSingleLittleEndian(b,v);
            else BinaryPrimitives.WriteDoubleLittleEndian(b,v);
            return;
        }
        int bits=(int)Math.Clamp(v*2147483648d,int.MinValue,int.MaxValue);
        switch(width)
        {
            case 1:b[0]=(byte)((bits>>24)+128);break;
            case 2:BinaryPrimitives.WriteInt16LittleEndian(b,(short)(bits>>16));break;
            case 3:b[0]=(byte)(bits>>8);b[1]=(byte)(bits>>16);b[2]=(byte)(bits>>24);break;
            default:BinaryPrimitives.WriteInt32LittleEndian(b,bits);break;
        }
    }
    internal void Encode(ReadOnlySpan<float> src,Span<byte> dst)
    {
        if(channels>2)dst.Fill(width==1?(byte)128:(byte)0);
        for(int i=0,p=0;i<src.Length;i+=2,p+=FrameBytes)
        {
            if(channels==1)Put(dst[p..],(src[i]+src[i+1])*.5f);
            else{Put(dst[p..],src[i]);Put(dst[(p+width)..],src[i+1]);}
        }
    }
}

// Input callbacks submit a bounded slice with no allocation or queue locks.
internal delegate void StereoSink(ReadOnlySpan<float> samples);
internal sealed class MixerInput
{
    private readonly MixerCodec codec;
    private readonly StereoRate rate;
    private readonly float[] decoded=new float[512],converted=new float[3072];
    internal MixerInput(WaveFormat input)
    {
        codec=new MixerCodec(input);rate=new StereoRate(input.SampleRate,48000);
    }
    internal void Push(ReadOnlySpan<byte> packet,StereoSink send)
    {
        while(packet.Length>0)
        {
            int frames=Math.Min(packet.Length/codec.FrameBytes,decoded.Length/2);
            if(frames==0)return;
            int size=frames*codec.FrameBytes;
            codec.Decode(packet[..size],decoded);
            int written=rate.Convert(decoded.AsSpan(0,frames*2),converted);
            if(written>0)send(converted.AsSpan(0,written));
            packet=packet[size..];
        }
    }
}

// Match the actual shared-mode endpoint format so NAudio does not install
// another converter on the output thread. Surround sinks use the front pair.
internal sealed class MixerOutput : IWaveProvider
{
    public WaveFormat WaveFormat {get;}
    private readonly ISampleProvider source;
    private readonly StereoRate rate;
    private readonly MixerCodec codec;
    private readonly float[] input=new float[3072],converted=new float[512];
    internal MixerOutput(ISampleProvider source,WaveFormat destination)
    {
        this.source=source;WaveFormat=destination;
        rate=new StereoRate(48000,destination.SampleRate);
        codec=new MixerCodec(destination);
    }
    public int Read(byte[] buffer,int offset,int count)
    {
        var dst=buffer.AsSpan(offset,count);
        while(dst.Length>=codec.FrameBytes)
        {
            int frames=Math.Min(dst.Length/codec.FrameBytes,converted.Length/2);
            int needed=rate.Needed(frames)*2;
            int got=needed>0?source.Read(input,0,needed):0;
            if(got<needed)input.AsSpan(got,needed-got).Clear();
            int written=rate.Convert(input.AsSpan(0,needed),converted.AsSpan(0,frames*2));
            int size=frames*codec.FrameBytes;
            codec.Encode(converted.AsSpan(0,written),dst[..size]);
            dst=dst[size..];
        }
        dst.Clear();
        return count;
    }
}
