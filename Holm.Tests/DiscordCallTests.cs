// Modified for Holm Local by mschr703 (2026).
using System.Text.Json;
using Holm.Platform;
#if HOLM_WINDOWS_TESTS
using Holm.Platform.Windows;
#endif

namespace WinNotch.Tests;

public sealed class DiscordCallTests
{
    [Fact]
    public void The_discord_tab_is_independent_from_general_calls_and_message_previews()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{\"Calls\":true,\"DiscordPreview\":true}")!;
        Assert.False(settings.DiscordCallOverlay);
        var now = DateTime.UtcNow;
        var zoom = new SensorUse(Sensor.Microphone, "Zoom", "Zoom", now.AddMinutes(-2));
        var voice = new SensorUse(Sensor.Microphone, "Discord", "Discord", now);
        var camera = new SensorUse(Sensor.Camera, "Discord", "Discord", now);
        Assert.Null(Calls.ForNotch([voice], false, false));
        Assert.Null(Calls.ForNotch([zoom, camera], false, true));
        Assert.Same(zoom, Calls.ForNotch([voice, zoom], true, false));
        Assert.Same(voice, Calls.ForNotch([voice, zoom], true, true));
        Assert.Same(voice, Calls.ForNotch([voice, zoom], false, true));
        Assert.Same(zoom, Calls.ForNotch([zoom], true, true));
    }

    [Fact]
    public void Detachment_defaults_to_inline_and_round_trips_without_enabling_integrations()
    {
        Assert.False(new AppSettings().DiscordDetached);
        var previous = JsonSerializer.Deserialize<AppSettings>("{\"DiscordCallOverlay\":true}")!;
        Assert.False(previous.DiscordDetached);
        Assert.False(previous.DiscordCompactParticipants);
        var settings = new AppSettings { DiscordDetached = true, DiscordCompactParticipants = true };
        var restored = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(settings))!;
        Assert.True(restored.DiscordDetached);
        Assert.True(restored.DiscordCompactParticipants);
        Assert.False(restored.DiscordCallOverlay);
        Assert.False(restored.DiscordPreview);
        Assert.False(restored.Notifications);
        Assert.False(restored.Calls);
    }

    [Theory]
    [InlineData(false, false, false, null, null)]
    [InlineData(false, false, true, null, null)]
    [InlineData(false, true, false, "Discord", null)]
    [InlineData(false, true, true, null, "Discord")]
    [InlineData(true, false, false, "Zoom", null)]
    [InlineData(true, false, true, "Zoom", null)]
    [InlineData(true, true, false, "Discord", null)]
    [InlineData(true, true, true, "Zoom", "Discord")]
    public void Detaching_preserves_the_main_call_when_zoom_and_discord_overlap(
        bool calls, bool overlay, bool detached, string? mainKey, string? sideKey)
    {
        var now = DateTime.UtcNow;
        var zoom = new SensorUse(Sensor.Microphone, "Zoom", "Zoom", now.AddMinutes(-2));
        var voice = new SensorUse(Sensor.Microphone, "Discord", "Discord", now);
        var (main, side) = Calls.ForNotches([voice, zoom], calls, overlay, detached);
        Assert.Equal(mainKey, main?.Key);
        Assert.Equal(sideKey, side?.Key);
    }

    [Fact]
    public void Only_the_earliest_discord_microphone_appears_and_never_on_both_notches()
    {
        var now = DateTime.UtcNow;
        var camera = new SensorUse(Sensor.Camera, "Discord", "Discord", now.AddHours(-1));
        var regular = new SensorUse(Sensor.Microphone, "Discord", "Discord", now.AddMinutes(-2));
        var canary = new SensorUse(Sensor.Microphone, "Discord Canary", "discordcanary", now.AddMinutes(-5));
        var ptb = new SensorUse(Sensor.Microphone, "Discord PTB", "DiscordPTB", now.AddMinutes(-3));
        var zoom = new SensorUse(Sensor.Microphone, "Zoom", "Zoom", now);
        var (main, side) = Calls.ForNotches([camera, regular, canary, ptb], true, true, true);
        Assert.Null(main);
        Assert.Same(canary, side);
        Assert.Same(zoom, Calls.ForNotches([regular, canary, ptb, zoom], true, true, true).Main);
        Assert.Same(canary, Calls.ForNotches([regular, canary, ptb, zoom], true, false, true).Main);
        Assert.Null(Calls.ForNotches([camera, zoom], true, true, true).Side);
    }

    [Theory]
    [InlineData("discord", true)]
    [InlineData("DiscordPTB", true)]
    [InlineData("DiscordCanary", true)]
    [InlineData("Discord - Chrome", false)]
    [InlineData("OtherDiscord", false)]
    [InlineData("", false)]
    public void Only_desktop_clients_are_candidates(string name, bool expected) =>
        Assert.Equal(expected, Calls.IsDiscord(name));

#if HOLM_WINDOWS_TESTS
    [Theory]
    [InlineData("Spiele / Freunde", "Spiele (Sprachkanal), Anrufdauer: 5 Minuten", true)]
    [InlineData("Room / Studio", "Room (Voice Channel)", true)]
    [InlineData("Room North / Studio", "Room (Voice Channel)", false)]
    [InlineData("Room / Studio", "Room (Voice Channel) 2", false)]
    [InlineData("Raum / Studio", "Raum (Textkanal)", false)]
    [InlineData("🎙 Büro / Team", "🎙 Büro (Sprachkanal), verbunden", true)]
    [InlineData(null, "Room (Voice Channel)", false)]
    [InlineData("Room / Team", null, false)]
    public void Match_only_the_connected_voice_channel(string? panel, string? heading, bool expected) =>
        Assert.Equal(expected, WindowsDiscordCall.MatchesChannel(panel, heading));

    [Theory]
    [InlineData("voiceUser_abc clickable_abc", true)]
    [InlineData("quiet_abc voiceUser__def", true)]
    [InlineData("notvoiceUser_abc", false)]
    [InlineData("voiceUserName_abc", false)]
    [InlineData(null, false)]
    public void Module_names_match_whole_tokens_without_depending_on_build_suffixes(string? classes, bool expected) =>
        Assert.Equal(expected, WindowsDiscordCall.HasModule(classes, "voiceUser"));

    [Theory]
    [InlineData("Sam", null, "Sam", false)]
    [InlineData("Kim, speaking", null, "Kim", true)]
    [InlineData("Kaya spricht", "", "Kaya", true)]
    [InlineData("Élie", "Spricht", "Élie", true)]
    [InlineData("Lina", "not speaking", "Lina", false)]
    [InlineData("SpeakingClub", "", "SpeakingClub", false)]
    [InlineData("Sam", "muted", "Sam", false)]
    public void A_ring_requires_explicit_speaking_metadata(string name, string? status, string label, bool active)
        => Assert.Equal(new VoiceParticipant(label, active), WindowsDiscordCall.Participant(name, status));

    [Fact]
    public void No_text_fields_urls_or_control_sequences_as_display_names()
    {
        foreach (var value in new[] { null, "  ", "x\nchat", "https://example.org", new string('x', 100) })
            Assert.Null(WindowsDiscordCall.Participant(value, null));
    }

    [Theory]
    [InlineData("Mute", DiscordControl.Microphone, null, false)]
    [InlineData("Unmute", DiscordControl.Microphone, null, true)]
    [InlineData("Stummschalten", DiscordControl.Microphone, 1, true)]
    [InlineData("Deafen", DiscordControl.Audio, 0, false)]
    [InlineData("Taubheit aufheben", DiscordControl.Audio, null, true)]
    [InlineData("Ein- und Ausgabe deaktivieren", DiscordControl.Audio, 0, false)]
    [InlineData("Ein- und Ausgabe deaktivieren", DiscordControl.Audio, 1, true)]
    [InlineData("Ein- und Ausgabe aktivieren", DiscordControl.Audio, null, true)]
    [InlineData("Ein- und Ausgabe aktivieren", DiscordControl.Microphone, 0, null)]
    [InlineData("Mute", DiscordControl.Microphone, 2, null)]
    [InlineData("Mute", DiscordControl.Audio, null, null)]
    [InlineData("Mute member", DiscordControl.Microphone, null, null)]
    [InlineData("Benutzer stummschalten", DiscordControl.Microphone, null, null)]
    [InlineData("Disconnect", DiscordControl.Audio, 1, null)]
    public void Only_unambiguous_self_controls_are_accepted(string label, DiscordControl control, int? toggle, bool? expected)
        => Assert.Equal(expected, WindowsDiscordCall.ActionState(label, control, toggle));

    [Fact]
    public void A_closed_panel_does_not_read_or_invoke_anything()
    {
        var cancelled = new CancellationToken(canceled: true);
        var platform = new WindowsDiscordCall();
        Assert.Same(DiscordCallSnapshot.Empty, platform.Read("Discord", cancelled));
        Assert.Empty(platform.ReadPeople("Discord", cancelled));
        Assert.False(platform.TryToggle("Discord", DiscordControl.Audio, false, cancelled));
        Assert.False(platform.TryToggle("not-discord", DiscordControl.Microphone, false, CancellationToken.None));
    }
#endif
}
