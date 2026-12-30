// Modified for Holm Local by mschr703 (2026).
using System.Text;
using System.Text.Json;

namespace WinNotch.Tests;

public class AiUsageTests
{
    static readonly DateTime Now = DateTimeOffset.FromUnixTimeSeconds(1800000000).UtcDateTime;
    static JsonElement Json(string json) => JsonSerializer.Deserialize<JsonElement>(json);
    static MemoryStream Input(string json) => new(Encoding.UTF8.GetBytes(json));

    [Fact]
    public void A_new_install_has_no_connected_providers_or_background_watchers()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("""{"AiUsage":true,"Friends":true}""")!;
        Assert.False(settings.AiUsage);
        Assert.False(settings.HotKey);
        Assert.False(settings.ReactiveEqualizer);
        Assert.False(settings.Downloads);
        Assert.False(settings.BluetoothBatteries);
        settings.ClaudeUsage = true;
        Assert.True(settings.AiUsage);
        Assert.True(settings.AiRings);
        Assert.False(settings.CodexUsage);
        Assert.DoesNotContain("AiUsage", JsonSerializer.Serialize(settings));
    }

    [Fact]
    public void Provider_changes_revert_when_the_settings_folder_is_unwritable()
    {
        using var tmp = new TempFolder();
        var blocked = tmp.File("blocked", []);
        var settings = new AppSettings();
        Assert.False(settings.TrySetUsage(AiTool.Codex, true, blocked));
        Assert.False(settings.AiUsage);
        Assert.True(settings.TrySetUsage(AiTool.ClaudeCode, true, tmp.Path));
        Assert.False(settings.TrySetUsage(AiTool.ClaudeCode, false, blocked));
        Assert.True(settings.ClaudeUsage);
        Assert.True(Json(File.ReadAllText(Path.Combine(tmp.Path, "settings.json"))).GetProperty("ClaudeUsage").GetBoolean());
    }

    [Fact]
    public void Codex_uses_the_named_bucket_and_preserves_distinct_windows_and_zero()
    {
        var report = UsageReport.Codex(Json("""
            {
              "rateLimits":{"primary":{"usedPercent":90}},
              "rateLimitsByLimitId":{
                "other":{"primary":{"usedPercent":70}},
                "codex":{"primary":{"usedPercent":0,"windowDurationMins":300,"resetsAt":1800000001},
                         "secondary":{"usedPercent":100,"windowDurationMins":10080,"resetsAt":1800000200}}
              }
            }
            """), Now)!;
        Assert.Equal(AiTool.Codex, report.Tool);
        Assert.Equal(0d, report.Percent);
        Assert.Equal(new AiUsageLimit(0, 300, Now.AddSeconds(1)), report.Limits[0]);
        Assert.Equal(new AiUsageLimit(100, 10080, Now.AddSeconds(200)), report.Limits[1]);
        var weekly = report.At(Now.AddSeconds(1))!;
        Assert.Equal(10080, Assert.Single(weekly.Limits).WindowMinutes);
        Assert.Null(report.At(Now.AddSeconds(200)));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("""{"rateLimits":{"limitId":"other","primary":{"usedPercent":1}}}""")]
    [InlineData("""{"rateLimits":{"secondary":{"usedPercent":"9"}}}""")]
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":-1}}}""")]
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":101}}}""")]
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":1e3000}}}""")]
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":70,"resetsAt":1799999999}}}""")]
    [InlineData("""{"rateLimits":{"primary":{"usedPercent":70,"resetsAt":1800000000000}}}""")]
    public void Missing_invalid_or_expired_limits_are_not_zero_usage(string json)
        => Assert.Null(UsageReport.Codex(Json(json), Now));

    [Fact]
    public async Task Codex_only_initializes_and_queries_limits_even_if_notifications_share_a_buffer()
    {
        using var replies = new StringReader("""
            {"id":1,"result":{"userAgent":"local"}}
            {"method":"account/rateLimits/updated","params":{}}
            {"id":3,"result":{"other":true}}
            {"id":2,"result":{"rateLimits":{"primary":{"usedPercent":37.5}}}}

            """);
        using var sent = new StringWriter();
        var report = await CodexUsage.QueryAsync(replies, sent, CancellationToken.None);
        Assert.Equal(37.5, report!.Percent);
        var requests = sent.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(Json).ToArray();
        Assert.Equal(new[] { "initialize", "initialized", "account/rateLimits/read" },
            requests.Select(r => r.GetProperty("method").GetString()));
        Assert.Equal("holm_local", requests[0].GetProperty("params").GetProperty("clientInfo").GetProperty("name").GetString());
        Assert.False(requests[2].TryGetProperty("params", out _));
    }

    [Fact]
    public async Task Codex_stops_on_protocol_errors_or_too_much_output()
    {
        foreach (var reply in new[] { "{\"id\":1,\"error\":{\"code\":1}}\n", "", new string(' ', 300000) })
        {
            using var sent = new StringWriter();
            Assert.Null(await CodexUsage.QueryAsync(new StringReader(reply), sent, CancellationToken.None));
            Assert.DoesNotContain("rateLimits/read", sent.ToString());
        }
    }

    [Fact]
    public void Codex_lookup_ignores_shell_wrappers_and_relative_paths()
    {
        using var tmp = new TempFolder();
        tmp.File("codex.cmd", []);
        Assert.Null(CodexUsage.FindExecutable(string.Join(Path.PathSeparator, ".", "bin", tmp.Path)));
        var cli = tmp.File(OperatingSystem.IsWindows() ? "codex.exe" : "codex", []);
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(cli, UnixFileMode.UserExecute);
        Assert.Equal(cli, CodexUsage.FindExecutable(tmp.Path));
    }

    [Fact]
    public void Claude_status_line_only_keeps_numeric_limits_and_report_time()
    {
        using var tmp = new TempFolder();
        string cache = Path.Combine(tmp.Path, "usage.json");
        using var input = Input("""
            {"session_id":"private-id","workspace":{"current_dir":"private-folder"},
             "context_window":{"used_percentage":99},"transcript_path":"private-transcript",
             "rate_limits":{"five_hour":{"used_percentage":12.3,"resets_at":1800003600},
                            "seven_day":{"used_percentage":30,"resets_at":1800200000}}}
            """);
        Assert.Equal("5h 12%  7d 30%", ClaudeStatus.Capture(input, cache, Now));
        Assert.DoesNotContain("private", File.ReadAllText(cache));
        var report = ClaudeStatus.Read(cache, Now)!;
        Assert.Equal(AiTool.ClaudeCode, report.Tool);
        Assert.Equal(Now, report.ReportedAt);
        Assert.Equal(12.3, report.Percent);
        Assert.Equal(30, report.Limits[1].UsedPercent);
        Assert.False(report.IsStale);
        Assert.True(ClaudeStatus.Read(cache, Now.AddMinutes(16))!.IsStale);
        Assert.Equal(30d, ClaudeStatus.Read(cache, Now.AddHours(1))!.Percent);
        Assert.Null(ClaudeStatus.Read(cache, Now.AddDays(3)));
        Assert.Null(ClaudeStatus.Read(cache, Now.AddHours(-2)));
    }

    [Fact]
    public void Missing_or_oversized_Claude_input_creates_no_report()
    {
        using var tmp = new TempFolder();
        var path = Path.Combine(tmp.Path, "usage.json");
        Assert.Equal("Claude Code", ClaudeStatus.Capture(Input("""{"context_window":{"used_percentage":60}}"""), path, Now));
        Assert.Throws<InvalidDataException>(() => ClaudeStatus.Capture(Input(new string(' ', 300000)), path, Now));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\r\n}\r\n")]
    [InlineData("\uFEFF{\n \"theme\":\"blå\", \"data\": {\"statusLine\":true}\n}\n")]
    [InlineData("""{"allowedTools":["one","two"]}""")]
    public void Status_line_setup_and_removal_preserve_other_settings(string settings)
    {
        using var tmp = new TempFolder();
        var original = Encoding.UTF8.GetBytes(settings);
        var file = tmp.File("settings.json", original);
        const string command = "'/test app' --claude-statusline";
        Assert.Equal(ClaudeStatus.Change.Connected, ClaudeStatus.Configure(file, command, true, out bool inserted));
        Assert.True(inserted);
        Assert.Equal(ClaudeStatus.Change.Connected, ClaudeStatus.Configure(file, command, true, out inserted));
        Assert.False(inserted);
        Assert.Equal(command, Json(File.ReadAllText(file)).GetProperty("statusLine").GetProperty("command").GetString());
        Assert.Equal(ClaudeStatus.Change.Existing, ClaudeStatus.Configure(file, "other", false));
        Assert.Equal(ClaudeStatus.Change.Disconnected, ClaudeStatus.Configure(file, command, false));
        Assert.Equal(original, File.ReadAllBytes(file));
    }

    [Theory]
    [InlineData("""{"statusLine":{"type":"command","command":"mine"}}""")]
    [InlineData("""{"statusLine":{"type":"command","command":"test","padding":0}}""")]
    [InlineData("""{"statusLine":null,"statusLine":null}""")]
    [InlineData("{")]
    [InlineData("[]")]
    public void Custom_or_invalid_settings_are_never_replaced(string json)
    {
        using var tmp = new TempFolder();
        var file = tmp.File("settings.json", Encoding.UTF8.GetBytes(json));
        Assert.NotEqual(ClaudeStatus.Change.Connected, ClaudeStatus.Configure(file, "test", true));
        Assert.NotEqual(ClaudeStatus.Change.Disconnected, ClaudeStatus.Configure(file, "test", false));
        Assert.Equal(json, File.ReadAllText(file));
    }

    [Fact]
    public void Status_line_requires_a_quoted_local_executable_path()
    {
        string path = Path.Combine(Path.GetTempPath(), "Holm Local", "app.exe");
        string command = ClaudeStatus.Command([path]);
        Assert.EndsWith("'" + path.Replace('\\', '/') + "' --claude-statusline", command);
        Assert.Throws<ArgumentException>(() => ClaudeStatus.Command(["./test"]));
        Assert.Throws<ArgumentException>(() => ClaudeStatus.Command([path + "'"]));
        Assert.Throws<ArgumentException>(() => ClaudeStatus.Command([path + "\n"]));
    }
}
