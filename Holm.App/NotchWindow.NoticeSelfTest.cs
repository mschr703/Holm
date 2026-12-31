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
        if (!ShowingDiscord || !_discordGlow.IsVisible || _state != NotchState.Peek || !_peekTimer.IsEnabled ||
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
        if (ShowingDiscord || _discordGlow.IsVisible || _noticePeek || _peekText.Text != "Test")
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
        if (_peekActive || ShowingDiscord || _discordGlow.IsVisible || _notices.Count != 0)
            throw new InvalidOperationException("Notification content survived opt-out.");
        _settings.DiscordPreview = false;
        _settings.Animations = animate;
    }
}
