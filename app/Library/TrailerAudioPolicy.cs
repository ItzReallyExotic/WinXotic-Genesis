namespace GHelper.Library;

// Single place for the dual-trailer audio rules.
// The selected main trailer is silent only when the user muted trailers.
// Miniature/background cover trailers never produce audio, regardless of the
// user's main-trailer mute state. A micro clip used as the selected main trailer
// must stay audible.
internal static class TrailerAudioPolicy
{
    internal static bool MainMuted(bool userMuted) => userMuted;

    internal static bool BackgroundMuted(bool userMuted) => true;

    internal static double MainVolume(int percent) => Math.Clamp(percent, 0, 100) / 100d;

    internal static double BackgroundVolume(bool userMuted) => 0d;

    // The "Trailer sound" option is stored as cosmic_trailer_mute (1 = muted).
    // When the key is absent, sound is on. Do not use IsNotFalse for the
    // inverted checkbox: an absent key must show as checked.
    internal static bool SoundEnabled(int? storedMute) => storedMute != 1;

    internal static int MuteValue(bool soundEnabled) => soundEnabled ? 0 : 1;
}
