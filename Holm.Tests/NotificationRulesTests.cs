using System;

namespace WinNotch.Tests;

public sealed class NotificationRulesTests
{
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
