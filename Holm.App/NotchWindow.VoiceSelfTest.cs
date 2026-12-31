// Modified for Holm Local by mschr703 (2026).
using System;
using System.IO;
using System.Linq;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    void CheckVoiceTab(string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        bool animate = _settings.Animations, calls = _settings.Calls, overlay = _settings.DiscordCallOverlay;
        var sensors = _allSensors;
        var position = _settings.NotchPosition;
        _settings.Animations = _settings.Calls = false;
        _settings.DiscordCallOverlay = true;
        SetNotchPosition(1);
        _allSensors = [new SensorUse(Sensor.Microphone, "Discord", "Discord", DateTime.UtcNow.AddSeconds(-86))];
        ShowPrivacy();
        ApplyState(animate: false);
        if (_state != NotchState.Call || !_voiceToolBtn.IsVisible || _voiceToolBtn != _toolBar.Children[0] ||
            _callRow.IsVisible || _voiceWash.IsVisible || _voiceSession != null)
            throw new InvalidOperationException("Discord did not select the compact call or opened the tab early.");
        SetExpanded(true);
        if (_tool != Tool.DiscordCall || !_voiceWash.IsVisible || !_voiceFallback.IsVisible ||
            _voiceMic.IsEnabled || _voiceAudio.IsEnabled || _voiceSession != null)
            throw new InvalidOperationException("Inaccessible call controls must stay disabled.");
        void Picture(string name)
        {
            ApplyState(animate: false);
            FreezeForPicture();
            CheckNotchWidth();
            Snapshot(Path.Combine(folder, name + ".png"));
        }
        Picture("voice-fallback");
        VoiceParticipant[] people = [new("Mina", false), new("Jona", true), new("Leo", false), new("Sam", false)];
        RenderVoice(new(people, false, false));
        Picture("voice");
        if (!_voicePage.IsVisible || _voiceFallback.IsVisible || _voicePeople.Children.Count != 4 ||
            !_voiceMic.IsEnabled || !_voiceAudio.IsEnabled || _voiceMicText.Text != L10n.T("Mute"))
            throw new InvalidOperationException("Missing call members or controls.");
        RenderVoice(new(people, true, false));
        Picture("voice-muted");
        if (_voiceMicText.Text != L10n.T("Unmute")) throw new InvalidOperationException("Missing unmute action.");
        RenderVoice(new(people, true, true));
        Picture("voice-deafened");
        if (_voiceMic.IsEnabled || !_voiceAudio.IsEnabled || _voiceAudioText.Text != L10n.T("Undeafen"))
            throw new InvalidOperationException("Deafen state must leave the restore action available.");
        var speaker = _voicePeople.Children[1];
        var other = people.Select((p, i) => p with { Speaking = i == 3 }).ToArray();
        RenderVoice(new(other, false, false));
        Picture("voice-other");
        if (_voicePeople.Children[1] == speaker) throw new InvalidOperationException("The speaking indicator did not move.");
        RenderVoice(new(other, true, false));
        Picture("voice-other-muted");
        RenderVoice(new(other, true, true));
        Picture("voice-other-deafened");
        RenderVoice(new(Enumerable.Range(1, 13).Select(i => new VoiceParticipant(new string('W', 48) + i, false)).ToArray(), null, null));
        ApplyState(animate: false);
        FreezeForPicture();
        if (_voiceScroller.Bounds.Height > 187 || _voiceMic.IsEnabled || _voiceAudio.IsEnabled)
            throw new InvalidOperationException("Large channels must scroll and unavailable controls must be disabled.");
        void CheckClosed()
        {
            if (_voicePeople.Children.Count != 0 || _voiceWash.IsVisible || _voiceSession != null || _voiceState.People.Count != 0)
                throw new InvalidOperationException("A closed voice tab kept member information.");
        }
        ToggleTool(Tool.DiscordCall);
        CheckClosed();
        ToggleTool(Tool.DiscordCall);
        RenderVoice(new(people, false, false));
        SetExpanded(false);
        CheckClosed();
        SetExpanded(true);
        RenderVoice(new(people, false, false));
        _settings.DiscordCallOverlay = false;
        ShowPrivacy();
        CheckClosed();
        if (_voiceToolBtn.IsVisible || _call != null || _tool == Tool.DiscordCall)
            throw new InvalidOperationException("A disabled call was still shown.");
        SetExpanded(false);
        _allSensors = sensors;
        _settings.Calls = calls;
        _settings.DiscordCallOverlay = overlay;
        ShowPrivacy();
        SetNotchPosition(position);
        _settings.Animations = animate;
    }
}
