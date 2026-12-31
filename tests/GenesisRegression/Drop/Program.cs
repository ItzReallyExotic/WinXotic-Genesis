using System.Reflection;
using GHelper;
using SW=System.Windows;
using WF=System.Windows.Forms;
using Control=System.Windows.Forms.Control;
namespace GHelper.UI;

// Native windows, input polling and user locations are not part of this harness.
internal static class Environment {
    public enum SpecialFolder { UserProfile, DesktopDirectory,MyDocuments }
    public enum SpecialFolderOption { DoNotVerify }
    public static string GetFolderPath(SpecialFolder value,SpecialFolderOption option)=>Program.Dir;
    public static string[] GetLogicalDrives()=>[Program.Dir];
    public static string ExpandEnvironmentVariables(string v)=>v;
}
internal sealed class RForm:Form {
    internal static readonly Color[] CosmicAccents=[Color.Red,Color.White,Color.Blue,Color.Black];
    internal static Color CosmicAccent=>Color.Red;
    internal RForm(){TopLevel=false;}
}
internal sealed class ListBox:WF.ListBox{public new bool Focus()=>false;}
internal sealed class RComboBox:ComboBox{}
internal sealed class CosmicHeading:Label{}
internal sealed class RButton:Button{
    [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)] internal object? HudAppearance{get;set;}
    internal static Color Shift(Color c,Color d,float t)=>c;
}
internal enum HudGlyph{None}
internal record HudButtonAppearance(HudGlyph Glyph,Color A,Color B,Color C,Color D,Color E,Color F,bool G,bool H);
internal static class CosmicTypography {
    internal static Font Command=>SystemFonts.DefaultFont;
    internal static Font Primary=>SystemFonts.DefaultFont;
    internal static Font Body=>SystemFonts.DefaultFont;
    internal static void Draw(Graphics g,string caption,Font f,Rectangle bounds,Color a,Color b,ContentAlignment align,float strength,bool sculpt){}
}
internal static partial class ScreenNavigation{
    internal static int Calls;
    static DialogResult Message(Form s,string t,string c,MessageBoxButtons m)=>throw new Exception("unexpected prompt");
    static Task<DialogResult> ShowAsync(Form owner,Form screen)=>throw new Exception("unexpected async route");
    static DialogResult Show(Form owner,Form screen){
      Calls++;
      Program.Check(!screen.TopLevel&&screen.Text=="Open a video","docked picker uses embedded screen");
      using var container=new Panel(){Size=new Size(680,510)};
      container.CreateControl();container.Controls.Add(screen);
      screen.Show();
      var list=(ListBox)screen.Controls[0].Controls.OfType<ListBox>().Single();
      var fields=screen.Controls[0].Controls.OfType<TextBox>().Single();
      var type=screen.Controls[0].Controls.OfType<FlowLayoutPanel>().SelectMany(p=>p.Controls.OfType<ComboBox>()).Single();
      Program.Wait(()=>list.Items.Count>0);
      Program.Check(type.SelectedItem?.ToString()=="Videos"&&type.Items.Count==2,"first run filter and locations");
      if(Calls==1){((Button)screen.CancelButton!).PerformClick();Program.Check(screen.DialogResult==DialogResult.Cancel,"cancel");}
      else{
        if(Calls==2){
          SynchronizationContext.SetSynchronizationContext(new Pump());list.SelectedIndex=0;Program.Event(list,"OnDoubleClick",EventArgs.Empty);
          Program.Wait(()=>list.Items.Cast<object>().Any(e=>e.ToString()=="fixture.MP4"));
          Program.Check(list.Items.Count==1,"only matching uppercase video listed");
          list.SelectedIndex=-1;list.SelectedIndex=0;
          Program.Check(fields.Text=="fixture.MP4","select fills filename");
          SynchronizationContext.SetSynchronizationContext(new Pump());Program.Event(list,"OnDoubleClick",EventArgs.Empty);
        }else{
          SynchronizationContext.SetSynchronizationContext(new Pump());fields.Text=Program.Video;((Button)screen.AcceptButton!).PerformClick();
        }
        Program.Wait(()=>screen.DialogResult==DialogResult.OK);
      }
      container.Controls.Remove(screen);
      return screen.DialogResult;
    }
}
internal sealed class Pump:SynchronizationContext{
    static System.Collections.Concurrent.ConcurrentQueue<Action> work=new();
    public override void Post(SendOrPostCallback action,object? state)=>work.Enqueue(()=>action(state));
    public static void Drain(){
      while(work.TryDequeue(out var action))action();
    }
}
internal static class Program{
 internal static readonly string Dir=Path.GetFullPath("fixtures");
 internal static readonly string Video=Path.Combine(Dir,"fixture.MP4");
 static int n;
 internal static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine($"PASS {++n} {name}");}
 internal static void Wait(Func<bool> predicate){
    var until=System.Environment.TickCount64+3000;
    while(!predicate()){Pump.Drain(); WF.Application.DoEvents(); Thread.Sleep(1);if(System.Environment.TickCount64>until)throw new TimeoutException();}
 }
 internal static void Event(Control c,string name,EventArgs ev)=>c.GetType().GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance)!.Invoke(c,[ev]);
 [STAThread]static void Main(){
    Directory.CreateDirectory(Dir);
    if(!File.Exists(Video))using(File.Open(Video,FileMode.CreateNew)){}
    if(!File.Exists(Path.Combine(Dir,"ignore.txt")))using(File.Open(Path.Combine(Dir,"ignore.txt"),FileMode.CreateNew)){}
    using var p=new CinemaProbe();SynchronizationContext.SetSynchronizationContext(new WindowsFormsSynchronizationContext());
    Check(CinemaDrop.Prompt(true).Contains("administrator")&&CinemaDrop.Prompt(false).Contains("drop"),"integrity-level guidance");
    foreach(var data in new object?[]{null,new string[0],new[]{"rel.mp4"},new[]{Video,Video},new[]{Video+".lnk"},new[]{Video+".exe"}})
        Check(CinemaDrop.SingleVideo(data)==null,"reject invalid payload");
    Check(CinemaDrop.SingleVideo(new[]{Video})==Video,"single local video");
    var f=new WF.DataObject(WF.DataFormats.FileDrop,new[]{Video});
    var bad=new WF.DataObject(WF.DataFormats.FileDrop,new[]{Video+".exe"});
    WF.DragDropEffects Win(Control target,string method,WF.DataObject data,WF.DragDropEffects allowed=WF.DragDropEffects.Copy|WF.DragDropEffects.Move){
      var e=new WF.DragEventArgs(data,0,0,0,allowed,WF.DragDropEffects.None);
      Event(target,"OnDrag"+method,e);return e.Effect;
    }
    foreach(Control t in new Control[]{p.player,p.title}){
        Check(t.AllowDrop&&Win(t,"Enter",bad)==0&&Win(t,"Over",bad)==0,"reject non-video drag");
        Check(Win(t,"Enter",f,WF.DragDropEffects.Move)==0,"refuse Move only");
        Check(Win(t,"Enter",f)==WF.DragDropEffects.Copy&&Win(t,"Over",f)==WF.DragDropEffects.Copy,"WinForms negotiate Copy");
        Event(t,"OnDragLeave",EventArgs.Empty);
        Check(Win(t,"Over",f)==0,"WinForms drag leave clears acceptance");
        Win(t,"Enter",f);
        int count=p.Opened.Count;
        Check(Win(t,"Drop",f)==WF.DragDropEffects.Copy&&p.Opened.Count==count,"WinForms queues drop");
        WF.Application.DoEvents();Check(p.Opened.Count==count+1&&p.Opened.Last()==Video,"WinForms single deferred open");
    }
    var wpf=new SW.DataObject(SW.DataFormats.FileDrop,new[]{Video});
    var ctor=typeof(SW.DragEventArgs).GetConstructors(BindingFlags.Instance|BindingFlags.NonPublic).Single();
    SW.DragDropEffects Wpf(SW.RoutedEvent evt,SW.DragDropEffects allowed=SW.DragDropEffects.Copy|SW.DragDropEffects.Move){
      var e=(SW.DragEventArgs)ctor.Invoke([wpf,SW.DragDropKeyStates.None,allowed,p.media,new SW.Point(2,2)]);
      e.RoutedEvent=evt;p.media.RaiseEvent(e);
      if(evt!=SW.DragDrop.PreviewDragLeaveEvent&&!e.Handled)throw new Exception("bubble risk");
      return e.Effects;
    }
    Check(Wpf(SW.DragDrop.PreviewDragEnterEvent,SW.DragDropEffects.Move)==0,"WPF refuse Move only");
    Check(Wpf(SW.DragDrop.PreviewDragEnterEvent)==SW.DragDropEffects.Copy&&Wpf(SW.DragDrop.PreviewDragOverEvent)==SW.DragDropEffects.Copy,"WPF negotiate Copy");
    Wpf(SW.DragDrop.PreviewDragLeaveEvent);Check(Wpf(SW.DragDrop.PreviewDragOverEvent)==0,"WPF drag leave clears acceptance");
    Wpf(SW.DragDrop.PreviewDragEnterEvent);
    int prior=p.Opened.Count;
    Check(Wpf(SW.DragDrop.PreviewDropEvent)==SW.DragDropEffects.Copy&&p.Opened.Count==prior,"WPF queues drop");
    WF.Application.DoEvents();Check(p.Opened.Count==prior+1&&p.Opened.Last()==Video,"WPF single deferred open");
    p.Opened.Clear();
    Event(p.open,"OnClick",EventArgs.Empty);
    Check(p.Opened.Count==0,"first Open cancel preserves player");
    var click=new WF.MouseEventArgs(MouseButtons.Left,1,10,10,0);
    Event(p.title,"OnMouseClick",click);
    Check(p.Opened.Count==1&&p.Opened.Last()==Video,"first-run title opens selected file");
    Event(p.open,"OnClick",EventArgs.Empty);
    Check(p.Opened.Count==2&&p.Opened.Last()==Video,"Open accepts full synthetic path");
    p.video=new object();Event(p.title,"OnMouseClick",click);
    Check(ScreenNavigation.Calls==3,"no unintended second picker during playback");
    Console.WriteLine($"PASS {n} total");
 }
}
