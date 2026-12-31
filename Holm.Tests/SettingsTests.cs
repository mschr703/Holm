// Modified for Holm Local by mschr703 (2026).
using System.Text.Json;

namespace WinNotch.Tests;

public class SettingsTests
{
    [Fact]
    public void Existing_profiles_keep_their_closed_notch_until_they_pin_something()
    {
        var old = Read("""{"ClaudeUsage":true,"CodexUsage":true,"Weather":true}""");
        Assert.False(old.NotchBattery);
        Assert.False(old.NotchClock);
        Assert.True(old.AiRings && old.ClaudeRing && old.CodexRing);
    }

    [Theory]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, true, false)]
    [InlineData(true, true, false, false)]
    public void Notch_choices_round_trip_independently_of_provider_connections(bool time, bool battery, bool claude, bool codex)
    {
        var settings = new AppSettings
        {
            ClaudeUsage = true, ClaudeDesktopUsage = true, CodexUsage = true,
            NotchClock = time, NotchBattery = battery, ClaudeRing = claude, CodexRing = codex,
        };
        var saved = Read(JsonSerializer.Serialize(settings));
        Assert.Equal(time, saved.NotchClock);
        Assert.Equal(battery, saved.NotchBattery);
        Assert.Equal(claude, saved.ClaudeRing);
        Assert.Equal(codex, saved.CodexRing);
        Assert.True(saved.AiRings && saved.ClaudeDesktopUsage && saved.ClaudeUsage && saved.CodexUsage);
    }

    [Fact]
    public void Missing_sizes_default_to_normal()
    {
        var settings = Read("{}");

        Assert.Equal(1, settings.CollapsedScale);
        Assert.Equal(1, settings.ExpandedScale);
    }

    [Theory]
    [InlineData(0.85)]
    [InlineData(1)]
    [InlineData(1.15)]
    [InlineData(1.3)]
    public void Legacy_shared_size_migrates_to_both_sizes(double scale)
    {
        var settings = Read(JsonSerializer.Serialize(new { Scale = scale }));

        Assert.Equal(scale, settings.CollapsedScale);
        Assert.Equal(scale, settings.ExpandedScale);
    }

    [Theory]
    [InlineData("{\"Scale\":1.15,\"CollapsedScale\":0.85}", 0.85, 1.15)]
    [InlineData("{\"CollapsedScale\":0.85,\"Scale\":1.15}", 0.85, 1.15)]
    [InlineData("{\"Scale\":1.15,\"ExpandedScale\":1.3}", 1.15, 1.3)]
    [InlineData("{\"ExpandedScale\":1.3,\"Scale\":1.15}", 1.15, 1.3)]
    [InlineData("{\"CollapsedScale\":0.85,\"ExpandedScale\":1.3,\"Scale\":1.15}", 0.85, 1.3)]
    public void Explicit_sizes_override_legacy_size_regardless_of_property_order(string json, double collapsed, double expanded)
    {
        var settings = Read(json);

        Assert.Equal(collapsed, settings.CollapsedScale);
        Assert.Equal(expanded, settings.ExpandedScale);
    }

    [Theory]
    [InlineData("{\"CollapsedScale\":0.85}", 0.85, 1)]
    [InlineData("{\"ExpandedScale\":1.3}", 1, 1.3)]
    public void Setting_one_size_leaves_the_other_at_normal(string json, double collapsed, double expanded)
    {
        var settings = Read(json);

        Assert.Equal(collapsed, settings.CollapsedScale);
        Assert.Equal(expanded, settings.ExpandedScale);
    }

    [Fact]
    public void Sizes_can_change_independently_and_survive_saving_without_legacy_size()
    {
        var settings = Read("{\"Scale\":1.15}");
        settings.CollapsedScale = 0.85;
        Assert.Equal(1.15, settings.ExpandedScale);
        settings.ExpandedScale = 1.3;
        Assert.Equal(0.85, settings.CollapsedScale);

        string json = JsonSerializer.Serialize(settings);
        using var saved = JsonDocument.Parse(json);
        Assert.False(saved.RootElement.TryGetProperty("Scale", out _));
        Assert.Equal(0.85, saved.RootElement.GetProperty("CollapsedScale").GetDouble());
        Assert.Equal(1.3, saved.RootElement.GetProperty("ExpandedScale").GetDouble());

        var reloaded = Read(json);
        Assert.Equal(0.85, reloaded.CollapsedScale);
        Assert.Equal(1.3, reloaded.ExpandedScale);
    }

    [Fact]
    public void Expanded_width_defaults_to_520_and_clamps_to_valid_range()
    {
        Assert.Equal(520, Read("{}").ExpandedWidth);
        Assert.Equal(520, AppSettings.ClampExpandedWidth(0));
        Assert.Equal(520, AppSettings.ClampExpandedWidth(-10));
        Assert.Equal(520, AppSettings.ClampExpandedWidth(double.NaN));
        Assert.Equal(420, AppSettings.ClampExpandedWidth(300));
        Assert.Equal(460, AppSettings.ClampExpandedWidth(460));
        Assert.Equal(820, AppSettings.ClampExpandedWidth(820));
        Assert.Equal(820, AppSettings.ClampExpandedWidth(1200));
    }

    static AppSettings Read(string json) => JsonSerializer.Deserialize<AppSettings>(json)!;
}

public class LookDefaultTests
{
    [Fact]
    public void The_classic_look_is_the_default() => Assert.False(new WinNotch.AppSettings().InstrumentLook);
}
