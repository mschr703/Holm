// Modified for Holm Local by mschr703 (2026).
using System;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Media;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    // A small sunset over mountains, generated without any account or network data.
    static string SampleVoicePicture()
    {
        const int size = VoiceParticipant.AvatarSize;
        var pixels = new byte[size * size * 4];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            int dx = x - 19, dy = y - 11;
            int rgb = y < 5 ? 0x8054CA : y < 10 ? 0xDF6FA9 : y < 16 ? 0xFF9072 : 0xFFBF7A;
            if (dx * dx + dy * dy <= 30) rgb = 0xFFF9B1;
            if (y >= 12 + Math.Abs(x - 7) || y >= 14 + Math.Abs(x - 27)) rgb = 0x7555A5;
            if (y >= 21) rgb = y < 24 && x > 12 && x < 23 ? 0xFFB36C : 0x627ADF;
            if (y >= 17 + x / 2 || y >= 33 - x / 2) rgb = 0x26245C;
            int p = (y * size + x) * 4;
            pixels[p] = (byte)(rgb & 255);
            pixels[p + 1] = (byte)((rgb >> 8) & 255);
            pixels[p + 2] = (byte)(rgb >> 16);
            pixels[p + 3] = 255;
        }
        return Convert.ToBase64String(pixels);
    }

    static VoiceFace CheckVoiceAvatar(Control control, bool speaking, bool picture)
    {
        var avatar = (Border)(control is StackPanel cell ? cell.Children[0] : control);
        var ring = (Border)avatar.Child!;
        var face = (VoiceFace)ring.Child!;
        if (speaking != (ring.BorderThickness.Left > 0) || speaking != (ring.BorderBrush != null) ||
            speaking != (avatar.Background is ISolidColorBrush glow && glow.Color.A > 0))
            throw new InvalidOperationException("A speaker ring or glow disagreed with the call state.");
        if (picture != (face.Background is ImageBrush) || picture == face.Child!.IsVisible ||
            face.CornerRadius.TopLeft != face.Width / 2 || face.Height != face.Width)
            throw new InvalidOperationException("The avatar lost its circular photo or initials fallback.");
        return face;
    }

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
            _callRow.IsVisible || _voiceOpen || _voiceSession != null)
            throw new InvalidOperationException("Discord did not select the compact call or opened the tab early.");
        SetExpanded(true);
        if (_tool != Tool.DiscordCall || !_voiceOpen || !_voiceHost.IsVisible || !_voiceFallback.IsVisible ||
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
        VoiceParticipant[] people = [new("Mina", false, SampleVoicePicture()), new("Jona", true), new("Leo", false), new("Sam", false)];
        RenderVoice(new(people, false, false));
        Picture("voice");
        var photo = CheckVoiceAvatar(_voicePeople.Children[0], speaking: false, picture: true);
        CheckVoiceAvatar(_voicePeople.Children[1], speaking: true, picture: false);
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
        if (photo != CheckVoiceAvatar(_voicePeople.Children[0], speaking: false, picture: true))
            throw new InvalidOperationException("A speaker change rebuilt an unrelated profile picture.");
        CheckVoiceAvatar(_voicePeople.Children[1], speaking: false, picture: false);
        if (_voicePeople.Children[1] == speaker) throw new InvalidOperationException("The speaking indicator did not move.");
        RenderVoice(new(other, true, false));
        Picture("voice-other-muted");
        RenderVoice(new(other, true, true));
        Picture("voice-other-deafened");
        RenderVoice(new(Enumerable.Range(1, 13).Select(i => new VoiceParticipant(new string('W', 48) + i, false)).ToArray(), null, null));
        if (photo.Background is ImageBrush) throw new InvalidOperationException("A removed avatar retained its picture.");
        ApplyState(animate: false);
        FreezeForPicture();
        if (_voiceScroller.Bounds.Height > 187 || _voiceMic.IsEnabled || _voiceAudio.IsEnabled)
            throw new InvalidOperationException("Large channels must scroll and unavailable controls must be disabled.");
        void CheckClosed()
        {
            if (_voicePeople.Children.Count != 0 || _voiceOpen || _voiceSession != null || _voiceState.People.Count != 0)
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
