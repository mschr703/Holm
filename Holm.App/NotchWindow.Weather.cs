// Modified for Holm Local by mschr703 (2026).
using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    // A manually selected city is the only location input. No GPS, IP lookup or requests on each keystroke.
    readonly DispatcherTimer _weatherTimer = new() { Interval = Weather.Every };
    CancellationTokenSource? _weatherRequest;
    WeatherNow? _weather;
    string? _weatherStatus;
    readonly StackPanel _idleWeather = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, IsVisible = false };
    readonly Border _idleWeatherIcon = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _idleWeatherText = new() { FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Dim, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };

    readonly StackPanel _weatherLine = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 2, 0, 0), Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), IsVisible = false };
    readonly Border _weatherIconHost = new() { VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _weatherTemp = new Holm.App.Controls.DotTextBlock { FontFamily = DisplayFont, FontSize = 26, FontWeight = FontWeight.Light, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _weatherText = new() { FontSize = 11, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 230, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
    readonly TextBlock _rainText = new() { FontSize = 11, Foreground = RainInk(), HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 230, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 1, 0, 0) };
    readonly TextBlock _weatherAdd = new() { Text = "+ " + L10n.T("Weather"), FontSize = 11, Foreground = Faint, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(12, 6, 0, 0), Cursor = new Cursor(StandardCursorType.Hand), IsVisible = false };
    readonly TextBlock _mediaWeatherTemp = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    readonly StackPanel _mediaWeather = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0), Background = Brushes.Transparent, MinHeight = 30, IsVisible = false, Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
    readonly Border _mediaWeatherIcon = new() { VerticalAlignment = VerticalAlignment.Center };

    static IBrush RainInk()
    {
        if (Look.Instrument || Look.Prism) return Dim;
        uint accent = Look.Current.Id == "classic" ? 0xFF64D2FF : Look.Current.Accent;
        foreach (var color in Look.Current.Fill)
            if (Designs.Contrast(accent, color) < 4.5) return Look.Ink;
        return Look.Brush(accent);
    }

    /// <summary>Builds the weather's parts and puts them beside the idle clock and the open notch's clock.</summary>
    void BuildWeather(Grid clockHeader)
    {
        _idleWeather.Children.Add(_idleWeatherIcon);
        _idleWeather.Children.Add(_idleWeatherText);
        _idleView.Children.Add(_idleWeather);

        var top = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        top.Children.Add(_weatherIconHost);
        top.Children.Add(_weatherTemp);
        _weatherLine.Children.Add(top);
        _weatherLine.Children.Add(_weatherText);
        _weatherLine.Children.Add(_rainText);
        ToolTip.SetTip(_weatherLine, L10n.T("Change the place"));
        ToolTip.SetTip(_weatherAdd, L10n.T("Show the weather for your city"));
        Grid.SetColumn(_weatherLine, 1);
        Grid.SetColumn(_weatherAdd, 1);
        clockHeader.Children.Add(_weatherLine);
        clockHeader.Children.Add(_weatherAdd);
        _weatherLine.PointerReleased += ChoosePlaceOnClick;
        _weatherAdd.PointerReleased += ChoosePlaceOnClick;
        _weatherTimer.Tick += (_, _) => RefreshWeather();
        _mediaWeather.Children.Add(_mediaWeatherIcon);
        _mediaWeather.Children.Add(_mediaWeatherTemp);
        _mediaWeather.PointerReleased += ChoosePlaceOnClick;
        _weatherLine.MaxWidth = 172;
        _weatherAdd.MaxWidth = 156;
        _weatherAdd.TextWrapping = TextWrapping.Wrap;
    }

    void ChoosePlaceOnClick(object? sender, PointerReleasedEventArgs e)
    {
        if (e.InitialPressMouseButton != MouseButton.Left) return;
        e.Handled = true;
        Dispatcher.UIThread.Post(() => ShowHub("extras"), DispatcherPriority.Background);
    }

    void StopWeather()
    {
        _weatherTimer.Stop();
        _weatherRequest?.Cancel();
        _weatherRequest = null;
        _weather = null;
        _weatherStatus = null;
        ShowWeather();
    }

    void RefreshWeather()
    {
        StopWeather();
        if (!_settings.Weather || !_opened || _settings.WeatherCity is not { IsValid: true } city || SelfTestFolder != null) return;
        _weatherRequest = new CancellationTokenSource();
        _weatherStatus = L10n.T("Loading weather…");
        ShowWeather();
        _ = LoadWeatherAsync(city, _weatherRequest);
    }

    async Task LoadWeatherAsync(WeatherPlace city, CancellationTokenSource request)
    {
        using (request)
        {
            WeatherNow? reading = null;
            try { reading = await Weather.NowAsync(city.Latitude, city.Longitude, request.Token); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            if (_weatherRequest != request || request.IsCancellationRequested || !_settings.Weather || !_opened) return;
            _weatherRequest = null;
            _weather = reading;
            _weatherStatus = reading == null ? L10n.T("Weather unavailable · will retry")
                : reading.Degrees + " · " + L10n.T(reading.Summary);
            _weatherTimer.Interval = reading == null ? TimeSpan.FromMinutes(5) : Weather.Every;
            _weatherTimer.Start();
            ShowWeather();
        }
    }

    static string RainHint(WeatherNow weather) => weather.RainInMinutes switch
    {
        null => "",
        <= 0 => L10n.Format("Rain now · {0} in the next hour", Weather.Mm(weather.RainMm)),
        int mins => L10n.Format("Rain in {0} min · {1}", mins, Weather.Mm(weather.RainMm)),
    };

    void ShowWeather()
    {
        var weather = _settings.Weather ? _weather : null;
        string city = _settings.WeatherCity?.Name ?? "";
        _idleWeather.IsVisible = _weatherLine.IsVisible = weather != null;
        _idleClock.IsVisible = weather == null;
        _weatherAdd.IsVisible = _settings.Weather && weather == null;
        _weatherAdd.Text = _weatherStatus ?? L10n.T("Choose weather city");
        _mediaWeather.IsVisible = weather != null && _settings.MediaControls && _info != null;
        if (weather != null)
        {
            _idleWeatherIcon.Child = WeatherIcons.Make(weather.RainInMinutes != null ? WeatherKind.Rain : weather.Kind, weather.IsDay, 12, Dim);
            _idleWeatherText.Text = _mediaWeatherTemp.Text = _weatherTemp.Text = weather.Degrees;
            _weatherIconHost.Child = WeatherIcons.Make(weather.Kind, weather.IsDay, 24, Look.Ink);
            _mediaWeatherIcon.Child = WeatherIcons.Make(weather.Kind, weather.IsDay, 15, Dim);
            _weatherText.Text = $"{L10n.T(weather.Summary)} · {city}";
            _rainText.Text = RainHint(weather);
            _rainText.IsVisible = _rainText.Text.Length != 0;
            ToolTip.SetTip(_mediaWeather, _weatherText.Text + "\nOpen-Meteo");
            ToolTip.SetTip(_weatherLine, _weatherText.Text + "\nOpen-Meteo · " + L10n.T("Change the place"));
        }
        else
        {
            _idleWeatherText.Text = _mediaWeatherTemp.Text = _weatherTemp.Text = "";
            _idleWeatherIcon.Child = _mediaWeatherIcon.Child = _weatherIconHost.Child = null;
            _weatherText.Text = _rainText.Text = "";
            ToolTip.SetTip(_mediaWeather, null);
            ToolTip.SetTip(_weatherLine, null);
        }
        ExtrasChanged?.Invoke();
        if (_opened && _state == NotchState.Expanded) ApplyState(animate: true);
    }
}
