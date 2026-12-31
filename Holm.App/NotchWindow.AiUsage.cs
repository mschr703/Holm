// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

/// <summary>
/// Codenotch's ring (github.com/vinzdg/codenotch, MIT), as the WPF app draws it: the tool's mark in a track whose arc
/// fills with the percentage of the reported allowance consumed.
/// </summary>
internal sealed class UsageRing
{
    static IBrush B(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b)).ToImmutable();

    public static readonly IBrush Ample = B(0x00, 0xFF, 0x88), Watch = B(0xF2, 0xFF, 0x00), Critical = B(0xFF, 0x3F, 0x00);
    static readonly IBrush Track = Look.InkA(40);

    /// <summary>Codenotch's default thresholds: watch from 50 %, critical from 70 %.</summary>
    static readonly IBrush DarkGreen = B(0x00, 0x72, 0x44), Ochre = B(0x94, 0x5D, 0x00), Red = B(0xB0, 0x22, 0x11);

    public static IBrush ColorOf(double? percent)
    {
        bool light = Designs.Contrast(Look.Current.Ink, 0xFFFFFFFF) >= Designs.Contrast(Look.Current.Ink, 0xFF000000);
        if (light) return percent >= 70 ? Red : percent >= 50 ? Ochre : DarkGreen;
        return percent >= 70 ? Critical : percent >= 50 ? Watch : Ample;
    }
    public static string NameOf(AiTool tool) => tool switch
    {
        AiTool.ClaudeCode => "Claude Code",
        AiTool.ClaudeDesktop => "Claude Desktop",
        AiTool.Codex => "Codex",
        _ => tool.ToString(),
    };

    public readonly Grid Root;

    readonly double _size, _radius, _stroke;
    readonly Path _arc;
    readonly Border _mark = new();
    AiTool? _markFor;

    public UsageRing(double size)
    {
        _size = size;
        _stroke = Math.Max(1.8, size / 11);
        _radius = (size - _stroke) / 2;
        var track = new Ellipse
        {
            Width = size - _stroke, Height = size - _stroke, Stroke = Track, StrokeThickness = _stroke,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        };
        _arc = new Path { StrokeThickness = _stroke, StrokeLineCap = PenLineCap.Round, Width = size, Height = size };
        _mark.HorizontalAlignment = HorizontalAlignment.Center;
        _mark.VerticalAlignment = VerticalAlignment.Center;
        Root = new Grid { Width = size, Height = size, Children = { track, _arc, _mark } };
    }

    public void Update(AiTool tool, AiUsageSnapshot? usage)
    {
        if (_markFor != tool)
        {
            _markFor = tool;
            _mark.Child = AiMarks.For(tool, Math.Round(_size * 0.46), Look.Ink);
        }
        _arc.Stroke = ColorOf(usage?.Percent);
        _arc.Data = usage?.Percent is { } p ? Arc(_size / 2, _radius, Math.Clamp(p, 0, 100)) : null;
        _arc.Opacity = usage?.IsStale == true ? 0.45 : 1;
    }

    /// <summary>The arc from twelve o'clock, clockwise.</summary>
    internal static Geometry? Arc(double c, double r, double percent)
    {
        if (percent < 0.5) return null;
        if (percent >= 99.5) return new EllipseGeometry { Center = new Point(c, c), RadiusX = r, RadiusY = r };
        double angle = percent / 100 * 2 * Math.PI;
        var arc = new StreamGeometry();
        using var ctx = arc.Open();
        ctx.BeginFigure(new Point(c, c - r), false);
        ctx.ArcTo(new Point(c + r * Math.Sin(angle), c - r * Math.Cos(angle)), new Size(r, r), 0, angle > Math.PI, SweepDirection.Clockwise);
        ctx.EndFigure(false);
        return arc;
    }
}

// Claude Code on the left, Codex on the right. Hover a ring to see each window and reset time.
public sealed partial class NotchWindow
{
    internal const double AiWing = 48;
    const double AiRingSize = 18;

    IReadOnlyList<AiUsageSnapshot> _aiUsage = Array.Empty<AiUsageSnapshot>();
    DispatcherTimer? _aiTimer;
    bool _aiReading, _aiRingHot, _openedFromRing;
    Grid? _aiWings;
    (StackPanel Panel, UsageRing Ring, TextBlock Number)? _aiLeft, _aiRight;
    readonly Dictionary<Control, Thickness> _wingBase = new();
    internal (bool Left, bool Right) AiWingsShown { get; private set; }

    readonly ScrollViewer _aiPage = new()
    {
        IsVisible = false, MaxHeight = 260, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    static readonly Geometry AiUsageDial = Geometry.Parse(
        "M2.3,10.9 A5.45,5.45 0 1 1 11.7,10.9 M7.8,7.8 L9.7,5.6 " +
        "M8.1,8.6 A1.1,1.1 0 1 1 5.9,8.6 A1.1,1.1 0 1 1 8.1,8.6 Z");

    static Control AiUsageIcon(IBrush brush, double size) => new Viewbox
    {
        Width = size, Height = size,
        Child = new Canvas
        {
            Width = 14, Height = 14,
            Children = { new Path { Data = AiUsageDial, Stroke = brush, StrokeThickness = 1.2, StrokeLineCap = PenLineCap.Round } },
        },
    };
    NotchButton _aiToolBtn = null!;

    CancellationTokenSource? _usageLifetime;
    readonly IClaudeDesktopPlatform? _claudeDesktop;
    readonly ClaudeReadings _desktopReadings = new();
    bool DesktopEnabled => _settings.ClaudeDesktopUsage && _claudeDesktop != null;
    AiUsageSnapshot? _terminalReport, _desktopReport;
    AiUsageSnapshot? _codexReport;
    DateTime _nextCodexRead;
    string? _codexStatus, _claudeStatus, _desktopStatus;
    event Action? UsageChanged;

    void StartAiUsage()
    {
        StopAiUsage();
        if (SelfTestFolder != null || !_settings.AiUsage)
        {
            ShowAiUsage(Array.Empty<AiUsageSnapshot>());
            return;
        }
        _usageLifetime = new CancellationTokenSource();
        // While Claude is in front, pick up its optional second meter during a short visit to the usage menu.
        // In the background the only extra work between regular polls is a foreground window comparison.
        _aiTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(DesktopEnabled ? 5 : 30) };
        int ticks = 0;
        _aiTimer.Tick += (_, _) =>
        {
            if (!DesktopEnabled || ++ticks >= 6)
            {
                ticks = 0;
                CheckUsageFeeds();
            }
            else if (_claudeDesktop?.IsForeground != true) return;
            _ = RefreshAiUsageAsync();
        };
        _aiTimer.Start();
        CheckUsageFeeds();
        _ = RefreshAiUsageAsync();
    }

    void StopAiUsage()
    {
        _aiTimer?.Stop();
        _aiTimer = null;
        _usageLifetime?.Cancel();
        _usageLifetime?.Dispose();
        _usageLifetime = null;
        StopUsageFeeds();
        _aiReading = false;
        _aiUsage = Array.Empty<AiUsageSnapshot>();
        if (!_settings.CodexUsage) { _codexReport = null; _codexStatus = null; _nextCodexRead = default; }
        if (!_settings.ClaudeUsage) { _claudeStatus = null; _terminalReport = null; }
        if (!DesktopEnabled) { _desktopStatus = null; _desktopReport = null; _desktopReadings.Clear(); }
    }

    static string? CodexExecutable()
    {
#if HOLM_WINDOWS
        if (Holm.Platform.Windows.WindowsCodex.InstalledCli() is { } installed) return installed;
#endif
        return CodexUsage.FindExecutable(Environment.GetEnvironmentVariable("PATH"));
    }

    async Task RefreshAiUsageAsync(bool manual = false)
    {
        if (_aiReading || _usageLifetime == null || _hiddenForFullscreen || SelfTestFolder != null) return;
        var token = _usageLifetime.Token;
        _aiReading = true;
        try
        {
            var now = DateTime.UtcNow;
            var reports = new List<AiUsageSnapshot>();
            if (_settings.ClaudeUsage)
            {
                AiUsageSnapshot? claude = null;
                try { claude = await Task.Run(() => ClaudeStatus.Read(ClaudeStatus.Cache, now), token); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { }
                if (token.IsCancellationRequested) return;
                _terminalReport = claude;
                _claudeStatus = claude == null ? L10n.T("Waiting for a limit from a Claude Code terminal session.") : null;
            }
            if (DesktopEnabled)
            {
                AiUsageLimit[] limits = [];
                try
                {
                    var meters = await Task.Run(() => _claudeDesktop!.Read(token), token)
                        .WaitAsync(TimeSpan.FromSeconds(6), token);
                    limits = meters.Select(m => new AiUsageLimit(m.Percent, m.WindowMinutes, m.ResetsAt)).ToArray();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { }
                if (token.IsCancellationRequested) return;
                _desktopReport = _desktopReadings.Update(limits, DateTime.UtcNow);
                _desktopStatus = _desktopReport == null
                    ? L10n.T("Open Claude Desktop and make sure its usage button is visible.") : null;
            }
            if (ClaudeReadings.Select(_terminalReport, _desktopReport) is { } selected) reports.Add(selected);
            if (_settings.CodexUsage && (manual || now >= _nextCodexRead))
            {
                _nextCodexRead = now.AddMinutes(5);
                _codexStatus = L10n.T("Checking limits…");
                Publish();
                AiUsageSnapshot? report = null;
                string? cli = null;
                try
                {
                    cli = await Task.Run(CodexExecutable, token);
                    if (cli != null) report = await Task.Run(() => CodexUsage.ReadAsync(cli, token), token);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { } // no process output or account details in logs
                if (token.IsCancellationRequested) return;
                _codexStatus = report != null ? null : cli == null
                    ? L10n.T("Codex CLI not found. Install Codex and reopen Holm Local.")
                    : L10n.T("Limits unavailable. Check your Codex sign-in and connection.");
                if (report != null) _codexReport = report;
            }
            Publish();

            void Publish()
            {
                var current = _codexReport?.At(DateTime.UtcNow);
                if (current != null && _settings.CodexUsage)
                {
                    if (_codexStatus != null) current = current with { IsStale = true };
                    ShowAiUsage(reports.Append(current).ToArray());
                }
                else ShowAiUsage(reports);
            }
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _aiReading = false;
                UsageChanged?.Invoke();
            }
        }
    }
    internal void ShowAiUsage(IReadOnlyList<AiUsageSnapshot> usage)
    {
        _aiUsage = usage;
        UsageChanged?.Invoke();
        if (_aiPage.IsVisible) FillAiPage();
        RefreshToolBar();
        ApplyState(animate: true);
    }

    // ───────────── the rings in the closed notch ─────────────

    /// <summary>
    /// Called by ApplyState for the shape it is about to take: which ends get a ring, the closed views moved in to
    /// make room, and the extra width the notch needs for them.
    /// </summary>
    double PlaceAiWings(NotchState target, bool mini)
    {
        // Keep each visible provider's place while waiting for the first reading or a reset.
        bool on = _settings.AiRings && !mini && !_hiddenForFullscreen
                  && target is NotchState.Idle or NotchState.Media or NotchState.Timer;
        AiTool? claude = null;
        if (on && _settings.ClaudeRing)
            claude = DesktopEnabled && !_aiUsage.Any(x => x.Tool == AiTool.ClaudeCode)
                ? AiTool.ClaudeDesktop : _settings.ClaudeUsage ? AiTool.ClaudeCode : null;
        bool codex = on && _settings.CodexUsage && _settings.CodexRing;
        AiTool? left = codex ? claude : null;
        AiTool? right = codex ? AiTool.Codex : claude;
        if (left != null || right != null) EnsureAiWings();
        if (_aiLeft is { } l) ShowWing(l, left);
        if (_aiRight is { } r) ShowWing(r, right);
        AiWingsShown = (left != null, right != null);

        // Leave a gap between a three-digit percentage and the pinned row's outer icons.
        double wing = AiWing + (HasNotchStatus ? 8 : 0);
        double insetLeft = left != null ? wing : 0, insetRight = right != null ? wing : 0;
        foreach (var view in new Control[] { _idleView, _compactView, _timerView })
        {
            if (!_wingBase.TryGetValue(view, out var margin)) _wingBase[view] = margin = view.Margin;
            view.Margin = new Thickness(margin.Left + insetLeft, margin.Top, margin.Right + insetRight, margin.Bottom);
        }
        return insetLeft + insetRight;
    }

    void ShowWing((StackPanel Panel, UsageRing Ring, TextBlock Number) wing, AiTool? slot)
    {
        bool on = slot != null;
        if (slot is { } tool)
        {
            var usage = _aiUsage.FirstOrDefault(u => u.Tool == tool);
            wing.Ring.Update(tool, usage);
            wing.Number.Text = usage?.Percent is { } p ? p.ToString("0", CultureInfo.InvariantCulture) + "%" : "–";
            wing.Number.Foreground = usage?.IsStale == false ? Look.Ink : HubTheme.Dim;
            string value = usage?.Percent == null ? L10n.T("No reading yet") : wing.Number.Text;
            Avalonia.Automation.AutomationProperties.SetName(wing.Number, L10n.Format("{0} usage {1}", UsageRing.NameOf(tool), value));
        }
        wing.Panel.IsHitTestVisible = on;
        double to = on ? 1 : 0;
        if (wing.Panel.Opacity == to && wing.Panel.IsVisible == on) return;
        if (on) wing.Panel.IsVisible = true;
        if (!_settings.Animations)
        {
            StopTween(wing.Panel, "opacity");
            wing.Panel.Opacity = to;
            if (!on) wing.Panel.IsVisible = false;
            return;
        }
        var panel = wing.Panel;
        Animate(panel, "opacity", v => panel.Opacity = v, panel.Opacity, to, on ? 260 : 110, on ? 120 : 0, on ? QuadOut : QuadIn,
                () => { if (!panel.IsHitTestVisible) panel.IsVisible = false; });
    }

    void EnsureAiWings()
    {
        if (_aiWings != null) return;
        (StackPanel, UsageRing, TextBlock) Wing(bool left)
        {
            var ring = new UsageRing(AiRingSize);
            ring.Root.VerticalAlignment = VerticalAlignment.Center;
            var number = new TextBlock { FontSize = 11, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = left ? new Thickness(5, 0, 0, 0) : new Thickness(0, 0, 5, 0) };
            var panel = new StackPanel
            {
                Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand),
                HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right, Margin = left ? new Thickness(10, 0, 0, 0) : new Thickness(0, 0, 10, 0),
                Opacity = 0, IsVisible = false, IsHitTestVisible = false,
            };
            if (left) { panel.Children.Add(ring.Root); panel.Children.Add(number); }
            else { panel.Children.Add(number); panel.Children.Add(ring.Root); }
            // Hovering a ring opens the notch on the AI page; so does a click.
            panel.PointerEntered += (_, _) => _aiRingHot = true;
            panel.PointerExited += (_, _) => _aiRingHot = false;
            panel.PointerReleased += (_, e) =>
            {
                if (_hovered) return;
                e.Handled = true;
                _expandDelay.Stop();
                _aiRingHot = true;
                SetExpanded(true);
            };
            return (panel, ring, number);
        }
        _aiLeft = Wing(true);
        _aiRight = Wing(false);
        _aiWings = new Grid { Children = { _aiLeft.Value.Panel, _aiRight.Value.Panel } };
        _islandContent.Children.Add(_aiWings);
    }

    /// <summary>Called as the notch opens: from a ring, it opens straight on the AI page.</summary>
    void OpenFromAiRing()
    {
        if (!_aiRingHot || !_settings.AiUsage) return;
        _aiRingHot = false;
        _openedFromRing = true;
        if (_tool != Tool.Ai) ShowTool(Tool.Ai);
    }

    // ───────────── the AI page in the open notch ─────────────

    void FillAiPage()
    {
        var offset = _aiPage.Offset;
        _aiPage.Content = BuildAiPage(_aiUsage, DateTime.UtcNow, _openedFromRing);
        if (offset.Y > 0) Dispatcher.UIThread.Post(() => _aiPage.Offset = offset, DispatcherPriority.Loaded);
    }

    internal Control BuildAiPage(IReadOnlyList<AiUsageSnapshot> usage, DateTime nowUtc, bool fromRing = false)
    {
        // Opening a ring respects hidden providers, including subsequent live updates.
        // The toolbar still opens the full usage page.
        bool claude = !fromRing || _settings.ClaudeRing, codex = !fromRing || _settings.CodexRing;
        if (!claude || !codex)
            usage = usage.Where(report => report.Tool == AiTool.Codex ? codex : claude).ToArray();
        var page = new StackPanel { Spacing = 12, Margin = new Thickness(2, 0, 4, 0) };
        page.Children.Add(new TextBlock { Text = L10n.T("AI usage"), FontSize = 11, Foreground = HubTheme.Dim });
        if (claude && DesktopEnabled && _desktopStatus != null && !usage.Any(r => r.Tool == AiTool.ClaudeCode))
            page.Children.Add(Note("Claude Desktop · " + _desktopStatus));
        else if (claude && !DesktopEnabled && _settings.ClaudeUsage && _claudeStatus != null)
            page.Children.Add(Note("Claude Code · " + _claudeStatus));
        if (codex && _settings.CodexUsage && _codexStatus != null) page.Children.Add(Note("Codex · " + _codexStatus));
        if (usage.Count == 0 && page.Children.Count == 1 && _settings.AdditionalUsage.Count == 0)
            page.Children.Add(Note(L10n.T("Checking limits…")));
        foreach (var provider in usage) page.Children.Add(AiSection(provider, nowUtc));
        if (usage.Any(r => r.Tool == AiTool.ClaudeDesktop && r.Limits.Count == 1))
            page.Children.Add(Note(L10n.T("For both limits, leave the usage menu open in Claude for a few seconds.")));
        AddUsageFeeds(page, nowUtc);
        return page;
    }

    static Control AiSection(AiUsageSnapshot usage, DateTime nowUtc)
    {
        var section = new StackPanel { Spacing = 7 };
        var header = new DockPanel();
        var ring = new UsageRing(23);
        ring.Update(usage.Tool, usage);
        DockPanel.SetDock(ring.Root, Dock.Left);
        header.Children.Add(ring.Root);
        var stamp = new TextBlock
        {
            Text = usage.IsStale ? L10n.T("May be outdated") + " · " + LimitReset(usage.ReportedAt)
                : L10n.Format("Last report · {0}", usage.ReportedAt.ToLocalTime().ToString("HH:mm")),
            FontSize = 10.5, Foreground = HubTheme.Dim, VerticalAlignment = VerticalAlignment.Center,
        };
        DockPanel.SetDock(stamp, Dock.Right);
        header.Children.Add(stamp);
        header.Children.Add(new TextBlock
        {
            Text = UsageRing.NameOf(usage.Tool), FontSize = 14, FontWeight = FontWeight.SemiBold,
            Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
        });
        section.Children.Add(header);
        foreach (var limit in usage.Limits)
            section.Children.Add(LimitBar(limit, usage.IsStale, nowUtc));
        return section;
    }

    static Control LimitBar(AiUsageLimit limit, bool stale, DateTime nowUtc, string? caption = null)
    {
        double percent = Math.Clamp(limit.UsedPercent, 0, 100);
        var top = new DockPanel();
        if (limit.ResetsAt is { } at)
        {
            var when = new TextBlock
            {
                Text = ResetText(at, nowUtc), FontSize = 11, Foreground = HubTheme.Dim,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
            };
            DockPanel.SetDock(when, Dock.Right);
            top.Children.Add(when);
        }
        var amount = new TextBlock
        {
            Text = percent.ToString("0", CultureInfo.InvariantCulture) + "%", FontSize = 12,
            FontWeight = FontWeight.SemiBold, Foreground = stale ? HubTheme.Dim : Look.Ink, MinWidth = 42,
        };
        DockPanel.SetDock(amount, Dock.Left);
        top.Children.Add(amount);
        top.Children.Add(new TextBlock
        {
            Text = caption ?? WindowName(limit.WindowMinutes), FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        });
        var fill = new Border
        {
            CornerRadius = new CornerRadius(2), Background = UsageRing.ColorOf(percent),
            HorizontalAlignment = HorizontalAlignment.Left, Opacity = stale ? 0.45 : 1,
        };
        var bar = new Grid { Height = 4, Margin = new Thickness(0, 3, 0, 0) };
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Look.InkA(40) });
        bar.Children.Add(fill);
        bar.SizeChanged += (_, e) => fill.Width = percent <= 0 ? 0 : Math.Max(4, e.NewSize.Width * percent / 100);
        return new StackPanel { Children = { top, bar } };
    }

    static TextBlock Note(string text) => new() { Text = text, FontSize = 11, Foreground = HubTheme.Dim, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 6, 0, 0) };
    static string WindowName(int? minutes) => minutes switch
    {
        10080 => L10n.T("Weekly limit"),
        1440 => L10n.T("Daily limit"),
        > 0 when minutes % 60 == 0 => L10n.Format("{0}-hour limit", minutes / 60),
        > 0 => L10n.Format("{0}-minute limit", minutes),
        _ => L10n.T("Account limit"),
    };

    /// <summary>Codenotch's reset wording: "Resets in 51 min", "Resets 18:00", "Resets Thu 09:00".</summary>
    internal static string ResetText(DateTime utc, DateTime nowUtc)
    {
        var left = utc - nowUtc;
        if (left <= TimeSpan.Zero) return L10n.T("Resetting");
        if (left < TimeSpan.FromHours(1)) return L10n.Format("Resets in {0} min", Math.Max(1, (int)Math.Ceiling(left.TotalMinutes)));
        var local = utc.ToLocalTime();
        return local.Date == nowUtc.ToLocalTime().Date
            ? L10n.T("Resets ") + local.ToString("HH:mm", CultureInfo.CurrentUICulture)
            : L10n.T("Resets ") + local.ToString("ddd HH:mm", CultureInfo.CurrentUICulture);
    }

    internal static string LimitReset(DateTime utc)
        => utc.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.CurrentUICulture);
}
