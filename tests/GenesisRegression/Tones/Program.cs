using Windows.Media.Editing;
using Windows.Media.MediaProperties;
using Windows.Storage;
using Windows.UI;
const int seconds=12,rate=48000;
foreach(var (name,hz) in new[]{("cinema",440),("system",1000)}){
 using var w=new BinaryWriter(File.Create(name+".wav"));
 int n=seconds*rate*2;
 w.Write("RIFF"u8);w.Write(36+n);w.Write("WAVEfmt "u8);w.Write(16);
 w.Write((short)1);w.Write((short)1);w.Write(rate);w.Write(rate*2);w.Write((short)2);w.Write((short)16);
 w.Write("data"u8);w.Write(n);
 for(int i=0;i<rate*seconds;i++)w.Write((short)(i%rate<rate*3/4?5000*Math.Sin(2*Math.PI*hz*i/rate):0));
}
var edit=new MediaComposition();
for(int i=0;i<seconds;i++){
 edit.Clips.Add(MediaClip.CreateFromColor(Color.FromArgb(255,25,(byte)(70+i*12),160),TimeSpan.FromMilliseconds(750)));
 edit.Clips.Add(MediaClip.CreateFromColor(Color.FromArgb(255,16,17,20),TimeSpan.FromMilliseconds(250)));
}
var dir=await StorageFolder.GetFolderFromPathAsync(Environment.CurrentDirectory);
var track=await BackgroundAudioTrack.CreateFromFileAsync(await dir.GetFileAsync("cinema.wav"));
edit.BackgroundAudioTracks.Add(track);
var file=await dir.CreateFileAsync("cinema.mp4",CreationCollisionOption.ReplaceExisting);
var profile=MediaEncodingProfile.CreateMp4(VideoEncodingQuality.Qvga);
var result=await edit.RenderToFileAsync(file,MediaTrimmingPreference.Precise,profile);
Console.WriteLine(result+" "+new FileInfo(file.Path).Length);
