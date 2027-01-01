// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Threading;

namespace Holm.Platform;

/// <summary>AvatarBgra is an optional in-memory square of opaque BGRA pixels in base64.
/// A value type comparison avoids rebuilding the UI when polling an unchanged picture.</summary>
public sealed record VoiceParticipant(string Name, bool Speaking, string? AvatarBgra = null)
{
    public const int AvatarSize = 32;
    public override string ToString() => $"VoiceParticipant (speaking={Speaking}, picture={AvatarBgra != null})";
}
public enum DiscordControl { Microphone, Audio }

/// <summary>Short-lived identity of the verified connected channel. Never logged or exported.</summary>
public sealed record DiscordChannel(string Label, string? Key)
{
    public override string ToString() => "Discord voice channel";
}

public interface IDiscordVoiceOverlay : IDisposable
{
    void Start(string key);
}

/// <summary>Null means the control could not be identified. Never infer one state from the other.</summary>
public sealed record DiscordCallSnapshot(IReadOnlyList<VoiceParticipant> People, bool? Muted, bool? Deafened)
{
    public static DiscordCallSnapshot Empty { get; } = new([], null, null);
}

/// <summary>Used only for a visible, opted-in call view. All names are transient.</summary>
public interface IDiscordCallPlatform
{
    /// <summary>Return a reader with an in-memory portrait cache for one visible call.</summary>
    IDiscordCallPlatform WithProfilePictures() => this;
    DiscordChannel? ReadChannel(string app, CancellationToken token) => null;
    string? ParseWidget(string? url) => null;
    IDiscordVoiceOverlay? CreateOverlay(bool pictures, Action<IReadOnlyList<VoiceParticipant>> changed) => null;
    DiscordCallSnapshot Read(string app, CancellationToken token);
    IReadOnlyList<VoiceParticipant> ReadPeople(string app, CancellationToken token) => [];
    bool TryToggle(string app, DiscordControl control, bool expected, CancellationToken token);
}
