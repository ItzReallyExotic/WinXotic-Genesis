using System.Text.Json;
using System.Windows.Forms.Integration;
using GHelper.Library;
using W=System.Windows;
using C=System.Windows.Controls;
using M=System.Windows.Media;
using I=System.Windows.Input;

namespace GHelper;

internal static class ClimateLibrary
{
    private static List<Climate> Load()
    {
        try{return JsonSerializer.Deserialize<List<Climate>>(AppConfig.GetString("climate_library","[]"))?.Where(Valid).Take(64).ToList()??[];}
        catch(JsonException){return [];}
    }
    internal static List<Climate> Custom=Load();
    internal static string Favorite => AppConfig.GetString("climate_favorite","");
    internal static IEnumerable<Climate> All=>Climate.Factory.Concat(Custom).OrderByDescending(p=>p.Name==Favorite);
    internal static bool Valid(Climate c) => c!=null && !string.IsNullOrWhiteSpace(c.Name) && c.Name.Length<=48 &&
        c.Weather is "Live" or "Rain" or "Snow" or "Fog" or "Storm" or "Sun" or "Clear" or "Clouds" &&
        c.Light is "Local" or "Day" or "Sunrise" or "Sunset" or "Night" &&
        c.Tint is "Aqua" or "Violet" or "Gold" or "Ice" && c.Display is "Both" or "Side Hub" or "Fullscreen" &&
        c.Quality is "Automatic" or "Balanced" or "Battery Saver" or "High" or "Maximum" &&
        c.Wind is >=-100 and <=100 &&
        new[]{c.Intensity,c.Side,c.Full,c.Density,c.Size,c.Speed,c.Motion,c.Opacity,c.Brightness,c.Clouds,c.Fog,c.Lightning,
            c.Volume,c.RainVolume,c.ThunderVolume,c.WindVolume}.All(n=>n is >=0 and <=100);
    internal static void Save()=>AppConfig.Set("climate_library",JsonSerializer.Serialize(Custom));
}

internal sealed class AtmosphereHub : Form
{
    private static AtmosphereHub? instance;
    internal static Intelligence.ActionResult Command(Form owner,string phrase)
    {
        var c=Atmosphere.Active;
        string cmd=phrase.Trim().TrimEnd('!','?','.').ToLowerInvariant();
        if(cmd.Contains("weather outside"))
            return new(LocalWeather.Report!=null,"Outside · "+LocalWeather.Summary,LocalWeather.Report is {Stale:false});
        if(cmd is "open atmosphere" or "open atmosphere hub" or "atmosphere" or "atmosphere hub" or "")
        {
            Open(owner);
            return new(Showing,Showing?"Atmosphere Hub opened.":"Could not open Atmosphere Hub.",Showing);
        }
        if(cmd=="save this as my favorite atmosphere")
        {
            if(!ClimateLibrary.All.Any(p=>p==c))return new(false,"Save your custom preset in the hub first.");
            AppConfig.Set("climate_favorite",c.Name);
            return new(true,"Favorite saved. "+c.Name,true);
        }
        var chosen=ClimateLibrary.All.FirstOrDefault(p=>cmd=="switch to "+p.Name.ToLowerInvariant());
        var target=chosen??cmd switch
        {
            "make it snow" or "enable snow effects"=>Climate.Factory[3],
            "make it rain" or "make it rain in my library"=>Climate.Factory[1],
            "give me a thunderstorm"=>Climate.Factory[6],
            "make the rain heavier" when c.Rain=>c with{Density=Math.Min(100,c.Density+20)},
            "turn down the thunder"=>c with{ThunderVolume=Math.Max(0,c.ThunderVolume-15)},
            "make it nighttime"=>c with{Light="Night",Enabled=true},
            "turn off the weather effects" or "turn off atmosphere"=>c with{Enabled=false},
            "switch back to live weather"=>Climate.Factory[0],
            "disable environmental audio"=>c with{Volume=0},
            "reduce visual effects"=>c with{Reduced=true},
            _=>null
        };
        if(target==null)return new(false,"Try opening Atmosphere Hub to choose that effect.");
        if(target.Live && LocalWeather.Report==null)return new(false,"Choose a location in Atmosphere Hub first.");
        Atmosphere.Apply(target);
        return new(true,!target.Enabled?"Weather effects off.":target.Live?"Live mode. "+LocalWeather.Summary:
            $"Manual atmosphere · {target.Weather}, {target.Light}.",true);
    }
    public static bool Owns(Form owner)=>instance is { IsDisposed:false } hub && hub.Owner==owner;
    public static bool Showing=>instance is {Visible:true,IsDisposed:false};
    public static void Open(Form? owner=null)
    {
        if(Showing){instance!.Activate();return;}
        var hub=new AtmosphereHub();
        instance=hub;
        var area=owner==null?Screen.PrimaryScreen!.Bounds:Screen.FromControl(owner).Bounds;
        hub.Bounds=area;
        if(owner is {Visible:true})
        {
            hub.Owner=owner;
            if(owner is GenesisFullscreenForm dashboard)
            {
                hub.Activated+=(_,_)=>dashboard.ClimateFocus(true);
                hub.Deactivate+=(_,_)=>
                {
                    // Windows sends deactivation before identifying the newly focused owner.
                    if(dashboard.IsDisposed || !dashboard.IsHandleCreated)return;
                    dashboard.BeginInvoke(new Action(() =>
                    {
                        if(!dashboard.IsDisposed && !dashboard.ContainsFocus && !hub.ContainsFocus &&
                           Form.ActiveForm!=dashboard && Form.ActiveForm!=hub)
                            dashboard.ClimateFocus(false);
                    }));
                };
            }
        }
        hub.Show();
        hub.Activate();
    }

    private Climate draft=Atmosphere.Active;
    private readonly C.Grid grid=new();
    private readonly C.StackPanel settings=new();
    private readonly C.StackPanel library=new();
    private readonly C.TextBlock report=Caption("",15), status=Caption("Preview only until applied",16);
    private readonly C.TextBox city=new(){MaxLength=80,FontSize=17,Padding=new W.Thickness(9)};
    private readonly C.TextBox name=new(){MaxLength=48,FontSize=17,Padding=new W.Thickness(9)};
    private readonly ClimateLayer preview;
    private readonly C.Border view=new(){ClipToBounds=true,CornerRadius=new W.CornerRadius(18)};
    private readonly System.Windows.Forms.Timer input=new(){Interval=65};
    private int page,held;
    private long nextReport;
    private ushort last;
    private long next;
    private bool expanded;
    private static M.SolidColorBrush Ink(string s)=>new((M.Color)M.ColorConverter.ConvertFromString(s));
    private static C.TextBlock Caption(string s,double size=17)=>new(){Text=s,FontSize=size,Foreground=Ink("#D8F6FF"),
        TextWrapping=W.TextWrapping.Wrap,Margin=new W.Thickness(5,4,5,5)};
    private C.Button Button(string label, Action action,bool primary=false)
    {
        var b=new C.Button{Content=label,Background=Ink(primary?"#177582":"#142C46"),BorderBrush=Ink(primary?"#78F9E9":"#30516B"),
            Foreground=M.Brushes.White,FontSize=16,MinHeight=36,Padding=new W.Thickness(10,5,10,5),Margin=new W.Thickness(3)};
        b.GotKeyboardFocus+=(_,_)=>b.BringIntoView();
        b.Click+=(_,_)=>{try{action();}catch(Exception ex){status.Text="Could not complete change · "+ex.GetType().Name;}};
        return b;
    }
    private static C.WrapPanel Row(params W.UIElement[] items)
    {
        var row=new C.WrapPanel();foreach(var x in items)row.Children.Add(x);return row;
    }
    private static C.ScrollViewer ScrollArea(W.UIElement item)=>new(){Content=item,VerticalScrollBarVisibility=C.ScrollBarVisibility.Auto,
        PanningMode=C.PanningMode.VerticalOnly,HorizontalScrollBarVisibility=C.ScrollBarVisibility.Disabled};
    private void Put(W.FrameworkElement el,int x,int y,int cols=1,int rows=1)
    {
        C.Grid.SetColumn(el,x);C.Grid.SetRow(el,y);C.Grid.SetColumnSpan(el,cols);C.Grid.SetRowSpan(el,rows);
        el.Margin=new W.Thickness(9);grid.Children.Add(el);
    }
    private AtmosphereHub()
    {
        Text="Atmosphere Hub";FormBorderStyle=FormBorderStyle.None;StartPosition=FormStartPosition.Manual;
        BackColor=System.Drawing.Color.FromArgb(6,14,28);ShowInTaskbar=false;KeyPreview=true;
        grid.Width=1380;grid.Height=780;
        grid.Background=new M.LinearGradientBrush(Ink("#0A2036").Color,Ink("#070D1C").Color,54);
        foreach(int n in new[]{288,570,522})grid.ColumnDefinitions.Add(new(){Width=new W.GridLength(n)});
        foreach(int n in new[]{90,380,230,80})grid.RowDefinitions.Add(new(){Height=new W.GridLength(n)});
        var heading=Caption("☁    Atmosphere Hub",36);heading.FontWeight=W.FontWeights.SemiBold;
        Put(heading,0,0,2);
        Put(Row(Button("Live weather",()=>Select(Climate.Factory[0])),Button("Reset preview",()=>Select(new())),
            Button("Close  ·  B",Close)),2,0);
        Put(ScrollArea(library),0,1,1,2);
        preview=new ClimateLayer(()=>draft);
        view.Background=new M.LinearGradientBrush(Ink("#0A2447").Color,Ink("#0A1122").Color,90);
        var sky=new C.Grid();
        var title=Caption("G E N E S I S",28);title.VerticalAlignment=W.VerticalAlignment.Center;title.HorizontalAlignment=W.HorizontalAlignment.Center;
        sky.Children.Add(title);sky.Children.Add(preview);view.Child=sky;
        view.MouseLeftButtonUp+=(_,_)=>Expand();
        Put(view,1,1);
        var live=new C.StackPanel();live.Children.Add(Caption("Live environment   ·   Open-Meteo",21));live.Children.Add(report);
        city.Background=name.Background=Ink("#10283E");
        city.Foreground=name.Foreground=Ink("#D8F6FF");
        city.CaretBrush=name.CaretBrush=M.Brushes.White;
        System.Windows.Automation.AutomationProperties.SetHelpText(city, "City to send to Open-Meteo");System.Windows.Automation.AutomationProperties.SetName(city,"City");
        city.Text=LocalWeather.Query;
        city.KeyDown+=async (_,e)=>{if(e.Key==I.Key.Enter){e.Handled=true;await Update(false);}};
        live.Children.Add(city);
        live.Children.Add(Row(Button("Look up city",async()=>await Update(false)),Button("Use my location",async()=>await Update(true)),
            Button("Expand preview",Expand)));
        live.Children.Add(Caption("Location requests send city or rounded coordinates to Open-Meteo.",13));
        Put(live,1,2);
        var right=new C.DockPanel();
        var tabs=Row();
        foreach(var (label,index) in new[]{"Scene","Effects","Display","Audio","Save"}.Select((s,i)=>(s,i)))
            tabs.Children.Add(Button(label,()=>{page=index;ControlsForPage();}));
        C.DockPanel.SetDock(tabs,C.Dock.Top);right.Children.Add(tabs);right.Children.Add(ScrollArea(settings));Put(right,2,1,1,2);
        Put(status,0,3,2);
        Put(Row(Button("Effects off",()=>{draft=draft with{Enabled=false};Apply();}),Button("Discard",()=>Select(Atmosphere.Active)),
            Button("Apply atmosphere",Apply,true)),2,3);
        var box=new C.Viewbox{Child=grid};
        var host=new ElementHost{Dock=DockStyle.Fill,Child=box,BackColor=BackColor};Controls.Add(host);
        grid.PreviewKeyDown+=(_,e)=>{if(e.Key==I.Key.Escape){e.Handled=true;Back();}};
        KeyDown+=(_,e)=>{if(e.KeyCode==Keys.Escape){e.Handled=true;Back();}};
        Shown+=(_,_)=>{last=LibraryGamepad.Read();input.Start();host.Focus();(library.Children[1] as C.Button)?.Focus();};
        FormClosed+=(_,_)=>{input.Dispose();if(instance==this)instance=null;};
        input.Tick+=(_,_)=>Poll();
        Select(draft);
        BindReport();
    }
    private void BindReport()=>report.Text=DateTime.Now.ToString("t")+"  ·  "+LocalWeather.Summary;
    private void Poll()
    {
        if(!ContainsFocus)return;
        if(Environment.TickCount64>=nextReport){nextReport=Environment.TickCount64+5000;BindReport();}
        ushort now=LibraryGamepad.Read();int pressed=now&~last;last=now;
        if((pressed&LibraryGamepad.Back)!=0){Back();return;}
        if(expanded){if((pressed&4096)!=0)Expand();return;}
        var focused=I.Keyboard.FocusedElement as W.UIElement;
        if((pressed&4096)!=0 && focused is C.Button b){b.RaiseEvent(new W.RoutedEventArgs(C.Button.ClickEvent));return;}
        int d=UI.ControllerNavigation.RepeatDirection(now,pressed,ref held,ref next);
        if(d==0)return;
        if(focused is C.Slider s && d is 4 or 8){s.Value+=d==4?-5:5;return;}
        (focused??grid).MoveFocus(new I.TraversalRequest(d switch{1=>I.FocusNavigationDirection.Up,2=>I.FocusNavigationDirection.Down,4=>I.FocusNavigationDirection.Left,_=>I.FocusNavigationDirection.Right}));
    }
    private void Back(){if(expanded)Expand();else Close();}
    private void Expand()
    {
        expanded=!expanded;
        C.Panel.SetZIndex(view,expanded?10:0);
        C.Grid.SetColumn(view,expanded?0:1);C.Grid.SetRow(view,expanded?0:1);
        C.Grid.SetColumnSpan(view,expanded?3:1);C.Grid.SetRowSpan(view,expanded?4:1);
    }
    private async Task Update(bool gps)
    {
        status.Text="Checking weather…";
        bool ok=gps?await LocalWeather.Locate():await LocalWeather.Sync(city.Text,true);
        if(IsDisposed)return;
        BindReport();
        if(ok)
        {
            city.Text=LocalWeather.Query;
            Select(Climate.Factory[0]);
            status.Text="Location saved. Apply atmosphere to enable live weather.";
        }
        else status.Text=LocalWeather.Status.Trim();
    }
    private void Select(Climate c)
    {
        bool refocus=library.IsKeyboardFocusWithin;
        draft=c;name.Text=c.Name;
        library.Children.Clear();library.Children.Add(Caption("PRESETS",15));
        foreach(var p in ClimateLibrary.All)
            library.Children.Add(Button((ClimateLibrary.Favorite==p.Name?"★  ":"")+p.Name,()=>Select(p),p.Name==draft.Name));
        if(refocus)library.Children.OfType<C.Button>().FirstOrDefault(b=>b.Content.ToString()!.EndsWith(c.Name))?.Focus();
        status.Text="Preview  ·  "+c.Name+"     Changes apply only when saved to the dashboard.";
        ControlsForPage();
    }
    private async void Apply()
    {
        if(draft.Enabled && city.Text.Trim().Length>0 && city.Text.Trim()!=LocalWeather.Query)
        {
            var selection=draft;
            status.Text="Checking city…";
            bool found=await LocalWeather.Sync(city.Text,true);
            if(IsDisposed || draft!=selection)return;
            BindReport();
            if(!found){status.Text=LocalWeather.Status.Trim();return;}
            Select(Climate.Factory[0]);
        }
        if(draft.Live && !LocalWeather.HasLocation){status.Text="Look up a city or use device location first.";return;}
        Atmosphere.Apply(draft);status.Text=draft.Enabled?"Applied  ·  "+draft.Name:"Weather effects off";
    }
    private void ControlsForPage()
    {
        preview.Refresh();settings.Children.Clear();
        void Options(string title,string selected,string[] choices,Action<string> change)
        {
            settings.Children.Add(Caption(title,16));
            var row=Row();foreach(var item in choices)row.Children.Add(Button(item,()=>{change(item);ControlsForPage();},item==selected));
            settings.Children.Add(row);
        }
        void Range(string title,int current,Action<int> set,int min=0)
        {
            var text=Caption(title+"     "+current,16);settings.Children.Add(text);
            var slider=new C.Slider{Minimum=min,Maximum=100,Value=current,TickFrequency=1,IsSnapToTickEnabled=true,Height=32,Margin=new W.Thickness(6)};
            System.Windows.Automation.AutomationProperties.SetName(slider,title);
            slider.ValueChanged+=(_,_)=>{int v=(int)slider.Value;text.Text=title+"     "+v;set(v);preview.InvalidateVisual();};
            settings.Children.Add(slider);
        }
        void Switch(string label,bool value,Action<bool> change)=>settings.Children.Add(Button(label+(value?"   ON":"   OFF"),()=>{change(!value);ControlsForPage();},value));
        switch(page)
        {
            case 0:
                Options("Weather",draft.Weather,["Live","Clear","Sun","Rain","Snow","Storm","Clouds","Fog"],v=>draft=draft with{Weather=v,Enabled=true});
                Options("Time of day",draft.Light,["Local","Sunrise","Day","Sunset","Night"],v=>draft=draft with{Light=v});
                Options("Environmental color",draft.Tint,["Aqua","Ice","Violet","Gold"],v=>draft=draft with{Tint=v});
                Range("Intensity",draft.Intensity,v=>draft=draft with{Intensity=v});
                Range("Brightness",draft.Brightness,v=>draft=draft with{Brightness=v});
                Range("Opacity",draft.Opacity,v=>draft=draft with{Opacity=v});
                break;
            case 1:
                if(!draft.Live && draft.Weather is not ("Clouds" or "Fog"))
                    Range(draft.Rain?"Rain density":draft.Weather=="Snow"?"Snow density":"Particle density",draft.Density,v=>draft=draft with{Density=v});
                if(draft.Weather is not ("Clouds" or "Fog"))
                {
                    Range("Particle size",draft.Size,v=>draft=draft with{Size=v});
                    Range("Particle speed",draft.Speed,v=>draft=draft with{Speed=v});
                }
                Range("Wind   ·   left / right",draft.Wind,v=>draft=draft with{Wind=v},-100);
                if(draft.Weather=="Fog"||draft.Live)Range("Fog density",draft.Fog,v=>draft=draft with{Fog=v});
                else Range("Cloud coverage",draft.Clouds,v=>draft=draft with{Clouds=v});
                if(draft.Weather=="Storm"||draft.Live)Range("Lightning   ·   0 disables",draft.Lightning,v=>draft=draft with{Lightning=v});
                Range("Animation speed",draft.Motion,v=>draft=draft with{Motion=v});
                break;
            case 2:
                Options("Display",draft.Display,["Both","Fullscreen","Side Hub"],v=>draft=draft with{Display=v});
                Options("Performance",draft.Quality,["Automatic","Battery Saver","Balanced","High","Maximum"],v=>draft=draft with{Quality=v});
                Range("Fullscreen strength",draft.Full,v=>draft=draft with{Full=v});
                Range("Side Hub strength",draft.Side,v=>draft=draft with{Side=v});
                Switch("Background lighting",draft.Background,v=>draft=draft with{Background=v});
                Switch("Foreground particles",draft.Particles,v=>draft=draft with{Particles=v});
                Switch("Reduced motion",draft.Reduced,v=>draft=draft with{Reduced=v});
                Switch("Effects",draft.Enabled,v=>draft=draft with{Enabled=v});
                break;
            case 3:
                settings.Children.Add(Caption("Generated ambience · zero volume mutes. Audio changes start on Apply.",18));
                Range("Master volume",draft.Volume,v=>draft=draft with{Volume=v});
                Range("Rain",draft.RainVolume,v=>draft=draft with{RainVolume=v});
                Range("Thunder",draft.ThunderVolume,v=>draft=draft with{ThunderVolume=v});
                Range("Wind",draft.WindVolume,v=>draft=draft with{WindVolume=v});
                break;
            default:
                settings.Children.Add(Caption("Custom preset name",18));settings.Children.Add(name);
                settings.Children.Add(Row(Button("Save copy",()=>Save(false)),Button("Update / rename",()=>Save(true)),
                    Button("Favorite",()=>{AppConfig.Set("climate_favorite",draft.Name);Select(draft);}),
                    Button("Delete custom",()=>{if(ClimateLibrary.Custom.Any(p=>p.Name==draft.Name) &&
                        MessageBox.Show(this,"Delete this custom preset?","Atmosphere",MessageBoxButtons.YesNo)==DialogResult.Yes){
                        ClimateLibrary.Custom.RemoveAll(p=>p.Name==draft.Name);ClimateLibrary.Save();Select(Atmosphere.Active);}})));
                settings.Children.Add(Row(Button("Export JSON",()=>FilePreset(true)),Button("Import preview",()=>FilePreset(false))));
                break;
        }
    }
    private void Save(bool replace)
    {
        var c=draft with{Name=name.Text.Trim()};
        var list=ClimateLibrary.Custom;
        int index=replace?list.FindIndex(p=>p.Name==draft.Name):-1;
        if(!ClimateLibrary.Valid(c)||replace&&index<0||index<0&&list.Count>=64||
            ClimateLibrary.All.Any(p=>p.Name.Equals(c.Name,StringComparison.OrdinalIgnoreCase)&&(!replace||p.Name!=draft.Name)))
        {status.Text="Use a unique name and Save copy. Only custom presets can be updated.";return;}
        if(index<0)list.Add(c);else list[index]=c;
        ClimateLibrary.Save();Select(c);status.Text="Preset saved  ·  "+c.Name;
    }
    private void FilePreset(bool export)
    {
        using FileDialog dialog=export?new SaveFileDialog():new OpenFileDialog();
        dialog.Filter="Atmosphere preset (*.json)|*.json";
        if(dialog.ShowDialog(this)!=DialogResult.OK)return;
        if(export)File.WriteAllText(dialog.FileName,JsonSerializer.Serialize(draft));
        else
        {
            if(new FileInfo(dialog.FileName).Length>16000)throw new InvalidDataException();
            var c=JsonSerializer.Deserialize<Climate>(File.ReadAllText(dialog.FileName));
            if(c==null||!ClimateLibrary.Valid(c))throw new InvalidDataException();
            Select(c);status.Text="Imported preview. Save a copy to keep it.";
        }
    }
}
