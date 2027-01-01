// Modified for Holm Local by mschr703 (2026).
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WinNotch.Tests;

public sealed class SettingsBackupTests
{
    [Fact]
    public async Task One_file_restores_all_switches_and_preferences_without_touching_local_data()
    {
        using var temp = new TempFolder();
        string file = Path.Combine(temp.Path, "profile.json");
        var source = new AppSettings
        {
            Language = "de", Design = "matcha", AccentColor = "#1A3386", BounceLevel = .5,
            NotchPosition = .8, Monitor = "Display 2", HomeSections = ["main", "tools", "today", "live", "shelf", "status"],
            HomeHidden = ["status"], HomeSwapped = ["today"], HomeTools = ["settings", "notes", "reminders", "calculator", "mixer", "ai", "clipboard"],
            HomeHiddenTools = ["ai"], HotKeyCombo = "Ctrl+Alt+N", ExpandedWidth = 680, ExpandedScale = 1.2,
            CollapsedScale = .9, ClockStyle = "mono", ClockColor = "rose", WinterFeatures = WinterFeature.Lights,
            WeatherCity = new WeatherPlace("Example", "Example town", 50, 12), QuietFrom = "18:15", QuietUntil = "09:30",
            QuietVips = ["app:Phone"], MutedApps = ["Mail"], AdditionalUsage = ["gemini"], SearchEngine = "bing", Ai = "claude",
            NoteText = "private-note", EncryptedPing = "private-key", SettingsLockHash = "private-lock",
            Shelf = ["private-shelf"], ReminderList = [new Reminder { Text = "private-reminder" }],
            ReportFiles = new() { ["gemini"] = "private-path" }, VerityFedAt = DateTime.UtcNow, WinterSleighSeen = new(2025, 1, 1),
        };
        var switches = typeof(AppSettings).GetProperties().Where(p => p.CanWrite && p.PropertyType == typeof(bool)).ToList();
        foreach (var p in switches) p.SetValue(source, !(bool)p.GetValue(source)!);
        SettingsBackup.Write(file, source, true);
        string json = File.ReadAllText(file);
        Assert.DoesNotContain("private-", json);
        foreach (string key in new[] { "NoteText", "EncryptedPing", "SettingsLockHash", "Shelf", "ReminderList",
            "ReportFiles", "DiskWarned", "VerityFedAt", "WinterSleighSeen" })
            Assert.DoesNotContain($"\"{key}\"", json);
        if (!OperatingSystem.IsWindows()) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));

        var backup = await SettingsBackup.ReadAsync(file);
        Assert.True(backup.StartAtSignIn);
        var target = new AppSettings
        {
            SettingsLockHash = "keep-lock", EncryptedPing = "keep-key", NoteText = "keep-note", Shelf = ["keep-shelf"],
            ReportFiles = new() { ["gemini"] = "keep-path" }, ReminderList = [new Reminder { Text = "keep-reminder" }],
        };
        Assert.True(backup.Restore(target, () => true));
        Assert.False(target.DiskWarned);
        Assert.Equal("keep-lock", target.SettingsLockHash);
        Assert.Equal("keep-key", target.EncryptedPing);
        Assert.Equal("keep-note", target.NoteText);
        Assert.Equal("keep-shelf", Assert.Single(target.Shelf));
        Assert.Equal("keep-path", target.ReportFiles["gemini"]);
        Assert.Equal("keep-reminder", Assert.Single(target.ReminderList).Text);
        foreach (var p in typeof(AppSettings).GetProperties().Where(p => p.CanWrite))
        {
            if (p.Name is "NoteText" or "EncryptedPing" or "SettingsLockHash" or "Shelf" or "ReminderList"
                or "ReportFiles" or "DiskWarned" or "VerityFedAt" or "WinterSleighSeen" or "LegacyScale") continue;
            Assert.True(JsonSerializer.Serialize(p.GetValue(source)) == JsonSerializer.Serialize(p.GetValue(target)), p.Name);
        }
    }

    [Fact]
    public void Custom_theme_includes_all_visual_values_skips_metadata_and_rolls_back_a_failed_save()
    {
        using var source = new TempFolder();
        using var dest = new TempFolder();
        const string theme = """
            { "name":"New moon", "base":"instrument", "fill":["#889","#112233"], "fillKind":"conic",
              "font":"plex", "glass":true, "corners":5, "accent":"#ff1100", "toggle":"#11AAFF",
              "unused":"private-field" }
            """;
        const string old = """{"name":"New moon"}""";
        source.File("example.json", Encoding.UTF8.GetBytes(theme));
        var current = new AppSettings { Design = "custom-new-moon", AccentColor = "#FEDCBA" };
        byte[] bytes = SettingsBackup.Export(current, false, source.Path);
        Assert.DoesNotContain("private-field", Encoding.UTF8.GetString(bytes));
        Assert.DoesNotContain("example.json", Encoding.UTF8.GetString(bytes));
        var backup = SettingsBackup.Parse(bytes);
        string path = dest.File("custom-new-moon.json", Encoding.UTF8.GetBytes(old));
        var target = new AppSettings { Design = "festive" };
        Assert.False(backup.Restore(target, () => false, dest.Path));
        Assert.Equal("festive", target.Design);
        Assert.Equal(old, File.ReadAllText(path));
        Assert.Empty(Directory.GetFiles(dest.Path, "*.bak"));
        Assert.True(backup.Restore(target, () => true, dest.Path));
        Assert.Equal(current.Design, target.Design);
        Assert.Equal(current.AccentColor, target.AccentColor);
        Assert.Equal(bytes, SettingsBackup.Export(target, false, dest.Path));
        Assert.Equal(old, File.ReadAllText(Assert.Single(Directory.GetFiles(dest.Path, "*.bak"))));
        Assert.True(backup.Restore(target, () => true, dest.Path));
        Assert.Single(Directory.GetFiles(dest.Path, "*.bak"));
    }

    [Theory]
    [InlineData("custom-lake.json")]
    [InlineData("my-own-filename.json")]
    public void Reusing_an_equivalent_design_preserves_the_original_file_and_metadata(string filename)
    {
        using var temp = new TempFolder();
        const string theme = """
            { /* local notes */ "name":"Lake", "accent":"#99A", "other":"keep this" }
            """;
        string path = temp.File(filename, Encoding.UTF8.GetBytes(theme));
        var source = new AppSettings { Design = "custom-lake" };
        var backup = SettingsBackup.Parse(SettingsBackup.Export(source, false, temp.Path));
        var target = new AppSettings();
        Assert.True(backup.Restore(target, () => true, temp.Path));
        Assert.Equal(source.Design, target.Design);
        Assert.Equal(path, Assert.Single(Directory.GetFiles(temp.Path)));
        Assert.Equal(theme, File.ReadAllText(path));
    }

    [Fact]
    public void ChatGpt_alerts_round_trip_and_are_off_for_pre_2_10_5_profiles()
    {
        var saved = SettingsBackup.Export(new AppSettings { Notifications = true, ChatGptAlerts = true }, false);
        Assert.True(SettingsBackup.Parse(saved).Settings.ChatGptAlerts);
        var file = JsonNode.Parse(saved)!.AsObject();
        file["Settings"]!.AsObject().Remove("ChatGptAlerts");
        var old = SettingsBackup.Parse(JsonSerializer.SerializeToUtf8Bytes(file));
        Assert.True(old.Settings.Notifications);
        Assert.False(old.Settings.ChatGptAlerts);
    }

    [Fact]
    public void A_build_15_backup_leaves_new_discord_access_off()
    {
        var original = new AppSettings { DiscordCallOverlay = true, DiscordProfilePictures = true };
        var file = JsonNode.Parse(SettingsBackup.Export(original, false))!.AsObject();
        file["Settings"]!.AsObject().Remove("DiscordBackground");
        var backup = SettingsBackup.Parse(JsonSerializer.SerializeToUtf8Bytes(file));
        Assert.True(backup.Settings.DiscordCallOverlay);
        Assert.True(backup.Settings.DiscordProfilePictures);
        var restored = JsonSerializer.SerializeToNode(backup.Settings)!;
        Assert.False(restored["DiscordBackground"]?.GetValue<bool>() ?? false);
    }

    [Fact]
    public void Rejects_unknown_versions_unsafe_fields_broken_themes_and_bad_values_before_preview()
    {
        byte[] bytes = SettingsBackup.Export(new(), false);
        void Refuse(Action<JsonObject> change)
        {
            var json = JsonNode.Parse(bytes)!.AsObject();
            change(json);
            var error = Record.Exception(() => SettingsBackup.Parse(JsonSerializer.SerializeToUtf8Bytes(json)));
            Assert.True(error is JsonException or InvalidDataException);
        }
        Refuse(b => b["Version"] = 2);
        Refuse(b => b.Remove("StartAtSignIn"));
        Refuse(b => b["Settings"]!["EncryptedPing"] = "invalid");
        Refuse(b => b["Settings"]!["ReportFiles"] = new JsonObject());
        Refuse(b => b["Settings"]!["NotchPosition"] = 9);
        Refuse(b => b["Settings"]!["ExpandedScale"] = 0);
        Refuse(b => b["Settings"]!["HomeTools"] = null);
        Refuse(b => b["Settings"]!["Design"] = "custom-../../outside");
        Refuse(b => b["CustomDesign"] = new JsonObject { ["name"] = "Unexpected" });
        Assert.Throws<InvalidDataException>(() => SettingsBackup.Parse(new byte[SettingsBackup.MaxBytes + 1]));
        Assert.Throws<IOException>(() => SettingsBackup.Write(Path.Combine(Diag.Folder, "settings.json"), new(), false));
    }
}
