using System.Text.Json;

namespace WinNotch.Tests;

public class NotchPlacementTests
{
    [Theory]
    [InlineData(0, 1920, 560, null, 680)]
    [InlineData(-1920, 0, 560, 0.5, -1240)]
    [InlineData(0, 1920, 560, 0.0, 0)]
    [InlineData(0, 1920, 560, 1.0, 1360)]
    [InlineData(0, 400, 560, 0.9, 0)]
    [InlineData(0, 1920, 840, 0.75, 1020)]
    public void Placement_stays_on_the_selected_display(int left, int right, int width, double? fraction, int expected)
        => Assert.Equal(expected, NotchPlacement.Left(left, right, width, fraction));

    [Theory]
    [InlineData(1.3, 540, 607, 605)]
    [InlineData(1.5, 700, 400, 398)]
    [InlineData(1.25, 540, 1920, 675)]
    public void Scale_keeps_the_shape_inside_the_display(double scale, double shapeWidth, double displayWidth, double fittedWidth)
        => Assert.Equal(fittedWidth, NotchPlacement.FitScale(scale, shapeWidth, displayWidth) * shapeWidth, 8);

    [Fact]
    public void Saved_position_survives_restart_and_disabling_dragging()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{}")!;
        Assert.False(settings.Draggable);
        Assert.Null(settings.NotchPosition);
        settings.Draggable = true;
        settings.NotchPosition = NotchPlacement.Fraction(-1920, 0, 560, -900);
        settings = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.True(settings.Draggable);
        Assert.Equal(-900, NotchPlacement.Left(-1920, 0, 560, settings.NotchPosition));
        settings.Draggable = false;
        settings = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.False(settings.Draggable);
        Assert.Equal(-900, NotchPlacement.Left(-1920, 0, 560, settings.NotchPosition));
        settings.NotchPosition = null;
        Assert.Equal(-1240, NotchPlacement.Left(-1920, 0, 560, settings.NotchPosition));
    }

    [Fact]
    public void The_same_edge_stays_pinned_as_the_shape_changes()
    {
        foreach (var dpi in new[] { 1, 1.25, 1.5, 2 })
        foreach (var edge in new[] { 0, 1 })
        {
            int width = (int)(560 * dpi);
            double offset = NotchPlacement.Offset(-1920, 0, width, edge) / dpi;
            foreach (var view in new[] { 116, 170, 392, 480, 558 })
            {
                double centre = 280 + NotchPlacement.FitOffset(offset, 560, view, dpi);
                double gap = edge == 0 ? centre - view / 2.0 : 560 - centre - view / 2.0;
                Assert.InRange(gap * dpi, 0.99, 2);
                double hit = view * 1.12;
                double clickCentre = 280 + NotchPlacement.HitOffset(offset, 560, hit);
                Assert.True(centre - view / 2.0 >= clickCentre - hit / 2);
                Assert.True(centre + view / 2.0 <= clickCentre + hit / 2);
            }
        }
    }

    [Fact]
    public void Dragging_past_an_edge_anchors_it_and_custom_positions_still_follow_the_pointer()
    {
        Assert.Equal(0, NotchPlacement.Fraction(-1920, 0, 170, -1930));
        Assert.Equal(1, NotchPlacement.Fraction(-1920, 0, 170, -170));
        Assert.Equal(0.5, NotchPlacement.Fraction(0, 400, 400, 0));
        // A position in the old transparent margin becomes reachable.
        double position = NotchPlacement.Fraction(0, 1920, 170, 1695);
        Assert.Equal(140, NotchPlacement.Offset(0, 1920, 560, position));
        Assert.Equal(0, NotchPlacement.Offset(-1920, 0, 560, 0.3));
        Assert.Equal(0, NotchPlacement.Offset(-1920, 0, 560, null));
        Assert.Equal(0, NotchPlacement.FitOffset(100, 400, 448, 1));
    }

    [Fact]
    public void Invalid_saved_position_falls_back_to_the_centre()
    {
        Assert.Equal(680, NotchPlacement.Left(0, 1920, 560, double.NaN));
        Assert.Equal(680, NotchPlacement.Left(0, 1920, 560, double.PositiveInfinity));
    }
}
