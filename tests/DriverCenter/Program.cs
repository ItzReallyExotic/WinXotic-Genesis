using GHelper.AutoUpdate;
using static GHelper.UpdatesController;

namespace GHelper.Helpers
{
    internal static class Logger { public static void WriteLine(string message) => Console.WriteLine(message); }
}
namespace GHelper.UI
{
    public class RForm : Form
    {
        public static Color foreMain = Color.White, buttonMain = Color.Black;
        public void InitTheme(bool dpi) { }
    }
    public class RButton : Button { internal bool Activated; }
}
namespace GHelper
{
    internal class AppConfig
    {
        public static (string,string) GetBiosAndModel() => ("313", "RC72LA");
        public static bool ContainsModel(string model) => false;
        public static string GetModelShort() => "RC72LA";
        public static bool IsROG() => true;
        public static string GetString(string key, string fallback) => fallback;
        public static void Set(string key, string value) => throw new InvalidOperationException();
    }

    public partial class Updates
    {
        [STAThread]
        static void Main()
        {
            int passed = 0;
            void Check(bool ok)
            {
                if (!ok) throw new InvalidOperationException($"Check {passed + 1} failed");
                passed++;
            }
            Check(Compare("313", "313", true) == STATUS_UPTODATE);
            Check(Compare("317", "V317", true) == STATUS_UPTODATE);
            Check(Compare("316", "317", true) == STATUS_NEW);
            Check(Compare("3.2", "3.2.0.0", false) == STATUS_UPTODATE);
            Check(Compare("1.0.3.2", "2.0.3.8", false) == STATUS_NOT_FOUND);
            Check(Compare("3.5.2.1383", "3.4.2.1304", false) == STATUS_UPTODATE);
            Check(Compare("1.2.3.4", "1.2.3.5", false) == STATUS_NEW);
            Check(Compare(null, "1.2", false) == STATUS_NOT_FOUND);
            Check(Compare("bad", "1.2", false) == STATUS_NOT_FOUND);
            Check(CurrentMcu("RC72LA", "FGA80100.RC72LA.317", "317") == "317");
            Check(CurrentMcu("RC72LA", "FGA80100.RC72LA.317", "316") == null);
            Check(CurrentMcu("RC72LA", "FGA80100.RC71L.317", "317") == null);
            Check(CurrentMcu("RC72LA", null, null) == null);
            var item = new DriverUpdate { title = "Sample", installed = "1.1", version = "1.2", status = STATUS_NEW,
                sha256 = new string('A', 64), downloadUrl = "https://dlcdnets.asus.com/pub/ASUS/test.exe" };
            Check(AsusPackage.Supported(item));
            Check(!AsusPackage.Supported(item with { downloadUrl = "https://dlcdnets.asus.com.example.org/pub/ASUS/test.exe" }));
            Check(!AsusPackage.Supported(item with { sha256 = "" }));
            Check(!AsusPackage.Supported(item with { downloadUrl = "http://dlcdnets.asus.com/pub/ASUS/test.exe" }));
            using var center = new Updates();
            center.entries.Add(item);
            center.entries.Add(item with { status = STATUS_UPTODATE, firmware = true });
            center.entries.Add(item with { status = STATUS_NOT_FOUND });
            center.Render();
            Check(center.counts[0].ForeColor == Green && center.counts[0].Text.EndsWith("1"));
            Check(center.counts[2].ForeColor == Red && center.counts[2].Text.EndsWith("1"));
            Check(center.counts[3].ForeColor == Neutral && center.counts[3].Text.EndsWith("1"));
            running.Add(item.sha256);
            center.Render();
            Check(center.counts[1].ForeColor == Blue && center.counts[1].Text.EndsWith("1"));
            Check(center.counts[2].Text.EndsWith("0"));
            center.category = 2;
            center.Render();
            Check(center.counts[0].Text.EndsWith("1") && center.counts[1].Text.EndsWith("0"));
            Console.WriteLine($"{passed} catalog, version, source and status checks passed");
        }
    }
}