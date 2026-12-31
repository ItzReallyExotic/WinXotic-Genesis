using GHelper.UI;
using System.Runtime.InteropServices;

internal static class Program
{
    static void Assert(bool condition,string message)
    {
        if(!condition)throw new Exception(message);
    }

    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    private static extern nint CreateDesktop(string name,nint device,nint mode,int flags,int access,nint security);
    [DllImport("user32.dll",SetLastError=true)] private static extern bool SetThreadDesktop(nint desktop);

    // Run before WinForms or STA initialization. Concurrent release tests and
    // the user's own desktop must not take focus from the row under test.
    // Never switch the user's input desktop. The OS closes this private
    // desktop when the test process exits.
    static void Main(string[] args)
    {
        nint desktop=CreateDesktop("SettingsBrowser-"+Guid.NewGuid().ToString("N"),0,0,0,0x01ff,0);
        if(desktop==0 || !SetThreadDesktop(desktop))throw new System.ComponentModel.Win32Exception();
        Console.WriteLine("SettingsBrowser isolated focus test");
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        Application.EnableVisualStyles();
        using var form=new Form{ShowInTaskbar=false,StartPosition=FormStartPosition.Manual,
            Location=new(-15000,-15000),AutoScaleMode=AutoScaleMode.None};
        var browser=new SettingsBrowser{Dock=DockStyle.Fill,AllowFocus=()=>true};
        form.Controls.Add(browser);
        int[] counts=Routes.Check();
        var rows=new List<(int topic,Button button)>();
        foreach(var area in Enum.GetValues<SettingsArea>()){
            var surface=new Panel{Padding=new(10,39,10,7)};
            var stack=new Panel{AutoSize=true,AutoSizeMode=AutoSizeMode.GrowAndShrink,Dock=DockStyle.Top};
            surface.Controls.Add(stack);
            for(int i=0;i<7;i++){
                var control=new Button{Height=43,Dock=DockStyle.Top,TabIndex=6-i};
                stack.Controls.Add(control);
                rows.Add(((int)area,control));
            }
            browser.Register(area,surface,stack);
            for(int i=1;i<counts[(int)area];i++){
                var action=new Button();
                rows.Add(((int)area,action));
                browser.Register(area,action,action);
            }
        }
        var nav=args.Length>1 ? System.Reflection.Assembly.LoadFrom(args[1])
            .GetType("GHelper.UI.ControllerNavigation",true) : null;
        bool Navigate(string name,params object?[] values) =>
            (bool)nav!.GetMethod(name,System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Static)!.Invoke(null,values)!;
        form.Show();
        var home=browser.Controls.OfType<Panel>().Single(p=>p.Visible);
        var buttons=home.Controls.OfType<Button>().OrderBy(b=>b.TabIndex).ToArray();
        Assert(buttons.Length==7 && buttons[5].Text=="Utilities" && buttons.Last().Text=="Advanced","Advanced missing");
        foreach(var size in new Size[]{new(520,650),new(320,330),new(400,420),new(450,520),new(700,880)}){
            form.ClientSize=size;
            Application.DoEvents();
            Assert(buttons.All(b=>b.CanSelect && home.ClientRectangle.Contains(b.Bounds)),"Index clipped "+size);
            Assert(buttons.Zip(buttons.Skip(1)).All(p=>p.First.Bottom<p.Second.Top),"Overlap");
            buttons[0].Focus();
            if(args.Length>0){
                using var bitmap=new Bitmap(browser.Width,browser.Height);
                browser.DrawToBitmap(bitmap,browser.ClientRectangle);
                bitmap.Save(Path.Combine(args[0],$"Settings-{size.Width}.png"));
            }
            foreach(var button in buttons){
                if(nav==null)button.PerformClick();
                else{
                    if(button.TabIndex>0)
                        Assert(Navigate("Move",form,buttons[button.TabIndex-1],2,browser),"Down");
                    Assert(button.Focused && Navigate("Activate",button,form),"Activate category");
                    Assert(rows.First(r=>r.topic==button.TabIndex).button.Parent!.ContainsFocus,"Enter detail");
                }
                Application.DoEvents();
                Assert((int?)browser.Current==button.TabIndex,"Wrong category");
                var detail=browser.Controls.OfType<Panel>().Single(p=>p.Visible);
                if(nav!=null){
                    var ordered=rows.Where(r=>r.topic==button.TabIndex).Select(r=>r.button)
                        .OrderBy(c=>c.PointToScreen(Point.Empty).Y).ToArray();
                    string State()=> $"{size} {button.Text}, form focused={form.ContainsFocus}, active owner={Form.ActiveForm==form}, row={Array.FindIndex(ordered,c=>c.Focused)}";
                    Assert(ordered[0].Focused,"Entry focus should be on the first row: "+State());
                    for(int i=1;i<ordered.Length;i++){
                        var target=nav.GetMethod("Destination",System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!
                            .Invoke(null,[form,ordered[i-1],2,browser]);
                        Assert(target==ordered[i],$"Wrong directional destination, expected {i}: "+State());
                        Assert(Navigate("Move",form,ordered[i-1],2,browser) && ordered[i].Focused,$"Correct destination {i} did not receive focus: "+State());
                        Assert(detail.ClientRectangle.Contains(detail.RectangleToClient(ordered[i].RectangleToScreen(ordered[i].ClientRectangle))),"Controller scroll clipped");
                    }
                }
                foreach(var (topic,control) in rows){
                    Assert(control.CanSelect==(topic==button.TabIndex),"Visibility");
                    if(!control.CanSelect)continue;
                    control.Focus();
                    detail.ScrollControlIntoView(control);
                    Assert(detail.ClientRectangle.Contains(detail.RectangleToClient(control.RectangleToScreen(control.ClientRectangle))),"Detail clipped "+size);
                }
                browser.Controls.OfType<Button>().Single().PerformClick();
                Assert(browser.Current==null && button.Focused && !browser.Back(),"Back/restore");
            }
            // Unsupported lighting sections must not block access to the common Utilities actions.
            var lighting=rows.First(r=>r.topic==(int)SettingsArea.Utilities).button.Parent!;
            lighting.Visible=false;
            browser.Open(SettingsArea.Utilities);
            var available=rows.Where(r=>r.topic==(int)SettingsArea.Utilities && r.button.CanSelect).ToArray();
            Assert(available.Length==counts[(int)SettingsArea.Utilities]-1 && available[0].button.Focused,"Hidden hardware focus");
            lighting.Visible=true;
            Assert(lighting.Height>0 && lighting.Visible,"Device control recovery");
            Assert(browser.Back() && buttons[(int)SettingsArea.Utilities].Focused,"Back from Utilities");
            Console.WriteLine($"OK {size} all categories, focus, scroll and return");
        }
    }
}
