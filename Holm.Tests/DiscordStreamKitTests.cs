// Modified for Holm Local by mschr703 (2027).
#if HOLM_WINDOWS_TESTS
using System.Text.Json;
using Holm.Platform;
using Holm.Platform.Windows;

namespace WinNotch.Tests;

public sealed class DiscordStreamKitTests
{
    static readonly string Key = new string('1', 17) + "/" + new string('2', 17);
    const string Base = "https://streamkit.discord.com/overlay/voice/";

    [Fact]
    public void Widget_accepts_only_official_voice_URLs_and_discards_all_query_options()
    {
        Assert.Equal(Key, DiscordStreamKit.WidgetKey(Base + Key + "?icon=true&icon_size=32"));
        Assert.Null(DiscordStreamKit.WidgetKey(null));
        Assert.Null(DiscordStreamKit.WidgetKey(Base + Key + "/extra"));
        Assert.Null(DiscordStreamKit.WidgetKey(Base + Key + "#fragment"));
        Assert.Null(DiscordStreamKit.WidgetKey(Base.Replace("voice", "chat") + Key));
        Assert.Null(DiscordStreamKit.WidgetKey(Base.Replace(".com", ".com.example.org") + Key));
        Assert.Null(DiscordStreamKit.WidgetKey(Base.Replace("https:", "http:") + Key));
        Assert.Null(DiscordStreamKit.WidgetKey(Base + "../voice/" + Key));
        Assert.Null(DiscordStreamKit.WidgetKey(Base + "1/2"));
    }

    [Fact]
    public void A_new_member_can_speak_and_go_quiet_without_the_local_window_or_an_old_ring()
    {
        string image = Convert.ToBase64String(new byte[VoiceParticipant.AvatarSize * VoiceParticipant.AvatarSize * 4]);
        var old = new { name = "Mina", talking = false, portrait = image };
        var join = new { name = "Leo", talking = true, portrait = image };
        string json = JsonSerializer.Serialize(new[] { old, join });
        var people = DiscordStreamKit.Parse(json, true)!;
        Assert.Equal(2, people.Count);
        Assert.Equal(new VoiceParticipant("Mina", false, image), people[0]);
        Assert.Equal(new VoiceParticipant("Leo", true, image), people[1]);
        var quiet = DiscordStreamKit.Parse(json.Replace("true", "false"), true)!;
        Assert.All(quiet, member => Assert.False(member.Speaking));
        Assert.All(DiscordStreamKit.Parse(json, false)!, member => Assert.Null(member.AvatarBgra));
        Assert.Empty(DiscordStreamKit.Parse("[]", true)!);
    }

    [Fact]
    public void Malformed_widget_messages_are_not_displayed()
    {
        Assert.Null(DiscordStreamKit.Parse("{", true));
        Assert.Null(DiscordStreamKit.Parse("""[{"name":"Sam","talking":1}]""", true));
        Assert.Null(DiscordStreamKit.Parse("""[{"name":"https://example.com","talking":true}]""", true));
        Assert.Null(DiscordStreamKit.Parse("""[{"name":" ","talking":true}]""", true));
        var invalid = DiscordStreamKit.Parse("""[{"name":"Mina","talking":false,"portrait":"not-raw"}]""", true);
        Assert.Null(Assert.Single(invalid!).AvatarBgra);
        var crowd = Enumerable.Range(1, 65).Select(i => new { name = "Person" + i, talking = false });
        Assert.Null(DiscordStreamKit.Parse(JsonSerializer.Serialize(crowd), true));
    }
}
#endif
