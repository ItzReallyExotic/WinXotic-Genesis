using System.Diagnostics;
using GHelper;
using GHelper.Library;
using GHelper.Streaming;
using GHelper.UI;

static class Program
{
    static int checks;
    static void Check(bool value,string reason)
    {
        if(!value) throw new InvalidOperationException(reason);
        checks++;
    }

    [STAThread]
    static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.DpiUnaware);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.ThrowException);
        var root=Directory.CreateTempSubdirectory("wx-ps-fixture-");
        try
        {
            if(args.Contains("--hud-preset"))
            {
                var calls=new List<int>();
                using var quality=new ControllerComboBox();
                quality.BindPreset(["Balanced","Quality","Custom"],calls.Add);
                quality.SelectedIndex=0;
                quality.Preview(1);
                quality.Preview(2);
                Check(calls.Count==0,"HUD quality preview never saves");
                quality.Finish(false);
                Check(quality.SelectedIndex==0 && calls.Count==0,"cancel restores quality");
                quality.SelectedIndex=-1;
                quality.Preview(2);
                quality.Finish(false);
                Check(quality.SelectedIndex==-1 && calls.Count==0,"custom resolution remains unselected");
                quality.Preview(1);
                quality.Finish(true);
                quality.Finish(true);
                quality.SelectedIndex=0;
                Check(calls.SequenceEqual([1]),"single confirmed save and silent refresh");
                Console.WriteLine($"PASS streaming HUD preset checks={checks}");
                return;
            }
            var path=AppConfig.FixturePath=Path.Combine(root.FullName,"mock.json");
            AppConfig.Set("exotic_ps_performance_profile",0);
            var sample=new PlayStationConsole("Alpha","alpha.invalid","Synthetic A",2);
            Check(ExoticPlayStationPage.Remember(sample),"commit synthetic console");
            var before=File.ReadAllBytes(path);
            using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))
                Check(!ExoticPlayStationPage.Remember(new("Beta","beta.invalid","Synthetic B",1)),"locked profile rejected");
            Check(before.SequenceEqual(File.ReadAllBytes(path)) && AppConfig.GetString("exotic_ps_nickname","")=="Alpha",
                "failed write retained disk and memory");
            AppConfig.ReloadFixture();

            using var host=new SettingsForm { Opacity=0, StartPosition=FormStartPosition.Manual,
                Bounds=new(-22000,-22000,520,636), FormBorderStyle=FormBorderStyle.None, ShowInTaskbar=false };
            using var page=new ExoticPlayStationPage(host) { TopLevel=false, Dock=DockStyle.Fill, FormBorderStyle=FormBorderStyle.None };
            host.Controls.Add(page);
            host.Show();
            page.Show();
            Application.DoEvents();
            var rows=page.Controls.OfType<FlowLayoutPanel>().Single();
            T Find<T>(string name) where T:Control=>rows.Controls.OfType<T>().Single(x=>x.AccessibleName==name);
            var names=Find<ComboBox>("Registered console");
            var nickname=Find<TextBox>("Registered console nickname");
            var address=Find<TextBox>("Console address");
            var profile=Find<TextBox>("Chiaki-ng configuration profile");
            var display=Find<ComboBox>("PlayStation presentation");
            var power=Find<ComboBox>("WinXotic streaming power profile");
            Check(power.SelectedValue is int mode && mode==0 && AppConfig.Get("exotic_ps_performance_profile",-1)==0,
                "opening preserves selected power profile");
            var refresh=Find<Button>("Refresh registered consoles");
            var add=Find<Button>("Add registered console to library");
            var status=page.Controls.OfType<Label>().Single();
            Check(new Control[]{names,nickname,address,profile,display}.All(control=>
                rows.Controls.OfType<Label>().Any(label=>label.Text==control.AccessibleName && label.Bottom<=control.Top)),
                "visible input labels retained after loading");
            Check(profile.Text==sample.Profile && nickname.Text==sample.Nickname && address.Text==sample.Address &&
                display.SelectedIndex==sample.Presentation,"restored complete launch tuple");
            Check(ControllerNavigation.Activate(refresh,page) && names.SelectedItem?.ToString()=="Alpha","refresh registered consoles");
            Check(ControllerNavigation.Adjust(names,2)==false,"closed selector cannot change identity on directional input");
            var selector=(ControllerComboBox)names;
            selector.Preview(1);
            Check(nickname.Text=="Beta" && address.Text=="","preview cannot borrow prior address");
            selector.Finish(false);
            Check(nickname.Text=="Alpha" && address.Text=="alpha.invalid","cancel restores selected target and address");
            names.SelectedIndex=1;
            Check(nickname.Text=="Beta" && address.Text=="","new console has no inherited address");
            address.Text="beta.invalid";
            names.SelectedIndex=0;
            Check(address.Text=="alpha.invalid","first draft restored");
            names.SelectedIndex=1;
            Check(address.Text=="beta.invalid","second draft restored");
            profile.Text="Synthetic B";
            Check(names.Items.Count==0 && address.Text=="","profile change clears registrations and target");
            Check(status.Text.Contains("Profile changed"),"clear stale registration status");
            address.Text="second.invalid";
            profile.Text=sample.Profile;
            Check(address.Text=="beta.invalid","profile-specific addresses isolated");
            nickname.Text="Alpha";
            Check(address.Text=="alpha.invalid","manually entered existing nickname resolves own draft");
            ControllerNavigation.Activate(refresh,page);
            Check(names.SelectedItem?.ToString()=="Alpha","refreshed the restored profile");
            using(var capture=new Bitmap(page.Width,page.Height))
            {
                page.DrawToBitmap(capture,page.ClientRectangle);
                capture.Save(Path.Combine(AppContext.BaseDirectory,"synthetic-console.png"),System.Drawing.Imaging.ImageFormat.Png);
            }
            var presentation=(ControllerComboBox)display;
            presentation.Preview(1);
            presentation.Finish(false);
            Check(display.SelectedIndex==2,"cancel restores presentation");
            var pending=PlayStationBackend.Pending=new();
            ControllerNavigation.Activate(refresh,page);
            profile.Text="Synthetic B";
            pending.SetResult(["Stale"]);
            Application.DoEvents();
            Check(names.Items.Count==0 && nickname.Text=="Alpha","late result from previous profile ignored");
            profile.Text=sample.Profile;
            pending=PlayStationBackend.Pending=new();
            ControllerNavigation.Activate(add,page);
            display.SelectedIndex=1;
            pending.SetResult(["Alpha"]);
            Application.DoEvents();
            Check(GameLibrary.Imports==0,"late import after presentation change rejected");
            pending=PlayStationBackend.Pending=new();
            ControllerNavigation.Activate(refresh,page);
            PlayStationBackend.Client="replacement";
            pending.SetResult(["Other"]);
            Application.DoEvents();
            Check(names.Items.Count==0 && status.Text.Contains("details changed"),"late registration from replacement client rejected");
            PlayStationBackend.Pending=null;
            Check(ControllerNavigation.Activate(refresh,page) && names.Items.Count==2,"fresh request works after stale completion");
            Check(before.SequenceEqual(File.ReadAllBytes(path)),"edits and registration do not write saved choices");
            var picker=(ControllerComboBox)power;
            picker.Preview(0);
            Check(AppConfig.Get("exotic_ps_performance_profile",-1)==0,"power preview does not write");
            picker.Finish(false);
            Check(power.SelectedValue is 0,"cancel restores previous power");
            using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))
            {
                picker.Preview(0);
                picker.Finish(true);
            }
            Check(power.SelectedValue is 0 && AppConfig.Get("exotic_ps_performance_profile",-1)==0 &&
                status.Text.Contains("not saved"),"save failure restores power without device changes");
            picker.Preview(0);
            picker.Finish(true);
            AppConfig.ReloadFixture();
            Check(AppConfig.Get("exotic_ps_performance_profile",0)==-1,"confirmed keep-current survives reload");
            if(args.Contains("--toggles"))
            foreach(string name in new[]{"Auto PlayStation Performance","Temporarily use 60 Hz for Quick Connect"})
            {
                var button=Find<RButton>(name);
                using(File.Open(path,FileMode.Open,FileAccess.Read,FileShare.None))
                    Check(ControllerNavigation.Activate(button,page) && !button.Activated &&
                        button.AccessibleDescription=="Off" && status.Text.Contains("not saved"),"locked preference stays off");
                Check(ControllerNavigation.Activate(button,page) && button.Activated &&
                    button.AccessibleDescription=="On" && status.Text.Contains("next Quick Connect"),"persist and announce");
                AppConfig.ReloadFixture();
                Check(AppConfig.Is(name.StartsWith("Auto")?"exotic_ps_auto_performance":"exotic_ps_match_refresh"),"toggle survives reload");
            }
            using var process=new Process();
            var session=new BackgroundActivity.StreamSession(process,true,()=>true,()=>true,()=>true,"client","Synthetic A");
            BackgroundActivity.BeginStream(session);
            Check(session.SettingsProfile("CLIENT")=="Synthetic A" && session.SettingsProfile("other")==null,"HUD bound to client and profile");
            Check(session.Request(true) && session.SettingsProfile("client")==null,"pending session not editable");
            var replacement=new BackgroundActivity.StreamSession(process,true,()=>true,()=>true,null,"client","");
            BackgroundActivity.BeginStream(replacement);
            Check(replacement.SettingsProfile("client")=="" && session.SettingsProfile("client")==null,"default profile only on replacement");
            BackgroundActivity.EndStream(process);
            Check(replacement.SettingsProfile("client")==null,"ended session unavailable");
            Console.WriteLine($"PASS WinXotic streaming route checks={checks}");
        }
        finally
        {
            AppConfig.FixturePath=null;
            root.Delete(true);
        }
    }
}
