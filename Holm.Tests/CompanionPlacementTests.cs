// Modified for Holm Local by mschr703 (2027).
namespace WinNotch.Tests;

public sealed class CompanionPlacementTests
{
    [Theory]
    [InlineData(false, 1078)]
    [InlineData(true, 714)]
    public void A_centred_notch_respects_the_requested_side(bool left, int x)
    {
        var result = CompanionPlacement.Fit(0, 0, 1920, 1080, 850, 1070, 32, 128, 32, 8, left);
        Assert.Equal(new CompanionPlacement(x, 0, 128, 32, left, false), result);
    }

    [Theory]
    [InlineData(0, 220, true, 228, false)]
    [InlineData(1700, 1920, false, 1292, true)]
    [InlineData(330, 700, true, 708, false)]
    [InlineData(1220, 1590, false, 812, true)]
    public void A_roomier_side_keeps_the_open_controls_at_full_size(int start, int end, bool preferLeft, int x, bool left)
    {
        var result = CompanionPlacement.Fit(0, 0, 1920, 1080, start, end, 200, 400, 220, 8, preferLeft);
        Assert.Equal(new CompanionPlacement(x, 0, 400, 220, left, false), result);
    }

    [Theory]
    [InlineData(1.0, false)]
    [InlineData(1.25, true)]
    [InlineData(1.5, false)]
    [InlineData(2.0, true)]
    public void Opening_keeps_the_facing_edge_fixed_on_a_negative_origin_display(double dpi, bool left)
    {
        int Px(int units) => (int)Math.Round(units * dpi);
        CompanionPlacement Place(int w, int h) => CompanionPlacement.Fit(Px(-1920), Px(-1080), 0, 0,
            Px(-1120), Px(-800), Px(-1048), Px(w), Px(h), Px(8), left);
        var small = Place(128, 32);
        var open = Place(400, 220);
        Assert.Equal(Px(-1080), open.Top);
        Assert.Equal(Px(400), open.Width);
        Assert.Equal(Px(220), open.Height);
        Assert.Equal(Px(left ? -1128 : -792), left ? open.Left + open.Width : open.Left);
        Assert.True(small.Left >= open.Left && small.Left + small.Width <= open.Left + open.Width);
    }

    [Fact]
    public void A_few_pixels_of_motion_do_not_flip_the_companion()
    {
        for (int d = -3; d <= 3; d++)
        {
            var result = CompanionPlacement.Fit(0, 0, 1000, 800, 360 + d, 640 + d, 32, 400, 200, 8, true);
            Assert.True(result.OnLeft);
            Assert.False(result.Below);
            Assert.Equal(352 + d, result.Width);
            Assert.InRange(Math.Abs(result.Height - result.Width / 2.0), 0, 0.5);
        }
    }

    [Fact]
    public void Straddling_the_row_cutoff_by_one_pixel_does_not_flip_sides()
    {
        var result = CompanionPlacement.Fit(0, 0, 1000, 800, 295, 704, 32, 400, 200, 8, true);
        Assert.True(result.OnLeft);
        Assert.False(result.Below);
        Assert.Equal(287, result.Width);
    }

    [Theory]
    [InlineData(296, 0, 0, 288, 144, false)]
    [InlineData(295, 295, 226, 400, 200, true)]
    public void The_readability_limit_changes_rows_instead_of_shrinking_further(
        int start, int x, int y, int width, int height, bool below)
    {
        var result = CompanionPlacement.Fit(0, 0, 1000, 800, start, 795, 218, 400, 200, 8, true);
        Assert.Equal(new CompanionPlacement(x, y, width, height, true, below), result);
    }

    [Fact]
    public void A_short_display_limits_both_dimensions_and_pins_the_lower_row_to_the_outer_edge()
    {
        var result = CompanionPlacement.Fit(0, 0, 880, 500, 20, 860, 374, 400, 200, 6, false);
        Assert.Equal(new CompanionPlacement(620, 380, 240, 120, false, true), result);
        result = CompanionPlacement.Fit(-900, -120, 0, 0, -900, -680, -4, 400, 200, 8, false);
        Assert.Equal(new CompanionPlacement(-672, -120, 240, 120, false, false), result);
    }

    [Fact]
    public void Even_a_sliver_of_free_space_is_preferred_to_overlap()
    {
        var result = CompanionPlacement.Fit(0, 0, 200, 100, 0, 196, 100, 128, 32, 8, true);
        Assert.Equal(new CompanionPlacement(196, 0, 4, 1, false, false), result);
    }

    [Fact]
    public void Fractional_scales_and_unusual_viewports_keep_the_card_inside_and_clear_of_the_main_notch()
    {
        const int x = -1600, y = -840;
        foreach (int width in new[] { 95, 390, 768, 1440 })
        foreach (int height in new[] { 100, 800 })
        foreach (int start in new[] { 0, width / 4, width / 2 })
        foreach (int end in new[] { width / 2 + 1, width - 2, width })
        foreach (int bottom in new[] { 40, height - 1, height })
        foreach (int gap in new[] { 0, 12 })
        foreach (bool left in new[] { false, true })
        foreach (var (w, h) in new[] { (128, 32), (501, 276), (600, 330) })
        {
            var r = CompanionPlacement.Fit(x, y, x + width, y + height, x + start, x + end, y + bottom, w, h, gap, left);
            Assert.InRange(r.Width, 1, Math.Min(w, width));
            Assert.InRange(r.Height, 1, Math.Min(h, height));
            Assert.InRange(r.Left, x, x + width - r.Width);
            Assert.InRange(r.Top, y, y + height - r.Height);
            Assert.InRange(Math.Abs(r.Height - r.Width * (double)h / w), 0, 1);
            int free = Math.Max(Math.Max(start, width - end), height - bottom);
            if (free == 0) continue;
            int margin = free > gap ? gap : 0;
            Assert.True(r.Below ? r.Top >= y + bottom + margin :
                r.OnLeft ? r.Left + r.Width + margin <= x + start : r.Left >= x + end + margin);
        }
    }
}
