using GHelper.Intelligence;
using GHelper.Library;
using NAudio.Wave;

namespace GHelper;

// One independent shared-mode audio client. No changes to session, system or trailer volume.
internal sealed class AtmosphereAudio : ISampleProvider
{
    private static readonly System.Windows.Forms.Timer Watch = new(){Interval=250};
    private static WaveOutEvent? output;
    private static AtmosphereAudio? source;
    private static long retry;
    private static int quiet;
    private Climate scene=new();
    private volatile float target;
    private float gain,wind,rain,rumble;
    private double seconds;
    private readonly Random noise=new();
    public WaveFormat WaveFormat {get;}=WaveFormat.CreateIeeeFloatWaveFormat(24000,1);
    static AtmosphereAudio()
    {
        Watch.Tick+=(_,_)=>Update();
        Application.ApplicationExit+=(_,_)=>Close();
    }
    internal static void Refresh()
    {
        if(Atmosphere.Active.Enabled && Atmosphere.Active.Volume>0)Watch.Start();
        Update();
    }
    private static void Close()
    {
        try {output?.Stop();}catch(Exception ex){Logger.WriteLine("Ambient stop "+ex.GetType().Name);}
        finally{output?.Dispose();output=null;source=null;}
    }
    private static void Update()
    {
        var c=Atmosphere.Resolve(Atmosphere.Active);
        var active=Form.ActiveForm;
        bool shown=active is AtmosphereHub || active is GenesisFullscreenForm or UI.ConsoleHome && Atmosphere.Visible(c,false)
            || active is SettingsForm && Atmosphere.Visible(c,true);
        if(!shown||!c.Enabled||c.Volume<=0||active?.WindowState==FormWindowState.Minimized)
        {
            if(source!=null)source.target=0;
            if(++quiet>=3)Close();
            if(output==null && (!c.Enabled||c.Volume==0))Watch.Stop();
            return;
        }
        quiet=0;
        if(Environment.TickCount64<retry)return;
        try
        {
            if(output==null)
            {
                source=new();
                output=new WaveOutEvent{DesiredLatency=140};
                output.Init(source);
                output.Play();
            }
            var state=IntelligenceState.Shared.State;
            float duck=state is IntelligenceVisualState.Listening or IntelligenceVisualState.Thinking or IntelligenceVisualState.Speaking
                ?.12f:active is GenesisFullscreenForm?.42f:1;
            Volatile.Write(ref source!.scene,c);
            source.target=Math.Clamp(c.Volume,0,100)/100f*duck;
        }
        catch(Exception ex)
        {
            Logger.WriteLine("Ambient audio unavailable "+ex.GetType().Name);
            Close();retry=Environment.TickCount64+30000;
        }
    }
    public int Read(float[] buffer,int offset,int count)
    {
        var c=Volatile.Read(ref scene);
        float rainGain=c.Rain?c.RainVolume*.0018f*(.2f+c.Density*.008f):0;
        float windGain=c.WindVolume*.004f*(c.Weather=="Snow"?1.4f:.7f);
        float thunder=c.Weather=="Storm"?c.ThunderVolume*.007f:0;
        bool night=Atmosphere.Phase(c)=="Night";
        for(int j=0;j<count;j++)
        {
            seconds+=1d/24000;
            gain+=(target-gain)*.0004f;
            float white=noise.NextSingle()*2-1;
            rain+=.42f*(white-rain);
            wind+=.015f*(white-wind);
            rumble+=.006f*(white-rumble);
            double wave=.65+.32*Math.Sin(seconds*.73+Math.Sin(seconds*.24));
            double pulse=Math.Exp(-(seconds%17)*.9);
            double sound=rain*rainGain+wind*windGain*wave+thunder*pulse*(rumble+.12*Math.Sin(seconds*251));
            if(night&&!c.Rain)sound+=.003*Math.Sin(seconds*7300)*Math.Pow(Math.Max(0,Math.Sin(seconds*4)),12);
            buffer[offset+j]=(float)Math.Clamp(sound*gain,-.75,.75);
        }
        return count;
    }
}
