using System.Runtime.InteropServices;

namespace GHelper.UI
{
    public class RForm : Form
    {
        internal static readonly Color[] CosmicAccents =
        [
            Color.FromArgb(15, 224, 217), Color.FromArgb(143, 145, 255), Color.FromArgb(192, 134, 255),
            Color.FromArgb(255, 125, 196), Color.FromArgb(124, 239, 165)
        ];
        internal static Color CosmicAccent => CosmicAccents[Math.Clamp(AppConfig.Get("cosmic_accent", 0), 0, CosmicAccents.Length - 1)];

        public static Color colorEco = Color.FromArgb(255, 6, 180, 138);
        public static Color colorStandard = Color.FromArgb(15, 224, 217);
        public static Color colorTurbo = Color.FromArgb(255, 125, 196);
        public static Color colorCustom = Color.FromArgb(192, 134, 255);
        public static Color colorGray = Color.FromArgb(255, 168, 168, 168);


        public static Color buttonMain;
        public static Color buttonSecond;

        public static Color formBack;
        public static Color foreMain;
        public static Color borderMain;
        public static Color borderSecond;
        public static Color chartMain;
        public static Color chartGrid;

        public static bool flatTheme = false;

        [DllImport("UXTheme.dll", SetLastError = true, EntryPoint = "#138")]
        public static extern bool CheckSystemDarkModeStatus();

        [DllImport("UXTheme.dll", SetLastError = true, EntryPoint = "#135")]
        private static extern int SetPreferredAppMode(int preferredAppMode);

        [DllImport("UXTheme.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(nint hWnd, string pszSubAppName, string? pszSubIdList);

        [DllImport("DwmApi")] //System.Runtime.InteropServices
        private static extern int DwmSetWindowAttribute(nint hwnd, int attr, int[] attrValue, int attrSize);

        internal static readonly Color FirstFrameColor = Color.FromArgb(3, 7, 19);

        public RForm()
        {
            BackColor = FirstFrameColor;
            ForeColor = Color.FromArgb(248, 251, 255);
            DoubleBuffered = true;
        }

        public bool darkTheme = false;
        private bool themeInitialized = false;
        protected override CreateParams CreateParams
        {
            get
            {
                var parms = base.CreateParams;
                parms.Style &= ~0x02000000;  // Turn off WS_CLIPCHILDREN
                parms.ClassStyle &= ~0x00020000;
                return parms;
            }
        }
        public static void InitColors(bool darkTheme)
        {
            flatTheme = AppConfig.GetString("theme")?.ToLower() == "flat";

            if (darkTheme)
            {
                buttonMain = Color.FromArgb(18, 35, 63);
                buttonSecond = Color.FromArgb(11, 23, 48);

                formBack = FirstFrameColor;
                foreMain = Color.FromArgb(248, 251, 255);
                borderMain = Color.FromArgb(62, 119, 168);
                borderSecond = Color.FromArgb(38, 83, 129);

                chartMain = buttonSecond;
                chartGrid = borderMain;
            }
            else
            {
                buttonMain = SystemColors.ControlLightLight;
                buttonSecond = SystemColors.ControlLight;

                formBack = SystemColors.Control;
                foreMain = SystemColors.ControlText;
                borderMain = Color.FromArgb(255, 220, 220, 220);
                borderSecond = Color.FromArgb(255, 215, 215, 215);

                chartMain = SystemColors.ControlLightLight;
                chartGrid = Color.LightGray;
            }
        }

        protected override void OnLoad(EventArgs e)
        {
            InitTheme();
            base.OnLoad(e);
        }

        internal bool LeaveScreen()
        {
            var closing = new FormClosingEventArgs(CloseReason.UserClosing, false);
            OnFormClosing(closing);
            if (closing.Cancel) return false;
            OnFormClosed(new FormClosedEventArgs(CloseReason.UserClosing));
            return true;
        }

        public bool InitTheme(bool setDPI = false)
        {
            const bool newDarkTheme = true;
            bool changed = darkTheme != newDarkTheme;
            bool firstInit = !themeInitialized;
            darkTheme = newDarkTheme;
            themeInitialized = true;

            InitColors(darkTheme);

            if (setDPI)
                ControlHelper.Resize(this);

            if (changed || firstInit)
            {
                DwmSetWindowAttribute(Handle, 20, new[] { darkTheme ? 1 : 0 }, 4);
                SetPreferredAppMode(darkTheme ? 1 : 0); 
                SetWindowTheme(Handle, darkTheme ? "DarkMode_Explorer" : "Explorer", null);
                ControlHelper.Adjust(this, changed);
                this.Invalidate();
            }


            return changed;

        }

    }
}
