namespace GHelper;

// Display only. Never changes the endpoint gain, mute state or outgoing audio.
internal sealed class MicMeter
{
    private bool open;
    private double hold;
    internal float Filter(float peak, int floorDb, double seconds)
    {
        if (!float.IsFinite(peak)) peak = 0;
        if (floorDb == 0) { Reset(); return peak; }
        float threshold = MathF.Pow(10, Math.Clamp(floorDb,-60,-12)/20f);
        if (peak >= threshold) { open = true; hold = .085; }
        if (!open) return 0;
        hold -= Math.Max(0,seconds);
        if (peak >= threshold * .63f) return peak;
        if (hold <= 0) open = false;
        return 0;
    }
    internal void Reset() { open = false; hold = 0; }
}