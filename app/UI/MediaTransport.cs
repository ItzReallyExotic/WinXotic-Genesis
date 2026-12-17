namespace GHelper.UI;

internal enum MediaOperation { None, Play, Pause, Toggle, Previous, Next }

internal readonly record struct MediaControls(bool Playing, bool Play, bool Pause, bool Toggle, bool Previous, bool Next)
{
    internal MediaOperation Primary => Playing && Pause ? MediaOperation.Pause :
        !Playing && Play ? MediaOperation.Play : Toggle ? MediaOperation.Toggle : MediaOperation.None;

    internal bool Allows(MediaOperation action, MediaControls displayed) => action switch
    {
        MediaOperation.Next => Next && displayed.Next,
        MediaOperation.Previous => Previous && displayed.Previous,
        MediaOperation.None => false,
        _ => action == Primary && action == displayed.Primary && Playing == displayed.Playing
    };
}

// HUD operations are serialized on the UI thread. A hide invalidates pending results.
internal sealed class MediaTransport
{
    private int generation;
    private bool busy;
    internal int? Begin()
    {
        if (busy) return null;
        busy = true;
        return generation;
    }
    internal void End() => busy = false;
    internal void Hide() => generation++;
    internal bool Current(int ticket) => generation == ticket;

    internal static bool Matches(string? id, string app)
    {
        if (string.IsNullOrWhiteSpace(id)) return false;
        if (id.Equals(app, StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(id).Equals(app + ".exe", StringComparison.OrdinalIgnoreCase)) return true;
        return app.Equals("Spotify", StringComparison.OrdinalIgnoreCase) &&
            id.StartsWith("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!", StringComparison.OrdinalIgnoreCase)
            && id.Last() != '!';
    }

    internal static T? Unique<T>(IEnumerable<T> sessions, Func<T, string?> identity, string app) where T : class
    {
        T? selected = null;
        foreach (var item in sessions)
        {
            if (!Matches(identity(item), app)) continue;
            if (selected != null) return null;
            selected = item;
        }
        return selected;
    }
}
