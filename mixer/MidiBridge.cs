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
    private readonly CommandQueue queue=new();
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

    // One pending UI post per device. Encoder acceleration never crosses
    // a direction change, a selection change, a mute or a submix switch.
    internal sealed class CommandQueue
    {
        internal const int Capacity=1088; // 1 second of buttons at 1 kHz, plus encoder reserve
        private int encoders;
        private readonly List<(string Command,int Value)> events=new(Capacity);
        private bool posted,overflow;
        internal int Count {get{lock(events)return events.Count;}}
        private static bool Continuous(string command)=>command is "gain" or "master" or "audience";
        internal bool Push((string Command,int Value) cmd)
        {
            lock(events){
                if(overflow)return false;
                if(events.Count>0 && Continuous(cmd.Command) && events[^1] is var last &&
                   last.Command==cmd.Command && Math.Sign(last.Value)==Math.Sign(cmd.Value)){
                    events[^1]=(cmd.Command,Math.Clamp(last.Value+cmd.Value,-100,100));
                    return false;
                }
                bool encoder=Continuous(cmd.Command);
                if(events.Count==Capacity || (encoder && encoders==64)){
                    // Never evict a state transition to make room for an encoder.
                    int discard=events.FindIndex(e=>Continuous(e.Command));
                    if(discard>=0){events.RemoveAt(discard);encoders--;}
                    else if(encoder)return false;
                    else{
                        // Selection state is no longer trustworthy. Discard stale
                        // toggles and force a mute instead of guessing their target.
                        events.Clear();
                        cmd=("overflow",0);
                        overflow=true;
                    }
                }
                if(encoder)encoders++;
                events.Add(cmd);
                if(posted)return false;
                posted=true;
                return true;
            }
        }
        internal bool Take(out (string Command,int Value) cmd)
        {
            lock(events){
                if(events.Count==0){cmd=default;posted=false;return false;}
                cmd=events[0];
                if(Continuous(cmd.Command))encoders--;
                events.RemoveAt(0);
                return true;
            }
        }
        internal void Reset(){lock(events){events.Clear();posted=overflow=false;encoders=0;}}
    }
    private void Receive(object? sender,MidiInMessageEventArgs e)
    {
        if(closed || Decode(e.RawMessage) is not {} cmd)return;
        if(queue.Push(cmd))Post();
    }
    private void Post()
    {
        try
        {
            owner.BeginInvoke((Action)Drain);
        }
        catch(InvalidOperationException){queue.Reset();}
    }
    private void Drain()
    {
        for(int count=0;count<16;count++){
            if(closed || !queue.Take(out var cmd))return;
            dispatch(cmd.Command,cmd.Value);
        }
        if(!closed)Post();
    }
    public void Dispose()
    {
        if(closed)return;
        closed=true;
        queue.Reset();
        port.MessageReceived-=Receive;
        try{port.Stop();}catch(Exception){}
        try{port.Dispose();}catch(Exception){}
    }
}
