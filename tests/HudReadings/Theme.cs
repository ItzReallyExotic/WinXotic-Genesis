// Fixed theme adapters for a reproducible control benchmark without user settings.
namespace GHelper.UI
{
    static class RForm { public static Color CosmicAccent => Color.Cyan; }
    static class RButton
    {
        public static Color Shift(Color a, Color b, float amount) => Color.FromArgb(
            (int)(a.R+(b.R-a.R)*amount), (int)(a.G+(b.G-a.G)*amount), (int)(a.B+(b.B-a.B)*amount));
    }
}
namespace GHelper.Library { static class CosmicAppearance { public static int Value(string key) => 30; } }
