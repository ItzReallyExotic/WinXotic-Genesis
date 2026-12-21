using GHelper.UI;
using System.Text.Json;

namespace GHelper.Library;

internal sealed class LibraryMediaQueue : IDisposable
{
    private const string QueueKey = "cosmic_media_queue";
    private const string FailureKey = "cosmic_media_failures";
    private sealed record Job(string Path, bool Metadata, bool Trailer, bool Replace, string? Url,
        bool Micro = false, bool Verify = false, string? OriginalSlot = null, TrailerPermission? Permission = null);
    private sealed record Failure(Job Job, int Attempts, DateTimeOffset RetryAt, string Error, bool MissingTool = false);
    // These are UI-thread-owned. Home and fullscreen share the same persisted work list.
    private static readonly Lazy<List<Job>> Pending = new(ReadJobs);
    private static List<Job> jobs => Pending.Value;
    private static LibraryMediaQueue? worker;
    private static long lastCheckpoint;
    private static bool pendingFlush;
    private const string StorageError = "Media paused. Queue changes are in memory only. Check storage and resume before closing.";
    private static bool paused = AppConfig.Is("cosmic_media_queue_paused");
    private static readonly Dictionary<string, List<JsonElement>> unreadable = new();
    private static readonly Dictionary<Job, Failure> failed = LoadFailures();

    // Preserve malformed entries across changes to readable jobs. Never dispatch them.
    private static List<T> ReadRows<T>(string key, string raw, Func<T, bool> valid)
    {
        var rows = new List<T>();
        var skipped = new List<JsonElement>();
        raw ??= "null";
        try
        {
            using var document = JsonDocument.Parse(raw);
            if (document.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException();
            foreach (var item in document.RootElement.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Null) continue;
                try
                {
                    var row = item.Deserialize<T>();
                    if (row != null && valid(row)) { rows.Add(row); continue; }
                }
                catch (JsonException) { }
                skipped.Add(item.Clone());
            }
        }
        catch (JsonException) { skipped.Add(JsonSerializer.SerializeToElement(raw)); }
        if (skipped.Count > 0)
        {
            unreadable[key] = skipped;
            paused = true;
            WinXoticHealth.Report("Media queue recovery", "Action required",
                "Unreadable queue records retained. Review valid jobs before resuming. Recover damaged records from settings backup.");
        }
        return rows;
    }

    private static string WriteRows<T>(string key, IEnumerable<T> rows) =>
        unreadable.TryGetValue(key, out var extra)
            ? JsonSerializer.Serialize(rows.Select(row => JsonSerializer.SerializeToElement(row)).Concat(extra))
            : JsonSerializer.Serialize(rows);

    private static Dictionary<Job, Failure> LoadFailures() =>
        ReadRows<Failure>(FailureKey, AppConfig.GetString(FailureKey, "[]"), item => item.Job != null &&
            !string.IsNullOrWhiteSpace(item.Job.Path) && item.Attempts >= 0)
        .GroupBy(item => item.Job).ToDictionary(group => group.Key,
            group => group.OrderByDescending(item => item.Attempts).ThenByDescending(item => item.RetryAt).First());

    private static bool Approved(Job job) => job.Url == null ||
        job.Trailer != job.Micro && !job.Verify && Uri.TryCreate(job.Url, UriKind.Absolute, out var uri)
        && TrailerPermission.Allows(job.Permission, uri, job.Micro);
    private bool CanRun(Job job) => Approved(job) && (!failed.TryGetValue(job, out var previous) ||
        previous.Attempts < 3 && previous.RetryAt <= DateTimeOffset.UtcNow);
    private readonly GameLibrary library;
    private readonly Func<string, Uri, CancellationToken, IProgress<int>?, Task<string>>? cache;
    private readonly Action<string> status;
    private readonly Action<string> refreshed;
    private readonly System.Windows.Forms.Timer retry = new() { Interval = 30_000 };
    private CancellationTokenSource? active;
    private Job? current;
    private int? transferPercent;
    private int dependencyGeneration = MediaDependencies.Generation;
    private bool suspended, disposed;

    internal LibraryMediaQueue(GameLibrary library, Action<string> status, Action<string> refreshed,
        Func<string, Uri, CancellationToken, IProgress<int>?, Task<string>>? cache = null)
    {
        this.library = library;
        this.cache = cache;
        this.status = status;
        this.refreshed = refreshed;
        retry.Tick += (_, _) =>
        {
            int updated = MediaDependencies.Generation;
            if (dependencyGeneration != updated)
            {
                dependencyGeneration = updated;
                // Never reset unrelated or exhausted budgets when a tool is installed.
                foreach (var entry in failed.Values.Where(f => f.MissingTool && f.Attempts < 3).ToArray())
                    failed[entry.Job] = entry with { RetryAt = DateTimeOffset.UtcNow };
            }
            ResumeWork();
        };
        retry.Start();
    }

    internal bool Busy => worker?.active != null;

    private static List<Job> ReadJobs() =>
        ReadRows<Job>(QueueKey, AppConfig.GetString(QueueKey, "[]"), job => !string.IsNullOrWhiteSpace(job.Path) &&
            (job.Metadata || job.Trailer || job.Micro || job.Verify)).Distinct().ToList();

    internal static void EnqueueHudGame(string path) => EnqueueHudGames([path]);

    internal static void EnqueueHudGames(IEnumerable<string> paths)
    {
        bool metadata = AppConfig.IsNotFalse("cosmic_metadata_auto");
        bool trailer = AppConfig.IsNotFalse("cosmic_trailer_auto_download");
        if (!metadata && !trailer) return;
        var known = jobs.ToHashSet();
        int before = jobs.Count;
        foreach (var path in paths)
        {
            var job = new Job(path, metadata, trailer, false, null, Micro: trailer);
            if (known.Add(job)) jobs.Add(job);
        }
        if (jobs.Count != before) Save();
    }

    internal bool Enqueue(IEnumerable<LibraryGame> games, bool metadata, bool trailer, bool replace = false,
        string? url = null, bool start = true, bool? micro = null, bool verify = false, TrailerPermission? permission = null)
    {
        bool generate = micro ?? (trailer && !replace && url == null);
        if (!metadata && !trailer && !generate && !verify) return false;
        if (url != null && (!Uri.TryCreate(url, UriKind.Absolute, out var source) ||
            trailer == generate || verify || !TrailerPermission.Allows(permission, source, generate)))
        {
            status("Use an authorized HTTPS media link without embedded credentials.");
            return false;
        }
        var known = jobs.ToHashSet();
        bool changed = false;
        foreach (var game in games)
        {
            var data = url == null ? null : library.Get(game.Path).Metadata;
            var job = new Job(game.Path, metadata, trailer, replace, url, generate, verify,
                url == null ? null : (trailer ? data?.LocalVideo : data?.LocalMicroVideo) ?? "", url == null ? null : permission);
            // A new confirmation replaces only the same game, URL and slot awaiting permission.
            if (url != null)
            {
                foreach (var old in jobs.Where(old => old.Url == url && old.Path == job.Path &&
                    old.Trailer == trailer && old.Micro == generate && !Approved(old)).ToArray())
                {
                    jobs.Remove(old);
                    failed.Remove(old);
                    changed = true;
                }
            }
            // Refreshing a library must not reset a deferred or exhausted retry budget.
            if (!known.Add(job)) continue;
            changed = true;
            jobs.Add(job);
            failed.Remove(job);
        }
        if (changed && !Save()) { status(StorageError); return false; }
        if (start) ResumeWork();
        return true;
    }

    internal void Suspend(bool value)
    {
        suspended = value;
        if (value) active?.Cancel();
        else ResumeWork();
    }

    internal void TogglePause()
    {
        paused = !paused;
        if (!Save()) { status(StorageError); return; }
        if (paused)
        {
            worker?.active?.Cancel();
            status($"Media queue paused · {jobs.Count} pending");
        }
        else ResumeWork();
    }

    internal void Retry() => Retry(null);

    internal void Retry(string? path)
    {
        foreach (var job in failed.Keys.Where(job => path == null ||
            job.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray()) failed.Remove(job);
        paused = false;
        if (!Save()) { status(StorageError); return; }
        ResumeWork();
    }

    internal void CancelAll()
    {
        jobs.Clear();
        failed.Clear();
        worker?.active?.Cancel();
        status(Save() ? "Media imports canceled" : StorageError);
    }

    internal string[] QueueDetails(bool forExport = false)
    {
        var names = forExport ? null : library.Games().DistinctBy(game => game.Path, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(game => game.Path, game => game.Name, StringComparer.OrdinalIgnoreCase);
        return jobs.Select((job,index) =>
        {
            string kind = job.Verify ? "Verification" : string.Join(", ", new[]
                { job.Trailer ? "Full trailer" : "", job.Micro ? "Micro trailer" : "", job.Metadata ? "Metadata" : "" }
                .Where(item => item.Length > 0));
            bool working = ReferenceEquals(worker?.current, job);
            string state = paused ? "Paused" : !working ? "Waiting" :
                worker?.transferPercent is int percent ? $"Downloading {percent}%" : "Working";
            if (!working && failed.TryGetValue(job, out var failure))
            {
                string retryText = failure.Attempts >= 3 || failure.RetryAt == DateTimeOffset.MaxValue ? "manual retry" :
                    $"retry {failure.RetryAt.ToLocalTime():g}";
                string cause = !forExport ? failure.Error : failure.MissingTool ? "Missing media tool" : "Failed";
                state = $"{cause} ({failure.Attempts} attempts, {retryText})";
            }
            if (!Approved(job)) state = "Permission required. Choose Review Source or cancel this job.";
            string label = names?.GetValueOrDefault(job.Path) ?? $"Job {index+1}";
            return $"{label} [{kind}] \u00b7 {state}";
        }).ToArray();
    }

    internal void ShowQueue(Form owner)
    {
        using var dialog = new LibraryDialog { Text = "WinXotic Media Import Queue", ClientSize = new Size(720, 420) };
        var list = new ListBox { Dock = DockStyle.Fill, HorizontalScrollbar = true, AccessibleName = "Media import queue" };
        var actions = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true };
        Job[] snapshot = [];
        Job? Selected()
        {
            int index = list.SelectedIndex;
            if (index < 0 || index >= snapshot.Length) return null;
            var selected = snapshot[index];
            return jobs.Any(job => ReferenceEquals(job, selected)) ? selected : null;
        }
        void Refresh()
        {
            var details = QueueDetails();
            if (snapshot.SequenceEqual(jobs, ReferenceEqualityComparer.Instance) && details.Length == list.Items.Count && details.Where((item, index) => !Equals(item, list.Items[index])).Any() == false) return;
            var selected = Selected();
            snapshot = jobs.ToArray();
            list.Items.Clear();
            list.Items.AddRange(details);
            if (selected != null) list.SelectedIndex = Array.FindIndex(snapshot, job => ReferenceEquals(job, selected));
        }
        void Add(string text, Action action)
        {
            var button = new RButton { Text = text, AutoSize = true };
            button.Click += (_, _) => action();
            actions.Controls.Add(button);
        }
        Add("Pause / Resume", TogglePause);
        Add("Review Source", () =>
        {
            if (Selected() is not { Url: { } url } job || Approved(job) || job.Verify || job.Micro == job.Trailer ||
                !Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
            var permission = TrailerPermissionDialog.ConfirmDownload(dialog, uri, job.Micro);
            if (permission == null || !ReferenceEquals(job, Selected())) return;
            var approved = job with { Permission = permission };
            if (!Approved(approved)) return;
            int index = jobs.FindIndex(entry => ReferenceEquals(job,entry));
            if (index < 0) return;
            if (jobs.Contains(approved)) jobs.RemoveAt(index);
            else jobs[index] = approved;
            if (failed.Remove(job, out var prior) && !failed.ContainsKey(approved))
                failed[approved] = prior with { Job = approved };
            if (!Save()) { status(StorageError); return; }
            Refresh();
            ResumeWork();
        });
        Add("Retry Selected", () =>
        {
            if (Selected() is not { } job || !failed.Remove(job)) return;
            if (!Save()) { status(StorageError); return; }
            ResumeWork();
            Refresh();
        });
        Add("Cancel Selected", () =>
        {
            if (Selected() is not { } job || !jobs.Remove(job)) return;
            failed.Remove(job);
            if (worker?.current == job) worker.active?.Cancel();
            if (!Save()) status(StorageError);
            Refresh();
        });
        Add("Retry Failed Imports", Retry);
        Add("Cancel All Imports", CancelAll);
        Add("Close", dialog.Close);
        using var timer = new System.Windows.Forms.Timer { Interval = 1000 };
        timer.Tick += (_, _) => Refresh();
        dialog.Controls.Add(list);
        dialog.Controls.Add(actions);
        Refresh();
        timer.Start();
        ScreenNavigation.Show(owner, dialog);
    }

    internal void Export(Form owner)
    {
        using var picker = new SaveFileDialog { Filter = "Text files (*.txt)|*.txt", FileName = "WinXotic-media-diagnostics.txt" };
        if (LibraryDialog.ShowPicker(owner, picker) != DialogResult.OK) return;
        try
        {
            File.WriteAllLines(picker.FileName, new[] { "WinXotic media diagnostics", DateTimeOffset.Now.ToString("O"),
                MediaDependencies.Status(), $"Catalog entries: {library.Games().Count}", "YouTube search: public yt-dlp discovery" }
                .Concat(QueueDetails(forExport:true)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            ScreenNavigation.Message(owner, ex.Message, "Export media diagnostics");
        }
    }

    internal void Cancel(string path)
    {
        jobs.RemoveAll(job => job.Path.Equals(path, StringComparison.OrdinalIgnoreCase));
        foreach (var job in failed.Keys.Where(job => job.Path.Equals(path, StringComparison.OrdinalIgnoreCase)).ToArray()) failed.Remove(job);
        if (worker?.current?.Path.Equals(path, StringComparison.OrdinalIgnoreCase) == true) worker.active?.Cancel();
        if (!Save()) { status(StorageError); return; }
        status($"Media canceled for this game · {jobs.Count} pending");
    }

    private static Dictionary<string,string> QueueChanges(Job? completed = null) => new()
    {
        [QueueKey] = WriteRows(QueueKey, jobs.Where(job => !ReferenceEquals(job,completed))),
        [FailureKey] = WriteRows(FailureKey, failed.Values.Where(failure => failure.Job != completed)),
        ["cosmic_media_queue_paused"] = paused ? "1" : "0"
    };

    private static bool Save(bool immediate = true)
    {
        var changes = QueueChanges();
        // User decisions must be durable before dispatch. Batch routine worker progress.
        if (immediate)
        {
            try
            {
                AppConfig.CommitStrings(changes);
                pendingFlush = false;
                return true;
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                paused = true;
                worker?.active?.Cancel();
                changes["cosmic_media_queue_paused"] = "1";
                AppConfig.StageStrings(changes);
                WinXoticHealth.Report("Media queue", "Action required", StorageError);
                return false;
            }
        }
        AppConfig.StageStrings(changes);
        pendingFlush = true;
        long now = Environment.TickCount64;
        if (now - lastCheckpoint >= 5000)
        {
            lastCheckpoint = now;
            _ = Task.Run(AppConfig.Flush);
        }
        return true;
    }

    internal void ResumeWork() => _ = RunAsync();

    private async Task RunAsync()
    {
        if (suspended || disposed || worker != null || jobs.Count == 0 || paused || BackgroundActivity.DownloadsDeferred || !jobs.Any(CanRun)) return;
        if (AppConfig.Is("cosmic_media_save_battery") && SystemInformation.PowerStatus.PowerLineStatus == PowerLineStatus.Offline)
        {
            status($"Media waiting for AC power · {jobs.Count} pending");
            return;
        }
        using var operation = new CancellationTokenSource();
        active = operation;
        worker = this;
        try
        {
            while (!operation.IsCancellationRequested && !BackgroundActivity.DownloadsDeferred)
            {
                current = null;
                await Task.Delay(15);
                if (operation.IsCancellationRequested || BackgroundActivity.DownloadsDeferred ||
                    jobs.FirstOrDefault(CanRun) is not { } job) break;
                current = job;
                transferPercent = null;
                var game = library.Games().FirstOrDefault(game => game.Path.Equals(job.Path, StringComparison.OrdinalIgnoreCase));
                if (game == null)
                {
                    const string reason = "Game missing from catalog. Restore it and retry, or cancel this request.";
                    failed[job] = new(job,failed.GetValueOrDefault(job)?.Attempts ?? 0,DateTimeOffset.MaxValue,reason);
                    Save(immediate:false);
                    status(reason);
                    continue;
                }
                bool recomp = library.Get(game.Path).Platform == "Recompiled";
                var project = recomp ? RecompiledGameDiscovery.Lookup(game.Path) : null;
                if (project != null) game = game with { Title = project.Title };
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(operation.Token);
                timeout.CancelAfter(TimeSpan.FromMinutes(5));
                var token = timeout.Token;
                try
                {
                    status($"Checking {game.Name} · {jobs.Count} pending");
                    bool recovering = failed.ContainsKey(job);
                    if (recovering) WinXoticHealth.Report("Media queue", "Recovering", "Retrying a temporary failure");
                    Exception? metadataFailure = null;
                    if (job.Metadata)
                    {
                        if (project?.Cover is { } coverUrl && !File.Exists(CosmicArtwork.Slots(game.Path, CosmicArtwork.Kind.Cover)))
                        {
                            try { await CosmicArtwork.SaveAsync(game.Path, CosmicArtwork.Kind.Cover, coverUrl, token, replace: false); }
                            catch (Exception ex) when (!token.IsCancellationRequested && ex is HttpRequestException or IOException or ArgumentException or TaskCanceledException)
                            { Logger.WriteLine("Recomp store artwork: " + ex.GetType().Name); }
                        }
                        LibraryMetadata? match = null;
                        try
                        {
                            match = await LibraryMetadataProviders.FindAsync(game, game.Name, AppConfig.Is("cosmic_igdb_first"), token,
                                reportNetworkFailure: true);
                        }
                        catch (IOException ex) when (!token.IsCancellationRequested)
                        {
                            metadataFailure = ex;
                        }
                        token.ThrowIfCancellationRequested();
                        if (match != null)
                        {
                            var state = library.Get(game.Path);
                            library.Save(game.Path, state with { Metadata = (state.Metadata ?? new()).FillFrom(match) });
                        }
                        await CosmicLibraryForm.FillArtworkAsync(game, token);
                    }
                    string issue = await ProcessTrailersAsync(game, job, token);
                    token.ThrowIfCancellationRequested();
                    if (issue.Length > 0) throw new InvalidOperationException(issue);
                    if (metadataFailure != null) throw metadataFailure;
                    var stateAfterMedia = library.Get(game.Path);
                    var metadata = stateAfterMedia.Metadata;
                    bool cover = File.Exists(CosmicArtwork.Slots(game.Path, CosmicArtwork.Kind.Cover));
                    bool video = OfflineTrailer.Available(metadata?.LocalVideo);
                    bool hasResults = !job.Metadata || cover && !string.IsNullOrWhiteSpace(metadata?.Source);
                    library.Save(game.Path, stateAfterMedia with
                    {
                        LastEnrichmentCheck = DateTimeOffset.UtcNow,
                        EnrichmentResult = hasResults ? "Requested associations found" : "Some requested associations unavailable"
                    });
                    jobs.Remove(job);
                    failed.Remove(job);
                    Save(immediate: false);
                    refreshed(game.Path);
                    WinXoticHealth.Report("Media queue", hasResults ? (recovering ? "Recovered" : "Healthy") : "Unavailable",
                        hasResults ? "Requested associations confirmed" : "Provider check completed with missing media or metadata");
                    status($"{game.Name}: {(cover ? "cover cached" : "no cover")}, {(video ? "trailer cached" : string.IsNullOrWhiteSpace(metadata?.Trailer) ? "no trailer" : "online trailer link")} · {jobs.Count} pending");
                }
                catch (OperationCanceledException) when (operation.IsCancellationRequested) { break; }
                catch (Exception ex)
                {
                    if (operation.IsCancellationRequested) break;
                    if (!jobs.Any(item => ReferenceEquals(item, job))) continue;
                    var deferred = ex as YouTubeTrailerSearch.SearchDeferredException;
                    int attempts = (failed.GetValueOrDefault(job)?.Attempts ?? 0) + (deferred?.Attempted == false ? 0 : 1);
                    bool retryScheduled = attempts < 3 && (deferred != null || WinXoticHealth.IsTransient(ex));
                    string detail = ex is HttpRequestException ? WinXoticHealth.Cause(ex) : ex.Message;
                    var retryAt = retryScheduled
                        ? deferred?.RetryAt ?? DateTimeOffset.UtcNow.AddSeconds(30 * attempts)
                        : DateTimeOffset.MaxValue;
                    failed[job] = new(job, attempts, retryAt, detail, ex is MediaDependencies.ProvisioningException);
                    Save(immediate: false);
                    refreshed(game.Path);
                    WinXoticHealth.Report("Media queue", retryScheduled ? "Degraded" : "Action required",
                        WinXoticHealth.Cause(ex) + (retryScheduled ? " · retry scheduled" : " · manual retry available"));
                    if (attempts == 1 && (failed.Count == 1 || AppConfig.Is("cosmic_diagnostics_verbose")))
                        Logger.Capture("Library enrichment", ex);
                    status($"{game.Name}: {detail}" + (retryScheduled ? " · retry scheduled" : ""));
                }
            }
        }
        catch (Exception ex)
        {
            paused = true;
            Save();
            WinXoticHealth.Report("Media queue", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("Media worker stopped", ex);
            if (!disposed) status("Media worker paused after an error. Use Retry media downloads.");
        }
        finally
        {
            current = null;
            active = null;
            worker = null;
            if (pendingFlush && !Save() && !disposed) status(StorageError);
            if (operation.IsCancellationRequested && !disposed && !paused && !suspended) ResumeWork();
        }
    }

    private static string MediaTitle(string title) =>
        string.Concat(title.Where(char.IsLetterOrDigit)).ToUpperInvariant();

    private async Task<string> ProcessTrailersAsync(LibraryGame game, Job job, CancellationToken token)
    {
        if (!job.Trailer && !job.Micro && !job.Verify) return "";
        var metadata = library.Get(game.Path).Metadata ?? new();
        if (job.OriginalSlot != null && job.OriginalSlot != ((job.Trailer ? metadata.LocalVideo : metadata.LocalMicroVideo) ?? ""))
            return "A newer trailer assignment exists. Review before replacing it.";
        if (!job.Trailer && job.Micro && job.Url != null && !job.Verify)
        {
            if (!Uri.TryCreate(job.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length != 0)
                return "Invalid authorized micro trailer URL.";
            var progress = TransferProgress(game, job, token);
            var input = await Task.Run(() => Acquire(game.Path, uri, job.Permission, true, token, progress), token);
            transferPercent = null;
            token.ThrowIfCancellationRequested();
            var clip = await TrailerDownload.CreateMicroTrailerAsync(game.Path, input, true, token);
            token.ThrowIfCancellationRequested();
            library.AssignTrailer(game.Path, metadata, clip, true, uri, queueCheckpoint: job.Metadata ? null : QueueChanges(job));
            return "";
        }
        bool micro = (job.Micro || job.Verify) && await TrailerDownload.IsPlayableAsync(metadata.LocalMicroVideo, true, token);
        if (micro && !job.Trailer && !job.Verify) return "";
        bool local = await TrailerDownload.IsPlayableAsync(metadata.LocalVideo, false, token);
        if (job.Verify) return (local, micro) switch
        {
            (true, true) => "",
            (true, false) => "Missing or unreadable offline micro trailer.",
            (false, true) => "Missing or unreadable offline full trailer.",
            _ => "Neither offline trailer could be decoded."
        };
        if (!local && job.Trailer && !job.Replace && job.Url == null && !metadata.AuthorizedTrailer &&
            library.Get(game.Path).Platform == "Recompiled" && AppConfig.Is("recomp_auto_import") &&
            AppConfig.IsNotFalse("cosmic_trailer_auto_download"))
        {
            var original = library.Games().FirstOrDefault(candidate =>
                !candidate.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase) &&
                MediaTitle(YouTubeTrailerSearch.GameTitle(candidate)) == MediaTitle(game.Name) &&
                OfflineTrailer.Available(library.Get(candidate.Path).Metadata?.LocalVideo));
            if (original != null)
            {
                var source = library.Get(original.Path).Metadata!.LocalVideo;
                var reused = await TrailerImporter.ImportLocalAsync(library, game, source, false, null, token);
                if (reused.Success) return "";
            }
            if (AppConfig.IsNotFalse("cosmic_youtube_auto_discover"))
            {
                var imported = await TrailerImporter.ImportAutoAsync(library, game,
                    _ => Task.FromResult(AppConfig.Is("recomp_auto_import")), false, null, token);
                token.ThrowIfCancellationRequested();
                return imported.Success ? "" : imported.Message;
            }
        }
        bool online = false;
        Exception? providerFailure = null;
        if (job.Trailer && (!local || job.Replace))
        {
            try { local = await DownloadAsync(game, job, token, metadata); }
            catch (Exception ex) when (!token.IsCancellationRequested && !job.Replace && job.Url == null &&
                ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException)
            {
                providerFailure = ex;
                Logger.Capture("Steam or authorized trailer retrieval", ex);
            }
        }
        if (job.Trailer && !local && job.Url == null && YouTubeTrailerSearch.WatchUri(metadata.Trailer) is { } saved && !metadata.AuthorizedTrailer)
            online = await YouTubeTrailerSearch.IsPublicVideoAsync(saved, token);
        if (job.Trailer && !local && !online && job.Url == null)
        {
            if (LibraryMetadataProviders.IgdbAvailable)
            {
                var state = library.Get(game.Path);
                var match = await LibraryMetadataProviders.ReadIgdbAsync(YouTubeTrailerSearch.GameTitle(game), state.Platform, token);
                if (YouTubeTrailerSearch.WatchUri(match?.Trailer) is { } igdb && string.IsNullOrWhiteSpace(state.Metadata?.Trailer) &&
                    await YouTubeTrailerSearch.IsPublicVideoAsync(igdb, token))
                {
                    var latest = library.Get(game.Path);
                    if (string.IsNullOrWhiteSpace(latest.Metadata?.Trailer))
                    {
                        library.Save(game.Path, latest with { Metadata = (latest.Metadata ?? new()).FillFrom(match!) });
                        online = true;
                    }
                }
            }
            if (!online && AppConfig.IsNotFalse("cosmic_youtube_auto_discover"))
                online = await AssociateOfficialYouTubeAsync(game, token);
        }
        if (!local && !online && providerFailure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Throw(providerFailure);
        if (!micro && local && job.Micro && !job.Verify)
        {
            var before = library.Get(game.Path).Metadata;
            if (before == null || before.LocalMicroVideo != metadata.LocalMicroVideo)
                return "Micro trailer changed during processing. Latest assignment kept.";
            string input = before.LocalVideo;
            string result = await TrailerDownload.CreateMicroTrailerAsync(game.Path, input, true, token);
            token.ThrowIfCancellationRequested();
            library.AssignTrailer(game.Path, before, result, true, derivedFromFull: true);
            micro = true;
        }
        var problems = new List<string>();
        if (job.Trailer && !local)
            problems.Add(online ? "Only an online link is available. Use Download and Assign with permission." :
                "No confident trailer match. Search manually or import a permitted video.");
        if ((job.Micro || job.Verify) && !micro)
            problems.Add(local ? "No playable micro trailer." : "Micro trailer requires a playable local full trailer or a permitted local clip.");
        return string.Join(" ", problems);
    }

    private async Task<bool> AssociateOfficialYouTubeAsync(LibraryGame game, CancellationToken token)
    {
        var state = library.Get(game.Path);
        var metadata = state.Metadata ?? new();
        if (!string.IsNullOrWhiteSpace(metadata.Trailer)) return false;
        var candidates = await YouTubeTrailerSearch.FindAsync(YouTubeTrailerSearch.Query(game, state), token);
        var match = YouTubeTrailerSearch.Choose(game, state, candidates, preview: false);
        bool fallback = false;
        if (match == null && LibraryLauncher.Actions(game).Any(action => action.Kind == LibraryActionKind.Emulator))
        {
            candidates = await YouTubeTrailerSearch.FindAsync(YouTubeTrailerSearch.Query(game, state, "gameplay preview"), token);
            match = YouTubeTrailerSearch.Choose(game, state, candidates, preview: true);
            fallback = match != null;
        }
        if (match == null || !await YouTubeTrailerSearch.IsPublicVideoAsync(match.WatchUri, token)) return false;
        token.ThrowIfCancellationRequested();
        var latest = library.Get(game.Path);
        if (!string.IsNullOrWhiteSpace(latest.Metadata?.Trailer) || OfflineTrailer.Available(latest.Metadata?.LocalVideo)) return false;
        library.Save(game.Path, latest with { Metadata = (latest.Metadata ?? new()) with
        {
            Trailer = match.WatchUri.AbsoluteUri,
            TrailerKind = fallback ? "YouTube gameplay or promotion (online)" : "YouTube trailer (online)"
        } });
        return true;
    }

    private async Task<bool> DownloadAsync(LibraryGame game, Job job, CancellationToken token, LibraryMetadata metadata)
    {
        // Explicit choices must either succeed as selected or fail. Only automatic discovery
        // can fall back to a different source, and only one previously authorized URL is eligible.
        if (job.Url != null)
        {
            if (!Uri.TryCreate(job.Url, UriKind.Absolute, out var explicitUri) ||
                explicitUri.Scheme != Uri.UriSchemeHttps || explicitUri.UserInfo.Length != 0) return false;
            return await CacheFullAsync(game, job, token, metadata, explicitUri);
        }

        Uri.TryCreate(metadata.Trailer, UriKind.Absolute, out var saved);
        Uri? authorized = metadata.AuthorizedTrailer && saved != null &&
            TrailerPermission.Allows(metadata.Permission, saved, false) ? saved : null;
        bool preferAuthorized = AppConfig.Is("cosmic_trailer_authorized_first");
        var tried = new HashSet<string>(StringComparer.Ordinal);
        Exception? lastError = null;
        async Task<bool> TrySource(Uri? uri)
        {
            token.ThrowIfCancellationRequested();
            if (uri == null || !tried.Add(uri.AbsoluteUri)) return false;
            try { return await CacheFullAsync(game, job, token, metadata, uri); }
            catch (Exception ex) when (!token.IsCancellationRequested && ex is
                HttpRequestException or InvalidDataException or TaskCanceledException or TimeoutException)
            {
                lastError = ex;
                return false;
            }
        }
        if (preferAuthorized && await TrySource(authorized)) return true;
        if (saved != null && TrailerDownload.IsSteamVideo(saved) && await TrySource(saved)) return true;
        token.ThrowIfCancellationRequested();
        string? steam = null;
        try { steam = (await LibraryMetadataProviders.ReadSteamAsync(game, game.Name, token))?.Trailer; }
        catch (Exception ex) when (!token.IsCancellationRequested && ex is
            IOException or HttpRequestException or InvalidDataException or TaskCanceledException or TimeoutException or JsonException)
        {
            lastError = ex;
        }
        if (Uri.TryCreate(steam, UriKind.Absolute, out var match) && TrailerDownload.IsSteamVideo(match) &&
            await TrySource(match)) return true;
        if (!preferAuthorized && await TrySource(authorized)) return true;
        if (lastError != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(lastError).Throw();
        return false;
    }

    private async Task<bool> CacheFullAsync(LibraryGame game, Job job, CancellationToken token,
        LibraryMetadata metadata, Uri uri)
    {
        var approval = job.Url == null ? metadata.Permission : job.Permission;
        if ((job.Url != null || !TrailerDownload.IsSteamVideo(uri)) && !TrailerPermission.Allows(approval, uri, false))
            throw new InvalidOperationException("Offline permission required for this trailer.");
        var savedPermission = job.Url == null && !TrailerDownload.IsSteamVideo(uri) ? approval : null;
        void CheckSavedPermission()
        {
            if (savedPermission == null) return;
            var latest = library.Get(game.Path).Metadata;
            if (latest is not { AuthorizedTrailer:true } || latest.Permission != savedPermission || latest.Trailer != metadata.Trailer)
                throw new UnauthorizedAccessException("Saved trailer permission changed. Review the source before retrying.");
        }
        CheckSavedPermission();
        string digest = OfflineTrailer.Fingerprint(uri);
        string? shared = await Task.Run(() =>
        {
            foreach (var item in library.Games())
            {
                token.ThrowIfCancellationRequested();
                if (item.Path.Equals(game.Path, StringComparison.OrdinalIgnoreCase)) continue;
                var saved = library.Get(item.Path).Metadata;
                if (saved?.FullSourceHash == digest && OfflineTrailer.Available(saved.LocalVideo)) return saved.LocalVideo;
            }
            return null;
        }, token);
        if (shared != null && !await TrailerDownload.IsPlayableAsync(shared, false, token)) shared = null;
        if (shared == null)
        {
            status($"Downloading trailer for {game.Name} · {jobs.Count} pending");
            var progress = TransferProgress(game, job, token);
            CheckSavedPermission();
            shared = await Task.Run(() => Acquire(game.Path, uri, approval, false, token, progress), token);
            transferPercent = null;
        }
        token.ThrowIfCancellationRequested();
        library.AssignTrailer(game.Path, metadata, shared, false, uri,
            queueCheckpoint: job.Url != null && !job.Metadata ? QueueChanges(job) : null, savedPermission: savedPermission);
        return true;
    }

    private Task<string> Acquire(string path, Uri source, TrailerPermission? permission, bool micro,
        CancellationToken token, IProgress<int>? progress)
    {
        if ((micro || !TrailerDownload.IsSteamVideo(source)) && !TrailerPermission.Allows(permission, source, micro))
            throw new InvalidOperationException("Offline permission required.");
        return cache == null ? TrailerDownload.CacheAsync(path, source, token, progress, permission, micro)
            : cache(path, source, token, progress);
    }

    private IProgress<int> TransferProgress(LibraryGame game, Job job, CancellationToken token) =>
        new Progress<int>(percent =>
        {
            if (disposed || token.IsCancellationRequested || !ReferenceEquals(current, job) || percent is < 0 or > 100) return;
            transferPercent = percent;
            status($"Downloading {game.Name} \u00b7 {percent}% \u00b7 {jobs.Count} pending");
        });

    public void Dispose()
    {
        disposed = true;
        retry.Dispose();
        active?.Cancel();
    }
}
