using System;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    sealed class UsageSettingsView(Action detach) : HubView
    {
        public override void Detach() => detach();
    }

    HubView BuildUsageSettings()
    {
        var panel = new StackPanel { Spacing = 12 };
        var codex = Provider(AiTool.Codex, L10n.T("Uses your signed-in Codex CLI to check limits with OpenAI every five minutes."));
        (Button Button, TextBlock Status)? desktop = _claudeDesktop == null ? null : Provider(AiTool.ClaudeDesktop,
            L10n.T("Shows the limit on Claude’s usage button. Open the usage menu for a few seconds to see both limits."));
        var claude = Provider(AiTool.ClaudeCode, _claudeDesktop == null
            ? L10n.T("Receives limits from Claude Code’s status line after each response. Your own status line is never replaced.")
            : L10n.T("Terminal only. A recent status line report takes priority over Claude Desktop. Your custom status line is preserved."));
        var rings = new CheckBox { Content = L10n.T("Show usage rings in the closed notch"), IsChecked = _settings.AiRings };
        var choices = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 18, Margin = new Thickness(24, -6, 0, 0),
            IsEnabled = _settings.AiRings,
        };
        void Ring(string label, bool visible, Action<bool> set)
        {
            var box = new CheckBox { Content = label, IsChecked = visible };
            box.IsCheckedChanged += (_, _) =>
            {
                set(box.IsChecked == true);
                _settings.Save();
                ApplyState(animate: true);
            };
            choices.Children.Add(box);
        }
        Ring("Claude", _settings.ClaudeRing, on => _settings.ClaudeRing = on);
        Ring("Codex", _settings.CodexRing, on => _settings.CodexRing = on);
        rings.IsCheckedChanged += (_, _) =>
        {
            choices.IsEnabled = _settings.AiRings = rings.IsChecked == true;
            _settings.Save();
            ApplyState(animate: true);
        };
        panel.Children.Add(rings);
        panel.Children.Add(choices);
        panel.Children.Add(Description(L10n.T("Hover over a ring to see each limit and reset time. Dimmed values may be outdated.")));
        var refresh = HubTheme.Action(L10n.T("Refresh now"));
        refresh.HorizontalAlignment = HorizontalAlignment.Left;
        refresh.Click += (_, _) => { CheckUsageFeeds(force: true); _ = RefreshAiUsageAsync(manual: true); };
        panel.Children.Add(refresh);
        var updateFeeds = AddFeedControls(panel);

        void Refresh()
        {
            Update(AiTool.Codex, codex, _settings.CodexUsage, _codexStatus);
            if (desktop is { } app) Update(AiTool.ClaudeDesktop, app, DesktopEnabled, _desktopStatus);
            Update(AiTool.ClaudeCode, claude, _settings.ClaudeUsage, _claudeStatus);
            refresh.IsEnabled = _settings.AiUsage && !_aiReading;
            updateFeeds();
        }
        void Update(AiTool tool, (Button Button, TextBlock Status) row, bool enabled, string? message)
        {
            row.Button.Content = enabled ? L10n.T("Disconnect") : L10n.T("Connect");
            var report = tool switch
            {
                AiTool.ClaudeDesktop => _desktopReport,
                AiTool.ClaudeCode => _terminalReport,
                _ => _aiUsage.FirstOrDefault(u => u.Tool == tool),
            };
            row.Status.Text = !enabled ? L10n.T("Off") : message ??
                (report != null ? WindowName(report.Limits[0].WindowMinutes) + " · " +
                    L10n.Format("{0:0}% used · {1}", report.Percent, LimitReset(report.ReportedAt))
                    : L10n.T("Checking limits…"));
        }
        bool SetConnection(AiTool tool, bool enabled)
        {
            if (!_settings.TrySetUsage(tool, enabled))
            {
                _settingsWindow?.ShowDialog(UsageRing.NameOf(tool),
                    L10n.T("Could not save your choice. The previous setting is still active."), ("OK", () => { }));
                return false;
            }
            StartAiUsage();
            RefreshToolBar();
            ApplyState(animate: true);
            Refresh();
            return true;
        }
        codex.Button.Click += (_, _) =>
        {
            if (_settings.CodexUsage) { SetConnection(AiTool.Codex, false); return; }
            _settingsWindow?.ShowDialog(L10n.T("Connect Codex?"),
                L10n.T("Holm Local will run the installed Codex CLI to request usage limits. Sign in through Codex. Holm Local does not read your login files or conversations."),
                (L10n.T("Cancel"), () => { }), (L10n.T("Connect"), () => SetConnection(AiTool.Codex, true)));
        };
        if (desktop is { } desktopRow) desktopRow.Button.Click += (_, _) =>
        {
            if (DesktopEnabled) { SetConnection(AiTool.ClaudeDesktop, false); return; }
            _settingsWindow?.ShowDialog(L10n.T("Connect Claude Desktop?"),
                L10n.T("Read the usage button and limit bars in the installed Claude app through Windows accessibility? Only percentages and reset times stay in memory. Holm will not open chats or send input."),
                (L10n.T("Cancel"), () => { }), (L10n.T("Connect"), () => SetConnection(AiTool.ClaudeDesktop, true)));
        };
        claude.Button.Click += (_, _) =>
        {
            bool connect = !_settings.ClaudeUsage;
            _settingsWindow?.ShowDialog(connect ? L10n.T("Connect Claude Code?") : L10n.T("Disconnect Claude Code?"),
                connect ? L10n.T("Add Holm Local as the status line in Claude Code’s settings.json? Only percentages and reset times are saved locally. Keep this app in its current location and restart Claude Code.")
                        : L10n.T("Remove this copy’s status line from Claude Code and clear the local usage report?"),
                (L10n.T("Cancel"), () => { }), (connect ? L10n.T("Connect") : L10n.T("Disconnect"), () => ConfigureClaude(connect)));
        };

        void ConfigureClaude(bool connect)
        {
            if (!connect && !SetConnection(AiTool.ClaudeCode, false)) return;
            ClaudeStatus.Change result;
            string command, file = "";
            bool inserted = false;
            try
            {
                command = ClaudeStatus.Command(AppCommand.Current());
                file = SelfTestFolder == null ? ClaudeStatus.SettingsFile : Path.Combine(Diag.Folder, "test-claude.json");
                result = ClaudeStatus.Configure(file, command, connect, out inserted);
            }
            catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
            {
                result = ClaudeStatus.Change.Unavailable;
                command = "";
            }
            void Explain(string message) => _settingsWindow?.ShowDialog("Claude Code", message, ("OK", () => { }));
            if (connect && result == ClaudeStatus.Change.Existing)
            {
                _settingsWindow?.ShowDialog(L10n.T("Custom status line found"),
                    L10n.T("Keep your status line and pipe the same JSON into the copied command. Discard its output to keep your current display. No Claude settings will be changed."),
                    (L10n.T("Cancel"), () => { }), (L10n.T("Copy command"), async () =>
                    {
                        try
                        {
                            if (_settingsWindow?.Clipboard is not { } clipboard) throw new InvalidOperationException();
                            await clipboard.SetTextAsync(command);
                            SetConnection(AiTool.ClaudeCode, true);
                        }
                        catch (Exception ex) when (ex is not OutOfMemoryException) { Explain(L10n.T("Clipboard busy, try again")); }
                    }));
                return;
            }
            if (connect && result != ClaudeStatus.Change.Connected)
            {
                Explain(L10n.T("Could not configure Claude Code. Run Claude Code once and check that its local settings file is writable."));
                return;
            }
            if (connect)
            {
                if (!SetConnection(AiTool.ClaudeCode, true) && inserted &&
                    ClaudeStatus.Configure(file, command, false) != ClaudeStatus.Change.Disconnected)
                    Explain(L10n.T("Access is off. Check your custom status line for an old Holm Local command."));
            }
            else
            {
                try { File.Delete(ClaudeStatus.Cache); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Explain(L10n.T("Access is off. The local report could not be deleted."));
                    return;
                }
                if (result != ClaudeStatus.Change.Disconnected)
                    Explain(L10n.T("Access is off. Check your custom status line for an old Holm Local command."));
            }
        }

        Refresh();
        UsageChanged += Refresh;
        return new UsageSettingsView(() => UsageChanged -= Refresh) { Child = HubTheme.Scroller(panel) };

        (Button Button, TextBlock Status) Provider(AiTool tool, string hint)
        {
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var mark = AiMarks.For(tool, 23, Look.Ink);
            mark.Margin = new Thickness(0, 3, 14, 0);
            mark.VerticalAlignment = VerticalAlignment.Top;
            row.Children.Add(mark);
            var words = new StackPanel { Spacing = 5, Margin = new Thickness(0, 0, 10, 0) };
            words.Children.Add(new TextBlock { Text = UsageRing.NameOf(tool), FontWeight = FontWeight.SemiBold, FontSize = 15 });
            words.Children.Add(Description(hint));
            var status = Description("");
            status.Foreground = Look.Ink;
            words.Children.Add(status);
            Grid.SetColumn(words, 1);
            row.Children.Add(words);
            var button = HubTheme.Action(L10n.T("Connect"));
            button.Tag = tool;
            button.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(button, 2);
            row.Children.Add(button);
            panel.Children.Add(new Border
            {
                Padding = new Thickness(16), CornerRadius = new CornerRadius(HubTheme.Round(12)),
                Child = row, Background = HubTheme.Card,
            });
            return (button, status);
        }

        static TextBlock Description(string text) => new()
        {
            Text = text, Foreground = HubTheme.Dim, TextWrapping = TextWrapping.Wrap, FontSize = 12,
        };
    }
}
