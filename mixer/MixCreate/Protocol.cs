using System.Buffers.Binary;

namespace WinXotic.Beacn;

// Wire format reference only: beacn-on-linux/beacn-lib (MIT, Craig McLure),
// 733603b823fbcbca2b48c8c0743984f2c2cb9da9, src/common.rs and src/controller/.
// Use a single worker with bounded interrupt transfers, never a UI/audio thread.
// The transport owns the USB handle. Call Stop in finally before releasing it.
internal sealed class Protocol(
    Action<byte[]> write, Func<byte[]> read, Action<int,int> turn, Action<string,bool> button)
{
    private static readonly string[] Keys =
        ["mix","left","right","","","","","","dial0","dial1","dial2","dial3","mute0","mute1","mute2","mute3"];
    private bool enabled,ready,baselineButtons;
    private ushort held;
    private long lastInput;
    internal Version Firmware { get; private set; } = new(0,0,0,0);
    private static readonly Version LastNotify=new(1,2,0,80);
    internal bool Polling => Firmware > LastNotify;

    internal void Start()
    {
        if(enabled)throw new InvalidOperationException("Already enabled");
        // Read-only device identification. No bootloader or firmware writes.
        write([0,0,0,0]);
        write([0,0,0,1]);
        long deadline=Environment.TickCount64+2000;
        byte[] reply;
        do{reply=read();}while(reply.Length==0 && Environment.TickCount64<deadline);
        if(reply.Length is <8 or >1024)throw new InvalidDataException("Invalid identification length "+reply.Length);
        uint v=BinaryPrimitives.ReadUInt32LittleEndian(reply.AsSpan(4));
        if(v is 0 or uint.MaxValue)throw new InvalidDataException("Unknown controller version");
        Firmware=new Version((int)(v>>28),(int)(v>>24)&15,(int)(v>>16)&255,(int)(v&65535));
        enabled=true;
        try
        {
            write([0,1,0,4,0,0,0,0]);
            Thread.Sleep(100);
            // Keep LCD brightness and dimming unchanged. Per-session button colors follow the active page.
            write([0,0,0,0xf1]);
            Thread.Sleep(250);
            // Polling returns a snapshot, including buttons held through a reconnect.
            // Notification firmware instead delivers the first actual change.
            baselineButtons=Polling;
            ready=true;
            lastInput=Environment.TickCount64;
        }
        catch
        {
            try{Stop();}catch(Exception){/* Preserve the original transfer error. */}
            throw;
        }
    }

    internal void Tick()
    {
        if(!ready)throw new InvalidOperationException("Controller is not ready");
        bool poll=Polling;
        if(poll)write([0,0,0,5]);
        byte[] report;
        try{report=read();}
        catch(TimeoutException) when(!poll){return;}
        if(!poll && report.Length==0)return;
        if(report.Length is <10 or >64)throw new InvalidDataException("Invalid input report length");
        lastInput=Environment.TickCount64;
        for(int i=0;i<4;i++)
        {
            int delta=unchecked((sbyte)report[4+i]);
            if(delta!=0)turn(i,delta);
        }
        var state=BinaryPrimitives.ReadUInt16BigEndian(report.AsSpan(8));
        int changed=baselineButtons?0:state^held;
        baselineButtons=false;
        held=state;
        for(int i=0;i<Keys.Length;i++)
            if(Keys[i].Length!=0 && (changed&(1<<i))!=0)button(Keys[i],(state&(1<<i))!=0);
    }

    // Only accept complete, single-scan baseline frames produced by the local
    // renderer. Validate the dimensions and placement before the first write.
    private static void CheckImage(int x,int y,ReadOnlySpan<byte> data)
    {
        if(x is <0 or >=800 || y is <0 or >=480)throw new ArgumentOutOfRangeException("Display position");
        if(data.Length is <16 or >1048576 || data[0]!=255 || data[1]!=216 ||
           data[^2]!=255 || data[^1]!=217)throw new InvalidDataException("Expected a complete JPEG under 1 MiB");
        int p=2;
        bool frame=false;
        while(p<data.Length-4 && data[p++]==255)
        {
            byte tag=data[p++];
            int n=BinaryPrimitives.ReadUInt16BigEndian(data[p..]);
            if(n<2 || p+n>data.Length-2)break;
            if(tag==0xc0)
            {
                if(frame || n<11 || data[p+2]!=8 || n!=8+3*data[p+7])break;
                int h=BinaryPrimitives.ReadUInt16BigEndian(data[(p+3)..]);
                int w=BinaryPrimitives.ReadUInt16BigEndian(data[(p+5)..]);
                if(w==0 || h==0 || x+w>800 || y+h>480)throw new InvalidDataException("JPEG exceeds display");
                frame=true;
            }
            else if(tag==0xda)
            {
                if(!frame || n<8 || n!=6+2*data[p+2] || p+n>=data.Length-2)break;
                for(int i=p+n;i<data.Length-2;i++)
                    if(data[i]==255 && data[++i] is not (0 or >=0xd0 and <=0xd7))
                        throw new InvalidDataException("Unexpected marker in image scan");
                return;
            }
            else if(tag is not (0xc4 or 0xdb or 0xdd or 0xfe or >=0xe0 and <=0xef))break;
            p+=n;
        }
        throw new InvalidDataException("Expected a single baseline JPEG scan");
    }

    internal void Draw(int x,int y,byte[] jpeg)
    {
        if(!ready)throw new InvalidOperationException("Controller is not ready");
        CheckImage(x,y,jpeg);
        long start=Environment.TickCount64;
        const int payload=1020;
        for(int offset=0;offset<jpeg.Length;offset+=payload)
        {
            // A notification read can block until idle timeout, so only poll
            // here on polling firmware. Legacy inputs are served between frames.
            if(Polling && Environment.TickCount64-lastInput>=16)Tick();
            if(!ready)throw new OperationCanceledException();
            if(Environment.TickCount64-start>=10_000)throw new TimeoutException("Frame transfer timed out");
            byte[] part=new byte[1024];
            BinaryPrimitives.WriteInt32LittleEndian(part,offset/payload);
            part[3]=0x50;
            jpeg.AsSpan(offset,Math.Min(payload,jpeg.Length-offset)).CopyTo(part.AsSpan(4));
            write(part);
        }
        byte[] finish=new byte[1024];
        BinaryPrimitives.WriteUInt32LittleEndian(finish,0x50ffffff);
        BinaryPrimitives.WriteInt32LittleEndian(finish.AsSpan(4),jpeg.Length-1);
        BinaryPrimitives.WriteInt32LittleEndian(finish.AsSpan(8),x);
        BinaryPrimitives.WriteInt32LittleEndian(finish.AsSpan(12),y);
        write(finish);
        Thread.Sleep(10);
    }

    internal void Lights(View? before, View after)
    {
        if(!ready)throw new InvalidOperationException();
        if(before==null)write([1,7,0,4,8,0,0,0]);
        static int ColorAt(View v,int k)=>k switch {
            <4=>k>=v.Slots.Length?0:v.Slots[k].Muted?v.Slots[k].MutedRgb:v.Slots[k].Rgb,
            4=>v.Audience?0xd54eff:0x00edff,
            5=>v.Page>0?0x00eaff:0x112044,
            _=>v.Page+1<v.Pages?0x00eaff:0x112044
        };
        for(byte i=0;i<7;i++){
            int rgb=ColorAt(after,i);
            if(before!=null && rgb==ColorAt(before,i))continue;
            write([1,i,0,4,(byte)rgb,(byte)(rgb>>8),(byte)(rgb>>16),255]);
        }
    }
    internal void Stop()
    {
        if(!enabled)return;
        ready=enabled=false;
        held=0;
        write([0,1,0,4,1,0,0,0]);
    }
}
