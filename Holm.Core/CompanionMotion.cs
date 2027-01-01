// Modified for Holm Local by mschr703 (2027).
using System;

namespace WinNotch;

// Keep the window still. Only its silhouette moves, so portraits stay circular
// and the shoulder next to the main notch stays close to the same spot.
internal readonly record struct CompanionMotion(double Left, double Width, double Height,
    double Radius, double Ear, double Opacity)
{
    internal static CompanionMotion Frame(double progress, double width, double height, double radius,
        double ear, bool onLeft, bool below)
    {
        double p = Math.Clamp(progress, 0, 1);
        // Borrow space from the shoulders at the peak of the spring. Even the
        // strongest bounce must fit the native window and its input region.
        double stretch = Math.Max(0, progress - 1);
        double extra = ear * 0.65 * Math.Tanh(stretch * 10);
        double w = 16 + (width - 16) * p + extra;
        double h = 2 + (height - 2) * p * (1.35 - 0.35 * p) - extra * 0.36;
        double pivot = below ? 0.5 : onLeft ? 0.82 : 0.18;
        double x = ear + (width - w) * pivot;
        double shoulder = below ? 0 : Math.Min(ear - extra, h * 0.34);
        return new(x, w, h, Math.Min(radius, Math.Min(w, h) / 2), shoulder, Math.Min(1, p * 3));
    }

    internal static double SmoothStep(double t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }
}
