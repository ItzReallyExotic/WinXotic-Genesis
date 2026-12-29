// Isolate the real media pipeline from user config, hardware, external lookup and all downloads.
namespace GHelper.UI
{
#if !TRAILER_ROUTE
    class RButton : Button {}
    class CosmicLabel : Label {}
    static class ScreenNavigation
    {
        public static void SetSurfaceOpacity(Control control, byte opacity) {}
        public static void Message(Form owner, string text, string caption) => throw new NotSupportedException();
        public static Action<Form>? InspectDialog;
        public static DialogResult Show(Form owner, Form form)
        {
            if (InspectDialog == null) throw new NotSupportedException();
            form.ShowInTaskbar=false;
            form.StartPosition=FormStartPosition.Manual;
            form.Bounds=new Rectangle(-20000,-20000,720,420);
            form.Show(owner);
            InspectDialog(form);
            return form.DialogResult;
        }
    }
#endif
}
namespace GHelper.Library
{
    class LibraryDialog : Form
    {
        public void ApplyTrailerChrome() {}
        public static void ShowMessage(Form owner,string body,string title)=>throw new NotSupportedException();
        public static DialogResult ShowPicker(Form owner, FileDialog picker) => throw new NotSupportedException();
    }
    static class AppConfig
    {
        public static readonly DirectoryInfo Root = Directory.CreateTempSubdirectory("offline-trailer-tests-");
        public static bool Fail = default;
        public static string? Storage = default;
        public static int QueueCommits;
        public static bool RejectCompletion = default;
        public static string? Mirror = default;
        public static bool SawLock;
        public static IReadOnlyDictionary<string,string>? Completion;
        public static void StageStrings(IReadOnlyDictionary<string,string> changes)
        {
            foreach(var kv in changes) Set(kv.Key,kv.Value);
        }
        public static string GetString(string key, string fallback = "") =>
            key == "cosmic_trailer_storage" ? Storage ?? Root.FullName :
            File.Exists(Path.Combine(Root.FullName,key)) ? File.ReadAllText(Path.Combine(Root.FullName,key)) : fallback;
        public static int Get(string key,int value) => key=="cosmic_trailer_enabled" ? (Is(key) ? 1 : 0) : value;
        public static bool Is(string key) => GetString(key)=="1" || key is "cosmic_trailer_mute" or "cosmic_console_reduce_motion";
        public static bool IsNotFalse(string key) => GetString(key) != "0";
        public static void Set(string key, object value) => File.WriteAllText(Path.Combine(Root.FullName,key),value.ToString());
        public static void CommitStrings(IReadOnlyDictionary<string,string> changes)
        {
            if (Fail) throw new IOException("fixture write failure");
            bool combined=changes.ContainsKey("cosmic_media_queue") && changes.ContainsKey("phase4_library_state");
            if(Mirror!=null)
            {
                var current=File.Exists(Mirror)
                    ? System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Mirror))!
                    : new Dictionary<string,string>();
                foreach(var change in changes) current[change.Key]=change.Value;
                using var hold=combined && RejectCompletion ? File.Open(Mirror,FileMode.Open,FileAccess.Read,FileShare.None) : null;
                try
                {
                    GHelper.Helpers.SettingsStore.Commit(Mirror,stream=>System.Text.Json.JsonSerializer.Serialize(stream,current),new());
                }
                catch(IOException) when(hold!=null) { SawLock=true; throw; }
                if(combined)
                    Completion=System.Text.Json.JsonSerializer.Deserialize<Dictionary<string,string>>(File.ReadAllText(Mirror))!;
            }
            if (changes.ContainsKey("cosmic_media_queue"))
            {
                if (!changes.ContainsKey("cosmic_media_failures") || !changes.ContainsKey("cosmic_media_queue_paused"))
                    throw new Exception("Incomplete queue commit");
                QueueCommits++;
            }
            foreach(var kv in changes) Set(kv.Key,kv.Value);
        }
        public static void Flush() {}
    }
    static class MediaDependencies
    {
        public static int Generation => 0;
        public sealed class ProvisioningException(string message) : IOException(message);
        public static string Status() => "test";
        public static string? Find(string executable)=> null;
        public static Task<string[]> RequireAsync(string tool,CancellationToken token) =>
            tool=="FFmpeg" ? Task.FromResult(new[]{"ffmpeg.exe","ffprobe.exe"}) : throw new NotSupportedException(tool);
        public static Task RunMediaAsync(Func<Task> run, CancellationToken token) => run();
    }
    static class Logger
    {
        public static void Capture(string name,Exception ex) => Console.WriteLine(name+" "+ex.GetType().Name);
        public static void WriteLine(string text) => Console.WriteLine(text);
    }
    static class WinXoticHealth
    {
        public static int Playing;
        public static void Report(string name,string state,string reason)
        {
            if (name=="Trailer playback" && state=="Healthy") Playing++;
            if (state=="Degraded") Console.WriteLine(reason);
        }
        public static string Cause(Exception e)=>e.Message;
        public static bool IsTransient(Exception ex)=>false;
    }
    static class CosmicAppearance { public static byte Alpha(string key)=>255; public static int Value(string key)=>0; }
    static class BackgroundActivity
    {
        public static bool DownloadsDeferred => false;
        public static Activity TrackDownload()=>new();
        public class Activity:IDisposable {public void Complete() {} public void Dispose() {}}
    }
    enum LibraryActionKind { Emulator }
    record LibraryAction(LibraryActionKind Kind);
    record ImportedGame(LibraryGame Game,string Platform,LibraryMetadata Metadata);
    record EmulatorScan();
    static class LibraryImport
    {
        public const string ScanKey="scan";
        public static string MergeScan(EmulatorScan scan)=>throw new NotSupportedException();
    }
    static class LibraryLauncher {public static LibraryAction[] Actions(LibraryGame game)=>[];}
    static class RecompiledGameDiscovery
    {
        internal record Project(string Title, string Cover);
        public static Project? Lookup(string path) => null;
    }
    static class TrailerImporter
    {
        public static Task<(bool Success,string Message)> ImportLocalAsync(GameLibrary library,LibraryGame game,string source,bool replace,object progress,CancellationToken token) => throw new NotSupportedException();
        public static Task<(bool Success,string Message)> ImportAutoAsync(GameLibrary library,LibraryGame game,Func<string,Task<bool>> confirm,bool replace,object progress,CancellationToken token) => throw new NotSupportedException();
    }
    static class CosmicArtwork
    {
        public static Task SaveAsync(string path,Kind kind,string url,CancellationToken token,bool replace) => throw new NotSupportedException();
        public enum Kind { Cover }
        public static string Slots(string game,Kind kind)=>"";
    }
    internal sealed partial class CosmicLibraryForm : Form
    {
        private readonly GameLibrary library;
        private readonly LibraryTrailer trailer;
        private readonly Button trailerAction = new() {Dock=DockStyle.Bottom};
        private readonly Panel consolePrompt = new() {Visible=false};
        private readonly Backdrop heroArt=new() {Dock=DockStyle.Fill};
        private sealed class Backdrop : PictureBox { internal bool ShowAmbientOnly => false; }
        private bool closing => false;
        private bool launching => false;
        private bool fullscreenBrowsing => true;
        private bool editingTrailerSettings => false;
        private bool presentationReady => true;
        private LibraryGame Current { get; set; }
        internal void RefreshPlayback() => RefreshSelectedTrailer();
        internal Button ActionButton => trailerAction;
        internal OfflineTrailer Selection => TrailerFor(Current);
        public static Task FillArtworkAsync(LibraryGame game,CancellationToken token)=>throw new NotSupportedException();

        internal CosmicLibraryForm(GameLibrary data, LibraryGame game)
        {
            library=data;
            Current=game;
            var surface=new Panel {Dock=DockStyle.Fill};
            surface.Controls.Add(heroArt);
            Controls.Add(surface);
            Controls.Add(trailerAction);
            trailer=new LibraryTrailer(surface,heroArt);
            trailer.StateChanged+=UpdateTrailerAction;
            trailerAction.Click+=(_,_)=>ToggleTrailerPlayback();
            UpdateTrailerAction();
            Disposed+=(_,_)=>trailer.Dispose();
        }
    }
    static class LibraryMetadataProviders
    {
        public static bool IgdbAvailable=>false;
        public static string? Steam = default;
        public static Exception? SteamFailure = default;
        public static Task<LibraryMetadata?> ReadSteamAsync(LibraryGame game,string name,CancellationToken token)=>SteamFailure!=null
            ? Task.FromException<LibraryMetadata?>(SteamFailure) : Steam==null
            ? throw new NotSupportedException() : Task.FromResult<LibraryMetadata?>(new(Trailer:Steam));
        public static Task<LibraryMetadata?> FindAsync(LibraryGame game,string name,bool first,CancellationToken token,bool reportNetworkFailure)=>throw new NotSupportedException();
        public static Task<LibraryMetadata?> ReadIgdbAsync(string title,string platform,CancellationToken token)=>throw new NotSupportedException();
    }
    static class YouTubeTrailerSearch
    {
        public class SearchDeferredException:Exception {public bool Attempted=>false;public DateTimeOffset RetryAt=>DateTimeOffset.MaxValue;}
        public record Candidate(Uri WatchUri);
        public static Uri? WatchUri(string url)=>url.StartsWith("https://www.youtube.com/watch?v=fixture") ? new Uri(url) : throw new NotSupportedException("No network during offline verification");
        public static Task<bool> IsPublicVideoAsync(Uri uri,CancellationToken token)=>throw new NotSupportedException();
        public static Task<Candidate[]> FindAsync(string query,CancellationToken token)=>throw new NotSupportedException();
        public static string GameTitle(LibraryGame game)=>game.Name;
        public static string Query(LibraryGame game,LibraryGameState state,string extra="")=>throw new NotSupportedException();
        public static Candidate? Choose(LibraryGame game,LibraryGameState state,Candidate[] candidates,bool preview)=>throw new NotSupportedException();
    }
}
