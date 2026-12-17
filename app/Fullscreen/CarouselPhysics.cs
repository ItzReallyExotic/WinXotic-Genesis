namespace GHelper.Library;

// Pure gesture math for the Genesis game wheel. Kept UI-free for regression tests.
internal static class CarouselPhysics
{
    internal const double DragThreshold = 12;
    internal const double MomentumMs = 180;
    internal const double MaxVelocity = 6;

    internal static bool IsDrag(double dx, double dy) =>
        Math.Abs(dx) >= DragThreshold && Math.Abs(dx) > Math.Abs(dy) * 1.15;

    internal static double MaxDrag(double slotWidth, int buffer) =>
        slotWidth <= 0 || buffer <= 0 ? 0 : slotWidth * buffer;

    internal static int Steps(double translation, double velocity, double slotWidth, int maxSteps)
    {
        if (slotWidth <= 0 || maxSteps <= 0) return 0;
        double clampedVelocity = Math.Clamp(velocity, -MaxVelocity, MaxVelocity);
        double projected = translation + clampedVelocity * MomentumMs;
        int steps = (int)Math.Round(-projected / slotWidth, MidpointRounding.AwayFromZero);
        return Math.Clamp(steps, -maxSteps, maxSteps);
    }

    internal static double EaseOut(double progress)
    {
        double t = Math.Clamp(progress, 0, 1);
        return 1 - Math.Pow(1 - t, 3);
    }

    internal static int WrapIndex(int current, int total, int steps)
    {
        if (total <= 0) return -1;
        return ((current + steps) % total + total) % total;
    }

    // Trailer playback eligibility uses real viewport visibility, including cards that are only
    // partially visible at either edge, never distance from the selected game.
    internal static bool IsCardVisible(double left, double cardWidth, double viewportWidth, double edge = 1)
    {
        if (cardWidth <= 0 || viewportWidth <= 0) return false;
        double epsilon = Math.Min(edge, viewportWidth / 4);
        return left + cardWidth > epsilon && left < viewportWidth - epsilon;
    }
}
