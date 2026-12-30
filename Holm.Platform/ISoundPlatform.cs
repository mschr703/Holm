// Modified for Holm Local by mschr703 (2026).
namespace Holm.Platform;

/// <summary>
/// Play the system alarm when a timer or reminder is due.
/// </summary>
public interface ISoundPlatform
{
    /// <summary>The system's alarm sound (Windows: Media\Alarm01.wav, else the exclamation sound; Linux: the sound theme's alarm).</summary>
    void PlayAlarm();
}

public sealed class NoSoundPlatform : ISoundPlatform
{
    public void PlayAlarm() { }
}
