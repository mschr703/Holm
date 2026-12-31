using System;

namespace WinNotch;

internal static class NotchPlacement
{
    internal const double WidthPadding = 2;

    internal static double FitScale(double scale, double shapeWidth, double availableWidth)
        => Math.Min(scale, Math.Max(1, availableWidth - WidthPadding) / shapeWidth);

    static int DesiredLeft(int left, int right, int width, double? position)
    {
        double fraction = position is { } value && double.IsFinite(value) ? Math.Clamp(value, 0, 1) : 0.5;
        return (int)Math.Round(left + (right - left) * fraction - width / 2.0);
    }

    internal static int Left(int left, int right, int width, double? position)
        => Math.Clamp(DesiredLeft(left, right, width, position), left, Math.Max(left, right - width));

    // Keep the native window on one display. The part of the move that is left over
    // happens inside its transparent margins as the notch expands and contracts.
    internal static int Offset(int left, int right, int width, double? position)
        => DesiredLeft(left, right, width, position) - Left(left, right, width, position);

    internal static double HitOffset(double offset, double windowWidth, double regionWidth)
    {
        double room = Math.Max(0, (windowWidth - regionWidth) / 2);
        return Math.Clamp(offset, -room, room);
    }

    internal static double FitOffset(double offset, double windowWidth, double contentWidth, double dpi)
    {
        double room = Math.Max(0, Math.Floor((windowWidth - contentWidth) * dpi / 2) - 1);
        return Math.Clamp(Math.Round(offset * dpi), -room, room) / dpi;
    }

    // A drag all the way to an edge pins that edge, even if a different view is wider.
    internal static double Fraction(int left, int right, int width, int x)
        => width >= right - left ? 0.5 : x <= left ? 0 : x + width >= right ? 1 :
            (x + width / 2.0 - left) / (right - left);
}
