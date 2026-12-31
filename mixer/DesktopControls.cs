using System.Runtime.InteropServices;
using System.Text.Json;
using GHelper.UI;
using Microsoft.Win32;

namespace GHelper;

public partial class SettingsForm
{
    private sealed class Preferences
    {
        public bool TrayOnClose {get;set;}=true;
        public Dictionary<string,Keys> Shortcuts {get;set;}=new();
    }
    private sealed record Binding(string Title,string Action,int Step=0)
    {
        public string Id=>Action+"."+Step;
    }
    private static readonly Binding[] bindings=[
        new("Show / hide mixer","show"),new("Toggle fullscreen","full"),
        new("Previous page","page",-1),new("Next page","page",1),
        new("Previous channel","channel",-1),new("Next channel","channel",1),
        new("Selected fader −1 tick","gain",-1),new("Selected fader +1 tick","gain",1),
        new("Switch submix","submix"),new("Selected mute mode","channelmute"),
        new("Listening −1 tick","master",-1),new("Listening +1 tick","master",1),
        new("Audience −1 tick","audience",-1),new("Audience +1 tick","audience",1),
        new("Toggle mic mute","mute"),new("Stop outputs","stop")
    ];
    private const string StartupKey=@"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string StartupName="WinXoticMixer";
    private const string PrefKey="desktop_controls";
    private bool quitting;
    private Preferences preferences=new();
    private readonly Dictionary<int,Binding> registered=new();
    private readonly List<string> conflicts=new();
    private MixDesk? board;
    private MidiBridge? midi;
    private DeckBridge? deck;
    private Form? optionsWindow;
    [DllImport("user32.dll",SetLastError=true)]
    private static extern bool RegisterHotKey(IntPtr handle,int id,uint mods,uint key);
    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr handle,int id);

    private void RestoreMixer()
    {
        if(IsDisposed || Disposing)return;
        if(!Visible)Show();
        if(WindowState==FormWindowState.Minimized)WindowState=FormWindowState.Normal;
        Activate();
    }
    private void QuitMixer()
    {
        if(optionsWindow!=null){optionsWindow.Activate();return;}
        quitting=true;Close();
    }
    private void InitializeDesktopControls(Control panel)
    {
        static MixDesk? FindBoard(Control node)
        {
            if(node is MixDesk found)return found;
            foreach(Control child in node.Controls)if(FindBoard(child) is {} desk)return desk;
            return null;
        }
        board=FindBoard(panel);
        try
        {
            var stored=JsonSerializer.Deserialize<Preferences>(AppConfig.GetString(PrefKey,"{}"));
            if(stored?.Shortcuts!=null)preferences=stored;
        }
        catch(Exception ex) when(ex is JsonException or IOException or UnauthorizedAccessException)
        { Logger.WriteLine("Desktop preferences unavailable."); }
        HandleCreated+=(_,_)=>ApplyBindings(preferences);
        HandleDestroyed+=(_,_)=>registered.Clear(); // Windows also drops bindings with the HWND.
        FormClosed+=(_,_)=>{DisconnectMidi();DisconnectDeck();ReleaseBindings();};
        Disposed+=(_,_)=>{DisconnectMidi();DisconnectDeck();};
        if(IsHandleCreated)ApplyBindings(preferences);
    }
    private void ReleaseBindings()
    {
        if(IsHandleCreated)foreach(int id in registered.Keys)UnregisterHotKey(Handle,id);
        registered.Clear();
    }
    private static bool Valid(Keys keys)
    {
        if(keys==(Keys.Alt|Keys.F4))return false;
        int code=(int)(keys&Keys.KeyCode);
        return (keys&(Keys.Control|Keys.Alt))!=0 &&
            (code is >=65 and <=90 or >=48 and <=57 or >=112 and <=122 or >=96 and <=105 or 107 or 109 or 187 or 189);
    }
    private void ApplyBindings(Preferences prefs)
    {
        ReleaseBindings();
        conflicts.Clear();
        var used=new HashSet<Keys>();
        foreach(var (binding,id) in bindings.Select((b,i)=>(b,0x2A10+i)))
        {
            Keys keys=prefs.Shortcuts.GetValueOrDefault(binding.Id);
            if(keys==Keys.None)continue;
            uint mods=(keys.HasFlag(Keys.Alt)?1u:0)|(keys.HasFlag(Keys.Control)?2u:0)|(keys.HasFlag(Keys.Shift)?4u:0);
            if(binding.Action is not ("gain" or "master" or "audience"))mods|=0x4000;
            if(!Valid(keys)||!used.Add(keys)||!RegisterHotKey(Handle,id,mods,(uint)(keys&Keys.KeyCode)))
                conflicts.Add(binding.Title);
            else registered.Add(id,binding);
        }
        if(IsHandleCreated && conflicts.Count!=0 && board is {IsHandleCreated:true})
            board.Notice("Hotkey unavailable · Open Settings to reassign "+conflicts[0]);
    }
    protected override void WndProc(ref Message m)
    {
        if(m.Msg==0x0312 && registered.TryGetValue((int)m.WParam,out var binding))
        {
            if(Enabled && !quitting && optionsWindow==null)
            {
                try
                {
                    if(binding.Action=="show")
                    {
                        if(Visible && WindowState!=FormWindowState.Minimized)Hide();else RestoreMixer();
                    }
                    else if(binding.Action=="full"){RestoreMixer();MixerChrome.Toggle(this);}
                    else if(board is {IsDisposed:false})board.HardwareCommand(binding.Action,binding.Step);
                }
                catch(Exception){board?.Notice("Control unavailable · Check audio devices");}
            }
            return;
        }
        base.WndProc(ref m);
    }
    private void DisconnectMidi()
    {
        var previous=midi;
        midi=null;
        previous?.Dispose();
    }
    private void MidiSettings(Form parent)
    {
        using var dialog=new RForm{Text="MIDI input",ClientSize=new Size(490,292),Font=new Font("Segoe UI",10)};
        var devices=new ComboBox{AccessibleName="Windows MIDI input",DropDownStyle=ComboBoxStyle.DropDownList,
            Bounds=new(16,46,458,32),BackColor=HudSurface,ForeColor=HudText};
        var status=new Label{Text=midi==null?"MIDI off · Session only":"Connected · "+midi.Name,
            Bounds=new(16,12,458,30),ForeColor=Color.Cyan,AutoEllipsis=true};
        var help=new Label{Bounds=new(16,86,462,134),Text=
            "Relative encoders · Two’s complement (+1 = 1, −1 = 127)\n"+
            "CC 16   Selected fader       CC 17   Channel selection\n"+
            "CC 18   Personal mix          CC 19   Audience mix\n\n"+
            "Notes 36 / 37   Previous / next page     38   Submix\n"+
            "39   Selected mute mode      40   Mic mute"};
        var connect=new RButton{Text="Connect",Bounds=new(332,234,142,42)};
        var off=new RButton{Text="Disconnect",Enabled=midi!=null,Bounds=new(16,234,142,42)};
        var close=new RButton{Text="Back",Bounds=new(174,234,142,42),DialogResult=DialogResult.Cancel};
        dialog.Controls.AddRange([devices,status,help,connect,off,close]);
        dialog.CancelButton=close;
        try
        {
            devices.Items.AddRange(MidiBridge.Inputs());
            if(devices.Items.Count>0)devices.SelectedIndex=0;
            else if(midi==null)status.Text="No MIDI input found · Connect a controller and reopen.";
        }
        catch(Exception){status.Text="Windows MIDI devices unavailable.";}
        connect.Enabled=devices.SelectedIndex>=0;
        off.Click+=(_,_)=>{DisconnectMidi();off.Enabled=false;status.Text="MIDI off";};
        connect.Click+=(_,_)=>{
            if(devices.SelectedItem is not MidiBridge.Input input)return;
            DisconnectMidi();
            try
            {
                midi=new MidiBridge(this,input,(command,value)=>{
                    // A modal Settings window disables its owner. MIDI transport
                    // and selection must keep their order even while it is open.
                    if(!quitting && board is {IsDisposed:false})
                        try{board.HardwareCommand(command,value);}
                        catch(Exception){board.Notice("MIDI control unavailable · Check audio devices");}
                });
                board?.HardwareCommand("midiready",0);
                status.Text="Connected for this session · "+midi.Name;
            }
            catch(Exception){status.Text="MIDI off · Input unavailable or in use. Reopen to refresh.";}
            off.Enabled=midi!=null;
        };
        dialog.ShowDialog(parent);
    }
    private void DisconnectDeck()
    {
        deck?.Dispose();
        deck=null;
    }
    private void DeckSettings(Form parent)
    {
        using var dialog=new RForm{Text="Stream Deck · Local WebSocket",ClientSize=new Size(516,328),Font=new Font("Segoe UI",10)};
        var endpoint=new TextBox{ReadOnly=true,AccessibleName="Local WebSocket URL",Bounds=new(16,15,484,31),
            BackColor=HudSurface,ForeColor=HudText};
        var info=new Label{Bounds=new(16,56,484,194),Text=
            "One local client · Session only · Off when Mixer quits\n"+
            "Use a trusted client with a custom Authorization header.\n"+
            "Copy header includes Bearer and the secret. Keep it private.\n"+
            "Close Settings to enable commands. Send JSON like\n"+
            "{\"command\":\"gain\",\"value\":2}\n\n"+
            "gain / master / audience     ±1 to 5 ticks\n"+
            "channel / page     −1 or +1\n"+
            "submix / channelmute / mute (mic)     omit value"};
        var toggle=new RButton{Bounds=new(16,266,130,44)};
        var copy=new RButton{Text="Copy header",Bounds=new(154,266,188,44)};
        var close=new RButton{Text="Back",Bounds=new(350,266,150,44),DialogResult=DialogResult.Cancel};
        dialog.Controls.AddRange([endpoint,info,toggle,copy,close]);dialog.CancelButton=close;
        void RefreshState()
        {
            toggle.Text=deck==null?"Enable":"Disable";
            copy.Enabled=deck!=null;
            copy.Text="Copy header";
            endpoint.Text=deck?.Url??"Local control off";
        }
        RefreshState();
        toggle.Click+=(_,_)=>{
            if(deck!=null)DisconnectDeck();
            else
            {
                try
                {
                    deck=new DeckBridge(async (command,value,token)=>{
                        bool sent=false;
                        await InvokeAsync(()=>{
                            if(!token.IsCancellationRequested && !quitting && Enabled && optionsWindow==null &&
                               board is {IsDisposed:false})
                            {
                                board.HardwareCommand(command,value);
                                sent=true;
                            }
                        },token);
                        return sent;
                    });
                }
                catch(Exception){endpoint.Text="Unable to open a local port.";return;}
            }
            RefreshState();
        };
        copy.Click+=(_,_)=>{
            if(deck==null)return;
            try{Clipboard.SetText("Authorization: "+deck.Authorization);copy.Text="Header copied";}
            catch(Exception){copy.Text="Retry copy";}
        };
        dialog.ShowDialog(parent);
    }
    private sealed class ShortcutBox:TextBox
    {
        internal Keys Combo;
        internal void Assign(Keys value)
        {
            Combo=value;
            Text=value==Keys.None?"Unassigned":new KeysConverter().ConvertToString(value);
        }
        protected override bool ProcessCmdKey(ref Message msg,Keys keyData)
        {
            if(keyData is Keys.Delete or Keys.Back){Assign(Keys.None);return true;}
            if(Valid(keyData)){Assign(keyData);return true;}
            return base.ProcessCmdKey(ref msg,keyData);
        }
    }
    private void DesktopSettings()
    {
        if(optionsWindow!=null){optionsWindow.Activate();return;}
        if(!Enabled)return;
        using var dialog=new RForm {Text="Mixer settings",ClientSize=new Size(650,532),Font=new Font("Segoe UI",10)};
        optionsWindow=dialog;
        var startup=new CheckBox{Text="Start in tray at Windows sign-in",Bounds=new(18,8,305,32)};
        var toTray=new CheckBox{Text="Close to tray · Quit still exits",Checked=preferences.TrayOnClose,Bounds=new(334,8,300,32)};
        var hint=new Label{Text="Global hotkeys   ·   Press Ctrl or Alt with a letter, number, +, − or F1–F11.\nShift is optional. Backspace clears a shortcut. Use the same keys on your controller.",
            ForeColor=Color.Cyan,Bounds=new(18,46,616,53)};
        var status=new Label{ForeColor=Color.Gold,Bounds=new(18,444,614,34),AutoEllipsis=true};
        bool startupBefore=false;
        try
        {
            using var key=Registry.CurrentUser.OpenSubKey(StartupKey);
            startupBefore=startup.Checked=key?.GetValue(StartupName) is string;
        }
        catch(Exception){startup.Enabled=false;status.Text="Windows startup settings are unavailable.";}
        if(conflicts.Count!=0)status.Text="Unavailable shortcut · "+string.Join(", ",conflicts);
        var boxes=new Dictionary<string,ShortcutBox>();
        dialog.Controls.AddRange([startup,toTray,hint,status]);
        for(int index=0;index<bindings.Length;index++)
        {
            var binding=bindings[index];
            int x=18+index%2*316,y=100+index/2*42;
            var label=new Label{Text=binding.Title,Bounds=new(x,y,153,32),TextAlign=ContentAlignment.MiddleLeft};
            var box=new ShortcutBox{AccessibleName=binding.Title,ReadOnly=true,Bounds=new(x+155,y+2,147,30),
                BackColor=HudSurface,ForeColor=HudText,TextAlign=HorizontalAlignment.Center};
            box.Assign(preferences.Shortcuts.GetValueOrDefault(binding.Id));
            boxes.Add(binding.Id,box);
            dialog.Controls.AddRange([label,box]);
        }
        var save=new RButton {Text="Save",Bounds=new(530,480,102,42)};
        var cancel=new RButton {Text="Cancel",Bounds=new(419,480,105,42),DialogResult=DialogResult.Cancel};
        var clear=new RButton {Text="Clear shortcuts",Bounds=new(18,480,150,42)};
        clear.Click+=(_,_)=>{foreach(var box in boxes.Values)box.Assign(Keys.None);};
        var midiSettings=new RButton{Text="MIDI…",Bounds=new(174,480,88,42)};
        midiSettings.Click+=(_,_)=>MidiSettings(dialog);
        var deckSettings=new RButton{Text="Stream Deck…",Bounds=new(268,480,145,42)};
        deckSettings.Click+=(_,_)=>DeckSettings(dialog);
        dialog.Controls.AddRange([save,cancel,clear,midiSettings,deckSettings]);dialog.CancelButton=cancel;
        bool applied=false;
        ReleaseBindings();
        save.Click+=(_,_)=>{
            var next=new Preferences{TrayOnClose=toTray.Checked};
            foreach(var entry in boxes)if(entry.Value.Combo!=Keys.None)next.Shortcuts.Add(entry.Key,entry.Value.Combo);
            ApplyBindings(next);
            if(conflicts.Count>0)
            {
                status.Text="Key in use or reserved · Reassign "+conflicts[0];
                ReleaseBindings();return;
            }
            try
            {
                AppConfig.Set(PrefKey,JsonSerializer.Serialize(next));
                if(startup.Checked!=startupBefore)
                {
                    try
                    {
                        using var key=Registry.CurrentUser.CreateSubKey(StartupKey);
                        if(startup.Checked)key.SetValue(StartupName,"\""+Application.ExecutablePath+"\" --tray");
                        else key.DeleteValue(StartupName,false);
                    }
                    catch
                    {
                        AppConfig.Set(PrefKey,JsonSerializer.Serialize(preferences));
                        throw;
                    }
                }
                preferences=next;applied=true;
                dialog.DialogResult=DialogResult.OK;
            }
            catch(Exception){ReleaseBindings();status.Text="Could not save preferences. Check Windows permissions.";}
        };
        try{dialog.ShowDialog(this);}
        finally
        {
            optionsWindow=null;
            if(!applied && IsHandleCreated && !quitting)ApplyBindings(preferences);
        }
    }
}
