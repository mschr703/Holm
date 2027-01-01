// Modified for Holm Local by mschr703 (2026).
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    async Task CheckEdgePlacementAsync(string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        var preset = new MenuItem();
        var previous = _settings.NotchPosition;
        bool drag = _settings.Draggable;
        // Allow X11 to acknowledge the preceding width test before checking the real visual bounds.
        await Task.Delay(180);
        void Select(int index, double? expected)
        {
            FillPositionMenu(preset);
            ((MenuItem)preset.Items[index]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            FillPositionMenu(preset);
            if (_settings.NotchPosition != expected || !((MenuItem)preset.Items[index]!).IsChecked || _settings.Draggable != drag)
                throw new InvalidOperationException("The selected preset changed the drag switch or was not saved.");
        }
        foreach (int side in new[] { 0, 1 })
        {
            Select(side * 2, side);
            foreach (bool open in new[] { false, true })
            {
                _hovered = open;
                ApplyState(animate: true);
                for (int frame = 0; _motionRunning && frame < 240; frame++)
                {
                    StepShape(_motionLastTick + Stopwatch.Frequency / 60);
                    UpdateLayout();
                    CheckNotchWidth();
                }
                ApplyState(animate: false);
                FreezeForPicture();
                CheckNotchWidth();
                var point = _backdrop.TranslatePoint(new Point(side * _backdrop.Width, 0), this);
                if (point == null || Math.Abs(point.Value.X - side * ClientSize.Width) * RenderScaling > 3)
                    throw new InvalidOperationException("The transparent window margin blocks an edge position.");
                if (side == 1) Snapshot(Path.Combine(folder, open ? "right-open.png" : "right.png"));
            }
        }
        Select(1, null);
        if (_positionShift.X != 0) throw new InvalidOperationException("Reset did not centre the notch.");
        var dragItem = (MenuItem)preset.Items[4]!;
        dragItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (_settings.Draggable == drag) throw new InvalidOperationException("Drag menu item did not toggle.");
        dragItem.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if (_settings.Draggable != drag) throw new InvalidOperationException("Drag menu item did not reset.");
        SetNotchPosition(previous);
        ApplyState(animate: false);
    }

    void CheckChatGptAlerts(string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        void Check(bool ok, string detail)
        {
            if (!ok) throw new InvalidOperationException(detail);
        }
        bool animate = _settings.Animations;
        _settings.Animations = false;
        SetExtra(Extra.Notifications, true);
        _notificationAccess = NotificationAccess.Allowed;
        var chat = new SystemNotification("ChatGPT", "Private title", "ChatGPT finished a turn.", DateTimeOffset.UtcNow)
            { FromChatGptDesktop = true };
        AddNotice(chat);
        Check(_noticePeek && !ShowingChatGpt && _peekText.Text == "ChatGPT", "ChatGPT alerts must start off.");
        ClearNotices();
        _settings.ChatGptAlerts = true;
        AddNotice(chat with { Title = "ChatGPT", Body = "Unrecognised private content" });
        Check(!ShowingChatGpt && _notices[0].Title == "" && _notices[0].Body == "",
            "An unknown ChatGPT template exposed a chat or invented a status.");
        ClearNotices();

        void Card(string body, ChatGptStatus expected, string file)
        {
            AddNotice(chat with { Body = body });
            FreezeForPicture();
            CheckNotchWidth();
            var label = ChatGptNoticeCard.Label(expected);
            Check(ShowingChatGpt && _noticeGlow.IsVisible && _peekTimer.IsEnabled && _state == NotchState.Peek,
                "Missing ChatGPT card.");
            Check(_notices[0].Title == label && _notices[0].Body.Length == 0 &&
                _peekView.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).SequenceEqual(["ChatGPT", label]),
                "The ChatGPT card or list included chat content.");
            Snapshot(Path.Combine(folder, "chatgpt-" + file + ".png"));
        }
        Card(chat.Body, ChatGptStatus.Ready, "ready");
        Card("Private answer preview", ChatGptStatus.Response, "response");
        Card("Your assistant has a question", ChatGptStatus.Question, "question");
        var question = _peekView.Child;
        AddNotice(chat);
        Check(_peekView.Child == question && _peekTimer.Interval.TotalSeconds == 7, "A completion hid an input request.");
        Card("Approval requested", ChatGptStatus.Approval, "approval");
        _hovered = true;
        ApplyState(animate: false);
        _hovered = false;
        ApplyState(animate: false);
        Check(!_peekActive && !ShowingChatGpt && !_noticeGlow.IsVisible, "A hover replayed an alert.");
        _settings.MutePopOuts = true;
        AddNotice(chat);
        Check(!_peekActive && _notices[0].Body == "", "Mute exposed an answer.");
        _settings.MutePopOuts = false;
        _settings.Animations = true;
        AddNotice(chat);
        Check(_tweens.ContainsKey((_peekView, "statusRing")), "No status ring animation.");
        SetExtra(Extra.Notifications, false);
        Check(!_peekActive && !_noticeGlow.IsVisible && _notices.Count == 0 &&
            !_tweens.ContainsKey((_peekView, "statusRing")), "Turning notices off retained a ChatGPT alert.");
        _settings.ChatGptAlerts = false;
        _settings.Animations = animate;
        ApplyState(animate: false);
    }

    void CheckDiscordPreviews(string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        var notice = new SystemNotification("Discord", "Lina", "Bist du gleich im Call?", DateTimeOffset.UtcNow);
        var position = _settings.NotchPosition;
        bool animate = _settings.Animations;
        _settings.Animations = false;
        SetExtra(Extra.Notifications, true);
        _notificationAccess = NotificationAccess.Allowed;
        AddNotice(notice);
        if (!_noticePeek || ShowingDiscord || _peekText.Text != "Discord" || _peekValue.Text != "1")
            throw new InvalidOperationException("Discord previews must default to the private app/count line.");
        _settings.DiscordPreview = true;
        AddNotice(notice with { App = "Calendar", Title = "Discord" });
        if (ShowingDiscord || _peekText.Text != "Calendar")
            throw new InvalidOperationException("The message title was mistaken for a notification source.");
        DismissNoticePeek();
        _settings.MutePopOuts = true;
        AddNotice(notice);
        if (_noticePeek || ShowingDiscord) throw new InvalidOperationException("A silent alert popped out.");
        _settings.MutePopOuts = false;
        AddNotice(notice);
        FreezeForPicture();
        if (!ShowingDiscord || !_noticeGlow.IsVisible || _state != NotchState.Peek || !_peekTimer.IsEnabled ||
            !_peekView.GetVisualDescendants().OfType<TextBlock>().Any(t => t.Text == notice.Body && t.MaxLines == 1))
            throw new InvalidOperationException("Discord content did not reach the closed notch.");
        Snapshot(Path.Combine(folder, "discord.png"));
        SetNotchPosition(1);
        CheckNotchWidth();
        Snapshot(Path.Combine(folder, "discord-right.png"));
        AddNotice(notice with { Title = "Équipe " + new string('W', 90), Body = new string('m', 500) });
        FreezeForPicture();
        CheckNotchWidth();
        Snapshot(Path.Combine(folder, "discord-long.png"));
        SetNotchPosition(position);
        ShowPeek(null, "Test", "", null);
        if (ShowingDiscord || _noticeGlow.IsVisible || _noticePeek || _peekText.Text != "Test")
            throw new InvalidOperationException("The next peek retained Discord content.");
        AddNotice(notice with { Body = "" });
        _hovered = true;
        ApplyState(animate: false);
        _hovered = false;
        ApplyState(animate: false);
        if (_peekActive || ShowingDiscord || _peekTimer.IsEnabled)
            throw new InvalidOperationException("Closing the notch replayed a message.");
        AddNotice(notice);
        _volumePeek = true;
        ApplyState(animate: false);
        _volumePeek = false;
        ApplyState(animate: false);
        if (_peekActive || ShowingDiscord) throw new InvalidOperationException("Volume feedback replayed a message.");
        AddNotice(notice);
        SetExtra(Extra.Notifications, false);
        if (_peekActive || ShowingDiscord || _noticeGlow.IsVisible || _notices.Count != 0)
            throw new InvalidOperationException("Notification content survived opt-out.");
        _settings.DiscordPreview = false;
        _settings.Animations = animate;
    }
}
