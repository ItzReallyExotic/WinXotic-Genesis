namespace GHelper.UI;

internal readonly record struct MediaTarget(object? Source,string Caption,MediaControls Controls,bool? Muted);

internal interface IPlaybackTarget
{
    Task<MediaTarget> ReadAsync(CancellationToken token);
    Task<bool> SendAsync(MediaTarget shown,MediaOperation action,bool mute,CancellationToken token);
}

// One set of controls. A loaded clip has priority over the current external session.
internal sealed class MediaBar : TableLayoutPanel
{
    private readonly Button previous,primary,next,mute;
    private readonly Label status;
    private readonly System.Windows.Forms.Timer timer=new(){Interval=1800};
    private readonly IPlaybackTarget windows;
    private Func<MediaTarget>? movie;
    private Action<bool>? movieCommand;
    private MediaTarget displayed;
    private int revision;
    private bool polling,command;
    internal MediaBar(Func<string,string,Button> create,Label caption,int height,IPlaybackTarget windows)
    {
        this.windows=windows;
        status=caption;
        Dock=DockStyle.Bottom; Height=height; ColumnCount=4;RowCount=2;
        RowStyles.Add(new RowStyle(SizeType.Percent,33));
        RowStyles.Add(new RowStyle(SizeType.Percent,67));
        status.Dock=DockStyle.Fill;status.AutoEllipsis=true;status.AutoSize=false;
        status.TextAlign=ContentAlignment.MiddleCenter;status.AccessibleName="Playback target";
        Controls.Add(status,0,0);SetColumnSpan(status,4);
        previous=create("Previous","Previous track");
        primary=create("Play","Play");
        next=create("Next","Next track");
        mute=create("Mute","Mute");
        int col=0;
        foreach(var item in new[]{previous,primary,next,mute}){
            item.TabIndex=col;item.Dock=DockStyle.Fill;
            ColumnStyles.Add(new ColumnStyle(SizeType.Percent,25));
            Controls.Add(item,col++,1);
        }
        previous.Click+=async (_,_)=>await Send(MediaOperation.Previous);
        primary.Click+=async (_,_)=>await Send(displayed.Controls.Primary);
        next.Click+=async (_,_)=>await Send(MediaOperation.Next);
        mute.Click+=async (_,_)=>await Send(MediaOperation.None,true);
        timer.Tick+=(_,_)=>RefreshTarget();
        VisibleChanged+=(_,_)=>{
            if(Disposing || IsDisposed)return;
            timer.Enabled=Visible;
            if(Visible)RefreshTarget();else revision++;
        };
        Present(default);
    }
    internal void Bind(Func<MediaTarget> current,Action<bool> send)
    {
        movie=current;movieCommand=send;
        timer.Enabled=Visible;
        RefreshTarget();
    }
    private void Present(MediaTarget value,string? message=null)
    {
        displayed=value;
        var c=value.Controls;
        previous.Enabled=c.Previous&&!command;
        next.Enabled=c.Next&&!command;
        primary.Enabled=c.Primary!=MediaOperation.None&&!command;
        mute.Enabled=value.Muted.HasValue&&!command;
        primary.Text=primary.AccessibleName=c.Playing?"Pause":"Play";
        mute.Text=mute.AccessibleName=value.Muted==true?"Unmute":"Mute";
        status.Text=message??value.Caption??"Open a video or start a media app";
    }
    internal async void RefreshTarget()
    {
        if(IsDisposed || Disposing || movie==null || !Visible)return;
        var local=movie();
        if(local.Source!=null){revision++;Present(local);return;}
        if(command || polling)return;
        int ticket=++revision;
        polling=true;
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(4));
            var state=await windows.ReadAsync(timeout.Token).WaitAsync(timeout.Token);
            if(!IsDisposed && ticket==revision && movie().Source==null)Present(state);
        }catch(Exception){
            if(!IsDisposed && ticket==revision)Present(default,"Windows media controls unavailable");
        }finally{polling=false;}
    }
    private async Task Send(MediaOperation action,bool toggleMute=false)
    {
        if(command || movie==null || displayed.Source==null || !Visible)return;
        var local=movie();
        if(local.Source!=null){
            if(ReferenceEquals(local.Source,displayed.Source) &&
                (toggleMute?local.Muted.HasValue && local.Muted==displayed.Muted:
                    local.Controls.Allows(action,displayed.Controls)))
                movieCommand!(toggleMute);
            RefreshTarget();return;
        }
        var shown=displayed;
        int ticket=++revision;
        command=true;
        Present(shown);
        bool ok=false;
        try{
            using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(4));
            ok=await windows.SendAsync(shown,action,toggleMute,timeout.Token).WaitAsync(timeout.Token);
        }catch(Exception){ok=false;}
        finally{command=false;}
        if(IsDisposed || !Visible)return;
        if(ticket!=revision || ok){Present(default,"Updating playback…");RefreshTarget();}
        else Present(default,"Player changed or declined the command");
    }
    protected override void Dispose(bool disposing)
    {
        if(disposing){revision++;timer.Dispose();}
        base.Dispose(disposing);
    }
}
