using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    event Action? ExtrasChanged;

    sealed class ExtrasView(Action detach) : HubView
    {
        public override void Detach() => detach();
    }

    // One control changes one service. Other listeners and in-flight requests stay as they are.
    void SetExtra(Extra feature, bool on)
    {
        if (_settings.Enabled(feature) == on) return;
        bool saved = _settings.TrySetExtra(feature, on);
        if (saved || !on)
        {
            switch (feature)
            {
                case Extra.Weather: RefreshWeather(); break;
                case Extra.Lyrics:
                    if (!on) StopLyrics();
                    break;
                case Extra.Clipboard:
                    SyncClipboard();
                    RefreshToolBar();
                    break;
                case Extra.Notifications:
                    if (on) StartNotifications(ask: true); else StopNotifications();
                    break;
            }
            ApplyState(animate: true);
        }
        ExtrasChanged?.Invoke();
        if (!saved) UnsavedExtra(on);
    }

    HubView BuildExtras()
    {
        CancellationTokenSource? active = null;
        var panel = new StackPanel { Spacing = 10 };
        var controls = new Dictionary<Extra, (Button Row, ToggleSwitch Switch, string Label, TextBlock Status)>();
        var input = HubTheme.Field(L10n.T("Your city, for the weather"));
        var weather = Row(Extra.Weather, "\uE706", 0xFFDA8500, L10n.T("Weather"),
            L10n.T("Open-Meteo receives your city search and the coordinates used for the forecast."));
        var picker = new StackPanel { Spacing = 7, Margin = new Thickness(0, 0, 0, 4) };
        var inputRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        input.Tag = "city";
        input.MaxLength = 80;
        AutomationProperties.SetName(input, L10n.T("Choose weather city"));
        var search = HubTheme.Action(L10n.T("Search"));
        search.Tag = "search";
        var forget = HubTheme.Action(L10n.T("Forget city"));
        forget.Tag = "forget-city";
        var savedCity = Description("");
        savedCity.VerticalAlignment = VerticalAlignment.Center;
        inputRow.Children.Add(savedCity);
        inputRow.Children.Add(input);
        AddButton(inputRow, search, 1);
        AddButton(inputRow, forget, 2);
        var hint = Description("");
        var choices = new StackPanel { Spacing = 4 };
        var automatic = OptionRow("automatic-weather", L10n.T("Approximate location"),
            L10n.T("Ask the system when refreshing the forecast. Only coordinates rounded to 0.1° go to Open-Meteo. Your manual city stays saved."),
            () => _settings.WeatherAutoLocation, on =>
            {
                if (!_settings.Weather) return;
                bool saved = _settings.ChangeSwitch(_settings.WeatherAutoLocation, on, v => _settings.WeatherAutoLocation = v);
                if (saved || !on) { ResetSearch(); input.Text = ""; RefreshWeather(); }
                if (!saved) UnsavedExtra(on);
            });
        picker.Children.Add(automatic);
        var locationActions = new WrapPanel { Orientation = Orientation.Horizontal };
        var reload = HubTheme.Action(L10n.T("Refresh weather"));
        reload.Tag = "refresh-weather";
        reload.Margin = new Thickness(0, 0, 8, 0);
        reload.Click += (_, _) => RefreshWeather();
        locationActions.Children.Add(reload);
        var howTo = Description(L10n.T("Allow location for desktop apps in Windows Settings → Privacy & security → Location."));
        howTo.Margin = new Thickness(0, 5, 0, 0);
        picker.Children.Add(howTo);
        picker.Children.Add(locationActions);
        picker.Children.Add(inputRow);
        hint.IsVisible = false;
        picker.Children.Add(hint);
        picker.Children.Add(choices);
        weather.Children.Add(picker);
        var lyrics = Row(Extra.Lyrics, "\uEC4F", 0xFFCE4662, L10n.T("Lyrics"),
            L10n.T("Show synced lyrics in the open player. LRCLIB receives the title, artist, album and duration."));
        var track = Description("");
        track.MaxLines = 2;
        track.TextTrimming = TextTrimming.CharacterEllipsis;
        track.Tag = "now-playing";
        lyrics.Children.Add(track);
        Row(Extra.Clipboard, ClipboardGlyph, 0xFF238672, L10n.T("Clipboard history"),
            L10n.T("Keep the last 20 texts and images in memory. Private markers are respected. Unmarked secrets may appear. Switching off clears the list."));
        var notices = Row(Extra.Notifications, NoticeGlyph, 0xFF497AC8, L10n.T("Notifications"),
            L10n.T("Open the list to read new notifications. You can enable Discord previews under Alerts. Switching off clears the list."));
        var permissions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var retry = HubTheme.Action(L10n.T("Try again"));
        retry.Click += (_, _) => { StartNotifications(ask: true); Refresh(); };
        permissions.Children.Add(retry);
        if (_notifications.CanOpenSettings)
        {
            var open = HubTheme.Action(L10n.T("Windows settings"));
            open.Click += (_, _) => _notifications.OpenSettings();
            permissions.Children.Add(open);
        }
        notices.Children.Add(permissions);

        void ResetSearch()
        {
            active?.Cancel();
            active = null;
            choices.Children.Clear();
            hint.IsVisible = false;
            search.IsEnabled = (input.Text ?? "").Trim().Length >= 2;
        }
        void Hint(string text)
        {
            hint.Text = text;
            hint.IsVisible = true;
        }
        void Pick(WeatherPlace? city)
        {
            ResetSearch();
            if (!_settings.TrySetCity(city))
            {
                Hint(L10n.T("Could not save your choice. The previous setting is still active."));
                return;
            }
            input.Text = "";
            RefreshWeather();
        }
        async Task SearchAsync()
        {
            var query = (input.Text ?? "").Trim();
            if (!_settings.Weather || _settings.WeatherAutoLocation || query.Length < 2 || active != null) return;
            ResetSearch();
            using var request = active = new CancellationTokenSource();
            search.IsEnabled = false;
            Hint(L10n.T("Searching…"));
            try
            {
                var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                IReadOnlyList<WeatherPlace> results = SelfTestFolder != null
                    ? new[] { new WeatherPlace("Bremen", "Bremen", 53.08, 8.8) }
                    : await Weather.SuggestAsync(query, request.Token, language: language == "gsw" ? "de" : language);
                if (active != request || !_settings.Weather) return;
                hint.IsVisible = results.Count == 0;
                if (results.Count == 0) Hint(L10n.T("No places found."));
                foreach (var place in results)
                {
                    var item = HubTheme.Action(place.Label);
                    item.Tag = place;
                    item.HorizontalAlignment = HorizontalAlignment.Stretch;
                    item.HorizontalContentAlignment = HorizontalAlignment.Left;
                    item.Click += (_, _) => Pick(place);
                    choices.Children.Add(item);
                }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                if (active == request) Hint(L10n.T("City search unavailable. Try again."));
            }
            finally
            {
                if (active == request) { active = null; search.IsEnabled = true; }
            }
        }
        search.Click += (_, _) => _ = SearchAsync();
        forget.Click += (_, _) => Pick(null);
        input.TextChanged += (_, _) => ResetSearch();
        input.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { e.Handled = true; _ = SearchAsync(); }
        };

        void Refresh()
        {
            picker.IsVisible = _settings.Weather || _settings.WeatherCity != null;
            automatic.IsVisible = _settings.Weather;
            locationActions.IsVisible = _settings.Weather && (_settings.WeatherAutoLocation || _settings.WeatherCity is { IsValid: true });
            howTo.IsVisible = _weatherLocationMissing && OperatingSystem.IsWindows();
            reload.IsEnabled = _weatherRequest == null;
            track.IsVisible = _settings.MediaControls;
            track.Text = !_settings.MediaControls ? null :
                _info is { } song && !string.IsNullOrWhiteSpace(song.Title)
                    ? (song.IsPlaying ? L10n.T("Playing") : L10n.T("Paused")) + " · " + song.Title
                        + (string.IsNullOrWhiteSpace(song.Artist) ? "" : " · " + song.Artist)
                    : L10n.T("Waiting for your player to share a title.");
            inputRow.IsVisible = !_settings.WeatherAutoLocation || !_settings.Weather;
            input.IsVisible = search.IsVisible = _settings.Weather && !_settings.WeatherAutoLocation;
            savedCity.Text = !_settings.Weather ? _settings.WeatherCity?.Label : null;
            savedCity.IsVisible = !_settings.Weather && _settings.WeatherCity != null;
            if (!_settings.Weather) { ResetSearch(); input.Text = ""; }
            forget.IsVisible = _settings.WeatherCity != null;
            permissions.IsVisible = _settings.Notifications && _notificationAccess is NotificationAccess.Denied or NotificationAccess.Unavailable;
            foreach (var (key, entry) in controls)
            {
                bool on = _settings.Enabled(key);
                if (entry.Switch.IsOn != on) entry.Switch.Set(on, _settings.Animations);
                AutomationProperties.SetName(entry.Row, entry.Label + " · " + (on ? L10n.T("On") : L10n.T("Off")));
                string? detail = !on ? null : key switch
                {
                    Extra.Weather when _settings.WeatherAutoLocation => _weatherStatus,
                    Extra.Weather when _settings.WeatherCity is { IsValid: true } city =>
                        city.Label + (_weatherStatus == null ? "" : " · " + _weatherStatus),
                    Extra.Lyrics when !_settings.MediaControls => L10n.T("Enable media controls on the Start page to see lyrics."),
                    Extra.Lyrics => _lyricsStatus,
                    Extra.Clipboard when _clipUnavailable => L10n.T("Clipboard changes unavailable on this desktop."),
                    Extra.Notifications => _notificationAccess switch
                    {
                        NotificationAccess.Checking => L10n.T("Checking notification access…"),
                        NotificationAccess.Denied => L10n.T("Notification access denied. Allow access and try again."),
                        NotificationAccess.Unavailable => L10n.T("This system does not provide notification access."),
                        _ => null,
                    },
                    _ => null,
                };
                entry.Status.Text = detail;
                entry.Status.IsVisible = !string.IsNullOrEmpty(detail);
            }
        }
        ResetSearch();
        Refresh();
        ExtrasChanged += Refresh;
        return new ExtrasView(() => { ExtrasChanged -= Refresh; ResetSearch(); }) { Child = HubTheme.Scroller(panel) };

        static void AddButton(Grid grid, Button button, int column)
        {
            button.Margin = new Thickness(7, 0, 0, 0);
            Grid.SetColumn(button, column);
            grid.Children.Add(button);
        }

        static TextBlock Description(string text) => new()
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Foreground = HubTheme.Dim, FontSize = 12,
        };

        StackPanel Row(Extra key, string glyph, uint color, string label, string description)
        {
            var column = new StackPanel { Spacing = 9 };
            var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            var tile = HubTheme.IconTile(glyph, Color.FromUInt32(color));
            tile.Margin = new Thickness(0, 0, 14, 0);
            grid.Children.Add(tile);
            var text = new StackPanel { Spacing = 3 };
            text.Children.Add(new TextBlock { Text = label, FontSize = 14, Foreground = Look.Ink, FontWeight = FontWeight.SemiBold });
            text.Children.Add(Description(description));
            var status = Description("");
            status.Foreground = Look.Ink;
            text.Children.Add(status);
            Grid.SetColumn(text, 1);
            grid.Children.Add(text);
            var toggle = new ToggleSwitch { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
            toggle.Set(_settings.Enabled(key), false);
            Grid.SetColumn(toggle, 2);
            grid.Children.Add(toggle);
            var row = new Button
            {
                Tag = key, Content = grid, HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(0, 5),
                Cursor = new Cursor(StandardCursorType.Hand), CornerRadius = new CornerRadius(HubTheme.Round(7)),
            };
            row.Click += (_, _) =>
            {
                SetExtra(key, !_settings.Enabled(key));
                if (key == Extra.Weather && _settings.Weather && !_settings.WeatherAutoLocation && _settings.WeatherCity == null) input.Focus();
            };
            column.Children.Add(row);
            controls.Add(key, (row, toggle, label, status));
            panel.Children.Add(new Border
            {
                Background = HubTheme.Card, CornerRadius = new CornerRadius(HubTheme.Round(12)),
                Padding = new Thickness(14, 8), Child = column,
            });
            return column;
        }
    }
}
