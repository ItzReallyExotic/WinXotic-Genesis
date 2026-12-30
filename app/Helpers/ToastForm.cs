using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace GHelper.Helpers
{

    static class Drawing
    {

        public static GraphicsPath RoundedRect(Rectangle bounds, int radius)
        {
            int diameter = radius * 2;
            Size size = new Size(diameter, diameter);
            Rectangle arc = new Rectangle(bounds.Location, size);
            GraphicsPath path = new GraphicsPath();

            if (radius == 0)
            {
                path.AddRectangle(bounds);
                return path;
            }

            path.AddArc(arc, 180, 90);
            arc.X = bounds.Right - diameter;
            path.AddArc(arc, 270, 90);
            arc.Y = bounds.Bottom - diameter;
            path.AddArc(arc, 0, 90);
            arc.X = bounds.Left;
            path.AddArc(arc, 90, 90);
            path.CloseFigure();
            return path;
        }

        public static void FillRoundedRectangle(this Graphics graphics, Brush brush, Rectangle bounds, int cornerRadius)
        {
            using (GraphicsPath path = RoundedRect(bounds, cornerRadius))
            {
                graphics.FillPath(brush, path);
            }
        }
    }

    public enum ToastIcon
    {
        BrightnessUp,
        BrightnessDown,
        BacklightUp,
        BacklightDown,
        Touchpad,
        Microphone,
        MicrophoneMute,
        FnLock,
        Battery,
        Charger,
        Controller
    }

    public sealed class ToastForm
    {
        private readonly System.Windows.Forms.Timer timer = new() { Interval = 2000 };
        private Label? label;
        private ModePopup? popup;

        private sealed class ModePopup : Form
        {
            protected override bool ShowWithoutActivation => true;
            protected override CreateParams CreateParams
            {
                get
                {
                    var p = base.CreateParams;
                    p.ExStyle |= 0x08000000 | 0x80 | 0x20 | 0x80000;
                    return p;
                }
            }
            internal ModePopup()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                TopMost = true;
                StartPosition = FormStartPosition.Manual;
                DoubleBuffered = true;
                BackColor = TransparencyKey = Color.Magenta;
                AutoScaleMode = AutoScaleMode.None;
            }
            internal void Display(string mode)
            {
                var area = Screen.FromHandle(Foreground()).Bounds;
                var scale = Math.Clamp(area.Height / 900f, .9f, 1.8f);
                var size = new Size((int)(245*scale),(int)(65*scale));
                Text = "WinXotic · " + mode;
                AccessibleName = mode;
                Bounds = new Rectangle(area.Left+(area.Width-size.Width)/2,area.Top+(area.Height-size.Height)/2,size.Width,size.Height);
                if (!Visible) Show();
                Invalidate();
            }
            [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="GetForegroundWindow")]
            private static extern IntPtr Foreground();
            protected override void OnPaint(PaintEventArgs e)
            {
                var rect=Rectangle.Inflate(ClientRectangle,-2,-2);
                UI.HudDrawing.Surface(e.Graphics,rect,14,Color.FromArgb(9,21,42),Color.Cyan,true);
                UI.HudDrawing.Icon(e.Graphics,UI.HudGlyph.Controller,new Point(Width/6,Height/2),Height/2,Color.Cyan);
                using var font = new Font("Segoe UI Semibold",Height*.36f,FontStyle.Regular,GraphicsUnit.Pixel);
                TextRenderer.DrawText(e.Graphics,AccessibleName,font,new Rectangle(Width/4,0,Width*7/10,Height),
                    Color.White,TextFormatFlags.HorizontalCenter|TextFormatFlags.VerticalCenter|TextFormatFlags.SingleLine);
            }
        }

        public ToastForm()
        {
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                label?.Hide();
                popup?.Hide();
                if (Program.trayIcon is { } tray) tray.Text = "WinXotic Genesis";
            };
        }

        public void RunToast(string text, ToastIcon? icon = null)
        {
            if (AppConfig.Is("disable_osd") || Program.settingsForm is not { IsDisposed: false } settings) return;
            if (settings.InvokeRequired) { settings.BeginInvoke(() => RunToast(text, icon)); return; }
            timer.Stop();
            if (icon == ToastIcon.Controller)
            {
                label?.Hide();
                popup ??= new ModePopup();
                popup.Display(text);
                timer.Interval = 1350;
                timer.Start();
                return;
            }
            popup?.Hide();
            timer.Interval = 2000;
            if (settings.Visible)
            {
                if (label == null)
                {
                    label = new UI.CosmicHeading { Font = UI.CosmicTypography.Command, Dock = DockStyle.Bottom, Height = 31, AutoEllipsis = true,
                        TextAlign = ContentAlignment.MiddleCenter, BackColor = Color.FromArgb(30, 33, 49),
                        ForeColor = UI.RForm.CosmicAccent, AccessibleName = "WinXotic Genesis status" };
                    settings.Controls.Add(label);
                }
                label.Text = text;
                label.Show();
                label.BringToFront();
            }
            else if (Program.trayIcon is { } tray)
            {
                string title = "WinXotic Genesis · " + text;
                tray.Text = title[..Math.Min(title.Length, 63)];
            }
            timer.Start();
            settings.AccessibilityObject.RaiseAutomationNotification(
                System.Windows.Forms.Automation.AutomationNotificationKind.ActionCompleted,
                System.Windows.Forms.Automation.AutomationNotificationProcessing.MostRecent, text);
        }
    }
}
