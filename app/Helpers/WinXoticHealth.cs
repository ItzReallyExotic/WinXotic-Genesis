using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;

namespace GHelper;

internal static class WinXoticHealth
{
    private sealed record Observation(string State, string Detail, DateTimeOffset At);
    private static readonly ConcurrentDictionary<string, Observation> observations = new();

    internal static void Report(string subsystem, string state, string detail)
    {
        detail = Logger.Redact(detail);
        var next = new Observation(state, detail, DateTimeOffset.Now);
        if (observations.TryGetValue(subsystem, out var previous) && previous.State == state && previous.Detail == detail)
            return;
        observations[subsystem] = next;
        Logger.WriteLine("Health " + JsonSerializer.Serialize(new { subsystem, next.State, next.Detail, next.At, Version = WinXoticVersion.Display }));
    }

    internal static bool BoostResult(bool confirmed)
    {
        Report("CPU boost", confirmed ? "Healthy" : "Action required", confirmed
            ? "Active AC and battery values confirmed."
            : "Windows did not confirm the request. Check the active plan and both battery and AC values.");
        return confirmed;
    }

    internal static void Failure(string subsystem, Exception error)
    {
        string action = subsystem switch
        {
            "Save Sync" => "Keep both saves. Check the paired share and compare revisions before retrying.",
            "Streaming" or "Moonlight catalog" => "Check the client, private route and pairing before retrying.",
            "Trailer playback" => "Check the local file and decoder, then select a verified clip.",
            _ => "Check storage and permissions. Preserve the settings and backup before retrying."
        };
        Report(subsystem, "Action required", Cause(error) + ". " + action);
    }

    internal static string Cause(Exception error)
    {
        foreach (var exception in Walk(error))
        {
            if (exception is HttpRequestException http)
                return http.StatusCode switch
                {
                    HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "Authentication or access rejected",
                    HttpStatusCode.TooManyRequests => "Provider rate limit",
                    null => "Network request failed",
                    _ => $"HTTP {(int)http.StatusCode}"
                };
            if (exception is UnauthorizedAccessException) return "Access denied";
            if (exception is System.Net.Sockets.SocketException) return "Network connection failed";
            if (exception is InvalidDataException) return "Invalid data";
            if (exception is ObjectDisposedException) return "Disposed resource";
            if (exception is FileNotFoundException) return "Missing file or dependency";
            if (exception is IOException) return "File or device I/O failed";
            if (exception is JsonException) return "Invalid JSON data";
            if (exception is OperationCanceledException or TimeoutException) return "Operation timed out or was canceled";
        }
        return "Cause unconfirmed";
    }

    internal static bool IsTransient(Exception error) => Walk(error).Any(exception =>
        exception is TimeoutException or OperationCanceledException ||
        exception is HttpRequestException http && (http.StatusCode == null || (int)http.StatusCode >= 500));

    private static IEnumerable<Exception> Walk(Exception error)
    {
        for (Exception? current = error; current != null; current = current.InnerException) yield return current;
    }

    internal static string Summary() => string.Join(Environment.NewLine, observations.OrderBy(item => item.Key)
        .Select(item => $"{item.Key} · {item.Value.State} · {item.Value.Detail} ({item.Value.At:g})"));

    internal static void CheckLibrary()
    {
        Report("Library database", "Checking", "Reading game records and saved state");
        try
        {
            var library = new Library.GameLibrary();
            var games = library.Games();
            foreach (var game in games) library.Get(game.Path);
            Report("Library database", "Healthy", $"{games.Count} game records readable");
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            Report("Library database", "Action required", Cause(ex));
            Logger.Capture("Library database health check", ex);
        }
    }
}
