// Modified for Holm Local by mschr703 (2026).
#if HOLM_WINDOWS_TESTS
using System.Globalization;
using Holm.Platform.Windows;

namespace WinNotch.Tests;

public sealed class DiscordChannelTests
{
    const string Anchor = "Raum / Beispiel", Prefix = "https://discord.com/channels/";
    static readonly string Guild = new('1', 18), Channel = new('2', 19);
    static readonly string Key = Guild + "/" + Channel;

    [Theory]
    [InlineData("discord.com")]
    [InlineData("discordapp.com")]
    [InlineData("PTB.discord.com")]
    [InlineData("canary.discord.com")]
    [InlineData("ptb.discordapp.com")]
    [InlineData("canary.discordapp.com")]
    public void Read_only_a_server_channel_from_a_recognized_https_link(string host)
    {
        Assert.Equal(Key, DiscordVoiceChannel.Parse("https://" + host + "/channels/" + Key));
        Assert.True(DiscordVoiceChannel.Valid(Key));
        Assert.True(DiscordVoiceChannel.Valid(new string('3', 15) + "/" + ulong.MaxValue.ToString(CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void Reject_personal_messages_malformed_ids_and_ambiguous_routes()
    {
        foreach (var invalid in new string?[] { null, "", Guild, Guild + "/", "@me/" + Channel, Key + "/" + Channel,
            Guild + "//" + Channel, Guild + "%2f" + Channel, Key + "/", Key + "?x", Key + "#", Key + "\n",
            "+" + Key, "0" + Key, " " + Key, Guild + "/0" + Channel, new string('8', 14) + "/" + Channel,
            new string('9', 20) + "/" + Channel, Guild + "/" + new string('１', 18) })
        {
            Assert.False(DiscordVoiceChannel.Valid(invalid));
            Assert.Null(DiscordVoiceChannel.Parse(Prefix + invalid));
        }
        foreach (var invalid in new string?[] { null, Key, "http://discord.com", "https://discord.com.example",
            "https://example@discord.com", "https://discord.com@unknown", "https://discord.com:443",
            "https://discord.com/..", "https://example.discord.com", "https://discord.com\\." })
            Assert.Null(DiscordVoiceChannel.Parse(invalid + "/channels/" + Key));
    }

    [Fact]
    public void Direct_link_precedes_the_sidebar_and_association_while_reporting_the_label_once()
    {
        var seen = new List<string>();
        string? Association(string label) { seen.Add(label); return Channel + "/" + Guild; }
        Assert.Equal(Key, DiscordVoiceChannel.Resolve(Anchor, Prefix + Key,
            _ => throw new InvalidOperationException(), Association, default));
        Assert.Equal(Anchor, Assert.Single(seen));
        Assert.Equal(Key, DiscordVoiceChannel.Resolve(Anchor, null,
            server => (false, server == "Beispiel" ? Prefix + Key : null), Association, default));
        Assert.Equal(2, seen.Count);
        Assert.Equal(Key, DiscordVoiceChannel.Resolve("Raum", Prefix + Key,
            _ => throw new InvalidOperationException(), Association, default));
        Assert.Equal("Raum", seen[^1]);
    }

    [Fact]
    public void Only_use_an_explicit_association_for_missing_links_and_a_unique_connection()
    {
        int called = 0;
        string? Resolve(string? href = null, bool ambiguous = false, string? candidate = null) =>
            DiscordVoiceChannel.Resolve(Anchor, href, _ => (ambiguous, candidate), _ => { called++; return Key; }, default);
        Assert.Equal(Key, Resolve());
        Assert.Equal(Key, Resolve("", false, ""));
        Assert.Equal(2, called);
        Assert.Null(Resolve(ambiguous: true));
        Assert.Null(Resolve("https://example.org"));
        Assert.Null(Resolve(candidate: Prefix + "@me/" + Channel));
        Assert.Equal(2, called);
        Assert.Null(DiscordVoiceChannel.Resolve(Anchor, null, _ => default, _ => Prefix + Key, default));
        Assert.Null(DiscordVoiceChannel.Resolve(Anchor, null, _ => default, null, default));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Raum")]
    [InlineData("Raum / ")]
    [InlineData(" / Beispiel")]
    [InlineData("Raum / Beispiel / Zweite")]
    [InlineData("Raum / Beispiel\n")]
    [InlineData("https://example.org / Beispiel")]
    public void Do_not_link_unqualified_or_ambiguous_labels(string label)
    {
        Assert.Null(DiscordVoiceChannel.Resolve(label, null, _ => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException(), default));
    }

    [Fact]
    public void A_closed_view_never_touches_automation_or_a_link_callback()
    {
        var cancelled = new CancellationToken(true);
        Assert.Null(DiscordVoiceChannel.Active(null!, null!, null, cancelled, _ => throw new InvalidOperationException()));
        Assert.Null(DiscordVoiceChannel.Resolve(Anchor, Prefix + Key, _ => throw new InvalidOperationException(),
            _ => throw new InvalidOperationException(), cancelled));
    }
}
#endif
