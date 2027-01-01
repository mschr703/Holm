// Modified for Holm Local by mschr703 (2026).
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;

namespace Holm.App;

/// <summary>
/// What the closed notch pops out by itself: a short line (the peek) and a card with buttons (the task: a reminder
/// that is due, a download that finished). Both go away by themselves.
/// </summary>
public sealed partial class NotchWindow
{
    static readonly IBrush TimerOrange = Brush("#FFFF9F0A"), ActionAccent = Look.Accent;

    // Peek: one line, for a few seconds
    readonly Border _peekView = new();
    readonly Grid _peekLine = new() { Margin = new Thickness(16, 0) };
    readonly Border _noticeGlow = new() { IsVisible = false, IsHitTestVisible = false, ZIndex = 3 };
    bool ShowingDiscord => _peekView.Child is DiscordNoticeCard;
    bool ShowingChatGpt => _peekView.Child is ChatGptNoticeCard;
    bool CanPeek => !_hiddenForFullscreen && !HiddenByChoice && _state != NotchState.Expanded;
    readonly TextBlock _peekIcon = new() { FontFamily = IconFont, FontSize = 16, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) };
    readonly TextBlock _peekText = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, MaxWidth = 170 };
    readonly TextBlock _peekValue = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
    readonly BatteryGlyph _peekBattery = new() { Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly DispatcherTimer _peekTimer = new() { Interval = TimeSpan.FromSeconds(3) };
    bool _peekActive;

    // Task: an icon, two lines and up to two buttons
    readonly Grid _taskView = new() { Margin = new Thickness(12, 0, 12, 0), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
    readonly Border _taskIconCircle = new() { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = ActionAccent, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _taskIcon = new() { FontFamily = IconFont, FontSize = 15, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _taskTitle = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _taskSubtitle = new() { FontSize = 12, Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
    readonly NotchButton _taskSecondary = NotchButton.Pill(), _taskPrimary = NotchButton.Pill(ActionAccent);
    readonly DispatcherTimer _taskHide = new() { Interval = TimeSpan.FromSeconds(5) };
    Action? _primaryAction, _secondaryAction;
    bool _taskVisible;

    void BuildPopups()
    {
        var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        left.Children.Add(_peekIcon);
        left.Children.Add(_peekText);
        _peekLine.Children.Add(left);
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(_peekValue);
        right.Children.Add(_peekBattery);
        _peekLine.Children.Add(right);
        _peekView.Child = _peekLine;
        _peekTimer.Tick += (_, _) => { EndPeek(); ApplyState(animate: true); };

        _taskIconCircle.Child = _taskIcon;
        var texts = new StackPanel { Margin = new Thickness(11, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(_taskTitle);
        texts.Children.Add(_taskSubtitle);
        Grid.SetColumn(texts, 1);
        _taskPrimary.Margin = new Thickness(6, 0, 0, 0);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        buttons.Children.Add(_taskSecondary);
        buttons.Children.Add(_taskPrimary);
        Grid.SetColumn(buttons, 2);
        _taskView.Children.AddRange(new Control[] { _taskIconCircle, texts, buttons });
        _taskPrimary.Click += () => _primaryAction?.Invoke();
        _taskSecondary.Click += () => _secondaryAction?.Invoke();
        // Stays while the mouse rests on it.
        _taskHide.Tick += (_, _) =>
        {
            _taskHide.Stop();
            if (_taskVisible && _island.IsPointerOver) _taskHide.Start();
            else HideTask();
        };
    }

    /// <summary>Pops a line out of the closed notch for a few seconds.</summary>
    void ShowPeek(string? glyph, string text, string value, IBrush? valueBrush, double seconds = 3, IBrush? glyphBrush = null,
                  int? battery = null, bool charging = false, bool notification = false)
    {
        // A hidden notch has no pop-outs: one started now would only show up later, over the closing notch.
        if (!CanPeek) return;

        StopTween(_peekView, "statusRing");
        _noticeGlow.IsVisible = false;
        _peekView.Child = _peekLine;
        _peekIcon.Text = glyph ?? "";
        _peekIcon.Foreground = glyphBrush ?? Look.Ink;
        _peekIcon.IsVisible = glyph != null;
        _peekText.Text = text;
        _peekText.MaxWidth = value.Length == 0 && battery == null ? 260 : 170; // a sentence on its own may use the whole width
        _peekValue.Text = value;
        _peekValue.Foreground = valueBrush ?? Look.Ink;
        _peekBattery.IsVisible = battery != null;
        _peekBattery.Level = battery ?? 0;
        _peekBattery.Charging = charging;
        StartPeek(seconds, notification);
    }

    void StartPeek(double seconds, bool notification)
    {
        _noticePeek = notification;
        bool wasPeek = _state == NotchState.Peek;
        _peekActive = true;
        _peekTimer.Stop();
        _peekTimer.Interval = TimeSpan.FromSeconds(seconds);
        _peekTimer.Start();
        ApplyState(animate: true);
        if (wasPeek && _state == NotchState.Peek) PulseNotch();
    }

    void EndPeek()
    {
        _peekTimer.Stop();
        _peekActive = _noticePeek = false;
        // Drop the text immediately. A later hover, volume change or shortcut must not reveal it again.
        if (ShowingDiscord || ShowingChatGpt)
        {
            StopTween(_peekView, "statusRing");
            _peekView.Child = null;
            _noticeGlow.IsVisible = false;
        }
    }

    /// <summary>Shows a card with up to two buttons in place of the closed notch; it stays until <see cref="HideTask"/>.</summary>
    void ShowTask(string icon, IBrush circle, string title, string subtitle,
                  (string Label, Action Act)? primary, (string Label, Action Act)? secondary)
    {
        ResetPreview();
        CloseQuickActions();
        _usbShown = null;
        _taskIcon.Text = icon;
        _taskIconCircle.Background = circle;
        _taskIcon.Foreground = Look.InkOn(circle);
        _taskTitle.Text = title;
        _taskSubtitle.Text = subtitle;
        _taskSubtitle.IsVisible = subtitle.Length > 0;

        _taskPrimary.Label = primary?.Label;
        _taskPrimary.IsVisible = primary != null;
        _primaryAction = primary?.Act;
        _taskSecondary.Label = secondary?.Label;
        _taskSecondary.IsVisible = secondary != null;
        _secondaryAction = secondary?.Act;

        _taskHide.Stop();
        if (!_taskVisible)
        {
            _taskVisible = true;
            EndPeek();
            _volumePeek = false;
            // The card takes the open notch's place: it closes, also under the mouse.
            EndTyping();
            _hovered = false;
        }
        ApplyState(animate: true);
    }

    void HideTask()
    {
        ResetPreview();
        _taskHide.Stop();
        _primaryAction = _secondaryAction = null;
        if (!_taskVisible) return;
        _usbShown = null;
        _taskVisible = false;
        ApplyState(animate: true);
    }

    // ───────────── volume and media keys ─────────────

    IMediaKeysPlatform _mediaKeys = null!;

    void InitMediaKeys(IPlatformServices platform) => _mediaKeys = platform.MediaKeys;

    void StartMediaKeys()
    {
        _mediaKeys.Stop();
        if (SelfTestFolder != null || !_opened || !_settings.NotchOnlyPopups) return;
        if (_mediaKeys.IsSupported && _mediaKeys.Start(TakesMediaKey, key => Dispatcher.UIThread.Post(() => PressMediaKey(key)))) return;
        _mediaKeys.Stop();
        _settings.ChangeSwitch(true, false, v => _settings.NotchOnlyPopups = v);
        _settingsWindow?.ShowDialog(L10n.T("Volume and media keys"),
            L10n.T("These keys are unavailable or managed by the desktop."), ("OK", () => { }));
    }

    bool TakesMediaKey(MediaKey key)
        => _opened && _settings.NotchOnlyPopups && !_hiddenForFullscreen && !HiddenByChoice && (key is MediaKey.VolumeMute or MediaKey.VolumeDown or MediaKey.VolumeUp || (_settings.MediaControls && _info != null));

    void PressMediaKey(MediaKey key)
    {
        if (!TakesMediaKey(key)) return;
        switch (key)
        {
            case MediaKey.VolumeMute:
                _audio.ToggleMute();
                ShowMediaKeyVolume();
                break;
            case MediaKey.VolumeUp or MediaKey.VolumeDown when _audio.TryGetVolume(out float level, out bool muted):
                if (muted) _audio.SetMute(false);
                _audio.SetVolume(MediaKeysMath.Step(level, key == MediaKey.VolumeUp));
                ShowMediaKeyVolume();
                break;
            case MediaKey.PlayPause: _media.PlayPause(); break;
            case MediaKey.NextTrack: _media.Next(); break;
            case MediaKey.PreviousTrack: _media.Previous(); break;
            case MediaKey.StopMedia: _media.Pause(); break;
        }
    }

    void ShowMediaKeyVolume()
    {
        // The Windows audio backend filters out changes made by Holm itself.
        if (!_hiddenForFullscreen && _audio.TryGetVolume(out float level, out bool muted))
            OnVolumeChanged(level, muted);
    }
}
