namespace GHelper.UI;
static class RForm
{
    internal static Color borderMain=>Color.White;
    internal static bool flatTheme=>true;
    internal static Color buttonSecond=>Color.Gray;
    internal static Color buttonMain=>Color.Black;
    internal static Color foreMain=>Color.White;
}
static class ControlHelper
{
    internal static void DrawGradientBorder(Graphics g,Rectangle r,Color c,float radius) => throw new NotSupportedException();
}
class BrowsePathField : TextBox { public void Browse()=>throw new NotSupportedException(); }
class Slider : Control { public void Nudge(int delta)=>throw new NotSupportedException(); }
class HudSidebarButton : Button {}
