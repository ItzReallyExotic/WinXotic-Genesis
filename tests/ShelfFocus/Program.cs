global using System.IO;
using System.Diagnostics;
using System.Windows.Forms.Integration;
using System.Windows.Controls;
using GHelper.Library;
using Panel = System.Windows.Forms.Panel;
using Application = System.Windows.Forms.Application;

static class Logger { public static void WriteLine(string value) => Console.WriteLine(value); }
static class AppConfig
{
    internal static bool Muted;
    public static int Get(string key,int fallback) => 1;
    public static bool Is(string key) => Muted;
}

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        var clip = Path.GetFullPath(args.Single());
        using var form = new Form { ClientSize = new(480,320), StartPosition = FormStartPosition.Manual,
            Location = new(-15000,-15000), ShowInTaskbar = false };
        using var shelf = new RecentTrailerShelf(form, () => true);
        var covers = new List<PictureBox>();
        for (int i=0;i<9;i++)
        {
            var panel = new Panel { Bounds = new(i%3*160,i/3*100,150,90) };
            var cover = new PictureBox { Dock = DockStyle.Fill };
            panel.Controls.Add(cover);
            form.Controls.Add(panel);
            covers.Add(cover);
            shelf.Add(cover,clip,()=>throw new Exception("unexpected launch"),null,i%2==0?clip:null);
        }
        form.Show();
        form.Activate();
        shelf.Sync();
        MediaElement[] Players(PictureBox c) => c.Parent!.Controls.OfType<ElementHost>()
            .Select(h=>(Grid)h.Child).SelectMany(g=>g.Children.OfType<MediaElement>()).ToArray();
        void Check(int index)
        {
            var sw=Stopwatch.StartNew();
            while(sw.ElapsedMilliseconds<8000)
            {
                Application.DoEvents();
                var playing = covers.Select(Players).ToArray();
                var audible = playing.SelectMany((list,i)=>list.Where(p=>!p.IsMuted).Select(_=>i)).ToArray();
                if(audible.Length>1 || audible.Any(i=>i!=index)) throw new Exception("Audio overlap or stale focus");
                if(playing.All(list=>list.Any(p=>p.HasVideo && p.Position.TotalMilliseconds>50)) &&
                    audible.Length==(index<0?0:1))
                {
                    Console.WriteLine($"PASS nine playing, audible index {index}");
                    return;
                }
                Thread.Sleep(15);
            }
            throw new Exception($"Failed focus {index}, active={form.ContainsFocus}");
        }
        Check(-1);
        shelf.SelectForAudio(covers[0],"pointer"); Check(0);
        shelf.SelectForAudio(covers[1],"direction"); Check(1);
        for(int i=0;i<9;i++) shelf.SelectForAudio(covers[i],"direction");
        Check(8);
        shelf.ClearAudioFocus(); Check(-1);
        AppConfig.Muted=true;
        shelf.SelectForAudio(covers[3],"pointer"); Check(-1);
        shelf.Stop();
        if(covers.Any(c=>Players(c).Length!=0))throw new Exception("Players survived hide");
    }
}
