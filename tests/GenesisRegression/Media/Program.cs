using GHelper.UI;
using System.Drawing.Imaging;
internal sealed class FakeSession : IPlaybackTarget{
 internal int commands,reads; internal bool decline;
 internal object Id=new();
 internal bool playing,muted;
 internal TaskCompletionSource<MediaTarget>? pending;
 public Task<MediaTarget> ReadAsync(CancellationToken t){
  reads++;
  return pending?.Task??Task.FromResult(new MediaTarget(Id,"Synthetic player",new MediaControls(playing,true,true,true,true,true),muted));
 }
 public Task<bool> SendAsync(MediaTarget shown,MediaOperation action,bool mute,CancellationToken token){
  if(decline||shown.Source!=Id)return Task.FromResult(false);
  commands++;
  if(mute)muted=!muted;
  else if(action==MediaOperation.Play||action==MediaOperation.Pause)playing=!playing;
  return Task.FromResult(true);
 }
}
internal class Program {
 [STAThread] public static void Main(){
  int count=0;
  void Check(bool success,string name){if(!success)throw new Exception(name);Console.WriteLine($"PASS {++count} {name}");}
  using var panel=new Panel{Size=new Size(480,90),BackColor=Color.FromArgb(9,14,35)};
  panel.CreateControl();
  Button Create(string text,string name){
   var b=new Button{Text=text,AccessibleName=name,FlatStyle=FlatStyle.Flat,BackColor=Color.FromArgb(21,34,66),ForeColor=Color.White,Margin=new Padding(2)};
   b.FlatAppearance.BorderColor=Color.FromArgb(50,90,132);return b;
  }
  var fake=new FakeSession();
  using var controls=new MediaBar(Create,new Label{ForeColor=Color.LightBlue},66,fake);
  panel.Controls.Add(controls);
  var btns=controls.Controls.OfType<Button>().OrderBy(x=>x.TabIndex).ToArray();
  var status=controls.Controls.OfType<Label>().Single();
  var before=btns[0];var play=btns[1];var next=btns[2];var mute=btns[3];
  object clip=new();
  bool active=false,playing=true,muted=false;
  controls.Bind(()=>active?new MediaTarget(clip,"Cinema · Single video",new MediaControls(playing,true,true,false,false,false),muted):default,m=>{if(m)muted=!muted;else playing=!playing;});
  void Render(string name){
   controls.PerformLayout();
   using var bmp=new Bitmap(controls.Width,controls.Height);
   controls.DrawToBitmap(bmp,new Rectangle(Point.Empty,bmp.Size));
   bmp.Save(name+".png",ImageFormat.Png);
   Check(btns.All(b=>b.Height>=36&&b.Width>=60&&controls.ClientRectangle.Contains(b.Bounds))&&
         btns.SelectMany(a=>btns.Where(b=>b!=a).Select(b=>a.Bounds.IntersectsWith(b.Bounds))).All(overlap=>!overlap),
         "no overlap, touch zone and bounds "+name);
  }
  Check(btns.Length==4&&btns.All(b=>b.Enabled&&b.TabStop)&&play.Text=="Play"&&mute.Text=="Mute","four accessible enabled controls");
  Render("external");
  before.PerformClick();next.PerformClick();play.PerformClick();mute.PerformClick();
  Check(fake.commands==4&&play.Text=="Pause"&&mute.Text=="Unmute","external previous next play mute");
  play.PerformClick();mute.PerformClick();
  Check(fake.commands==6&&play.Text=="Play"&&mute.Text=="Mute","external pause unmute");
  fake.decline=true;play.PerformClick();
  Check(fake.commands==6&&btns.All(x=>!x.Enabled)&&status.Text.Contains("declined"),"rejected command disables stale controls");
  fake.decline=false;controls.RefreshTarget();fake.Id=new();mute.PerformClick();
  Check(fake.commands==6&&!fake.muted,"stale session receives no mute");
  controls.RefreshTarget();fake.pending=new();controls.RefreshTarget();
  active=true;controls.RefreshTarget();fake.pending.SetResult(new MediaTarget(fake.Id,"Old session",default,null));Application.DoEvents();fake.pending=null;
  Check(!before.Enabled&&!next.Enabled&&play.Text=="Pause"&&mute.Enabled&&status.Text.Contains("Cinema"),"single clip owns bar and stale response ignored");
  Render("cinema");
  before.PerformClick();next.PerformClick();play.PerformClick();mute.PerformClick();
  Check(!playing&&muted&&play.Text=="Play"&&mute.Text=="Unmute"&&fake.commands==6,"clip-only pause and mute");
  panel.Width=316;Render("compact");
  play.PerformClick();mute.PerformClick();Check(playing&&!muted&&fake.commands==6,"clip play unmute");
  active=false;controls.RefreshTarget();Check(before.Enabled&&next.Enabled,"close restores external controls");
  controls.Bind(()=>new MediaTarget(clip,"Video-only",default,null),_=>throw new Exception());
  Check(btns.All(x=>!x.Enabled),"unavailable controls disabled");
  Check(MediaTransport.Matches("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify","Spotify")&&!MediaTransport.Matches("other.exe","Spotify"),"session identity");
  Console.WriteLine($"PASS {count} total");
 }
}
