// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    sealed class BackupView : HubView
    {
        public required Action<SettingsBackup, Action> Review { get; init; }
    }

    HubView BuildBackupPage()
    {
        var hub = _settingsWindow!;
        var panel = new StackPanel { Spacing = 14 };
        var export = HubTheme.Action(L10n.T("Export…"), primary: true);
        var import = HubTheme.Action(L10n.T("Import…"));
        var apply = HubTheme.Action(L10n.T("Apply"));
        var pending = Paragraph(L10n.T("Apply pending changes before transferring your settings."));
        var status = Paragraph("");
        var review = new StackPanel { Spacing = 10, IsVisible = false };
        var actions = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 10, Children = { export, import, apply },
        };
        var main = new StackPanel
        {
            Spacing = 12,
            Children =
            {
                Paragraph(L10n.T("Includes the selected design, accent colour, layout, shortcuts, feature switches and startup preference."), strong: true),
                Paragraph(L10n.T("Keep the file private. It can contain your weather city and names in notification rules.")),
                Paragraph(L10n.T("Passwords, PingID keys, notes, reminders, file paths and history stay on this device.")),
                pending, actions,
            },
        };
        panel.Children.Add(new Border
        {
            Background = HubTheme.Card, CornerRadius = new CornerRadius(HubTheme.Round(12)),
            Padding = new Thickness(18), Child = new StackPanel { Children = { main, review } },
        });
        panel.Children.Add(status);
        var view = new BackupView { Review = Review, Child = HubTheme.Scroller(panel) };
        ShowActions();
        apply.Click += (_, _) => { hub.ApplyChanges(); ShowActions(); };

        var json = new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } };
        export.Click += async (_, _) =>
        {
            if (SelfTestFolder != null || AppSettings.ReadOnly || hub.HasChanges) { ShowActions(); return; }
            try
            {
                using var file = await hub.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = L10n.T("Backup"), SuggestedFileName = $"Holm-{DateTime.Now:yyyy-MM-dd}.json",
                    DefaultExtension = "json", FileTypeChoices = new[] { json }, ShowOverwritePrompt = true,
                });
                if (file == null || TopLevel.GetTopLevel(view) != hub) return;
                if (hub.HasChanges) { ShowActions(); return; }
                SettingsBackup.Write(file.TryGetLocalPath(), _settings, _autostart.IsEnabled);
                ShowActions(L10n.T("Settings exported."));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ShowActions(L10n.T("Could not export settings. Choose a writable JSON file outside Holm’s data folder."), true);
            }
        };
        import.Click += async (_, _) =>
        {
            if (SelfTestFolder != null || AppSettings.ReadOnly || hub.HasChanges) { ShowActions(); return; }
            try
            {
                var files = await hub.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = L10n.T("Import…"), AllowMultiple = false, FileTypeFilter = new[] { json },
                });
                if (files.Count == 0) return;
                using var file = files[0];
                var backup = await SettingsBackup.ReadAsync(file.TryGetLocalPath() ?? throw new IOException());
                if (TopLevel.GetTopLevel(view) != hub) return;
                if (hub.HasChanges) { ShowActions(); return; }
                Review(backup, () => Restore(backup));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ShowActions(L10n.T("This file is unreadable or is not a compatible Holm backup."), true);
            }
        };
        return view;

        static TextBlock Paragraph(string text, bool strong = false) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, LineHeight = 19,
            FontWeight = strong ? FontWeight.SemiBold : FontWeight.Normal, Foreground = strong ? Look.Ink : HubTheme.Dim,
        };

        void ShowActions(string message = "", bool error = false)
        {
            review.IsVisible = false;
            review.Children.Clear();
            main.IsVisible = true;
            pending.IsVisible = apply.IsVisible = hub.HasChanges;
            export.IsVisible = import.IsVisible = !hub.HasChanges;
            status.IsVisible = message.Length > 0;
            status.Text = message;
            status.Foreground = error ? HubTheme.Red : Look.Ink;
        }

        void Review(SettingsBackup backup, Action confirm)
        {
            status.IsVisible = main.IsVisible = false;
            review.Children.Clear();
            review.IsVisible = true;
            var settings = backup.Settings;
            string name = backup.CustomDesign?.GetProperty("name").GetString() ?? Designs.Current(settings).Name;
            review.Children.Add(Paragraph(L10n.T("Replace current settings and restart Holm?"), strong: true));
            review.Children.Add(Paragraph(L10n.T("Design") + " · " + name + "  " + settings.AccentColor));
            review.Children.Add(Paragraph(L10n.T("Start at sign-in") + " · " + (backup.StartAtSignIn ? L10n.T("On") : L10n.T("Off"))));
            review.Children.Add(Paragraph(L10n.T("Enabled features"), strong: true));
            review.Children.Add(Paragraph(string.Join(" · ", Enabled(settings))));
            review.Children.Add(Paragraph(L10n.T("Only import files you trust. Apps and system permissions may need reconnecting.")));
            var cancel = HubTheme.Action(L10n.T("Cancel"));
            var restore = HubTheme.Action(L10n.T("Apply and restart"), primary: true);
            cancel.Click += (_, _) => ShowActions();
            restore.Click += (_, _) => confirm();
            review.Children.Add(new WrapPanel
            {
                Children = { cancel, restore },
            });
            cancel.Margin = new Thickness(0, 0, 10, 4);
        }

        IEnumerable<string> Enabled(AppSettings s)
        {
            if (s.Weather) yield return L10n.T("Weather");
            if (s.WeatherAutoLocation) yield return L10n.T("Approximate location");
            if (s.Lyrics) yield return L10n.T("Lyrics");
            if (s.Notifications) yield return L10n.T("Notifications");
            if (s.ChatGptAlerts) yield return L10n.T("ChatGPT alerts");
            if (s.DiscordPreview) yield return L10n.T("Discord preview");
            if (s.ClipboardHistory) yield return L10n.T("Clipboard history");
            if (s.CodexUsage) yield return "Codex";
            if (s.ClaudeUsage) yield return "Claude Code";
            if (s.ClaudeDesktopUsage) yield return "Claude Desktop";
            foreach (var feed in UsageFeed.All.Where(f => f.Enabled(s))) yield return feed.Name;
            if (s.PingAuthenticator) yield return "PingID";
            foreach (var group in SettingsGroups())
            {
                if (group.Key == "winter" && !s.WinterMode) continue;
                foreach (var item in group.Switches)
                    if (item.Read?.Invoke(s) == true) yield return item.Header;
            }
        }

        void Restore(SettingsBackup backup)
        {
            if (SelfTestFolder != null || AppSettings.ReadOnly || hub.HasChanges) { ShowActions(); return; }
            bool previous = _autostart.IsEnabled;
            bool changed = previous != backup.StartAtSignIn;
            bool saved = false;
            try
            {
                saved = backup.Restore(_settings, () =>
                {
                    if (changed)
                    {
                        if (!_autostart.CanChange) return false;
                        _autostart.Set(backup.StartAtSignIn);
                        if (_autostart.IsEnabled != backup.StartAtSignIn) return false;
                    }
                    return _settings.Persist();
                });
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            if (!saved)
            {
                if (changed && _autostart.IsEnabled != previous) _autostart.Set(previous);
                ShowActions(L10n.T("Could not restore settings. Check write access and try again."), true);
                return;
            }
            hub.Refresh();
            ShowActions(L10n.T("Settings restored. Restart Holm to finish."));
            if (!RestartHolm())
            {
                var banner = RestartBanner();
                banner.IsVisible = true;
                panel.Children.Add(banner);
            }
        }
    }
}
