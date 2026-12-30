using System.Diagnostics;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace GHelper.Ally;

internal static class PulseMemory
{
    internal static string? Identify(int pid)
    {
        try
        {
            using var app = Process.GetProcessById(pid);
            return app.MainModule?.FileName;
        }
        catch (Exception) { return null; }
    }

    // Keep install paths local and distinguish identical filenames in different games.
    // Versioned launchers may rotate an opaque build directory on every update.
    internal static string Key(string path, bool ac, int goal, int refresh)
    {
        string game = Regex.Replace(path.ToUpperInvariant(), @"(\\VERSIONS\\)[0-9A-F]{12,64}\\", "$1");
        int target = goal is >= 30 and <= 120 ? goal : 0;
        string id = $"{game}|{(ac ? 1 : 0)}|{target}|{refresh}";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(id)));
    }

    internal static string Folder => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "WinXotic", "Pulse");
    internal static string ContextKey(string key, int width, int height) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{key}|{width}x{height}")));

    internal static int Read(string folder, string key, int ceiling)
    {
        try
        {
            string file = Path.Combine(folder, key + ".watts");
            if (File.Exists(file) && int.TryParse(File.ReadAllText(file), out int watts)
                && watts >= 8 && watts <= ceiling) return watts;
        }
        catch (Exception) { }
        return 0;
    }

    internal static bool Save(string folder, string key, int watts)
    {
        try
        {
            string file = Path.Combine(folder, key + ".watts");
            if (watts == 0) { if (File.Exists(file)) File.Delete(file); return true; }
            if (watts is < 8 or > 30) return false;
            Directory.CreateDirectory(folder);
            File.WriteAllText(file + ".tmp", watts.ToString());
            File.Move(file + ".tmp", file, true);
            return true;
        }
        catch (Exception) { return false; }
    }
}