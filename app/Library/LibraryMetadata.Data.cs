namespace GHelper.Library;

internal sealed record LibraryMetadata(string Description = "", string Genres = "", string Platforms = "",
    string Developers = "", string Publishers = "", string Released = "", string Source = "",
    string Trailer = "", string LocalVideo = "", bool AuthorizedTrailer = false, string LocalMicroVideo = "", string CoverUrl = "", string BackgroundUrl = "", int? IgdbId = null, string TrailerKind = "", string FullSourceHash = "", string MicroSourceHash = "",
    string PreviousFull = "", string PreviousMicro = "", string PreviousFullHash = "", string PreviousMicroHash = "",
    TrailerPermission? Permission = null)
{
    internal LibraryMetadata WithTrailer(string url, bool authorized) => this with
    {
        Trailer = url,
        Permission = authorized && url == Trailer ? Permission : null,
        AuthorizedTrailer = url.Length > 0 && authorized,
        TrailerKind = url.Length > 0 && string.Equals(Trailer, url, StringComparison.Ordinal) ? TrailerKind : ""
    };

    internal LibraryMetadata FillFrom(LibraryMetadata other)
    {
        static string Prefer(string original, string fallback) => string.IsNullOrWhiteSpace(original) ? fallback : original;
        return new(Prefer(Description, other.Description), Prefer(Genres, other.Genres), Prefer(Platforms, other.Platforms),
            Prefer(Developers, other.Developers), Prefer(Publishers, other.Publishers), Prefer(Released, other.Released),
            Prefer(Source, other.Source), Prefer(Trailer, other.Trailer), Prefer(LocalVideo, other.LocalVideo),
            string.IsNullOrWhiteSpace(Trailer) ? other.AuthorizedTrailer : AuthorizedTrailer, Prefer(LocalMicroVideo, other.LocalMicroVideo),
            Prefer(CoverUrl, other.CoverUrl), Prefer(BackgroundUrl, other.BackgroundUrl), IgdbId ?? other.IgdbId,
            string.IsNullOrWhiteSpace(Trailer) ? other.TrailerKind : TrailerKind,
            string.IsNullOrWhiteSpace(LocalVideo) ? other.FullSourceHash : FullSourceHash,
            string.IsNullOrWhiteSpace(LocalMicroVideo) ? other.MicroSourceHash : MicroSourceHash,
            PreviousFull, PreviousMicro, PreviousFullHash, PreviousMicroHash, string.IsNullOrWhiteSpace(Trailer) ? null : Permission);
    }
}
