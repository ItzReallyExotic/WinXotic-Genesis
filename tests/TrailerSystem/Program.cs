using System.IO;
using System.Text;
using System.Text.Json;
using GHelper.Library;

namespace TrailerSystem;

internal static class Program
{
    private static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        string mode = args.Length > 0 ? args[0].ToLowerInvariant() : "help";
        var library = new GameLibrary();
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        switch (mode)
        {
            case "live-fixture":
            {
                var root = AppContext.BaseDirectory;
                if (!File.Exists(Path.Combine(root, "config.json")) || AppConfig.Get("genesis_fixture", 0) != 1 ||
                    AppConfig.GetString("cosmic_trailer_storage") != root || args.Length != 2 ||
                    args[1] is not ("steam" or "youtube" or "verify" or "preview"))
                    throw new InvalidOperationException("Requires isolated live fixture config and provider");
                var games = new[] {
                    new LibraryGame("steam://rungameid/620", null, "Portal 2", SteamAppId:620),
                    new LibraryGame("steam://rungameid/105600", null, "Terraria", SteamAppId:105600),
                    new LibraryGame("steam://rungameid/413150", null, "Stardew Valley", SteamAppId:413150)
                };
                cts.CancelAfter(TimeSpan.FromMinutes(6));
                Task<bool> Consent(Uri u) => Task.FromResult(u.Scheme == "https" &&
                    u.IdnHost is "www.youtube.com" or "youtube.com" or "youtu.be");
                bool ok = true;
                if (args[1] == "preview")
                {
                    foreach (var game in games)
                    {
                        var metadata = library.Get(game.Path).Metadata ?? throw new InvalidDataException();
                        string path = await TrailerDownload.CreateMicroTrailerAsync(game.Path, metadata.LocalVideo, true, cts.Token);
                        Console.WriteLine(Path.GetFileName(path));
                    }
                    return 0;
                }
                if (args[1] != "verify")
                {
                    library.Import(games);
                    if (library.Games().Count() != 3) throw new InvalidOperationException("Unexpected library");
                    var single = args[1] == "steam"
                        ? await TrailerImporter.ImportSteamAsync(library,games[0],false,null,cts.Token)
                        : await TrailerImporter.ImportYouTubeAsync(library,games[0],false,Consent,null,cts.Token);
                    Console.WriteLine($"Individual {single.Outcome} {Logger.Redact(single.Message)}");
                    var first = library.Get(games[0].Path).Metadata?.LocalVideo;
                    var bulk = await TrailerImporter.BulkImportMissingAsync(library,args[1],Consent,null,cts.Token,1);
                    Console.WriteLine($"Bulk total={bulk.Total} imported={bulk.Imported} unavailable={bulk.Unavailable} failed={bulk.Failed} canceled={bulk.Canceled}");
                    foreach (var failure in bulk.Failures) Console.WriteLine(Logger.Redact(failure.Reason));
                    ok = single.Success && bulk.Total == 2 && bulk.Imported == 2 && !bulk.Canceled &&
                        first == library.Get(games[0].Path).Metadata?.LocalVideo;
                    AppConfig.Flush();
                }
                foreach (var game in games)
                {
                    var m = library.Get(game.Path).Metadata;
                    bool full = OfflineTrailer.Available(m?.LocalVideo);
                    Console.WriteLine($"{game.Name} full={full} micro={OfflineTrailer.Available(m?.LocalMicroVideo)}");
                    ok &= full;
                }
                return ok ? 0 : 1;
            }
            case "scan":
            {
                var scan = PlayniteRecovery.Scan(cts.Token);
                Console.WriteLine($"Roots: {string.Join(" | ", scan.Roots)}");
                Console.WriteLine($"Unavailable: {string.Join(" | ", scan.UnavailableDrives)}");
                Console.WriteLine($"Entries: {scan.Entries.Count}");
                Console.WriteLine($"With media: {scan.Entries.Count(e => e.FullTrailer.Length > 0 || e.MicroTrailer.Length > 0)}");
                foreach (var note in scan.Notes) Console.WriteLine("Note: " + note);
                return 0;
            }
            case "recover":
            {
                var progress = new Progress<PlayniteRecoveryProgress>(p =>
                {
                    if (p.Processed % 50 == 0 || p.Processed == p.Total)
                        Console.WriteLine($"{p.Processed}/{p.Total} matched {p.Matched} recovered {p.Recovered} reused {p.Reused} failed {p.Failed} · {p.Message}");
                });
                var report = await PlayniteRecovery.RecoverAsync(library, progress, cts.Token);
                Console.WriteLine($"Roots: {string.Join(" | ", report.Roots)}");
                Console.WriteLine($"Unavailable: {string.Join(" | ", report.UnavailableDrives)}");
                Console.WriteLine($"PlayniteGames={report.PlayniteGames} MediaGames={report.PlayniteMediaGames} Matched={report.MatchedGames} Recovered={report.Recovered} Reused={report.Reused} SkippedExisting={report.SkippedExisting} Failed={report.Failed} RemainingMissing={report.RemainingMissing}");
                foreach (var note in report.Notes) Console.WriteLine("Note: " + note);
                foreach (var failure in report.Failures) Console.WriteLine("Failure: " + failure);
                return 0;
            }
            case "coverage":
            {
                var report = TrailerImporter.Coverage(library);
                Console.WriteLine($"Total={report.Total} Existing={report.Existing} Recovered={report.Recovered} Steam={report.Steam} YouTube={report.YouTube} Missing={report.Missing} Ambiguous={report.Ambiguous} Failed={report.Failed} NoSource={report.NoSource}");
                foreach (var group in report.Unresolved.GroupBy(e => e.Category).OrderByDescending(g => g.Count()))
                    Console.WriteLine($"  {group.Key}: {group.Count()}");
                if (args.Length > 1)
                {
                    File.WriteAllText(args[1], JsonSerializer.Serialize(report.Unresolved, new JsonSerializerOptions { WriteIndented = true }));
                    Console.WriteLine("Exported unresolved entries to " + args[1]);
                }
                if (args.Contains("--list"))
                    foreach (var entry in report.Unresolved.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase))
                        Console.WriteLine($"{entry.Name}\t{entry.Platform}\t{entry.Category}\t{entry.Reason}");
                return 0;
            }
            case "youtube":
            {
                string query = args.Length > 1 ? args[1] : "";
                var game = FindMissing(library, query);
                Console.WriteLine($"Game: {game.Name} | {game.Path} | platform={library.Get(game.Path).Platform}");
                var progress = new Progress<string>(m => Console.WriteLine("  progress: " + m));
                var discovery = await TrailerImporter.DiscoverYouTubeAsync(library, game, false, progress, cts.Token);
                Console.WriteLine($"Discovery: {discovery.Outcome} · {discovery.Message}");
                if (discovery.Best != null)
                    Console.WriteLine($"Best: {discovery.Best.Candidate.Title} · {discovery.Best.Candidate.Channel} · score {discovery.Best.Score} · {discovery.Best.Candidate.VideoId} · {discovery.Best.Reason}");
                if (discovery.Candidates != null)
                    foreach (var candidate in discovery.Candidates.Take(8))
                        Console.WriteLine($"  Candidate: {candidate.Title} · {candidate.Channel} · {candidate.VideoId}");
                if (args.Contains("--download") && discovery.Best != null)
                {
                    var result = await TrailerImporter.ImportYouTubeCandidateAsync(library, game,
                        discovery.Best.Candidate, false, _ => Task.FromResult(true), progress, cts.Token);
                    PrintResult(result);
                }
                return 0;
            }
            case "steam":
            {
                string query = args.Length > 1 ? args[1] : "";
                var game = FindMissing(library, query);
                Console.WriteLine($"Game: {game.Name} | {game.Path}");
                var progress = new Progress<string>(m => Console.WriteLine("  progress: " + m));
                var result = await TrailerImporter.ImportSteamAsync(library, game, false, progress, cts.Token);
                PrintResult(result);
                return 0;
            }
            case "steamreplace":
            {
                string query = args.Length > 1 ? args[1] : "";
                var game = library.Games().First(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase));
                Console.WriteLine($"Game: {game.Name} | {game.Path}");
                var progress = new Progress<string>(m => Console.WriteLine("  progress: " + m));
                var result = await TrailerImporter.ImportSteamAsync(library, game, true, progress, cts.Token);
                PrintResult(result);
                return 0;
            }
            case "auto":
            {
                string query = args.Length > 1 ? args[1] : "";
                var game = FindMissing(library, query);
                Console.WriteLine($"Game: {game.Name} | {game.Path}");
                var progress = new Progress<string>(m => Console.WriteLine("  progress: " + m));
                var result = await TrailerImporter.ImportAutoAsync(library, game, _ => Task.FromResult(true), false, progress, cts.Token);
                PrintResult(result);
                return 0;
            }
            case "probe":
            {
                var result = TrailerImporter.Probe(args[1]);
                Console.WriteLine(result == null ? "Invalid or missing video." :
                    $"{result.Path} | {result.Bytes} bytes | {result.Duration:N2}s | {result.VideoCodec} {result.Width}x{result.Height} | audio {result.AudioCodec}");
                return 0;
            }
            case "complete":
            {
                int max = args.Contains("--all") ? 99999 : args.Length > 1 && int.TryParse(args[1], out int n) ? n : 50;
                var progress = new Progress<TrailerBatchProgress>(p =>
                {
                    if (p.Processed % 5 == 0 || p.Processed == p.Total)
                        Console.WriteLine($"{p.Processed}/{p.Total} imported={p.Imported} failed={p.Failed} skipped={p.Skipped} · {p.GameName} · {p.Message}");
                });
                var report = await TrailerImporter.CompleteLibraryAsync(library, _ => Task.FromResult(true), progress, cts.Token, 2);
                Console.WriteLine($"Total={report.Total} Existing={report.Existing} Recovered={report.Recovered} Steam={report.Steam} YouTube={report.YouTube} Missing={report.Missing} Ambiguous={report.Ambiguous} Failed={report.Failed} NoSource={report.NoSource}");
                return 0;
            }
            case "config":
            {
                if (args.Length < 3) { Console.WriteLine("config <key> <int>"); return 1; }
                AppConfig.Set(args[1], int.Parse(args[2]));
                Console.WriteLine($"{args[1]}={AppConfig.Get(args[1], 0)}");
                return 0;
            }
            case "missing":
            {
                int take = args.Length > 1 && int.TryParse(args[1], out int count) ? count : 60;
                string filter = args.Length > 2 ? args[2] : "";
                foreach (var game in library.Games().Where(g =>
                {
                    var meta = library.Get(g.Path).Metadata;
                    return !OfflineTrailer.Available(meta?.LocalVideo) &&
                        (filter.Length == 0 || library.Get(g.Path).Platform.Contains(filter, StringComparison.OrdinalIgnoreCase));
                }).Take(take))
                {
                    var state = library.Get(game.Path);
                    Console.WriteLine($"{game.Name}\t{state.Platform}\tsteam={game.SteamIdentity?.ToString() ?? "-"}\t{game.Path}");
                }
                return 0;
            }
            case "library":
            {
                foreach (var game in library.Games().Where(g => g.Name.Contains(args.Length > 1 ? args[1] : "", StringComparison.OrdinalIgnoreCase)).Take(40))
                {
                    var meta = library.Get(game.Path).Metadata;
                    Console.WriteLine($"{game.Name}\t{library.Get(game.Path).Platform}\t{game.Path}\tfull={OfflineTrailer.Available(meta?.LocalVideo)}\tmicro={OfflineTrailer.Available(meta?.LocalMicroVideo)}");
                }
                return 0;
            }
            default:
                Console.WriteLine("Modes: scan | recover | coverage [export] [--list] | youtube <name> [--download] | steam <name> | auto <name> | probe <path> | complete [count|--all] | library <name>");
                return 0;
        }
    }

    private static LibraryGame FindMissing(GameLibrary library, string query)
    {
        var matches = library.Games().Where(g => g.Name.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
        var missing = matches.Where(g =>
        {
            var meta = library.Get(g.Path).Metadata;
            return !OfflineTrailer.Available(meta?.LocalVideo);
        }).ToArray();
        if (missing.Length == 0) throw new InvalidOperationException("No game without a local trailer matches: " + query);
        return missing[0];
    }

    private static void PrintResult(TrailerImportResult result)
    {
        Console.WriteLine($"Outcome: {result.Outcome} · {result.Message}");
        if (result.Source.Length > 0) Console.WriteLine("Source: " + result.Source);
        if (result.Full != null)
            Console.WriteLine($"Full: {result.Full.Path} | {result.Full.Bytes} bytes | {result.Full.Duration:N2}s | {result.Full.VideoCodec} {result.Full.Width}x{result.Full.Height} | audio: {result.Full.AudioCodec}");
        if (result.Micro != null)
            Console.WriteLine($"Micro: {result.Micro.Path} | {result.Micro.Bytes} bytes | {result.Micro.Duration:N2}s | {result.Micro.VideoCodec} {result.Micro.Width}x{result.Micro.Height}");
        if (result.Candidates != null)
            foreach (var candidate in result.Candidates.Take(8))
                Console.WriteLine($"  Candidate: {candidate.Title} · {candidate.Channel} · {candidate.VideoId}");
    }
}
