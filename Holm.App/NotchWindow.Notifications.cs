using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    const string NoticeGlyph = "\uE7E7";
    INotificationsPlatform _notifications = null!;
    NotificationAccess _notificationAccess;
    CancellationTokenSource? _notificationSession;
    readonly List<SystemNotification> _notices = new();
    readonly StackPanel _noticeRow = new() { Margin = new Thickness(0, 12, 0, 0), IsVisible = false, Spacing = 6 };
    readonly StackPanel _noticeItems = new() { Spacing = 6 };
    readonly TextBlock _noticeLabel = new()
    {
        FontWeight = FontWeight.SemiBold, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis,
        VerticalAlignment = VerticalAlignment.Center,
    };
    NotchButton _noticeToggle = null!;
    bool _noticeDetails, _noticePeek;
    int _unread;
    readonly TextBlock _badgeText = new()
    {
        FontSize = 11, FontWeight = FontWeight.Bold, Foreground = Look.OnAccent,
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
    };
    readonly Border _noticeBadge = new()
    {
        Background = Look.Accent, Height = 18, MinWidth = 18, Margin = new Thickness(0, 0, 10, 0),
        Padding = new Thickness(4, 0), CornerRadius = new CornerRadius(9), IsVisible = false,
        VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false,
    };

    bool BadgeDue => _settings.Notifications && _settings.ClosedNotchMessages && _unread > 0;
    double PlaceUnreadBadge(NotchState target, bool mini)
    {
        bool show = BadgeDue && !mini && target is NotchState.Idle or NotchState.Media or NotchState.Timer or NotchState.Call;
        _noticeBadge.IsVisible = show;
        _badgeText.Text = show ? _unread.ToString() : "";
        return show ? _unread >= 10 ? 35 : 28 : 0;
    }

    void StartNotifications(bool ask)
    {
        StopNotifications();
        if (!_settings.Notifications || SelfTestFolder != null) return;
        _notificationAccess = NotificationAccess.Checking;
        _notificationSession = new CancellationTokenSource();
        _ = ObserveNotificationsAsync(ask, _notificationSession.Token);
    }

    async Task ObserveNotificationsAsync(bool ask, CancellationToken token)
    {
        void Post(Action update) => Dispatcher.UIThread.Post(() =>
        {
            if (!token.IsCancellationRequested && _opened && _settings.Notifications) update();
        });
        void Report(NotificationAccess access) => Post(() =>
        {
            _notificationAccess = access;
            if (access != NotificationAccess.Allowed) ClearNotices();
            ExtrasChanged?.Invoke();
        });

        try
        {
            await _notifications.ListenAsync(ask, Report, notice => Post(() => AddNotice(notice)), token);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (!token.IsCancellationRequested)
                Report(ex is UnauthorizedAccessException ? NotificationAccess.Denied : NotificationAccess.Unavailable);
        }
    }

    void StopNotifications()
    {
        _notificationSession?.Cancel();
        _notificationSession?.Dispose();
        _notificationSession = null;
        _notificationAccess = NotificationAccess.Off;
        ClearNotices();
    }

    void BuildNotifications()
    {
        _noticeBadge.Child = _badgeText;
        _islandContent.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
        Grid.SetColumn(_noticeBadge, 2);
        _islandContent.Children.Add(_noticeBadge);
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        line.Children.Add(new TextBlock
        {
            Text = NoticeGlyph, FontFamily = IconFont, Foreground = Dim, FontSize = 15,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
        });
        Grid.SetColumn(_noticeLabel, 1);
        line.Children.Add(_noticeLabel);
        _noticeToggle = NotchButton.Row(line);
        line.HorizontalAlignment = HorizontalAlignment.Stretch;
        _noticeToggle.Click += ToggleNotices;
        grid.Children.Add(_noticeToggle);
        var clear = NoticeAction("\uE74D", L10n.T("Clear the list"), ClearNotices);
        Grid.SetColumn(clear, 1);
        grid.Children.Add(clear);
        _noticeRow.Children.Add(grid);
        _noticeRow.Children.Add(new ScrollViewer
        {
            MaxHeight = 154, Content = _noticeItems,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
        });
        _liveSection.Children.Add(_noticeRow);
    }

    void ToggleNotices()
    {
        HoldOpenAfterUiRebuild();
        _noticeDetails = !_noticeDetails;
        if (_noticeDetails) _unread = 0;
        RenderNotices();
    }
    NotchButton NoticeAction(string glyph, string tip, Action run)
    {
        var button = new NotchButton(new TextBlock { Text = glyph, FontFamily = IconFont, FontSize = 12, Foreground = Dim })
        {
            Width = 28, Height = 28, Margin = new Thickness(6, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        };
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        button.Click += () => { HoldOpenAfterUiRebuild(); run(); };
        return button;
    }

    void AddNotice(SystemNotification notice)
    {
        if (!_settings.Notifications || _notificationAccess != NotificationAccess.Allowed) return;
        var mode = NotificationRules.Decide(_settings, DateTime.Now, NoticeName(notice), notice.Title);
        if (mode == NotificationMode.Skip) return;
        bool chat = _settings.ChatGptAlerts && (notice.FromChatGptDesktop || ChatGptNotifications.IsApp(notice.App));
        var status = chat
            ? ChatGptNotifications.Classify(notice.App, notice.Title, notice.Body, notice.FromChatGptDesktop)
            : ChatGptStatus.None;
        // An unfamiliar template should still keep the conversation private.
        if (chat)
            notice = notice with { Title = status == ChatGptStatus.None ? "" : ChatGptNoticeCard.Label(status), Body = "" };
        _notices.Insert(0, notice);
        if (!_noticeDetails && _settings.ClosedNotchMessages) _unread = Math.Min(20, _unread + 1);
        if (_notices.Count > 20) _notices.RemoveAt(20);
        RenderNotices();
        if (mode != NotificationMode.Announce || _taskVisible || _menuOpen || _settingsWindow != null ||
            _hiddenForFullscreen || HiddenByChoice) return;
        bool discord = _settings.DiscordPreview && NotificationRules.IsDiscord(notice.App);
        if (discord && _settings.DiscordDetached)
        {
            ShowDiscordSideNotice(notice);
            return;
        }
        if (!CanPeek) return;
        if (status != ChatGptStatus.None)
        {
            if (_volumePeek) return;
            // A simultaneous completion in another chat must not bury an input request.
            if (_peekView.Child is ChatGptNoticeCard { NeedsInput: true } &&
                status is ChatGptStatus.Ready or ChatGptStatus.Response) return;
            var card = new ChatGptNoticeCard(status, notice.App.Equals("Codex", StringComparison.OrdinalIgnoreCase));
            _peekView.Child = card;
            _noticeGlow.Background = card.Glow;
            _noticeGlow.IsVisible = true;
            StopTween(_peekView, "statusRing");
            if (_settings.Animations)
            {
                card.DrawRing(0);
                Animate(_peekView, "statusRing", card.DrawRing, 0, 1, 420, 120, QuadOut);
            }
            StartPeek(card.NeedsInput ? 7 : 4.5, notification: true);
        }
        else if (discord)
        {
            // Only Discord's separate opt-in may display message content.
            if (_volumePeek) return;
            StopTween(_peekView, "statusRing");
            _peekView.Child = new DiscordNoticeCard(notice);
            _noticeGlow.Background = DiscordNoticeCard.Glow;
            _noticeGlow.IsVisible = true;
            StartPeek(4.5, notification: true);
        }
        else
            ShowPeek(NoticeGlyph, NoticeName(notice), _notices.Count.ToString(), Dim, notification: true);
    }

    static string NoticeName(SystemNotification item) =>
        string.IsNullOrEmpty(item.App) ? L10n.T("Notifications") : item.App;

    void ClearNotices()
    {
        _notices.Clear();
        _noticeDetails = false;
        _unread = 0;
        DismissNoticePeek();
        RenderNotices();
    }

    void DismissNoticePeek()
    {
        ClearDiscordSideNotice();
        if (_noticePeek)
        {
            EndPeek();
            _peekText.Text = _peekValue.Text = "";
        }
    }

    void RenderNotices(bool resize = true)
    {
        _noticeItems.Children.Clear();
        _noticeRow.IsVisible = _notices.Count != 0;
        if (!_noticeRow.IsVisible)
        {
            _noticeDetails = false;
            _noticeLabel.Text = "";
            if (_noticeToggle != null) Avalonia.Automation.AutomationProperties.SetName(_noticeToggle, "");
        }
        else
        {
            _noticeLabel.Text = (_noticeDetails ? "−  " : "+  ") + L10n.T("Notifications") +
                $" ({_notices.Count}) · {NoticeName(_notices[0])}";
            Avalonia.Automation.AutomationProperties.SetName(_noticeToggle, _noticeLabel.Text);
        }
        if (_noticeRow.Children.Count > 1) _noticeRow.Children[1].IsVisible = _noticeDetails;
        if (_noticeDetails)
        {
            foreach (var item in _notices)
            {
                var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(10, 3) };
                var text = new StackPanel { Spacing = 2 };
                text.Children.Add(new TextBlock
                {
                    Text = $"{NoticeName(item)}  ·  {item.Time.LocalDateTime:t}", FontSize = 11,
                    Foreground = Dim, TextTrimming = TextTrimming.CharacterEllipsis,
                });
                if (item.Title.Length > 0) text.Children.Add(new TextBlock
                {
                    Text = item.Title, FontSize = 13, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis,
                });
                if (item.Body.Length > 0) text.Children.Add(new TextBlock
                {
                    Text = item.Body, FontSize = 12, TextWrapping = TextWrapping.Wrap, MaxLines = 4,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                });
                grid.Children.Add(text);
                var remove = NoticeAction("\uE711", L10n.T("Remove"), () => { _notices.Remove(item); RenderNotices(); });
                var mute = NoticeAction("\uE74F", L10n.T("Hide this app"), () => MuteNoticeApp(NoticeName(item)));
                Grid.SetColumn(mute, 1);
                grid.Children.Add(mute);
                Grid.SetColumn(remove, 2);
                grid.Children.Add(remove);
                _noticeItems.Children.Add(grid);
            }
        }
        if (resize && _opened) ApplyState(animate: true);
    }
}
