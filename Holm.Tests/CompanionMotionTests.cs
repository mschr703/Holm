// Modified for Holm Local by mschr703 (2027).
namespace WinNotch.Tests;

public sealed class CompanionMotionTests
{
    [Theory]
    [InlineData(100, 32, 16)]
    [InlineData(254, 32, 16)]
    [InlineData(372, 312, 28)]
    public void The_shoulder_and_corners_fit_the_window_even_during_overshoot(int width, int height, int radius)
    {
        foreach (bool below in new[] { false, true })
        for (int i = 0; i <= 160; i++)
        {
            double t = i / 100.0;
            var a = CompanionMotion.Frame(t, width, height, radius, 10, false, below);
            var b = CompanionMotion.Frame(t, width, height, radius, 10, true, below);
            Assert.Equal(width + 20, a.Left + a.Width + b.Left, 8);
            if (below) Assert.Equal(a, b);
            Assert.True(a.Left >= a.Ear && b.Left >= b.Ear);
            Assert.InRange(a.Height, a.Ear + a.Radius, height);
            Assert.InRange(a.Radius, 0, Math.Min(a.Width, a.Height) / 2);
            Assert.InRange(a.Opacity, 0, 1);
        }
    }

    [Fact]
    public void The_compact_outline_settles_at_the_original_size_and_folds_toward_the_main_notch()
    {
        CompanionMotion At(double t) => CompanionMotion.Frame(1 - CompanionMotion.SmoothStep(t),
            108, 32, 16, 10, false, false);
        Assert.Equal(new CompanionMotion(10, 108, 32, 16, 10, 1), At(0));
        Assert.Equal(0, At(1).Opacity);
        var previous = At(0);
        for (int i = 1; i <= 100; i++)
        {
            var next = At(i / 100.0);
            Assert.True(next.Width < previous.Width && next.Height < previous.Height);
            Assert.True(next.Left + next.Width / 2 < previous.Left + previous.Width / 2);
            Assert.True(next.Opacity <= previous.Opacity);
            previous = next;
        }
    }
}
