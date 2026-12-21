using System.Diagnostics;
using System.Text.Json;
using W = System.Windows;
using M = System.Windows.Media;
using G = System.Drawing;
using System.Windows.Threading;

namespace GHelper;

internal sealed record Climate
{
    public string Name { get; init; } = "Clear Night";
    public string Weather { get; init; } = "Clear";
    public string Light { get; init; } = "Night";
    public string Display { get; init; } = "Both";
    public string Quality { get; init; } = "Automatic";
    public string Tint { get; init; } = "Aqua";
    public int Density { get; init; } = 58;
    public int Intensity { get; init; } = 65;
    public int Side { get; init; } = 55;
    public int Full { get; init; } = 75;
    public int Size { get; init; } = 44;
    public int Speed { get; init; } = 50;
    public int Wind { get; init; } = 18;
    public int Fog { get; init; } = 32;
    public int Clouds { get; init; } = 42;
    public int Lightning { get; init; }
    public int Brightness { get; init; } = 55;
    public int Opacity { get; init; } = 70;
    public int Motion { get; init; } = 50;
    public bool Background { get; init; } = true;
    public bool Particles { get; init; } = true;
    public bool Reduced { get; init; }
    public bool Enabled { get; init; } = true;
    public int Volume { get; init; }
    public int RainVolume { get; init; } = 60;
    public int ThunderVolume { get; init; } = 25;
    public int WindVolume { get; init; } = 30;
    public bool Live => Weather == "Live";
    public bool Rain => Weather is "Rain" or "Storm";
    public static Climate[] Factory =>
    [
        new(){ Name="Live Local Weather", Weather="Live", Light="Local" },
        new(){ Name="Rainy Night", Weather="Rain", Density=78 },
        new(){ Name="Cyberpunk Storm", Weather="Storm", Tint="Violet", Wind=-42, Density=92 },
        new(){ Name="Winter Wonderland", Weather="Snow", Light="Day", Tint="Ice", Density=84 },
        new(){ Name="Cozy Rain", Weather="Rain", Light="Sunset", Wind=6, Speed=30, Tint="Gold" },
        new(){ Name="Midnight Snowfall", Weather="Snow", Tint="Ice", Wind=-14 },
        new(){ Name="Thunderstorm", Weather="Storm", Density=95, Wind=65, Clouds=88 },
        new(){ Name="Foggy Morning", Weather="Fog", Light="Sunrise", Fog=92 },
        new(){ Name="Golden Sunset", Weather="Clear", Light="Sunset", Tint="Gold" },
        new(){ Name="Sunny Day", Weather="Sun", Light="Day", Tint="Gold", Clouds=10 },
        new(),
        new(){ Name="Minimal Atmosphere", Light="Local", Intensity=28, Particles=false },
        new(){ Name="Battery Saver", Light="Local", Quality="Battery Saver", Density=18, Reduced=true }
    ];
}

internal static class Atmosphere
{
    private const string Key = "genesis_atmosphere_v1";
    public static Climate Active { get; private set; } = Read();
    public static event Action? Changed;
    public static void Notify(){ Changed?.Invoke(); AtmosphereAudio.Refresh(); }
    public static Climate Resolve(Climate c)
    {
        if(!c.Live)return c;
        return LocalWeather.Report?.Resolve(c) ?? c with { Enabled=false };
    }
    public static Climate Read()
    {
        try { var c=JsonSerializer.Deserialize<Climate>(AppConfig.GetString(Key, "{}")); return c!=null && ClimateLibrary.Valid(c)?c:new(); }
        catch (JsonException) { return new(); }
    }
    public static void Apply(Climate value)
    {
        AppConfig.Set(Key, JsonSerializer.Serialize(value));
        AppConfig.Flush();
        Active = value;
        Notify();
    }
    public static bool Battery => SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline;
    public static int Interval(Climate c) => c.Reduced ? 1000 : c.Quality switch {
        "Battery Saver" => 100, "Balanced" => 50, "High" => 33, "Maximum" => 16, _ => Battery ? 33 : 16 };
    public static (byte r,byte g,byte b) Color(Climate c) => c.Tint switch {
        "Violet" => (191,124,255), "Ice" => (201,233,255), "Gold" => (255,181,96), _ => (84,218,255) };
    public static double Seconds => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    public static string Phase(Climate c) => c.Light != "Local" ? c.Light :
        DateTime.Now.Hour switch { 6 or 7 => "Sunrise", >= 8 and < 18 => "Day", 18 or 19 => "Sunset", _ => "Night" };
    public static double Strength(Climate c,bool side) =>
        Math.Clamp(c.Intensity/100d,0,1)*Math.Clamp((side?c.Side:c.Full)/100d,0,1)*Math.Clamp(c.Opacity/100d,0,1);
    private static double Unit(double v) => v - Math.Floor(v);
    public static void Scene(Climate c,double w,double h,double t,bool side,
        Action<double,double,double,double,double,bool> emit)
    {
        if (!c.Particles || c.Weather is "Fog" or "Clouds" or "Live") return;
        bool rain=c.Rain, snow=c.Weather=="Snow";
        int budget=c.Quality switch { "Battery Saver" => 100, "Balanced" => 180, "High" => 280,
            "Automatic" when Battery => 100, _ => 420 };
        int count=(int)(budget*(snow?1.9:rain?1.35:1)*Math.Clamp(c.Density/100d,0,1)*Math.Min(1,Math.Sqrt(w*h/650000))*(rain||snow?1:.44));
        double wind=Math.Clamp(c.Wind/100d,-1,1);
        for(int j=0;j<count;j++)
        {
            double z=.24+.76*Unit(j*.75487766), a=j*2.39996;
            double v=(rain?.52:snow?.077:.009)*(.35+c.Speed*.016)*z;
            double y=Unit(j*.618034+t*v);
            double drift=snow?Math.Sin(a+t*.61)*.022:0;
            double x=Unit(j*.41421356+t*v*wind*.48+drift);
            double radius=(.62+c.Size*.032)*z*Math.Clamp(h/720,.85,1.6);
            emit(x*w,y*h,radius,z,wind,rain);
        }
    }
    public static void Paint(G.Graphics g,G.Size area,bool side)
    {
        var c=Resolve(Active);
        if(!Visible(c,side)||area.Width<2||area.Height<2)return;
        var (r,bg,b)=Color(c);
        double strength=Strength(c,side), time=c.Reduced?0:Seconds*(c.Motion/50d);
        if(c.Background)
        {
            using var glow=new G.Drawing2D.LinearGradientBrush(new G.Rectangle(G.Point.Empty,area),
                G.Color.FromArgb((int)(strength*(32+c.Brightness*.7)),r,bg,b),G.Color.Transparent,65f);
            g.FillRectangle(glow,0,0,area.Width,area.Height);
        }
        using var pen=new G.Pen(G.Color.FromArgb((int)(strength*200),r,bg,b));
        using var dot=new G.SolidBrush(pen.Color);
        Scene(c,area.Width,area.Height,time,side,(x,y,size,z,wind,rain)=>{
            float px=(float)x,py=(float)y,d=(float)size;
            if(rain)g.DrawLine(pen,px,py,px+(float)wind*d*6,py+d*9);
            else g.FillEllipse(dot,px,py,d*2,d*2);
        });
    }
    public static bool Visible(Climate c,bool side)=>c.Enabled && (c.Display=="Both"||c.Display==(side?"Side Hub":"Fullscreen"));
    public static void Attach(Control target,bool side)
    {
        AtmosphereAudio.Refresh();
        var clock=new System.Windows.Forms.Timer();
        long nextCheck=0;
        void Refresh()
        {
            clock.Stop();
            if(target.IsDisposed)return;
            target.Invalidate();
            if(target.Visible && Visible(Active,side)&& !Active.Reduced)
            {
                clock.Interval=Interval(Active);
                clock.Start();
            }
        }
        clock.Tick+=(_,_)=>{
            if(!target.Visible || target.FindForm() is not { } form || form.WindowState==FormWindowState.Minimized)return;
            // The passive Side Hub deliberately leaves keyboard focus with the game.
            if(form.ContainsFocus || (side && form is SettingsForm { PassiveOverlay: true }))
            {
                if(Environment.TickCount64>=nextCheck)
                {
                    nextCheck=Environment.TickCount64+5000;
                    clock.Interval=Interval(Active);
                    if(Active.Live) _=LocalWeather.Sync();
                }
                target.Invalidate();
            }
        };
        target.VisibleChanged+=(_,_)=>Refresh();
        Changed+=Refresh;
        target.Disposed+=(_,_)=>{Changed-=Refresh;clock.Dispose();};
        target.Paint+=(_,e)=>Paint(e.Graphics,target.ClientSize,side);
        Refresh();
    }
}

internal sealed class ClimateLayer : W.FrameworkElement
{
    private readonly DispatcherTimer timer = new(DispatcherPriority.Background);
    private readonly Func<Climate>? preview;
    private Climate? prior, current;
    private bool paused;
    private long nextCheck;
    private int scheduledInterval;
    public void Suspend(bool value){paused=value;Refresh();}
    private double transition, elapsed, previous;
    public ClimateLayer(Func<Climate>? draft=null)
    {
        preview=draft;
        IsHitTestVisible=false;
        Focusable=false;
        ClipToBounds=true;
        Loaded+=(_,_)=>{ Atmosphere.Changed+=Refresh;Refresh();AtmosphereAudio.Refresh(); };
        Unloaded+=(_,_)=>{ Atmosphere.Changed-=Refresh; StopFrames(); };
        IsVisibleChanged+=(_,_)=>Refresh();
        timer.Tick+=(_,_)=>{
            if(Environment.TickCount64>=nextCheck)
            {
                nextCheck=Environment.TickCount64+5000;
                if(preview==null && Atmosphere.Active.Live) _=LocalWeather.Sync();
                if(scheduledInterval!=Atmosphere.Interval(preview?.Invoke()??Atmosphere.Active)) Refresh();
            }
            InvalidateVisual();
        };
    }

    private double nextFrame;
    private int frameRate;
    private void StopFrames()
    {
        timer.Stop();
        M.CompositionTarget.Rendering -= RenderFrame;
    }

    private void RenderFrame(object? sender, EventArgs args)
    {
        double now = ((M.RenderingEventArgs)args).RenderingTime.TotalSeconds;
        if(nextFrame==0) nextFrame=now;
        if(now + .001 < nextFrame) return;
        double period = 1d / frameRate;
        // Retain the fractional deadline across refreshes and skip missed frames.
        nextFrame += (1 + Math.Max(0, Math.Floor((now - nextFrame) / period))) * period;
        InvalidateVisual();
    }

    public void Refresh()
    {
        StopFrames();
        if(!paused && IsLoaded && IsVisible && (preview!=null || Atmosphere.Visible(Atmosphere.Active,false)))
        {
            previous=Atmosphere.Seconds;
            var scene=preview?.Invoke()??Atmosphere.Active;
            int interval=scheduledInterval=Atmosphere.Interval(scene);
            bool animate=!scene.Reduced && interval<=33;
            if(animate)
            {
                frameRate=interval==16 ? 60 : 30;
                nextFrame=0;
                M.CompositionTarget.Rendering += RenderFrame;
            }
            timer.Interval=TimeSpan.FromMilliseconds(scene.Reduced ? 30000 : animate ? 5000 : interval);
            timer.Start();
        }
        InvalidateVisual();
    }
    protected override void OnRender(M.DrawingContext dc)
    {
        var c=Atmosphere.Resolve(preview?.Invoke()??Atmosphere.Active);
        if(!c.Enabled || (preview==null && !Atmosphere.Visible(c,false)) || ActualWidth<2 || ActualHeight<2)return;
        double now=Atmosphere.Seconds;
        if(c!=current){prior=current;current=c;transition=now;}
        if(!c.Reduced)elapsed+=Math.Clamp(now-previous,0,.15)*c.Motion/50;
        previous=now;
        double mix=prior==null||c.Reduced?1:Math.Clamp((now-transition)/.75,0,1);
        if(prior!=null && mix<1)Draw(dc,prior,1-mix);
        else prior=null;
        Draw(dc,c,mix);
    }
    private void Draw(M.DrawingContext dc,Climate c,double mix)
    {
        double w=ActualWidth,h=ActualHeight;
        var (r,g,b)=Atmosphere.Color(c);
        double strength=Atmosphere.Strength(c,false)*mix;
        string phase=Atmosphere.Phase(c);
        // Bake alpha into the brushes to avoid allocating a full-screen opacity layer
        // plus an extra compositing group for every single drop.
        double alphaScale=Math.Clamp(strength*(c.Rain||c.Weather=="Snow"?1.55:1),0,1);
        if(c.Background)
        {
            void Glow(double x,double y,double rx,double ry,M.Color color)
            {
                color.A=(byte)(color.A*alphaScale);
                if(color.A==0)return;
                var brush=new M.RadialGradientBrush(color,M.Color.FromArgb(0,color.R,color.G,color.B));
                brush.Freeze();
                dc.DrawEllipse(brush,null,new W.Point(w*x,h*y),w*rx,h*ry);
            }
            bool amber=phase is "Sunrise" or "Sunset" || c.Weather=="Sun";
            int alpha=(int)Math.Clamp(52+c.Brightness*1.35,0,235);
            Glow(phase=="Sunrise"?.2:.81,amber?.21:.04,.68,.72,amber?
                M.Color.FromArgb((byte)alpha,255,157,67):M.Color.FromArgb((byte)alpha,r,g,b));
            if(phase=="Night")Glow(.16,.8,.6,.45,M.Color.FromArgb(85,83,54,201));
            for(int i=0;i<5;i++)
            {
                double level=(c.Weather=="Fog"?c.Fog:c.Clouds*.38);
                Glow(.5+.46*Math.Sin(i*2.31+elapsed*(.045+i*.004)*c.Wind/45),
                    c.Weather=="Fog"?.4+i*.13:.08+i*.035,.45,.19,M.Color.FromArgb((byte)Math.Clamp(level*1.3,0,165),195,219,242));
            }
            if(c.Weather=="Storm" && !c.Reduced && c.Lightning>0)
            {
                double period=6+(.01*(100-c.Lightning))*25;
                double flash=Math.Pow(Math.Max(0,Math.Cos(elapsed*2*Math.PI/period)),80);
                if(flash>.01)Glow(.52,.12,.86,.73,M.Color.FromArgb((byte)(flash*110),224,235,255));
            }
        }
        if(!c.Particles)return;
        var inks=new M.SolidColorBrush[4];
        var pens=new M.Pen[4];
        for(int n=0;n<4;n++)
        {
            inks[n]=new M.SolidColorBrush(M.Color.FromArgb((byte)(alphaScale*(104+50*n)),r,g,b));
            inks[n].Freeze();
            pens[n]=new M.Pen(inks[n],.65+n*.35);
            pens[n].Freeze();
        }
        Atmosphere.Scene(c,w,h,elapsed,false,(x,y,size,z,wind,rain)=>{
            int layer=Math.Clamp((int)(z*4),0,3);
            if(rain)dc.DrawLine(pens[layer],new(x,y),new(x+size*wind*6,y+size*9));
            else dc.DrawEllipse(inks[layer],null,new(x,y),size,size);
        });
    }
}
