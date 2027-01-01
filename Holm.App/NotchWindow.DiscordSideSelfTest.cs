// Modified for Holm Local by mschr703 (2027).
using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    async Task CheckDetachedDiscordAsync(string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }
        void Toggle()
        {
            var menu = new MenuItem();
            FillPositionMenu(menu);
            var option = (MenuItem)menu.Items[5]!;
            Check(option.IsChecked == _settings.DiscordDetached, "Stale detach menu.");
            option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        async Task Picture(string name)
        {
            ApplyState(animate: false);
            var side = _discordNotch ?? throw new InvalidOperationException("No second notch.");
            await Task.Delay(130);
            FreezeForPicture();
            side.UpdateLayout();
            // The first participant row creates a ScrollViewer template. Its final
            // height can reach the native window on the following layout pass.
            for (int frame = 0; frame < 24; frame++)
            {
                var previous = side.Placement;
                await Task.Delay(25);
                side.UpdateLayout();
                if (previous == side.Placement &&
                    Math.Abs(side.ClientSize.Width * side.RenderScaling - previous.Width) <= 2 &&
                    side.ClientSize.Height * side.RenderScaling >= previous.Height - 2 &&
                    Math.Abs(side.Position.X - previous.Left) <= 2 && Math.Abs(side.Position.Y - previous.Top) <= 2) break;
            }
            side.SetDuration("12:48");
            side.UpdateLayout();
            CheckNotchWidth();
            var p = side.Placement;
            var bounds = ChosenScreen()!.Bounds;
            int x = side.Position.X, y = side.Position.Y;
            Check(side.IsVisible && !side.ShowActivated && !side.ShowInTaskbar && _voiceSession == null,
                "The second notch took focus or started a live session.");
            Check(ReferenceEquals(side.Backdrop.Background, _backdrop.Background) && side.Backdrop.IsVisible,
                "The second notch lost the main theme.");
            Check(Math.Abs(p.Left - x) <= 2 && Math.Abs(p.Top - y) <= 2 &&
                x >= bounds.X - 1 && x + p.Width <= bounds.Right + 1 &&
                y >= bounds.Y - 1 && y + p.Height <= bounds.Bottom + 1, "Second notch left the monitor.");
            var a = _backdrop.TranslatePoint(default, this)!.Value;
            var b = _backdrop.TranslatePoint(new Point(_backdrop.Width, _backdrop.Height), this)!.Value;
            Check(x + p.Width <= Position.X + a.X * RenderScaling + 1 ||
                x >= Position.X + b.X * RenderScaling - 1 || y >= Position.Y + b.Y * RenderScaling - 1,
                "The two notches overlapped.");
            Check(Math.Abs(side.ClientSize.Width * side.RenderScaling - p.Width) <= 2 &&
                side.ClientSize.Height * side.RenderScaling >= p.Height - 2,
                $"Second window clipped {name}: {side.ClientSize} at {side.RenderScaling}, bounds {side.Bounds} requested {side.Width}x{side.Height}, wanted {p}.");
            if (_sideOpen)
                foreach (var button in new[] { _voiceMic, _voiceAudio })
                {
                    var end = button.TranslatePoint(new Point(button.Bounds.Width, button.Bounds.Height), side.Shape);
                    Check(end.HasValue && end.Value.X <= side.Shape.Width - MaxEar && end.Value.Y <= side.Shape.Height - 8,
                        "A call control was cut off in " + name);
                }
            var view = (Control)side.Content!;
            var size = new PixelSize((int)Math.Ceiling(view.Bounds.Width * 2), (int)Math.Ceiling(view.Bounds.Height * 2));
            using var bitmap = new RenderTargetBitmap(size, new Vector(192, 192));
            bitmap.Render(view);
            bitmap.Save(Path.Combine(folder, name + ".png"), new PngBitmapEncoderOptions());
        }

        bool animations = _settings.Animations, calls = _settings.Calls;
        var position = _settings.NotchPosition;
        var oldSensors = _allSensors;
        var oldInfo = _info;
        _settings.Animations = _settings.Calls = false;
        SetNotchPosition(null);
        Toggle();
        Check(_settings.DiscordDetached && !_settings.DiscordCallOverlay && !_settings.DiscordPreview &&
            _discordNotch == null, "Detaching should not start a Discord feature.");
        _settings.DiscordCallOverlay = true;
        _info = new MediaInfo { IsPlaying = true, Title = "Field recordings", Artist = "Local player", App = "Player" };
        RefreshMediaUi();
        var now = DateTime.UtcNow;
        var discord = new SensorUse(Sensor.Microphone, "Discord", "Discord", now.AddSeconds(-768));
        _allSensors = [discord];
        ShowPrivacy();
        await Picture("side");
        Check(_state == NotchState.Media && _call == null && _sideCall == discord && !_voiceToolBtn.IsVisible &&
            !_discordNotch!.Placement.OnLeft && !_voiceOpen && _callTick.IsEnabled,
            $"Discord replaced the player ({_state}, main={_call != null}, side={_sideCall == discord}, tool={_voiceToolBtn.IsVisible}, left={_discordNotch?.Placement.OnLeft}, voice={_voiceOpen}, clock={_callTick.IsEnabled}).");
        void Compact()
        {
            var menu = new MenuItem();
            FillPositionMenu(menu);
            var option = (MenuItem)menu.Items[6]!;
            Check(option.IsEnabled && option.IsChecked == _settings.DiscordCompactParticipants, "Stale compact menu.");
            option.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }
        void Roster(params VoiceParticipant[] participants)
        {
            Check(CompactVoice && _voiceSource == discord && !_voiceOpen && _voiceSession == null,
                "The compact view started controls or lacked consent.");
            _voiceState = new(participants, null, null);
            SyncDiscordNotch();
        }
        var small = _discordNotch!;
        Check(_voiceSource == null && !CompactVoice, "The timer alone started a participant session.");
        Check(small.CompactBadge.IsVisible, "The timer lost its Discord badge.");
        Compact();
        string photo = SampleVoicePicture();
        Roster(new VoiceParticipant("Mina", false, new string('!', photo.Length)));
        CheckVoiceAvatar(small.Participants.Children[0], speaking: false, picture: false);
        Roster(new VoiceParticipant("Mina", false, photo));
        await Picture("side-solo");
        var face = CheckVoiceAvatar(small.Participants.Children[0], speaking: false, picture: true);
        Check(!small.CompactBadge.IsVisible && small.Participants.Children.Count == 1 && small.Shape.Height == 32 &&
            !small.Overflow.IsVisible && _voicePeople.Children.Count == 0, "Solo compact view missing.");
        SetSideOpen(true);
        Check(face.Background is not ImageBrush, "The compact portrait survived a change of view.");
        foreach (var (suffix, muted, deaf) in new[] { ("", false, false), ("-muted", true, false), ("-deafened", true, true) })
        {
            RenderVoice(new([new("Mina", false, photo)], muted, deaf));
            await Picture("side-solo-open" + suffix);
            Check(!small.ExpandedBadge.IsVisible, "The expanded roster still has a Discord badge.");
            CheckVoiceAvatar(_voicePeople.Children[0], speaking: false, picture: true);
        }
        SetSideOpen(false);
        Roster(new VoiceParticipant("Mina", true, photo));
        await Picture("side-solo-speaking");
        CheckVoiceAvatar(small.Participants.Children[0], speaking: true, picture: true);
        Roster(new("Mina", false, photo), new("Jona", true), new("Leo", false), new("Sam", false));
        await Picture("side-people");
        CheckVoiceAvatar(small.Participants.Children[0], speaking: false, picture: true);
        CheckVoiceAvatar(small.Participants.Children[1], speaking: true, picture: false);
        Check(small.Participants.Children.Count == 4 && small.Participants.Children[1].Tag is VoiceParticipant { Speaking: true } &&
            !_voiceMic.IsEnabled && !_voiceAudio.IsEnabled, "Missing speaker or active controls in the compact row.");
        Roster(new("Mina", false, photo), new("Jona", false), new("Leo", false), new("Sam", true));
        await Picture("side-people-other");
        CheckVoiceAvatar(small.Participants.Children[1], speaking: false, picture: false);
        Roster(new("Mina", false, photo), new("Jona", false), new("Leo", false), new("Sam", false),
            new("Jay", false), new("Lina", false), new("Toni", true));
        await Picture("side-overflow");
        Check(small.Participants.Children.Count == 5 && small.Overflow.IsVisible && small.Overflow.Text == "+2" &&
            small.Participants.Children[4].Tag is VoiceParticipant { Speaking: true }, "Overflow hid the speaker.");
        SetSideOpen(true);
        Check(_voiceOpen && _voicePeople.Children.Count == 7 && !small.Participants.IsVisible, "Hover lost the roster.");
        SetSideOpen(false);
        Check(CompactVoice && _voicePeople.Children.Count == 0 && small.Participants.Children.Count == 5,
            "The compact row did not return after hover.");
        _hiddenForFullscreen = true;
        ApplyState(animate: false);
        Check(_voiceSource == null && _voiceState.People.Count == 0 && small.Participants.Children.Count == 0,
            "Fullscreen retained the compact roster.");
        _hiddenForFullscreen = false;
        ApplyState(animate: false);
        Roster(new VoiceParticipant("Mina", true));
        Compact();
        Check(_voiceSource == null && _voiceState.People.Count == 0 && !_discordNotch!.Participants.IsVisible,
            "Opting out retained the compact roster.");
        SetSideOpen(true);
        await Picture("side-fallback");
        Check(_discordNotch!.ExpandedBadge.IsVisible, "Discord badge missing when no roster is available.");
        Check(!_voiceMic.IsEnabled && !_voiceAudio.IsEnabled && _voiceHost.Child == null &&
            !_voiceHost.IsVisible && _voiceOpen, "Unavailable voice controls or duplicate host.");
        // Simulate a single frame of an album change, without loading a real cover.
        var oldBrush = _artFront.Background;
        double oldOpacity = _artFront.Opacity;
        _artFront.Background = Look.Ink;
        _artFront.Opacity = 0.42;
        Check(_discordNotch!.Backdrop.Children.OfType<Border>().Any(layer =>
            ReferenceEquals(layer.Background, _artFront.Background) && layer.Opacity == _artFront.Opacity),
            "The detached background did not follow the cover fade.");
        _artFront.Opacity = oldOpacity;
        _artFront.Background = oldBrush;
        VoiceParticipant[] people = [new("Mina", false, photo), new("Jona", true), new("Leo", false), new("Sam", false)];
        foreach (bool other in new[] { false, true })
        {
            people[1] = new("Jona", !other);
            people[3] = new("Sam", other);
            foreach (var (suffix, muted, deaf) in new[] { ("", false, false), ("-muted", true, false), ("-deafened", true, true) })
            {
                RenderVoice(new([.. people], muted, deaf));
                await Picture((other ? "side-other" : "side-open") + suffix);
                Check(_voiceMic.IsEnabled == !deaf && _voiceAudio.IsEnabled && _voicePeople.Children.Count == 4,
                    "The detached controls lost their state.");
            }
        }
        SetExtra(Extra.Notifications, true);
        _notificationAccess = NotificationAccess.Allowed;
        _settings.DiscordPreview = true;
        var alert = new SystemNotification("Discord", "Lina", "Bist du gleich im Call?", DateTimeOffset.UtcNow);
        AddNotice(alert);
        Check(_sideOpen && _sideNotice == null && !_peekActive, "An alert covered the call controls.");
        SetExpanded(true);
        ShowTool(Tool.Calculator);
        await Picture("side-with-tool");
        Check(_state == NotchState.Expanded && _tool == Tool.Calculator && _voiceOpen &&
            _voicePeople.Children.Count == 4, "Opening another tool closed the second notch.");
        SetExpanded(false);
        SetNotchPosition(1);
        await Picture("side-right");
        Check(_discordNotch!.Placement.OnLeft && _voiceOpen, "The side notch did not switch sides.");
        await CheckVoiceActionsAsync();
        Check(!_voiceOpen && _voicePeople.Children.Count == 0 && _voiceHost.Child == _voicePage, "Stale call content.");
        SetNotchPosition(0);
        AddNotice(alert);
        await Picture("side-notice");
        Check(!_discordNotch!.Placement.OnLeft, $"Detached preview stayed on the left at {Position} with {_discordNotch.Placement}.");
        Check(_sideNotice != null && _sideExpiry.IsEnabled, "Missing detached preview or expiry timer.");
        Check(!_peekActive && _state == NotchState.Media, $"A detached preview displaced the player with {_state}.");
        ClearDiscordSideNotice();
        Check(_discordNotch != null && _sideNotice == null && !_sideExpiry.IsEnabled, "The timer did not return.");
        _settings.Calls = true;
        var zoom = new SensorUse(Sensor.Microphone, "Zoom", "Zoom", now.AddSeconds(-43));
        _allSensors = [discord, zoom];
        ShowPrivacy();
        Check(_call == zoom && _sideCall == discord && _callRow.IsVisible, "A second call was lost.");
        SetSideOpen(true);
        RenderVoice(new(people, false, false));
        _hiddenForFullscreen = true;
        ApplyState(animate: false);
        Check(_discordNotch == null && _voicePeople.Children.Count == 0 && !_sideOpen, "Fullscreen retained voice data.");
        _hiddenForFullscreen = false;
        ApplyState(animate: false);
        Check(_discordNotch != null && !_sideOpen, "Fullscreen restored member names.");
        Toggle();
        Check(_call == discord && _discordNotch == null && _voiceToolBtn.IsVisible && !_peekActive, "Reattaching lost the call.");
        SetExpanded(true);
        Check(_voiceOpen && _voiceHost.Child == _voicePage && _voiceHost.IsVisible, "Inline tab did not recover.");
        Toggle();
        Check(_sideCall == discord && _call == zoom && !_voiceOpen && !_voiceToolBtn.IsVisible, "Inline tab stayed open.");
        SetExpanded(false);
        _settings.Calls = _settings.DiscordCallOverlay = false;
        _allSensors = [];
        ShowPrivacy();
        Check(_discordNotch == null && !_callTick.IsEnabled, "A detached call survived opt-out.");
        _settings.MutePopOuts = true;
        AddNotice(alert);
        Check(_discordNotch == null, "Muted alert opened a second notch.");
        _settings.MutePopOuts = false;
        AddNotice(alert);
        Check(_sideNotice != null, "A separate preview required microphone access.");
        SetExtra(Extra.Notifications, false);
        Check(_discordNotch == null && _sideNotice == null && !_sideExpiry.IsEnabled, "Revocation retained message text.");
        _settings.DiscordPreview = false;
        _settings.DiscordCallOverlay = true;
        await CheckDiscordMotionAsync(discord);
        _settings.DiscordCallOverlay = false;
        Toggle();
        _settings.Calls = calls;
        _allSensors = oldSensors;
        _info = oldInfo;
        RefreshMediaUi();
        ShowPrivacy();
        SetNotchPosition(position);
        ApplyState(animate: false);
        _settings.Animations = animations;
    }

    async Task CheckDiscordMotionAsync(SensorUse discord)
    {
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }
        void Call(bool joined)
        {
            _allSensors = joined ? [discord] : [];
            ShowPrivacy();
            SyncDiscordNotch(); // A second sync must not restart or discard an exit.
        }
        bool compact = _settings.DiscordCompactParticipants;
        _settings.DiscordCompactParticipants = _settings.Animations = true;
        Call(true);
        var side = _discordNotch ?? throw new InvalidOperationException("No joining notch.");
        var key = (side, "presence");
        Check(side.Shape.Opacity == 0 && _tweens.ContainsKey(key), "The first frame flashed at full size.");
        _voiceState = new([new("Mina", true, SampleVoicePicture())], null, null);
        var enter = _tweens[key];
        SyncDiscordNotch();
        Check(_tweens[key] == enter && side.Participants.Children.Count == 1, "A portrait replayed the entrance.");
        enter.Set(1);
        Call(false);
        Check(side.Leaving && !side.Shape.IsHitTestVisible && side.Participants.Children.Count == 0 &&
            _voiceSource == null && _voiceState.People.Count == 0, "A departing call retained a participant or input.");
        var exit = _tweens[key];
        exit.Set(0.5);
        var partial = side.Shape.Clip!.Bounds;
        Call(true);
        Check(_discordNotch == side && !side.Leaving && side.Shape.IsHitTestVisible &&
            side.Shape.Clip!.Bounds == partial && _tweens[key] != exit, "Rejoining jumped or duplicated the notch.");
        exit.Done!();
        Check(_discordNotch == side, "The old exit closed a new call.");
        SetSideOpen(true);
        var expanded = side.Placement;
        Call(false);
        Check(side.Leaving && !_sideOpen && !_voiceOpen && _voiceHost.Child == _voicePage &&
            side.Placement == expanded, "An expanded call flashed its timer on exit.");
        Call(true);
        Check(side.FinishingFold && side.Placement == expanded, "A rejoin abruptly resized the expanded notch.");
        for (int i = 0; i < 80 && side.Leaving; i++) await Task.Delay(25);
        Check(_discordNotch == side && !side.Leaving && !side.Expanded, "A rejoin lost the call.");
        Call(false);
        for (int i = 0; i < 80 && _discordNotch != null; i++) await Task.Delay(25);
        Check(_discordNotch == null && !_tweens.ContainsKey(key) && !side.IsVisible, "The exit never finished.");

        Call(true);
        Call(false);
        _settings.Animations = false;
        SyncDiscordNotch();
        Check(_discordNotch == null, "Switching off animations retained the exit.");
        _settings.DiscordCompactParticipants = compact;
    }
}
