// Modified for Holm Local by mschr703 (2026).
using System;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Holm.App.Controls;

namespace Holm.App;

public sealed partial class NotchWindow
{
    readonly StackPanel _notchStatus = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 13, IsVisible = false, IsHitTestVisible = false,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };
    readonly TextBlock _notchTime = new DotTextBlock
    {
        FontSize = 12, FontWeight = FontWeight.SemiBold, Foreground = Look.Ink, MinWidth = 33,
        TextAlignment = TextAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center,
    };
    readonly StackPanel _notchBattery = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center,
    };
    readonly BatteryGlyph _notchCell = new();
    readonly TextBlock _notchPercent = new()
    {
        FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Look.Ink, MinWidth = 27,
        TextAlignment = TextAlignment.Right,
        VerticalAlignment = VerticalAlignment.Center,
    };

    void BuildNotchStatus()
    {
        _notchBattery.Children.Add(_notchPercent);
        _notchBattery.Children.Add(new Viewbox { Child = _notchCell, Width = 21, Height = 11 });
        _notchStatus.Children.Add(_notchTime);
        _notchStatus.Children.Add(_notchBattery);
    }

    // The usual icon and activity keep their own space at each end. The middle belongs to the pins.
    static void MakeStatusRoom(Grid view, Control right)
    {
        view.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
        Grid.SetColumn(right, 2);
    }

    bool ShowNotchBattery => _settings.NotchBattery && _power.HasBattery && _power.Percent is >= 0 and <= 100;
    bool HasNotchStatus => _settings.NotchClock || ShowNotchBattery;

    void UpdateNotchBattery()
    {
        _notchBattery.IsVisible = ShowNotchBattery;
        if (!_notchBattery.IsVisible) return;
        _notchCell.Level = _power.Percent;
        _notchCell.Charging = _power.OnAc;
        _notchPercent.Text = $"{_power.Percent}%";
        AutomationProperties.SetName(_notchBattery, L10n.Format("Battery level {0}", _notchPercent.Text));
    }

    // Use the existing minute tick and power events. Only one closed view is active at a time,
    // so the strip travels with that view and shares its fade when the notch opens.
    double PlaceNotchStatus(NotchState target, bool mini, double width)
    {
        _idleClock.IsVisible = !_idleWeather.IsVisible && !_settings.NotchClock;
        Grid.SetColumnSpan(_idleClock, HasNotchStatus ? 1 : 3);
        Grid? view = target switch
        {
            NotchState.Idle when !mini => _idleView,
            NotchState.Media => _compactView,
            NotchState.Timer => _timerView,
            NotchState.Call => _callView,
            NotchState.Download => _downloadView,
            NotchState.Listening => _listeningView,
            _ => null,
        };
        if (view == null) return width;
        _notchStatus.IsVisible = HasNotchStatus;
        if (!_notchStatus.IsVisible) return width;
        if (_notchStatus.Parent != view)
        {
            if (_notchStatus.Parent is Grid previous) previous.Children.Remove(_notchStatus);
            Grid.SetColumn(_notchStatus, view == _downloadView ? 3 : 1);
            _notchStatus.Margin = view == _downloadView || view == _listeningView
                ? new Thickness(14, 0, 0, 0) : default;
            view.Children.Add(_notchStatus);
        }
        _notchTime.IsVisible = _settings.NotchClock;
        UpdateNotchBattery();

        // Measure the actual labels and icons, including a long timer, negative temperatures and
        // reminder times. Reserve a little extra so the notch stays still as the digits change.
        var margin = _wingBase.TryGetValue(view, out var saved) ? saved : view.Margin;
        double needed = margin.Left + margin.Right;
        foreach (var child in view.Children)
        {
            if (!child.IsVisible) continue;
            // The download name is the only flexible label and may be arbitrarily long.
            if (child == _downloadName) { needed += 108; continue; }
            child.Measure(Size.Infinity);
            double content = child.DesiredSize.Width;
            if (content == 0) continue;
            needed += content + (child == _notchStatus ? 6 : 12);
        }
        return Math.Max(width, Math.Ceiling(needed));
    }
}
