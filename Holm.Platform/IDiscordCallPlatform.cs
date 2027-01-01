// Modified for Holm Local by mschr703 (2026).
using System.Collections.Generic;
using System.Threading;

namespace Holm.Platform;

public sealed record VoiceParticipant(string Name, bool Speaking);
public enum DiscordControl { Microphone, Audio }

/// <summary>Null means the control could not be identified. Never infer one state from the other.</summary>
public sealed record DiscordCallSnapshot(IReadOnlyList<VoiceParticipant> People, bool? Muted, bool? Deafened)
{
    public static DiscordCallSnapshot Empty { get; } = new([], null, null);
}

/// <summary>Used only for a visible, opted-in call view. All names are transient.</summary>
public interface IDiscordCallPlatform
{
    DiscordCallSnapshot Read(string app, CancellationToken token);
    IReadOnlyList<VoiceParticipant> ReadPeople(string app, CancellationToken token) => [];
    bool TryToggle(string app, DiscordControl control, bool expected, CancellationToken token);
}
