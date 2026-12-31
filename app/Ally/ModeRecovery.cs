namespace GHelper.Ally;

// Wake-only job. A second suspend invalidates every outstanding delayed attempt.
internal sealed class ModeRecovery
{
    private int generation;
    private long? started;
    internal int Begin(long now)
    {
        lock(this){
            if(started is long last && now-last<5000)return 0;
            started=now;
            return Interlocked.Increment(ref generation);
        }
    }
    internal void Cancel()
    {
        lock(this){started=null;Interlocked.Increment(ref generation);}
    }
    internal bool Current(int ticket)=>ticket!=0 && ticket==Volatile.Read(ref generation);
    internal async Task<bool> Restore(int ticket,Func<bool> allowed,Func<bool> write,Func<int,Task> delay)
    {
        // Some USB interfaces enumerate before accepting their feature reports.
        foreach(int wait in new[]{0,250,500,1000,2000,4000,5000,5000,5000,5000,5000}){
            if(!Current(ticket))return false;
            if(wait>0)await delay(wait).ConfigureAwait(false);
            if(!Current(ticket)||!allowed())return false;
            if(write())return true;
        }
        return false;
    }
    internal static bool NextGamepad(bool requestedGamepad,bool automatic,bool appliedGamepad)
        =>!(automatic?appliedGamepad:requestedGamepad);
    internal static byte[] Report(byte input,byte zone,byte[] left,byte[] leftAlt,byte[] right,byte[] rightAlt)
    {
        var packet=new byte[50];
        packet[0]=input; packet[1]=0xd1; packet[2]=2; packet[3]=zone; packet[4]=0x2c;
        left.CopyTo(packet,5);leftAlt.CopyTo(packet,16);
        right.CopyTo(packet,27);rightAlt.CopyTo(packet,38);
        return packet;
    }
}
