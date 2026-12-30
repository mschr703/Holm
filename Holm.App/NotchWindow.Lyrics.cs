// Modified for Holm Local by mschr703 (2026).
using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using WinNotch;

namespace Holm.App;

/// <summary>
/// Optional time-synced lyrics panel inside the expanded music player.
/// Strictly uses real LRC timestamps from LRCLIB (never fake duration-based interpolation).
/// </summary>
public sealed partial class NotchWindow
{
    Border _lyricsCard = null!;
    TextBlock _lyricsPrev = null!, _lyricsCurrent = null!, _lyricsNext1 = null!, _lyricsNext2 = null!;
    readonly DispatcherTimer _lyricsTimer = new() { Interval = TimeSpan.FromMilliseconds(60) };
    CancellationTokenSource? _lyricsFetchCts;
    string? _lyricsTrackKey;
    SyncedLyrics? _currentLyrics;
    int _lyricsActiveIdx = -2;
    int _lyricsHighlightedWords = -1;
    Color? _lyricsTint;

    static readonly IBrush LyricsLitBrush = Look.Ink;
    static readonly IBrush LyricsDimActiveBrush = Look.Prism ? Look.Brush(Look.Current.DimColor) : Look.InkA(0xB8);
    static readonly IBrush LyricsUpcomingBrush = Look.Prism ? Look.Brush(Look.Current.DimColor) : Look.InkA(0xAA);
    static readonly IBrush LyricsFarBrush = Look.Prism ? Look.Brush(Look.Current.DimColor) : Look.InkA(0x90);
    static readonly IBrush LyricsStaticBackground = Look.Aero || Look.Prism
        ? HubTheme.ActionSurface
        : Look.Pick<IBrush>(Brushes.Transparent, Look.InkA(0x14));
    static readonly IBrush LyricsBorderBrush = Look.Aero ? HubTheme.Edge
        : Look.Instrument ? HubTheme.Line
        : Look.InkA(0x1C);

    void BuildLyrics()
    {
        _lyricsPrev = MakeLyricText(12.5, FontWeight.SemiBold, LyricsFarBrush);
        _lyricsCurrent = MakeLyricText(16.5, FontWeight.Bold, LyricsLitBrush);
        _lyricsNext1 = MakeLyricText(14, FontWeight.SemiBold, LyricsUpcomingBrush);
        _lyricsNext2 = MakeLyricText(13, FontWeight.SemiBold, LyricsFarBrush);

        WireLyricSeek(_lyricsPrev, -1);
        WireLyricSeek(_lyricsNext1, +1);
        WireLyricSeek(_lyricsNext2, +2);

        var stack = new StackPanel { Spacing = 6 };
        stack.Children.Add(_lyricsPrev);
        stack.Children.Add(_lyricsCurrent);
        stack.Children.Add(_lyricsNext1);
        stack.Children.Add(_lyricsNext2);

        _lyricsCard = new Border
        {
            Margin = new Thickness(0, 12, 0, 0),
            Padding = Look.Pick(new Thickness(12, 10), new Thickness(14, 12)),
            CornerRadius = new CornerRadius(Look.Pick(4, HubTheme.Round(14))),
            Background = LyricsStaticBackground,
            BorderBrush = LyricsBorderBrush,
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            IsVisible = false,
            Child = stack,
        };
        _mediaPanel.Children.Add(_lyricsCard);
        _lyricsTimer.Tick += (_, _) => TickLyrics(resize: true);
    }

    static TextBlock MakeLyricText(double size, FontWeight weight, IBrush fg) => new()
    {
        FontSize = size,
        FontWeight = weight,
        Foreground = fg,
        TextWrapping = TextWrapping.Wrap, MaxLines = 2, TextTrimming = TextTrimming.CharacterEllipsis,
        LineHeight = size * 1.24,
    };

    void WireLyricSeek(TextBlock tb, int offset)
    {
        tb.Cursor = new Cursor(StandardCursorType.Hand);
        tb.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(tb).Properties.IsLeftButtonPressed) return;
            if (_info is not { CanSeek: true } || _currentLyrics == null) return;
            int target = _lyricsActiveIdx + offset;
            if (target >= 0 && target < _currentLyrics.Lines.Count)
            {
                _media.Seek(_currentLyrics.Lines[target].Time);
                e.Handled = true;
            }
        };
    }

    void RefreshLyricsSurface(MediaInfo? info)
    {
        if (_lyricsCard == null) return;
        if (!Look.Current.Wash || info == null)
        {
            if (_lyricsTint.HasValue || !ReferenceEquals(_lyricsCard.Background, LyricsStaticBackground))
            {
                _lyricsTint = null;
                _lyricsCard.Background = LyricsStaticBackground;
                _lyricsCard.BorderBrush = LyricsBorderBrush;
            }
            return;
        }

        Color c = info.Accent;
        if (_lyricsTint == c) return;
        _lyricsTint = c;
        _lyricsCard.Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromArgb(0x46, c.R, c.G, c.B), 0),
                new GradientStop(Color.FromArgb(0x22, (byte)(c.R / 2), (byte)(c.G / 2), (byte)(c.B / 2)), 1),
            },
        }.ToImmutable();
        _lyricsCard.BorderBrush = Look.InkA(0x18);
    }

    string? _lyricsStatus;
    DateTime _lyricsRetry;

    void StopLyrics()
    {
        _lyricsTimer.Stop();
        _lyricsFetchCts?.Cancel();
        _lyricsFetchCts = null;
        _currentLyrics = null;
        _lyricsTrackKey = null;
        _lyricsActiveIdx = -2;
        _lyricsHighlightedWords = -1;
        _lyricsRetry = default;
        if (_lyricsCard != null)
        {
            _lyricsCard.IsVisible = false;
            _lyricsCurrent.Inlines?.Clear();
            _lyricsPrev.Text = _lyricsNext1.Text = _lyricsNext2.Text = "";
        }
        if (_lyricsStatus != null) { _lyricsStatus = null; ExtrasChanged?.Invoke(); }
    }

    static string TrackIdentity(MediaInfo info) => LyricsService.MakeTrackKey(info.Title, info.Artist)
        + $"|{info.Album}|{(long)info.Duration.TotalSeconds}";

    // Called before layout. A media session alone never starts a lookup.
    void PrepareLyrics(bool expanded)
    {
        if (_lyricsCard == null) return;
        var info = _info;
        if (!_settings.Lyrics || !_settings.MediaControls || info == null ||
            !LyricsService.Suitable(info.Title) || !LyricsService.Suitable(info.Artist))
        {
            if (_lyricsTrackKey != null) StopLyrics();
            return;
        }
        string key = TrackIdentity(info);
        if (_lyricsTrackKey != key && _lyricsTrackKey != null) StopLyrics();
        if (!expanded || !_opened || _tool != Tool.None || _hiddenForFullscreen || HiddenByChoice ||
            !_mediaPanel.IsVisible || _clockFullView.IsVisible)
        {
            _lyricsTimer.Stop();
            if (_lyricsFetchCts != null) StopLyrics();
            return;
        }
        RefreshLyricsSurface(info);
        if (_currentLyrics != null)
        {
            TickLyrics();
            return;
        }
        if (SelfTestFolder != null || _lyricsFetchCts != null || DateTime.UtcNow < _lyricsRetry) return;
        _lyricsTrackKey = key;
        _lyricsFetchCts = new CancellationTokenSource();
        _ = LoadLyricsAsync(info, _lyricsFetchCts);
    }

    async Task LoadLyricsAsync(MediaInfo info, CancellationTokenSource request)
    {
        using (request)
        {
            SyncedLyrics? lines = null;
            bool failed = false;
            try
            {
                await Task.Delay(250, request.Token);
                lines = await LyricsService.FetchAsync(info.Title, info.Artist, info.Album, info.Duration, request.Token);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { failed = true; }
            if (_lyricsFetchCts != request || request.IsCancellationRequested || !_settings.Lyrics || !_opened) return;
            _lyricsFetchCts = null;
            _lyricsRetry = DateTime.UtcNow.AddMinutes(failed ? 1 : 10);
            _currentLyrics = lines;
            _lyricsCard.IsVisible = lines != null;
            _lyricsStatus = failed ? L10n.T("Lyrics unavailable · will retry")
                : lines == null ? L10n.T("No synced lyrics for this track.") : null;
            ExtrasChanged?.Invoke();
            if (lines != null && _state == NotchState.Expanded) ApplyState(animate: true);
        }
    }

    void UpdateLyricsTimerState()
    {
        bool shouldRun = _opened && !_hiddenForFullscreen && _state == NotchState.Expanded
            && _mediaPanel.IsVisible && _mainSection.IsVisible && !_clockFullView.IsVisible
            && _settings.Lyrics && _settings.MediaControls && !HiddenByChoice && _lyricsCard.IsVisible && _currentLyrics != null && _info?.IsPlaying == true;
        if (shouldRun && !_lyricsTimer.IsEnabled) _lyricsTimer.Start();
        else if (!shouldRun && _lyricsTimer.IsEnabled) _lyricsTimer.Stop();
    }

    void TickLyrics(bool resize = false)
    {
        var lyrics = _currentLyrics;
        var info = _info;
        if (!_settings.Lyrics || !_settings.MediaControls || lyrics == null || info == null || !_lyricsCard.IsVisible) return;

        var (idx, progress) = LyricsService.FindActive(lyrics.Lines, info.CurrentPosition, info.Duration);
        var lines = lyrics.Lines;

        // Before the first lyric line starts: show upcoming lines dimmed
        string prevText = idx > 0 ? lines[idx - 1].Text : "";
        string currText = idx >= 0 ? lines[idx].Text : "•••";
        string next1Text = idx + 1 < lines.Count ? lines[idx + 1].Text : "";
        string next2Text = idx + 2 < lines.Count ? lines[idx + 2].Text : "";

        string[] words = currText.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int litWords = idx < 0 || words.Length == 0 ? 0 : Math.Clamp((int)Math.Ceiling(progress * words.Length), 1, words.Length);

        if (idx == _lyricsActiveIdx && litWords == _lyricsHighlightedWords) return;
        bool lineChanged = idx != _lyricsActiveIdx;
        _lyricsActiveIdx = idx;
        _lyricsHighlightedWords = litWords;

        _lyricsPrev.Text = prevText;
        _lyricsPrev.IsVisible = prevText.Length > 0;

        // Word-by-word highlight on the active line: spoken words full ink, remaining words dimmed
        _lyricsCurrent.Inlines ??= new InlineCollection();
        _lyricsCurrent.Inlines.Clear();
        if (idx < 0 || words.Length == 0)
        {
            _lyricsCurrent.Inlines.Add(new Run(currText) { Foreground = LyricsDimActiveBrush });
        }
        else if (litWords >= words.Length)
        {
            _lyricsCurrent.Inlines.Add(new Run(currText) { Foreground = LyricsLitBrush });
        }
        else
        {
            string litPart = string.Join(" ", words, 0, litWords) + " ";
            string dimPart = string.Join(" ", words, litWords, words.Length - litWords);
            _lyricsCurrent.Inlines.Add(new Run(litPart) { Foreground = LyricsLitBrush });
            _lyricsCurrent.Inlines.Add(new Run(dimPart) { Foreground = LyricsDimActiveBrush });
        }

        _lyricsNext1.Text = next1Text;
        _lyricsNext1.IsVisible = next1Text.Length > 0;
        _lyricsNext2.Text = next2Text;
        _lyricsNext2.IsVisible = next2Text.Length > 0;

        if (resize && lineChanged && _state == NotchState.Expanded) ApplyState(animate: true);
    }
}
