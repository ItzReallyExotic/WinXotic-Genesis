// Route hosts are real WinForms controls. Exclude hardware input, production settings and artwork.
namespace GHelper.UI
{
    class Fans : Form { internal int SliderHeight => Height; }
    class Handheld : Form { }
    class Matrix : Form { }
    class Slash : Form { }
    class Extra : Form { }
    class AsusHeadsetSettings : Form { }
    class AsusKeyboardSettings : Form { }
    class AsusMouseSettings : Form { }
    class SettingsForm : Form
    {
        public bool PassiveOverlay => false;
        protected override bool ShowWithoutActivation => true;
        public void RefreshHudTopMost() { }
        public void ShowAll() { }
    }
    class RForm : Form
    {
#if STREAM_ROUTE
        internal static readonly Color borderMain=Color.Gray, buttonMain=Color.White, buttonSecond=Color.Silver;
        internal static bool flatTheme=>true;
#endif
        internal static readonly Color chartGrid = Color.Gray, FirstFrameColor = Color.Black, CosmicAccent = Color.Blue, foreMain = Color.White;
        internal static readonly Color[] CosmicAccents = [Color.Blue, Color.Blue, Color.Blue, Color.Blue];
        public void InitTheme() { }
        public bool LeaveScreen() => true;
    }
    class RButton : Button { public bool Activated=false; }
    class CosmicHeading : Label { }
    static class CosmicTypography { public static Font Command=>Control.DefaultFont; public static Font Heading(int size)=>new(Control.DefaultFont.FontFamily,size); public static Font Description=>Control.DefaultFont; public static Font Primary => Control.DefaultFont; }
    static class Logger
    {
        public static void WriteLine(string value) { }
        public static void Navigation(string value) { }
    }
    class BrowsePathField : TextBox { public void Browse() { } }
}
namespace GHelper.Library
{
#if !TRAILER_ROUTE
    class CosmicLibraryForm : Form { public static bool ReduceMotion {get;set;} = true; public void SetRouteActive(bool value) { } }
    class LibraryDialog : Form { }
    static class CosmicAppearance { public static byte Alpha(string key) => 255; }
#endif
    class CosmicAppearancePage : Form { }
    static class LibraryGamepad
    {
        public const ushort Back = 1;
        public static ushort Read() => 0;
        public static bool TryBack(ushort input) => false;
    }
}
#if !STREAM_ROUTE
namespace GHelper.Streaming { class ExoticPlayStationPage : Form { } }
#endif
