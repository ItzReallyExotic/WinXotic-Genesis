using System.Reflection;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX.Direct3D11;

// Exercise the production video encoder and PCM clock using only generated
// buffers. These stand-ins have no audio device or loopback implementation.
namespace GHelper.Streaming
{
    internal static class StreamBackdrop
    {
        internal static Type Native=null!;
        static object Call(string method,params object[] args)=>
            Native.GetMethod(method,BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,args)!;
        internal static GraphicsCaptureItem CreateItem(nint window)=>(GraphicsCaptureItem)Call("CreateItem",window);
        internal static IDirect3DDevice CreateDevice()=>(IDirect3DDevice)Call("CreateDevice");
    }
}

namespace GHelper
{
    internal static class MixerTrees
    {
        internal static volatile bool Child;
        internal static Dictionary<int,int> Parents()=>Child?new(){[100001]=1,[100002]=100001}:new(){[100001]=1};
    }
    internal static class AudioProducer
    {
        internal static void Start(string name,Action work,Action<Exception> error)=>
            Task.Run(()=>{try{work();}catch(Exception ex){error(ex);}});
    }
    internal sealed class AppTap:IDisposable
    {
        internal static AppTap Create(int pid)=>new();
        internal static int Disposals;
        public void Dispose()=>Interlocked.Increment(ref Disposals);
        internal void Drain(FeedPair feed){}
    }
    internal record struct FeedGain(float Left,float Right);
    internal sealed class FeedPair
    {
        internal readonly FeedPair[] Mix;
        internal FeedPair()=>Mix=[this];
        private volatile bool active;
        internal void Set(FeedGain gain)=>active=gain.Left>0;
        internal void Add(Span<float> block)
        {
            if(!active)return;
            for(int i=0;i<block.Length;i++)block[i]=.08f*(float)Math.Sin(2*Math.PI*500*(i/2)/48000);
        }
    }
}
