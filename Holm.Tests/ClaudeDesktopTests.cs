// Modified for Holm Local by mschr703 (2026).
namespace WinNotch.Tests;

public class ClaudeDesktopTests
{
    static readonly DateTime Now = new(2026, 2, 2, 20, 45, 0, DateTimeKind.Utc); // Monday
    static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Fixture", TimeSpan.FromHours(2), "Fixture", "Fixture");
    static readonly AiUsageLimit Weekly = new(37, 10080, Now.AddDays(3));
    static readonly AiUsageLimit Session = new(0, 300, Now.AddHours(1));

    [Fact]
    public void Desktop_and_terminal_are_independent_and_default_off()
    {
        using var tmp = new TempFolder();
        var blocked = tmp.File("blocked", []);
        var settings = new AppSettings();
        Assert.False(settings.ClaudeDesktopUsage);
        Assert.False(settings.TrySetUsage(AiTool.ClaudeDesktop, true, blocked));
        Assert.False(settings.ClaudeDesktopUsage);
        Assert.True(settings.TrySetUsage(AiTool.ClaudeDesktop, true, tmp.Path));
        Assert.Equal(OperatingSystem.IsWindows(), settings.AiUsage);
        Assert.False(settings.ClaudeUsage);
        Assert.True(settings.TrySetUsage(AiTool.ClaudeCode, true, tmp.Path));
        Assert.True(settings.TrySetUsage(AiTool.ClaudeDesktop, false, tmp.Path));
        Assert.True(settings.ClaudeUsage);
        Assert.False(settings.ClaudeDesktopUsage);
    }

    [Theory]
    [InlineData("Nutzung: Wöchentlich · alle Modelle: 37%, Zurücksetzung am Do., 22:45", 10080, 37, 4320)]
    [InlineData("Usage: Weekly · all models: 25% used, Resets Thu, 10:45 PM", 10080, 25, 4320)]
    [InlineData("Nutzung: 5-Stunden-Limit: 0%, Wird um 23:45 zurückgesetzt", 300, 0, 60)]
    [InlineData("Usage: 5-hour limit: 100%, Resets at 12:45 AM", 300, 100, 120)]
    [InlineData("Nutzung: Wöchentlich · alle Modelle: 37%, Zurücksetzung am Do., 22:45 und Wird automatisch komprimiert", 10080, 37, 4320)]
    [InlineData("Usage: Weekly · all models: 25%, Resets Thu, 10:45 PM and context 83% used", 10080, 25, 4320)]
    [InlineData("Nutzung: 5-Stunden-Limit: 19%, Wird um 23:45 zurückgesetzt und Kontext 73%", 300, 19, 60)]
    [InlineData("Nutzung: Aktuelle Sitzung: 1,5 %, Wird um 1:15 zurückgesetzt", 300, 1.5, 150)]
    [InlineData("Usage: Current session: 98.5%, Resets at 1:45\u202fAM", 300, 98.5, 180)]
    public void Uses_the_explicit_window_and_local_reset_from_the_badge(string text, int minutes, double percent, int until)
    {
        var meter = ClaudeDesktop.Button(text, Now, Zone);
        Assert.Equal(new AiUsageLimit(percent, minutes, Now.AddMinutes(until)), meter);
    }

    [Theory]
    [InlineData("Weekly · all models: 37%")]
    [InlineData("Usage: Weekly · Sonnet: 90%")]
    [InlineData("Nutzung: Kontextfenster: 91%")]
    [InlineData("Usage: Extra usage: 74%")]
    [InlineData("text Usage: Weekly · all models: 60%")]
    [InlineData("Usage: 5-hour limit: 101%")]
    [InlineData("Usage: 5-hour limit: -3%")]
    [InlineData("Usage: 5-hour limit: 22")]
    [InlineData("Usage: 5-hour limit: NaN%")]
    public void Unrelated_or_invalid_numbers_are_never_plan_usage(string text)
    {
        Assert.Null(ClaudeDesktop.Button(text, Now, Zone));
        Assert.Null(ClaudeDesktop.Button("Usage: Current session: 59%, " + new string('x', 321), Now, Zone));
    }

    [Theory]
    [InlineData("Resets at 1:13 PM", 300)]
    [InlineData("Resets at 26:01", 300)]
    [InlineData("Resets at 1:61", 300)]
    [InlineData("Wird um 23:00 zurückgesetzt", 10080)]
    [InlineData("Resets Tue, 43:05", 10080)]
    [InlineData("tomorrow", 10080)]
    public void Never_invents_a_reset_from_an_ambiguous_clock(string caption, int minutes) =>
        Assert.Null(ClaudeDesktop.Reset(caption, minutes, Now, Zone));

    [Fact]
    public void Extra_meter_expires_even_if_the_usage_button_stays_visible()
    {
        var reader = new ClaudeReadings();
        Assert.Equal(Weekly, Assert.Single(reader.Update([Weekly], Now)!.Limits));
        Assert.Equal(0d, reader.Update([Weekly, Session], Now)!.Limits[1].UsedPercent);
        Assert.Equal(2, reader.Update([Weekly], Now.AddMinutes(10))!.Limits.Count);
        Assert.Equal(Weekly, Assert.Single(reader.Update([Weekly], Now.AddMinutes(16))!.Limits));
        reader.Update([Weekly, Session], Now);
        Assert.Equal(Weekly, Assert.Single(reader.Update([Weekly], Now.AddHours(1))!.Limits));
        Assert.Null(reader.Update([Weekly], Now.AddDays(3)));
    }

    [Fact]
    public void Losing_the_button_or_switching_accounts_drops_the_other_meter()
    {
        var reader = new ClaudeReadings();
        reader.Update([Weekly, Session], Now);
        Assert.Null(reader.Update([], Now));
        Assert.Single(reader.Update([Weekly], Now)!.Limits);
        reader.Update([Weekly, Session], Now);
        Assert.Single(reader.Update([Weekly with { UsedPercent = 40 }], Now)!.Limits);
        reader.Update([Weekly, Session], Now);
        reader.Clear();
        Assert.Single(reader.Update([Weekly], Now)!.Limits);
    }

    [Fact]
    public void Chooses_one_source_without_mixing_two_accounts()
    {
        var terminal = new AiUsageSnapshot(AiTool.ClaudeCode, Now, [Session]);
        var desktop = new ClaudeReadings().Update([Weekly], Now);
        Assert.Same(terminal, ClaudeReadings.Select(terminal, desktop));
        var old = terminal.At(Now.AddMinutes(25));
        Assert.Same(desktop, ClaudeReadings.Select(old, desktop));
        Assert.Same(old, ClaudeReadings.Select(old, null));
        Assert.Same(desktop, ClaudeReadings.Select(null, desktop));
        Assert.Null(ClaudeReadings.Select(null, null));
    }
}
