namespace GHelper.UI
{
    class CosmicLabel : Label { }
}

namespace GHelper.Library
{
    static class WinXoticBrand { public static Icon AppIcon => SystemIcons.Application; }
    class SaveSyncPage : Form
    {
        public SaveSyncPage(string path, string name) => throw new NotSupportedException();
    }

    internal sealed partial class CosmicLibraryForm
    {
        internal static bool ReduceMotion => true;
        internal void SetRouteActive(bool value) { if (!value) trailer.Stop(); }
        private static int LibraryPixels(int value) => value;
        private static Color CosmicAccent => Color.Cyan;
        private readonly Button play=new();
        private readonly Button gameHub=new();
        private const int selected=0;
        private void Select(int index, bool focus) => trailerAction.Focus();
        private void RestoreBrowsing(bool value) { }
        private static string DescribeGame(LibraryGame game, LibraryGameState state) => game.Name;
        private static Button Button(string label, Action action, int color, bool primary=false)
        {
            var control = new Button { Text=label, AutoSize=true };
            control.Click += (_,_) => action();
            return control;
        }
        private Task LaunchSelectedAsync() => throw new NotSupportedException();
        private void ShowGameMenu(LibraryGame game, Button source, Point point) => throw new NotSupportedException();
        private void ToggleFavorite() => throw new NotSupportedException();

        internal bool Shoulders(ushort input, int pressed) => HandleConsoleShoulders(input,pressed);
        internal bool PanelKey(Keys keys) => HandleConsoleKey(keys);
        internal void Grid()
        {
            var buttons=Enumerable.Range(0,36).Select(index =>
            {
                var item=Button("Item "+index,()=>throw new NotSupportedException(),0);
                item.AutoSize=false;
                item.Size=new Size(185,48);
                item.Enabled=index!=1;
                return item;
            }).ToArray();
            ShowConsolePanel("Synthetic actions","Command grid",buttons);
        }
        internal void ShowReading(string message) => ShowConsolePanel("Synthetic paging",message,
            Button("First",()=>throw new NotSupportedException(),0), Button("Back",CloseConsolePanel,0));
        internal void ChangeSelection(LibraryGame game) { Current=game; UpdateTrailerAction(); }
        internal bool Details(bool matched) => ShowRequestedDetails(matched);
        internal int ActivationChanges;
        internal void Prepare()
        {
            TrackPlaybackWindow(_=>ActivationChanges++);
            consolePrompt.Dock=DockStyle.Fill;
            Controls.Add(consolePrompt);
            Controls.Add(play);
            Controls.Add(gameHub);
            Shown += (_,_) => ShowRequestedDetails(true);
        }
    }
}
