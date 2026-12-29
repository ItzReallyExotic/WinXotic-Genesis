using System.Diagnostics;

namespace GHelper;

internal static class BackgroundActivity
{
    internal sealed class StreamSession(Process owner, bool playStation, Func<bool> alive,
        Func<bool> disconnect, Func<bool>? reconnect, string? client = null, string? profile = null)
    {
        private int pending;
        internal Process Owner => owner;
        internal bool IsPlayStation => playStation;
        internal bool Alive => TrySessionAction(alive);
        internal bool CanReconnect => playStation && reconnect != null && !Pending;
        internal bool Pending => Volatile.Read(ref pending) != 0;

        internal string? SettingsProfile(string selectedClient) =>
            playStation && !Pending && !string.IsNullOrWhiteSpace(client) &&
            string.Equals(client, selectedClient, StringComparison.OrdinalIgnoreCase) &&
            ReferenceEquals(Current, this) ? profile : null;

        internal bool Request(bool reconnecting)
        {
            if (reconnecting && !CanReconnect || Interlocked.CompareExchange(ref pending, 1, 0) != 0) return false;
            // Dispatch only to the child captured by this card. Never redirect to a replacement.
            if (ReferenceEquals(Current, this) && TrySessionAction(reconnecting ? reconnect! : disconnect)) return true;
            Volatile.Write(ref pending, 0);
            return false;
        }
    }
    private static StreamSession? activeStream;
    private static StreamSession? Current
    {
        get
        {
            var session = Volatile.Read(ref activeStream);
            return session is { Alive: true } ? session : null;
        }
    }

    internal static StreamSession? CaptureStream(bool playStation) =>
        Current is { } session && session.IsPlayStation == playStation ? session : null;
    internal static bool PlayStation => Current is { IsPlayStation: true };
    internal static bool Streaming => Current != null;
    internal static bool DetectedGame { get; set; }
    internal static bool Gameplay => DetectedGame || Library.MediaDependencies.Gameplay || Streaming;
    internal static bool DownloadsDeferred => AppConfig.Is("exotic_downloads_paused") ||
        (AppConfig.IsNotFalse("exotic_gaming_priority") && Gameplay);

    private static readonly object DownloadLock = new();
    private static int activeDownloads;
    private static TaskCompletionSource<bool>? downloadsFinished;
    private static bool downloadFailed;

    internal static Task<bool>? ActiveDownloadCompletion
    {
        get { lock (DownloadLock) return downloadsFinished?.Task; }
    }

    internal static DownloadScope TrackDownload()
    {
        lock (DownloadLock)
        {
            if (activeDownloads++ == 0)
            {
                downloadFailed = false;
                downloadsFinished = new(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
        return new DownloadScope();
    }

    internal sealed class DownloadScope : IDisposable
    {
        private bool released, completed;
        internal void Complete() => completed = true;
        public void Dispose()
        {
            lock (DownloadLock)
            {
                if (released) return;
                released = true;
                downloadFailed |= !completed;
                if (--activeDownloads != 0) return;
                downloadsFinished?.TrySetResult(!downloadFailed);
                downloadsFinished = null;
            }
        }
    }
    internal static void BeginStream(Process process, bool playStation = false, Func<bool>? onReconnect = null,
        string? profile = null) =>
        BeginStream(new StreamSession(process, playStation, () => !process.HasExited, process.CloseMainWindow, onReconnect,
            playStation ? process.StartInfo.FileName : null, profile));

    internal static void BeginStream(StreamSession session) => Volatile.Write(ref activeStream, session);

    internal static void EndStream(Process process)
    {
        var session = Volatile.Read(ref activeStream);
        if (ReferenceEquals(session?.Owner, process)) Interlocked.CompareExchange(ref activeStream, null, session);
    }

    private static bool TrySessionAction(Func<bool> action)
    {
        try { return action(); }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }
}
