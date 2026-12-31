// Modified for Holm Local by mschr703 (2026).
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
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"Calls\":true,\"DiscordPreview\":true}")!;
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
        Assert.False(platform.TryToggle("Discord", DiscordControl.Audio, false, cancelled));
        Assert.False(platform.TryToggle("not-discord", DiscordControl.Microphone, false, CancellationToken.None));
    }
#endif
}
