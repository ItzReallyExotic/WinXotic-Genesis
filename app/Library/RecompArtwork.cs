using GHelper.UI;

namespace GHelper.Library;

internal static class RecompArtwork
{
    private static readonly SemaphoreSlim Worker = new(1);
    private static readonly HashSet<string> Checked = new(StringComparer.OrdinalIgnoreCase);

    internal static async Task PopulateAsync(IReadOnlyList<LibraryGame> games,
        IReadOnlyDictionary<string, ImportedGame> sources, IProgress<string> refreshed, CancellationToken token)
    {
        await Worker.WaitAsync(token).ConfigureAwait(false);
        try
        {
            foreach (var game in games)
            {
                token.ThrowIfCancellationRequested();
                var imported = sources.GetValueOrDefault(game.Path)?.Artwork;
                await PopulateLocalAsync(game, imported, token).ConfigureAwait(false);
                refreshed.Report(game.Path);
            }
            if (!AppConfig.IsNotFalse("cosmic_metadata_auto")) return;
            foreach (var game in games)
            {
                token.ThrowIfCancellationRequested();
                if (BackgroundActivity.DownloadsDeferred) return;
                if (Enum.GetValues<CosmicArtwork.Kind>().All(kind => File.Exists(CosmicArtwork.Slots(game.Path, kind))) ||
                    !Checked.Add(game.Path)) continue;
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(16));
                    await CosmicLibraryForm.FillArtworkAsync(game, timeout.Token).ConfigureAwait(false);
                    refreshed.Report(game.Path);
                }
                catch (OperationCanceledException) when (!token.IsCancellationRequested) { Checked.Remove(game.Path); }
                catch (OperationCanceledException) { Checked.Remove(game.Path); throw; }
                catch (Exception ex) when (ex is IOException or HttpRequestException or ArgumentException or UnauthorizedAccessException)
                {
                    Checked.Remove(game.Path);
                    Logger.WriteLine("Recomp artwork lookup: " + ex.GetType().Name);
                }
            }
        }
        finally { Worker.Release(); }
    }

    internal static async Task PopulateLocalAsync(LibraryGame game, IReadOnlyDictionary<CosmicArtwork.Kind, string>? imported,
        CancellationToken token)
    {
        if (imported != null)
            foreach (var (kind, source) in imported)
            {
                if (File.Exists(CosmicArtwork.Slots(game.Path, kind))) continue;
                try { await CosmicArtwork.SaveAsync(game.Path, kind, source, token, replace: false).ConfigureAwait(false); }
                catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
                { Logger.WriteLine("Recomp artwork import: " + ex.GetType().Name); }
            }
        try { await CosmicArtwork.GenerateRecompCoverAsync(game.Path, game.Name, token).ConfigureAwait(false); }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException or System.Runtime.InteropServices.ExternalException)
        { Logger.WriteLine("Recomp cover generation: " + ex.GetType().Name); }
    }
}
