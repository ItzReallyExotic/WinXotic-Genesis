using GHelper;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;
using var wav=new AudioFileReader(args.Single());
ISampleProvider src=wav;
if(src.WaveFormat.Channels==2)src=src.ToMono();
src=new WdlResamplingSampleProvider(src,48000);
float[] data=new float[48000*12];
int size=src.Read(data,96000,data.Length-192000);
int total=192000+size;
foreach(float scale in new[]{1f,.25f}){
var original=(float[])data.Clone();
for(int i=0;i<total;i++)data[i]*=scale;
Random r=new(41);
for(int i=0;i<total;i++)data[i]+=(float)((r.NextDouble()-.5)*.018+.006*Math.Sin(i*.02));
static double Db(IEnumerable<float> buf)=>10*Math.Log10(1e-12+buf.Average(v=>v*v));
Console.WriteLine($"Original noise {Db(data.Take(96000))} speech {Db(data.Skip(96000).Take(size))}");
double light=0,lightSpeech=0;foreach(bool heavy in new[]{false,true}){
 using var c=new VoiceCleaner {Heavy=heavy};
 var output=new List<float>();
 var provider=new BufferedWaveProvider(WaveFormat.CreateIeeeFloatWaveFormat(48000,1)){ReadFully=false};
 var floats=provider.ToSampleProvider();
 var b=new byte[total*4];Buffer.BlockCopy(data,0,b,0,b.Length);
 for(int i=0;i<b.Length;i+=4000){
 provider.AddSamples(b,i,Math.Min(4000,b.Length-i));
 c.Process(floats,frame=>output.AddRange(frame));}
 double noise=Db(output.Skip(48000).Take(48000)),speech=Db(output.Skip(96000).Take(size));
 Console.WriteLine($"Heavy {heavy} noise {noise} end {Db(output.TakeLast(48000))} speech {speech} samples {output.Count}");
 if(!heavy){light=noise;lightSpeech=speech;}
 else if(noise>light-2 || speech<lightSpeech-3)throw new Exception("Check speech retention and noise floor");
 if(noise>-46 || speech<Db(data.Skip(96000).Take(size))-8 || Math.Abs(output.Count-total)>480)throw new Exception();
}
data=original;
}



