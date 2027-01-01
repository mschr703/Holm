// Modified for Holm Local by mschr703 (2027).
using System;

namespace WinNotch;

/// <summary>Device pixels, with right and bottom exclusive. The main bounds include both shoulders.</summary>
internal readonly record struct CompanionPlacement(int Left, int Top, int Width, int Height, bool OnLeft, bool Below)
{
    internal static CompanionPlacement Fit(int screenLeft, int screenTop, int screenRight, int screenBottom,
        int mainLeft, int mainRight, int mainBottom, int width, int height, int gap, bool preferLeft)
    {
        if (screenRight <= screenLeft || screenBottom <= screenTop)
            return new(screenLeft, screenTop, 1, 1, preferLeft, false);

        width = Math.Max(1, width);
        height = Math.Max(1, height);
        long left = Math.Clamp(Math.Min(mainLeft, mainRight), screenLeft, screenRight);
        long right = Math.Clamp(Math.Max(mainLeft, mainRight), screenLeft, screenRight);
        long bottom = Math.Clamp(mainBottom, screenTop, screenBottom);
        long roomLeft = left - screenLeft, roomRight = screenRight - right, roomBelow = screenBottom - bottom;
        // Sacrifice the gap before allowing overlap on a tiny display.
        if (gap < 0 || gap >= Math.Max(roomBelow, Math.Max(roomLeft, roomRight))) gap = 0;

        double Scale(long spaceX, long spaceY) =>
            Math.Clamp(Math.Min((double)spaceX / width, (double)spaceY / height), 0, 1);
        long screenHeight = (long)screenBottom - screenTop;
        double leftScale = Scale(roomLeft - gap, screenHeight);
        double rightScale = Scale(roomRight - gap, screenHeight);
        double belowScale = Scale((long)screenRight - screenLeft, roomBelow - gap);
        const double minScale = 0.72;
        double preferred = preferLeft ? leftScale : rightScale;
        double other = preferLeft ? rightScale : leftScale;
        // Keep the preferred side through a few pixels of spring motion, even
        // at the row cutoff. The tolerance must never shrink the card below 70%.
        bool flip = other > preferred + 0.03 || (preferred < 0.70 && other >= minScale)
            || (preferred == 0 && other > 0);
        double scale = flip ? other : preferred;
        bool below = Math.Max(preferred, other) < minScale && belowScale >= scale;
        bool onLeft = flip && !below ? !preferLeft : preferLeft;
        if (below) scale = belowScale;
        // If the main notch already fills the whole display no disjoint placement exists.
        if (scale == 0) scale = Scale((long)screenRight - screenLeft, screenHeight);

        int w = Math.Max(1, (int)Math.Round(width * scale));
        int h = Math.Max(1, (int)Math.Round(height * scale));
        long x = below ? (onLeft ? left : right - w) : (onLeft ? left - gap - w : right + gap);
        long y = below ? bottom + gap : screenTop;
        return new((int)Math.Clamp(x, screenLeft, (long)screenRight - w),
            (int)Math.Clamp(y, screenTop, (long)screenBottom - h), w, h, onLeft, below);
    }
}
