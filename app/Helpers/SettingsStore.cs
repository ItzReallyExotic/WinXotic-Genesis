using System.Text.Json;

namespace GHelper.Helpers;

internal sealed class SettingsStore
{
    private int failures;
    internal void Reset() => failures = 0;
    internal int RetryDelay(Exception error) => error is IOException ? ++failures switch
    {
        1 => 2000,
        2 => 8000,
        _ => 0
    } : 0;

    private static bool Valid(string path, JsonSerializerOptions options)
    {
        try
        {
            return JsonSerializer.Deserialize<Dictionary<string, object>>(File.ReadAllText(path), options) != null;
        }
        catch (JsonException) { return false; }
    }

    internal static void Commit(string path, Action<FileStream> write, JsonSerializerOptions options)
    {
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                write(stream);
                stream.Flush(flushToDisk: true);
            }
            if (!Valid(temporary, options)) throw new InvalidDataException("The new settings are unreadable.");
            if (!File.Exists(path)) File.Move(temporary, path);
            else
            {
                // A recovered profile must never rotate its corrupt primary over the usable backup.
                string backup = Valid(path, options) ? path + ".bak" :
                    path + ".damaged-" + Guid.NewGuid().ToString("N");
                File.Replace(temporary, path, backup);
            }
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
