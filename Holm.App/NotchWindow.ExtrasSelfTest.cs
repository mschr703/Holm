using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    // These are actual settings controls. No OS listener, private clipboard or network call runs in the test profile.
    async Task CheckExtraControlsAsync(SettingsWindow hub, string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        var keys = Enum.GetValues<Extra>();
        void Click(Func<Button, bool> predicate)
        {
            hub.UpdateLayout();
            var button = hub.GetVisualDescendants().OfType<Button>().Single(predicate);
            if (!button.IsEnabled || !button.IsEffectivelyVisible) throw new InvalidOperationException("Unexpected hidden or disabled action.");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        void Toggle(Extra key)
        {
            var before = keys.ToDictionary(k => k, k => _settings.Enabled(k));
            bool codex = _settings.CodexUsage, claude = _settings.ClaudeUsage;
            Click(b => Equals(b.Tag, key));
            foreach (var other in keys)
                if (_settings.Enabled(other) != (before[other] ^ (other == key)))
                    throw new InvalidOperationException("Optional features did not change independently.");
            if (_settings.CodexUsage != codex || _settings.ClaudeUsage != claude)
                throw new InvalidOperationException("An extra changed a usage provider.");
            if (_clipboardPlatform == null || _clipHandler != null || _notificationSession != null ||
                _weatherRequest != null || _lyricsFetchCts != null)
                throw new InvalidOperationException("An isolated test started a live integration.");
        }

        foreach (var key in keys) if (!_settings.Enabled(key)) Toggle(key);
        hub.UpdateLayout();
        var input = hub.GetVisualDescendants().OfType<TextBox>().Single(b => Equals(b.Tag, "city"));
        input.Text = "Bremen";
        await Task.Delay(150);
        Click(b => Equals(b.Tag, "search"));
        Click(b => b.Tag is WeatherPlace);
        if (_settings.WeatherCity?.Name != "Bremen") throw new InvalidOperationException("City selection failed.");
        _weather = new WeatherNow(16, 2, true, 15, 0.4);
        _weatherStatus = _weather.Degrees + " · " + L10n.T(_weather.Summary);
        ShowWeather();
        await Task.Delay(350);
        hub.UpdateLayout();
        using var picture = new RenderTargetBitmap(new PixelSize((int)hub.Bounds.Width, (int)hub.Bounds.Height));
        picture.Render(hub);
        picture.Save(Path.Combine(folder, "settings-extras-enabled.png"), new PngBitmapEncoderOptions());
        foreach (var key in keys)
        {
            Toggle(key);
            Toggle(key);
        }
        Toggle(Extra.Weather);
        Click(b => Equals(b.Tag, "forget-city"));
        if (_settings.Weather || _settings.WeatherCity != null || _weatherRequest != null)
            throw new InvalidOperationException("Could not forget a city while offline.");
        Toggle(Extra.Weather);
    }

    // Drive the same format, content and thumbnail handling as a live copy with in-memory transfers only.
    async Task CheckClipboardTransfersAsync()
    {
        async Task Copy(DataTransferItem item, Func<bool>? current = null)
        {
            using var transfer = new DataTransfer();
            transfer.Add(item);
            await CaptureTransferAsync(transfer, current ?? (() => true));
        }

        foreach (string marker in new[] { "ExcludeClipboardContentFromMonitorProcessing", "CanIncludeInClipboardHistory" })
        {
            var item = new DataTransferItem();
            item.Set(DataFormat.CreateBytesPlatformFormat(marker), BitConverter.GetBytes(0));
            item.Set(DataFormat.Text, () => throw new InvalidOperationException("Read protected clipboard data."));
            await Copy(item);
        }
        int checks = 0;
        await Copy(DataTransferItem.CreateText("Superseded"), () => ++checks == 1);
        if (_clips.Items.Count != 0) throw new InvalidOperationException("Kept stale or protected clipboard data.");

        using var sample = new RenderTargetBitmap(new PixelSize(12, 8));
        using (var context = sample.CreateDrawingContext()) context.FillRectangle(Avalonia.Media.Brushes.Teal, new Rect(0, 0, 12, 8));
        var image = new DataTransferItem();
        image.SetBitmap(sample);
        await Copy(image);
        if (_clips.Items.Count != 1 || _clips.Items[0].Png is not { Length: > 0 } || _clipThumbs.Count != 1)
            throw new InvalidOperationException("Missing image or thumbnail.");
        ClearClips();
        if (_clipThumbs.Count > 0) throw new InvalidOperationException("Stale thumbnail.");

        foreach (string text in new[] { "Holm Local", "https://open-meteo.com/", "Bremen · 16 °C", "https://open-meteo.com/" })
            await Copy(DataTransferItem.CreateText(text));
        if (_clips.Items.Count != 3 || _clips.Items[0].Text != "https://open-meteo.com/")
            throw new InvalidOperationException("Incorrect clipboard order or duplicate.");
    }

    async Task SnapshotExtrasAsync(string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        async Task Picture(string name)
        {
            _hovered = true;
            ApplyState(animate: false);
            await Task.Delay(450);
            _hovered = true;
            ApplyState(animate: false);
            FreezeForPicture();
            Snapshot(Path.Combine(folder, name + ".png"));
        }

        _hovered = true;
        ShowTool(Tool.None);
        _settings.TrySetCity(new WeatherPlace("Bremen", "Bremen", 53.08, 8.8));
        _weather = new WeatherNow(16, 2, true, 15, 0.4);
        ShowWeather();
        if (!_weatherLine.IsVisible || !_idleWeather.IsVisible || !_clipboardToolBtn.IsVisible)
            throw new InvalidOperationException("Missing weather or clipboard.");
        await Picture("home-weather");

        _settings.CodexUsage = _settings.ClaudeUsage = true;
        RefreshToolBar();
        _info = new MediaInfo
        {
            IsPlaying = false, Title = "Field recordings", Artist = "Local player", App = "Player",
            Duration = TimeSpan.FromMinutes(4), Position = TimeSpan.FromSeconds(81),
            CanSeek = true, CanPlayPause = true, CanPrevious = true, CanNext = true,
            Accent = Avalonia.Media.Color.FromRgb(84, 180, 236),
        };
        RefreshMediaUi();
        _lyricsTrackKey = TrackIdentity(_info);
        _currentLyrics = new SyncedLyrics(_lyricsTrackKey, new[]
        {
            new LyricLine(TimeSpan.FromSeconds(65), "A trail through the reeds"),
            new LyricLine(TimeSpan.FromSeconds(76), "Morning settles on the water"),
            new LyricLine(TimeSpan.FromSeconds(90), "Two gulls cross the harbour"),
            new LyricLine(TimeSpan.FromSeconds(97), "And the last blue ferry turns"),
        });
        _lyricsCard.IsVisible = true;
        await Picture("player-lyrics");
        if (!_lyricsCard.IsVisible || _lyricsActiveIdx != 1 || !_mediaWeather.IsVisible)
            throw new InvalidOperationException("Timed lyrics or player weather not visible.");
        SetExtra(Extra.Lyrics, false);
        if (_lyricsCard.IsVisible || _currentLyrics != null || _lyricsTimer.IsEnabled || _lyricsCurrent.Inlines?.Count > 0)
            throw new InvalidOperationException("Lyrics survived switch-off.");
        _info = null;
        RefreshMediaUi();
        _settings.CodexUsage = _settings.ClaudeUsage = false;
        RefreshToolBar();
        await CheckClipboardTransfersAsync();
        ToggleTool(Tool.Clipboard);
        if (_clipRows.Children.Count != 3 || _tool != Tool.Clipboard) throw new InvalidOperationException("Could not open clipboard.");
        await Picture("clipboard");
        if (_clipRows.Children.Count != 3) throw new InvalidOperationException($"Missing clipboard previews after layout: {_tool}, {_clipRows.Children.Count} rows, {_clips.Items.Count} entries.");
        SetExtra(Extra.Clipboard, false);
        if (_tool != Tool.None || _clipboardToolBtn.IsVisible || _clips.Items.Count != 0 || _clipRows.Children.Count != 0)
            throw new InvalidOperationException("Clipboard survived switch-off.");

        _notificationAccess = NotificationAccess.Allowed;
        AddNotice(new SystemNotification("Calendar", "Design review", "Studio 2", DateTimeOffset.Now));
        AddNotice(new SystemNotification("Files", "Export", "Holm Local.zip", DateTimeOffset.Now));
        if (!_noticeRow.IsVisible || _noticeDetails || _noticeItems.Children.Count != 0)
            throw new InvalidOperationException("Private notification text must stay closed.");
        ToggleNotices();
        await Picture("notifications");
        if (_noticeItems.Children.Count != 2) throw new InvalidOperationException("Notifications missing.");
        SetExtra(Extra.Notifications, false);
        if (_noticeRow.IsVisible || _noticeItems.Children.Count > 0 || _notices.Count > 0)
            throw new InvalidOperationException("Notification previews survived switch-off.");
        SetExtra(Extra.Weather, false);
        if (_weather != null || _weatherTimer.IsEnabled || _idleWeather.IsVisible || _weatherLine.IsVisible || !_idleClock.IsVisible)
            throw new InvalidOperationException("Weather survived switch-off.");
        _settings.TrySetCity(null);
        _hovered = false;
        ApplyState(animate: false);
        CheckChatGptAlerts(folder);
        CheckDiscordPreviews(folder);
        CheckVoiceTab(folder);
        await CheckDetachedDiscordAsync(folder);
    }
}
