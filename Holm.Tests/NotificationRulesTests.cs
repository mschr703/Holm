using System;

namespace WinNotch.Tests;

public sealed class NotificationRulesTests
{
    [Theory]
    [InlineData("Discord", true)]
    [InlineData("discord", true)]
    [InlineData(" Discord PTB ", true)]
    [InlineData("DiscordCanary", true)]
    [InlineData("com.discordapp.Discord", true)]
    [InlineData("Discord - Chrome", false)]
    [InlineData("Calendar", false)]
    [InlineData("New Discord message", false)]
    [InlineData("", false)]
    public void Only_recognised_discord_app_names_can_show_content(string app, bool expected)
        => Assert.Equal(expected, NotificationRules.IsDiscord(app));

    [Fact]
    public void Discord_content_requires_a_separate_opt_in_and_respects_alert_rules()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"Notifications\":true}")!;
        Assert.False(settings.DiscordPreview);
        settings.DiscordPreview = true;
        var restored = System.Text.Json.JsonSerializer.Deserialize<AppSettings>(System.Text.Json.JsonSerializer.Serialize(settings))!;
        Assert.True(restored.DiscordPreview);
        var night = new DateTime(2026, 12, 12, 23, 0, 0);
        NotificationMode Mode() => NotificationRules.Decide(restored, night, "Discord", "Sam");
        Assert.Equal(NotificationMode.Announce, Mode());
        restored.QuietHours = true;
        Assert.Equal(NotificationMode.Silent, Mode());
        restored.MutedApps.Add("discord");
        Assert.Equal(NotificationMode.Skip, Mode());
        restored.MutedApps.Clear();
        restored.Notifications = false;
        Assert.Equal(NotificationMode.Skip, Mode());
    }

    [Fact]
    public void Blocked_apps_beat_vips_and_global_mute_beats_quiet_hour_exceptions()
    {
        var settings = new AppSettings { QuietHours = true, QuietVips = ["who:Alex", "app:Calendar"] };
        var night = new DateTime(2026, 12, 12, 23, 0, 0);
        NotificationMode Decide(string app, string title) => NotificationRules.Decide(settings, night, app, title);
        Assert.Equal(NotificationMode.Skip, Decide("Example", "Alex"));
        settings.Notifications = true;
        Assert.Equal(NotificationMode.Announce, Decide("Example", "Alex"));
        Assert.Equal(NotificationMode.Silent, Decide("Example", "Alexei"));
        Assert.Equal(NotificationMode.Announce, Decide("Calendar", "Example"));
        settings.MutePopOuts = true;
        Assert.Equal(NotificationMode.Silent, Decide("Calendar", "Example"));
        settings.MutedApps.Add("calendar");
        Assert.Equal(NotificationMode.Skip, Decide("Calendar", "Alex"));
    }

    [Fact]
    public void Filter_names_are_trimmed_bounded_and_case_insensitive()
    {
        Assert.Equal(["App"], NotificationRules.Clean(["", " App ", "APP", "x\ny", new string('a', 150)]));
        Assert.Empty(NotificationRules.Clean(null));
    }
}
