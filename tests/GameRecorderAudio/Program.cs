using GHelper;
using GHelper.UI;

static void Check(bool ok,string message){
    if(!ok)throw new Exception(message);
    Console.WriteLine("PASS "+message);
}
Check(await GameRecorderAudio.TryOpenAsync(0,()=>throw new Exception())==null,"disabled recording");
Check(await GameRecorderAudio.TryOpenAsync(Environment.ProcessId,()=>true)==null,"self rejected");
Check(await GameRecorderAudio.TryOpenAsync(101,()=>false)==null,"invalid identity rejected before activation");
Check(GameRecorderAudio.Isolated(101,new(){[101]=1,[102]=1}),"independent siblings");
Check(!GameRecorderAudio.Isolated(101,new(){[101]=1,[102]=101}),"child rejected");
Check(!GameRecorderAudio.Isolated(101,new()),"failed process enumeration rejected");
var feed=new FeedPair();
var other=new FeedPair();
other.Set(new FeedGain(1,1,1,1,1,1));
other.Push(Enumerable.Repeat(.5f,1920).ToArray());
Check(GameRecorderAudio.ReadPcm(feed).All(x=>x==0),"no unrelated samples");
feed.Set(new FeedGain(1,0));
feed.Push(Enumerable.Range(0,1920).Select(i=>i%2==0?.25f:-.5f).ToArray());
byte[] bytes=GameRecorderAudio.ReadPcm(feed);
Check(bytes.Length==3840 && BitConverter.ToInt16(bytes,3836)==8192 && BitConverter.ToInt16(bytes,3838)==-16384,"20 ms stereo PCM, channel isolation");
Check(GameRecorderAudio.ReadPcm(feed).All(x=>x==0),"underflow emits silence");
feed.Push(Enumerable.Repeat(float.NaN,1920).ToArray());
Check(GameRecorderAudio.ReadPcm(feed).All(x=>x==0),"malformed samples become silence");
feed.Push(Enumerable.Repeat(1f,1920).ToArray());feed.Set(default);
Check(GameRecorderAudio.ReadPcm(feed).All(x=>x==0),"capture termination flushes queued samples");
Check(other.Mix.All(s=>s.RequestedGain==1),"other sends untouched");
