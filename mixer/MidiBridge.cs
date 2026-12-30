using NAudio.Midi;

namespace GHelper;

// Session-only. Windows MIDI input numbers can change after unplugging.
internal sealed class MidiBridge : IDisposable
{
    internal sealed record Input(int Index,string Name)
    {
        public override string ToString()=>$"{Index+1} · {Name}";
    }
    internal static Input[] Inputs()=>Enumerable.Range(0,MidiIn.NumberOfDevices)
        .Select(i=>new Input(i,MidiIn.DeviceInfo(i).ProductName)).ToArray();

    private readonly Control owner;
    private readonly MidiIn port;
    private readonly Action<string,int> dispatch;
    private volatile bool closed;
    private int pending;
    internal string Name {get;}

    internal MidiBridge(Control owner,Input input,Action<string,int> dispatch)
    {
        this.owner=owner;
        this.dispatch=dispatch;
        Name=input.Name;
        if(MidiIn.DeviceInfo(input.Index).ProductName!=Name)
            throw new InvalidOperationException("MIDI device changed.");
        port=new MidiIn(input.Index);
        try
        {
            port.MessageReceived+=Receive;
            port.Start();
        }
        catch{Dispose();throw;}
    }

    internal static (string Command,int Value)? Decode(int raw)
    {
        int status=raw&0xf0,number=(raw>>8)&255,value=(raw>>16)&255;
        if(value is 0 or >127)return null;
        if(status==0x90)return number switch
        {
            36=>("page",-1),37=>("page",1),38=>("submix",0),
            39=>("channelmute",0),40=>("mute",0),_=>null
        };
        if(status!=0xb0 || value==64)return null;
        int delta=Math.Clamp(value<64?value:value-128,-5,5);
        return number switch
        {
            16=>("gain",delta),17=>("channel",Math.Sign(delta)),
            18=>("master",delta),19=>("audience",delta),_=>null
        };
    }

    private void Receive(object? sender,MidiInMessageEventArgs e)
    {
        if(closed || Decode(e.RawMessage) is not {} cmd)return;
        // Never block the native callback or queue an unbounded encoder burst.
        if(Interlocked.Increment(ref pending)>32){Interlocked.Decrement(ref pending);return;}
        try
        {
            owner.BeginInvoke(new Action(()=>{
                Interlocked.Decrement(ref pending);
                if(!closed)dispatch(cmd.Command,cmd.Value);
            }));
        }
        catch(InvalidOperationException){Interlocked.Decrement(ref pending);}
    }
    public void Dispose()
    {
        if(closed)return;
        closed=true;
        port.MessageReceived-=Receive;
        try{port.Stop();}catch(Exception){}
        try{port.Dispose();}catch(Exception){}
    }
}
