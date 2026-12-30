using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    readonly Dictionary<string, UsageMetrics> _metrics = new();
    readonly Dictionary<string, DateTime> _retryFeed = new();
    readonly HashSet<string> _readingFeed = new();
    readonly HashSet<string> _failedFeed = new();

    void StopUsageFeeds()
    {
        _readingFeed.Clear();
        _failedFeed.Clear();
        _retryFeed.Clear();
        _metrics.Clear();
    }

    void CheckUsageFeeds(bool force = false)
    {
        if (_usageLifetime == null || SelfTestFolder != null || _hiddenForFullscreen) return;
        foreach (var feed in UsageFeed.All)
        {
            if (!feed.Enabled(_settings) || _readingFeed.Contains(feed.Id)) continue;
            if (!force && _retryFeed.GetValueOrDefault(feed.Id) > DateTime.UtcNow) continue;
            string? path = _settings.ReportFiles.GetValueOrDefault(feed.Id);
            if (!feed.Command && path == null) continue;
            _readingFeed.Add(feed.Id);
            _retryFeed[feed.Id] = DateTime.UtcNow.AddSeconds(path == null ? 300 : 25);
            _ = ReadFeedAsync(feed, path, _usageLifetime.Token);
        }
    }

    async Task ReadFeedAsync(UsageFeed feed, string? path, CancellationToken token)
    {
        UsageMetrics? data = null;
        try
        {
            var report = await Task.Run(() => path == null ? UsageCommands.QueryAsync(feed, token) : feed.ReadAsync(path, token), token);
            data = report?.At(DateTime.UtcNow);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        if (token.IsCancellationRequested || !feed.Enabled(_settings)) return;
        _readingFeed.Remove(feed.Id);
        if (data == null)
        {
            _failedFeed.Add(feed.Id);
            _metrics.Remove(feed.Id);
        }
        else
        {
            _failedFeed.Remove(feed.Id);
            _metrics[feed.Id] = data;
        }
        UsageChanged?.Invoke();
        if (_aiPage.IsVisible) { FillAiPage(); ApplyState(animate: true); }
    }

    static string Totals(UsageMetrics metrics)
    {
        var values = new List<string>();
        if (metrics.Tokens is { } tokens) values.Add(L10n.Format("{0:N0} tokens", tokens));
        if (metrics.Credits is { } credits) values.Add(L10n.Format("{0:0.##} AI credits", credits));
        if (metrics.Cost is { } usd) values.Add(L10n.Format("Reported cost · {0:0.####} USD", usd));
        return string.Join("  ·  ", values);
    }

    string FeedStatus(UsageFeed feed)
    {
        if (!feed.Enabled(_settings)) return L10n.T("Off");
        if (_failedFeed.Contains(feed.Id))
            return _settings.ReportFiles.ContainsKey(feed.Id) ? L10n.T("Report unavailable or expired.")
                : L10n.T("No usage data. Check your CLI version, plan and sign-in.");
        if (!_metrics.TryGetValue(feed.Id, out var item))
            return feed.Command || _settings.ReportFiles.ContainsKey(feed.Id) ? L10n.T("Checking limits…") : L10n.T("Choose a usage report.");
        var stamp = item.Stamp.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
        string value = Totals(item);
        if (value.Length == 0 && item.Rates.Count > 0) value = L10n.Format("{0:0}% used", item.Rates[0].Limit.UsedPercent);
        return value + "  ·  " + stamp;
    }

    void AddUsageFeeds(StackPanel page, DateTime now)
    {
        foreach (var feed in UsageFeed.All)
        {
            if (!feed.Enabled(_settings)) continue;
            var section = new StackPanel { Spacing = 5 };
            section.Children.Add(new TextBlock { Text = feed.Name, FontSize = 14, FontWeight = FontWeight.SemiBold });
            var current = _metrics.GetValueOrDefault(feed.Id)?.At(now);
            if (current == null) section.Children.Add(Note(FeedStatus(feed)));
            else
            {
                bool old = now - current.Stamp > AiUsageSnapshot.MaxAge;
                string stamp = current.Stamp.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
                section.Children.Add(Note((old ? L10n.T("May be outdated") + " · " : "") + stamp));
                if (Totals(current) is { Length: > 0 } amount) section.Children.Add(Note(amount));
                foreach (var rate in current.Rates)
                {
                    string caption = rate.Context ? L10n.T("Context window") : WindowName(rate.Limit.WindowMinutes);
                    if (!rate.Context && rate.Group.Length > 0) caption = rate.Group + " · " + caption;
                    section.Children.Add(LimitBar(rate.Limit, old, now, caption));
                }
            }
            page.Children.Add(section);
        }
    }

    Action AddFeedControls(StackPanel panel)
    {
        var rows = new List<Action>();
        panel.Children.Add(HubTheme.Caption(L10n.T("More providers")));
        panel.Children.Add(OptionHint(L10n.T("Only link usage reports. Holm checks linked files every 30 seconds. Disconnecting forgets the path and leaves the file in place.")));
        foreach (var feed in UsageFeed.All)
        {
            var stack = new StackPanel { Spacing = 6 };
            var status = OptionHint("");
            var choose = HubTheme.Action(L10n.T("Link report…"));
            var forget = HubTheme.Action(L10n.T("Unlink"));
            var panelActions = new WrapPanel();

            void Set(bool on, string? file)
            {
                var old = _settings.ReportFiles.GetValueOrDefault(feed.Id);
                bool was = feed.Enabled(_settings);
                _settings.AdditionalUsage.Remove(feed.Id);
                if (on) _settings.AdditionalUsage.Add(feed.Id);
                if (file != null && on) _settings.ReportFiles[feed.Id] = file;
                else _settings.ReportFiles.Remove(feed.Id);
                if (!_settings.Persist())
                {
                    if (on)
                    {
                        _settings.AdditionalUsage.Remove(feed.Id);
                        if (was) _settings.AdditionalUsage.Add(feed.Id);
                        if (old != null) _settings.ReportFiles[feed.Id] = old;
                        else _settings.ReportFiles.Remove(feed.Id);
                    }
                    UnsavedExtra(on);
                }
                StartAiUsage();
                RefreshToolBar();
                UsageChanged?.Invoke();
            }

            var toggle = OptionRow("feed-" + feed.Id, feed.Name, feed.Id switch
            {
                "gemini" => L10n.T("Gemini CLI JSON report with stats.models or quota buckets."),
                "antigravity" => L10n.T("Runs agy usage --json every five minutes. Requires Antigravity CLI 1.5.22 or later."),
                "copilot" => L10n.T("Uses gh to read personal GitHub Copilot AI credits every five minutes. Organization plans need a report."),
                "pi" => L10n.T("Pi JSON session statistics with token count, cost and context usage."),
                _ => L10n.T("Link a CSV from Cursor’s Usage dashboard to show tokens and reported cost."),
            }, () => feed.Enabled(_settings), on => Set(on, null));
            stack.Children.Add(toggle);
            stack.Children.Add(status);
            panelActions.Children.Add(choose);
            forget.Margin = new Thickness(8, 0, 0, 0);
            panelActions.Children.Add(forget);
            stack.Children.Add(panelActions);
            panel.Children.Add(OptionCard(stack));
            void Refresh()
            {
                status.IsVisible = panelActions.IsVisible = feed.Enabled(_settings);
                bool attached = _settings.ReportFiles.TryGetValue(feed.Id, out var file);
                forget.IsVisible = attached;
                status.Text = (attached ? Path.GetFileName(file) + " · " : "") + FeedStatus(feed);
            }
            rows.Add(Refresh);
            forget.Click += (_, _) => Set(true, null);
            choose.Click += async (_, _) =>
            {
                if (_settingsWindow is not { } owner || SelfTestFolder != null || !feed.Enabled(_settings)) return;
                try
                {
                    var picked = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                    {
                        Title = feed.Name, AllowMultiple = false, FileTypeFilter = [new FilePickerFileType(feed.Name)
                        {
                            Patterns = feed.Id == "cursor" ? ["*.csv", "*.json"] : ["*.json"],
                        }],
                    });
                    if (picked.Count == 0) return;
                    using var file = picked[0];
                    string? path = file.TryGetLocalPath();
                    if (path == null || !feed.Enabled(_settings) || owner != _settingsWindow || owner.Page != "usage") return;
                    var parsed = await Task.Run(() => feed.ReadAsync(path, CancellationToken.None));
                    if (!feed.Enabled(_settings) || owner != _settingsWindow || owner.Page != "usage") return;
                    if (parsed == null) { status.Text = L10n.T("Unrecognized usage report."); return; }
                    Set(true, path);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { status.Text = L10n.T("Unrecognized usage report."); }
            };
        }
        return () => rows.ForEach(update => update());
    }
}
