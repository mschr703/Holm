using System.Text.Json;
using Holm.Platform;
using Holm.Platform.Linux;

namespace WinNotch.Tests;

public class OptionalFeaturesTests
{
    static AppSettings Load(string folder) =>
        JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Path.Combine(folder, "settings.json")))!;

    [Fact]
    public void Existing_profiles_get_no_new_access_by_default()
    {
        var old = JsonSerializer.Deserialize<AppSettings>("""{"CodexUsage":true,"ClaudeUsage":true,"NoteText":"sample"}""")!;
        Assert.All(Enum.GetValues<Extra>(), key => Assert.False(old.Enabled(key)));
        Assert.True(old.ClaudeUsage && old.CodexUsage);
        Assert.Null(old.WeatherCity);
    }

    [Fact]
    public void Every_combination_survives_reload_without_changing_provider_preferences()
    {
        using var temp = new TempFolder();
        var settings = new AppSettings { CodexUsage = true, NoteText = "sample" };
        var keys = Enum.GetValues<Extra>();
        Assert.Equal(4, keys.Length);
        for (int mask = 0; mask < 16; mask++)
        {
            foreach (var key in keys)
                Assert.True(settings.TrySetExtra(key, (mask & (1 << (int)key)) != 0, temp.Path));
            settings = Load(temp.Path);
            foreach (var key in keys) Assert.Equal((mask & (1 << (int)key)) != 0, settings.Enabled(key));
            Assert.True(settings.CodexUsage);
            Assert.False(settings.ClaudeUsage);
            Assert.Equal("sample", settings.NoteText);
        }
    }

    [Fact]
    public void Saving_failure_cannot_enable_features_or_prevent_stopping_them()
    {
        using var temp = new TempFolder();
        string failed = temp.File("blocked", []);
        var settings = new AppSettings();
        foreach (var key in Enum.GetValues<Extra>())
        {
            Assert.False(settings.TrySetExtra(key, true, failed));
            Assert.False(settings.Enabled(key));
            Assert.True(settings.TrySetExtra(key, true, temp.Path));
            Assert.False(settings.TrySetExtra(key, false, failed));
            Assert.False(settings.Enabled(key));
        }
    }

    [Fact]
    public void City_is_explicit_can_be_forgotten_and_cannot_turn_other_options_on()
    {
        using var temp = new TempFolder();
        var settings = new AppSettings();
        var city = new WeatherPlace("Bremen", "Bremen", 53.08, 8.8);
        Assert.False(settings.TrySetCity(city, temp.Path));
        Assert.True(settings.TrySetExtra(Extra.Weather, true, temp.Path));
        Assert.False(settings.TrySetCity(city with { Latitude = 123 }, temp.Path));
        Assert.True(settings.TrySetCity(city, temp.Path));
        Assert.Equal(city, Load(temp.Path).WeatherCity);
        Assert.False(settings.TrySetCity(city with { Longitude = double.NaN }, temp.Path));
        Assert.False(settings.TrySetCity(null, temp.File("blocked", [])));
        Assert.Equal(city, settings.WeatherCity);
        Assert.True(settings.TrySetExtra(Extra.Weather, false, temp.Path));
        Assert.True(settings.TrySetCity(null, temp.Path));
        Assert.Null(Load(temp.Path).WeatherCity);
        Assert.All(Enum.GetValues<Extra>(), key => Assert.False(settings.Enabled(key)));
    }

    [Fact]
    public void Weather_uses_the_selected_place_and_precipitation_within_one_hour()
    {
        var place = new Uri(Weather.GeocodeUrl("A & B", 4, "de"));
        Assert.Equal("geocoding-api.open-meteo.com", place.Host);
        Assert.Contains("language=de", place.Query);
        Assert.Contains("name=A%20%26%20B", place.Query);
        var url = new Uri(Weather.ForecastUrl(12.345678, 9.87654));
        Assert.Equal("api.open-meteo.com", url.Host);
        Assert.Contains("latitude=12.3457&longitude=9.8765", url.Query);
        var when = new DateTime(2026, 12, 30, 8, 0, 0, DateTimeKind.Utc);
        var forecast = Weather.ParseForecast("""
            {"current":{"temperature_2m":8.7,"weather_code":2,"is_day":1},
             "minutely_15":{"time":["2026-12-30T07:45","2026-12-30T08:15","2026-12-30T08:30","2026-12-30T09:00"],
             "precipitation":[5,0.2,0.3,9]}}
            """, when);
        Assert.NotNull(forecast);
        Assert.Equal("9°", forecast.Degrees);
        Assert.Equal(WeatherKind.PartlyCloudy, forecast.Kind);
        Assert.Equal(15, forecast.RainInMinutes);
        Assert.Equal(0.5, forecast.RainMm);
        Assert.Null(Weather.ParseForecast("""{"current":{"temperature_2m":null}}""", when));
        Assert.Empty(Weather.ParsePlaces("""{"results":[{"name":"bad","latitude":500,"longitude":99}]}"""));
    }

    [Fact]
    public async Task Opting_out_cancels_both_text_requests_before_any_network_call()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Weather.SuggestAsync("Test", stop.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Weather.NowAsync(40, 20, stop.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            LyricsService.FetchAsync("Sample", "Fixture", null, TimeSpan.FromMinutes(3), stop.Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"C:\example\sample.mp3")]
    [InlineData("/tmp/sample.mp3")]
    [InlineData("https://example.test/")]
    [InlineData("name@example.test")]
    [InlineData("not\na title")]
    public void Skip_unusable_media_fields(string title) => Assert.False(LyricsService.Suitable(title));

    [Fact]
    public void Images_share_a_memory_budget_and_clearing_drops_every_entry()
    {
        var clips = new ClipboardHistory();
        var data = new byte[ClipboardHistory.MaxPngBytes / 4 + 1];
        for (int i = 0; i < 5; i++)
            clips.Add(new ClipEntry { Key = i.ToString(), Png = data });
        Assert.Equal(new[] { "4", "3", "2" }, clips.Items.Select(item => item.Key));
        Assert.Equal(3, clips.Clear().Count);
        Assert.Empty(clips.Items);
    }

    [Fact]
    public void Notification_previews_are_bounded_plain_text()
    {
        Assert.Null(SystemNotification.Create("app", null, " ", DateTimeOffset.UtcNow));
        var n = SystemNotification.Create(new string('x', 500), "one\ntwo", new string('y', 5000), DateTimeOffset.UtcNow);
        Assert.NotNull(n);
        Assert.Equal(64, n.App.Length);
        Assert.Equal("one two", n.Title);
        Assert.Equal(500, n.Body.Length);
        Assert.Equal("hello & bye", LinuxNotificationsPlatform.Plain("<b>hello</b> &amp; bye"));
    }
}
