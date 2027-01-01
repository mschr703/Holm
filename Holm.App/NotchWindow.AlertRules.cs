using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    void MuteNoticeApp(string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return;
        var before = _settings.MutedApps;
        _settings.MutedApps = NotificationRules.Clean([.. before, name]);
        if (!_settings.Persist()) { _settings.MutedApps = before; UnsavedExtra(true); return; }
        ApplyNoticeFilter();
    }

    void ApplyNoticeFilter()
    {
        var hidden = _settings.MutedApps;
        bool Skip(SystemNotification n) => hidden.Contains(NoticeName(n), StringComparer.OrdinalIgnoreCase);
        int removed = _notices.Take(_unread).Count(Skip);
        _unread = Math.Max(0, _unread - removed);
        _notices.RemoveAll(Skip);
        DismissNoticePeek();
        RenderNotices();
    }

    HubView BuildAlertRules()
    {
        var panel = new StackPanel { Spacing = 10 };
        if (!_settings.Notifications)
        {
            var start = HubTheme.Action(L10n.T("Enable notifications in Extras"));
            start.Click += (_, _) => _settingsWindow?.Navigate("extras");
            panel.Children.Add(start);
        }
        var switches = new StackPanel { Spacing = 6 };
        panel.Children.Add(OptionCard(switches));
        void Row(string key, string title, string help, Func<bool> enabled, Action<bool> set)
        {
            switches.Children.Add(OptionRow(key, L10n.T(title), L10n.T(help), enabled, on =>
            {
                bool saved = _settings.ChangeSwitch(enabled(), on, set);
                if (saved || !on)
                {
                    if (!_settings.ClosedNotchMessages) _unread = 0;
                    if (_settings.MutePopOuts || _settings.QuietHours || ((ShowingDiscord || _sideNotice != null) && !_settings.DiscordPreview))
                        DismissNoticePeek();
                    else if (ShowingChatGpt && !_settings.ChatGptAlerts)
                        EndPeek(); // Leave any detached Discord notice alone.
                    RenderNotices();
                }
                if (!saved) UnsavedExtra(on);
            }));
        }
        Row("badge", "Unread badge", "Count new alerts until you open the list.",
            () => _settings.ClosedNotchMessages, v => _settings.ClosedNotchMessages = v);
        Row("chatgpt", "ChatGPT alerts", "Use desktop notifications to show when ChatGPT is done, asks a question or needs approval. Chat text stays hidden.",
            () => _settings.ChatGptAlerts, v => _settings.ChatGptAlerts = v);
        Row("discord", "Discord preview", "Show the sender and one line of text on the closed notch for a few seconds. Anyone looking at your screen can read it.",
            () => _settings.DiscordPreview, v => _settings.DiscordPreview = v);
        Row("silent", "Mute all pop-ups", "Keep alerts in the list. This also silences exceptions.",
            () => _settings.MutePopOuts, v => _settings.MutePopOuts = v);
        Row("quiet", "Quiet hours", "Silence pop-ups on a daily schedule. Choose exceptions below.",
            () => _settings.QuietHours, v => _settings.QuietHours = v);

        var times = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        TextBox TimeField(string label, string value)
        {
            var field = HubTheme.Field("00:00");
            field.Width = 78;
            field.MaxLength = 5;
            field.Text = value;
            AutomationProperties.SetName(field, label);
            times.Children.Add(field);
            return field;
        }
        var from = TimeField(L10n.T("From"), _settings.QuietFrom);
        times.Children.Add(new TextBlock { Text = "–", Foreground = HubTheme.Dim, VerticalAlignment = VerticalAlignment.Center });
        var until = TimeField(L10n.T("Until"), _settings.QuietUntil);
        switches.Children.Add(times);

        var filters = new StackPanel { Spacing = 8 };
        panel.Children.Add(OptionCard(filters));
        filters.Children.Add(OptionHint(L10n.T("Use one name per line. Hidden apps never enter the list. Exceptions match the app or a name in the title.")));
        TextBox Names(string title, IEnumerable<string> values)
        {
            var field = HubTheme.Field(title, multiline: true);
            field.MinHeight = 42;
            field.MaxHeight = 112;
            field.MaxLength = 4096;
            field.Text = string.Join(Environment.NewLine, values);
            AutomationProperties.SetName(field, title);
            filters.Children.Add(HubTheme.Caption(title));
            filters.Children.Add(field);
            return field;
        }
        IEnumerable<string> Vips(string prefix) => _settings.QuietVips.Where(v => v.StartsWith(prefix, StringComparison.Ordinal))
            .Select(v => v[prefix.Length..]);
        var blocked = Names(L10n.T("Hidden apps"), _settings.MutedApps);
        var apps = Names(L10n.T("Allowed during quiet hours"), Vips(QuietHours.AppPrefix));
        var people = Names(L10n.T("People during quiet hours"), Vips(QuietHours.PersonPrefix));
        var status = OptionHint("");
        var save = HubTheme.Action(L10n.T("Save times and filters"), primary: true);
        save.Tag = "save-alerts";
        filters.Children.Add(save);
        filters.Children.Add(status);
        status.IsVisible = false;
        static List<string> Values(TextBox box) => NotificationRules.Clean((box.Text ?? "").Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries));
        save.Click += (_, _) =>
        {
            status.IsVisible = true;
            if (QuietHours.Parse(from.Text) is not { } a || QuietHours.Parse(until.Text) is not { } b || a == b)
            {
                status.Text = L10n.T("Use two different times in 24-hour format (HH:mm).");
                return;
            }
            var previous = (_settings.QuietFrom, _settings.QuietUntil, _settings.MutedApps, _settings.QuietVips);
            _settings.QuietFrom = from.Text = QuietHours.Format(a);
            _settings.QuietUntil = until.Text = QuietHours.Format(b);
            _settings.MutedApps = Values(blocked);
            _settings.QuietVips = NotificationRules.Clean(Values(apps).Select(v => QuietHours.AppPrefix + v)
                .Concat(Values(people).Select(v => QuietHours.PersonPrefix + v)));
            if (!_settings.Persist())
            {
                (_settings.QuietFrom, _settings.QuietUntil, _settings.MutedApps, _settings.QuietVips) = previous;
                status.Text = L10n.T("Could not save your choice. The previous setting is still active.");
                return;
            }
            ApplyNoticeFilter();
            status.Text = L10n.T("Saved");
        };
        return new ExtrasView(() => { }) { Child = HubTheme.Scroller(panel) };
    }
}
