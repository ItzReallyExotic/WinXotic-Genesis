namespace GHelper.Library;

internal sealed record RomImportProgress(string Operation, int Examined, int Discovered, int Imported,
    int Duplicates, int Unsupported, int Failed, string[] Recent);
internal sealed record RomImportResult(RomImportProgress Progress, LibraryGame[] Games, bool Canceled, string? Error);

internal static class RomImport
{
    private static readonly SemaphoreSlim ImportGate = new(1, 1);
    private const int FirstBatchSize = 256;
    private const int BatchSize = 1024;
    private static readonly Dictionary<EmulatorScan, long> LastScan = [];

    internal static async Task<RomImportResult> RunAsync(string source, string emulator, bool folder,
        EmulatorScan? custom, IProgress<RomImportProgress>? progress, CancellationToken token, bool automatic = false)
    {
        var waiting = new RomImportProgress("Waiting for the import slot", 0, 0, 0, 0, 0, 0, []);
        progress?.Report(waiting);
        try { await ImportGate.WaitAsync(token).ConfigureAwait(false); }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return new(waiting with { Operation = "Canceled" }, [], true, null);
        }
        try
        {
            return await Task.Run(() => Run(source, emulator, folder, custom, progress, token, automatic)).ConfigureAwait(false);
        }
        finally { ImportGate.Release(); }
    }

    private static RomImportResult Run(string source, string emulator, bool folder, EmulatorScan? custom,
        IProgress<RomImportProgress>? progress, CancellationToken token, bool automatic)
    {
        int examined = 0, discovered = 0, duplicates = 0, unsupported = 0, failed = 0;
        var imported = new List<LibraryGame>();
        var recent = new Queue<string>();
        var batch = new List<ImportedGame>(BatchSize);
        bool canceled = false;
        string? error = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            token.ThrowIfCancellationRequested();
            progress?.Report(Snapshot("Checking the emulator and library"));
            if (!File.Exists(emulator) || !Path.GetExtension(emulator).Equals(".exe", StringComparison.OrdinalIgnoreCase))
                throw new FileNotFoundException("Choose an existing emulator executable.", emulator);
            if (folder && !Directory.Exists(source))
                throw new DirectoryNotFoundException("The ROM folder is missing or inaccessible.");
            var scan = folder ? (custom ?? LibraryImport.ResolveScan(emulator, source)) with
                { RomDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(source)) } : custom;
            if (automatic && folder && scan != null && LastScan.TryGetValue(scan, out long previous) &&
                Environment.TickCount64 - previous < 60_000)
                return new(Snapshot("Recently scanned"), [], false, null);
            if (scan?.CorePath is { } core && !File.Exists(core))
                throw new FileNotFoundException("The selected RetroArch core is missing. Choose an installed core.", core);
            if (scan != null && !string.IsNullOrWhiteSpace(scan.WorkingDirectory) && !Directory.Exists(scan.WorkingDirectory))
                throw new DirectoryNotFoundException("The emulator working directory is missing or inaccessible. Update the emulator profile.");
            var profileToSave = automatic || !folder ? null : scan;
            var library = new GameLibrary();
            var index = new RomDuplicates.Index(library.Games(), token);
            var candidates = folder && scan != null
                ? LibraryImport.ScanRoms(scan, token, null, (files, skipped, errors) =>
                {
                    examined = files;
                    unsupported = skipped;
                    failed = errors;
                    if (clock.ElapsedMilliseconds >= 125)
                    {
                        progress?.Report(Snapshot("Scanning folders"));
                        clock.Restart();
                    }
                })
                : [LibraryImport.ImportRom(source, emulator, scan, token)];
            if (!folder) examined = 1;
            foreach (var item in candidates)
            {
                token.ThrowIfCancellationRequested();
                discovered++;
                if (!index.Add(item.Game, token)) duplicates++;
                else batch.Add(item);
                if (batch.Count >= (imported.Count == 0 ? FirstBatchSize : BatchSize)) Commit();
                if (clock.ElapsedMilliseconds >= 125)
                {
                    progress?.Report(Snapshot("Checking ROMs and saving batches"));
                    clock.Restart();
                }
            }
            token.ThrowIfCancellationRequested();
            if (batch.Count > 0 || (profileToSave != null && (discovered > 0 || examined == 0 && failed == 0))) Commit();
            if (automatic && folder && scan != null && discovered > 0 && failed == 0)
            {
                long now = Environment.TickCount64;
                foreach (var stale in LastScan.Where(pair => now - pair.Value >= 60_000).Select(pair => pair.Key).ToArray())
                    LastScan.Remove(stale);
                LastScan[scan] = now;
            }
            if (discovered == 0 && scan != null && (examined > 0 || failed > 0))
                error = $"No compatible ROMs found. Supported formats: {scan.Extensions}.";

            void Commit()
            {
                var saved = library.CommitRomBatch(batch, profileToSave);
                profileToSave = null;
                duplicates += batch.Count - saved.Count;
                foreach (var game in saved)
                {
                    imported.Add(game);
                    recent.Enqueue(game.Name);
                    if (recent.Count > 24) recent.Dequeue();
                }
                batch.Clear();
                progress?.Report(Snapshot("Saved a batch to the library"));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { canceled = true; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or
            System.Text.Json.JsonException or System.Security.SecurityException or InvalidDataException)
        {
            WinXoticHealth.Report("ROM import", "Action required", WinXoticHealth.Cause(ex));
            Logger.Capture("ROM import", ex);
            error = ex.Message;
            failed += Math.Max(1, batch.Count);
        }
        return new(Snapshot(canceled ? "Canceled · completed batches kept" : error == null ? "Import complete" : "Import stopped"),
            imported.ToArray(), canceled, error);

        RomImportProgress Snapshot(string operation) => new(operation, examined, discovered, imported.Count, duplicates, unsupported,
            failed, recent.ToArray());
    }
}
