namespace GHelper.Streaming;

internal sealed record CloudProvider(string Name, Uri Url)
{
    internal static IReadOnlyList<CloudProvider> Available { get; } = Array.AsReadOnly<CloudProvider>(
    [
        new("Xbox Cloud Gaming", new("https://www.xbox.com/play")),
        new("GeForce NOW", new("https://play.geforcenow.com/"))
    ]);
}
