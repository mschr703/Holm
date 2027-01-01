// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

/// <summary>
/// Like a phone's privacy dots: orange inside the notch while an app uses the microphone, green while one uses the
/// camera. The open notch says which apps and has a button that mutes the microphone for all of them
/// (the WPF app's MainWindow.Privacy.cs).
/// </summary>
public sealed partial class NotchWindow
{
    const string MicGlyph = "", CameraGlyph = "";
    static IBrush SensorInk(uint normal, uint onLight)
    {
        if (Look.Instrument || Look.Prism) return Look.Ink;
        foreach (var color in Look.Current.Fill)
            if (Designs.Contrast(normal, color) < 4.5)
            {
                foreach (var bg in Look.Current.Fill)
                    if (Designs.Contrast(onLight, bg) < 4.5) return Look.Ink;
                return Look.Brush(onLight);
            }
        return Look.Brush(normal);
    }

    static readonly IBrush MicOrange = SensorInk(0xFFFF9F0A, 0xFF884700);
    static readonly IBrush LiveIndicator = SensorInk(0xFF30D158, 0xFF006536);

    Func<ISensorPlatform> _createSensors = null!;
    ISensorPlatform _sensors = new NoSensorPlatform();
    bool _watchingCamera;
    HashSet<(Sensor, string)> _knownSensors = new();
    readonly StackPanel _privacyDots = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
    readonly Ellipse _microphoneDot = new() { Width = 7, Height = 7, Fill = MicOrange, IsVisible = false };
    readonly Ellipse _cameraDot = new() { Width = 7, Height = 7, Fill = LiveIndicator, Margin = new Thickness(4, 0, 0, 0), IsVisible = false };
    readonly Border _privacyHost = new() { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsVisible = false };
    readonly StackPanel _privacyRows = new() { Margin = new Thickness(2, 12, 2, 0), IsVisible = false };
    IReadOnlyList<SensorUse> _allSensors = Array.Empty<SensorUse>();

    /// <summary>Every app recording now, whatever the dot's switch says (calls show on their own).</summary>
    IReadOnlyList<SensorUse> AllSensors => _allSensors;

    /// <summary>The apps the dot is for: none when it's switched off.</summary>
    IReadOnlyList<SensorUse> SensorsInUse => _settings.Privacy ? _allSensors : Array.Empty<SensorUse>();

    void InitPrivacy(IPlatformServices platform)
    {
        _createSensors = platform.CreateSensors;
        _privacyDots.Children.Add(_microphoneDot);
        _privacyDots.Children.Add(_cameraDot);
        _privacyHost.Child = _privacyDots;
        // The dots keep their own space beside the content, as in the WPF app's second column.
        _islandContent.ColumnDefinitions = new ColumnDefinitions("*,Auto");
        Grid.SetColumn(_privacyHost, 1);
        _islandContent.Children.Add(_privacyHost);
        BuildCall();
        _islandContent.Children.Add(_listeningView);
    }

    bool _sensorsRunning, _dictating;
    readonly Grid _listeningView = new()
    {
        ColumnDefinitions = new ColumnDefinitions("Auto,Auto"), Margin = new Thickness(14, 0),
        Children = { new TextBlock { Text = L10n.T("Handy · Listening"), FontSize = 13,
            FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center } },
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        IsHitTestVisible = false, Opacity = 0,
    };
    void SyncSensors()
    {
        bool needed = _opened && SelfTestFolder == null &&
            (_settings.Privacy || _settings.Calls || DiscordTabEnabled || _settings.PauseForCalls || _settings.Dictation);
        // A microphone-only feature never starts a camera observer. A fresh backend also
        // prevents delayed callbacks from an old subscription reviving after a rapid toggle.
        if (_sensorsRunning && (!needed || _watchingCamera != _settings.Privacy))
        {
            _sensorsRunning = false;
            _sensors.Changed -= SensorsChanged;
            _sensors.Stop();
            _sensors = new NoSensorPlatform();
        }
        if (needed && !_sensorsRunning)
        {
            _sensors = _createSensors();
            _watchingCamera = _settings.Privacy;
            _sensorsRunning = true;
            _sensors.Changed += SensorsChanged;
            _sensors.Start(_watchingCamera);
        }
        if (_sensorsRunning) ReadSensors();
        else _allSensors = Array.Empty<SensorUse>();
        _knownSensors = SensorsInUse.Select(u => (u.Sensor, u.Key)).ToHashSet();
        if (_opened) ShowPrivacy();
    }
    void SensorsChanged() => Dispatcher.UIThread.Post(() =>
    {
        if (_sensorsRunning && _opened) OnSensorsChanged();
    });

    static bool IsHandy(SensorUse u) => u.Key.Equals("handy", StringComparison.OrdinalIgnoreCase)
        || u.Key.Equals("handy.exe", StringComparison.OrdinalIgnoreCase)
        || u.Name.Equals("Handy", StringComparison.OrdinalIgnoreCase);

    void ReadSensors()
        => _allSensors = _sensors.InUse.Select(u => new SensorUse(u.Camera ? Sensor.Camera : Sensor.Microphone, u.Name, u.Key, u.Since)).ToList();

    void OnSensorsChanged()
    {
        ReadSensors();
        var uses = SensorsInUse;
        var started = uses.Where(u => !_knownSensors.Contains((u.Sensor, u.Key))).ToList();
        _knownSensors = uses.Select(u => (u.Sensor, u.Key)).ToHashSet();
        ShowPrivacy();
        // Say once which app started (the camera first); the dot then stays while it records. A call shows itself.
        started.RemoveAll(u => u.Sensor == Sensor.Microphone && (u.Key == _call?.Key || u.Key == _sideCall?.Key));
        // Dictation shows itself too (Listening), so Handy's microphone isn't announced a second time over it.
        if (_settings.Dictation) started.RemoveAll(u => u.Sensor == Sensor.Microphone && IsHandy(u));
        if (started.Count == 0) return;
        var first = started[0];
        ShowPeek(first.Sensor == Sensor.Camera ? CameraGlyph : MicGlyph, L10n.Format("{0} is using the {1}", first.Name, SensorWord(first.Sensor)), "", null);
    }

    static string SensorWord(Sensor sensor) => L10n.T(sensor == Sensor.Camera ? "camera" : "microphone");

    /// <summary>The dots inside the closed notch, or the rows in the open one.</summary>
    void ShowPrivacy()
    {
        var uses = SensorsInUse;
        _microphoneDot.IsVisible = uses.Any(u => u.Sensor == Sensor.Microphone);
        _cameraDot.IsVisible = uses.Any(u => u.Sensor == Sensor.Camera);
        // The camera dot keeps its gap only after the microphone's.
        _cameraDot.Margin = new Thickness(_microphoneDot.IsVisible ? 4 : 0, 0, 0, 0);
        bool listening = _settings.Dictation && AllSensors.Any(u => u.Sensor == Sensor.Microphone && IsHandy(u));
        bool changed = listening != _dictating;
        _dictating = listening;
        _privacyHost.IsVisible = !_hovered && uses.Count != 0;
        RefreshPrivacyRows();
        ShowCall();
        UpdateCallPause();
        // The minimized idle bar is too thin to sit beside: it grows back while the dot shows (ApplyState knows).
        if (changed || _state == NotchState.Idle || _hovered) ApplyState(animate: true);
    }

    void RefreshPrivacyRows()
    {
        _privacyRows.Children.Clear();
        // The generic call row already has a system mute button. Discord's own tab
        // only controls Discord, so leave the system microphone in the privacy area.
        var (call, _) = Calls.ForNotches(AllSensors, _settings.Calls, DiscordTabEnabled, _settings.DiscordDetached);
        if (DiscordTabEnabled && call != null && Calls.IsDiscord(call.Key)) call = null;
        var uses = SensorsInUse.Where(u => call == null || u.Sensor != Sensor.Microphone || u.Key != call.Key).ToList();
        bool shown = uses.Count > 0;
        bool resize = _privacyRows.IsVisible != shown;
        _privacyRows.IsVisible = shown;

        foreach (var group in uses.GroupBy(u => u.Sensor))
        {
            var sensor = group.Key;
            var row = new Grid { Margin = new Thickness(0, 0, 0, 6), MinHeight = 26, ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
            row.Children.Add(new TextBlock
            {
                Text = sensor == Sensor.Camera ? CameraGlyph : MicGlyph, FontFamily = IconFont, FontSize = 14,
                Foreground = sensor == Sensor.Camera ? LiveIndicator : MicOrange, VerticalAlignment = VerticalAlignment.Center,
            });
            var text = new TextBlock { FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0), TextTrimming = TextTrimming.CharacterEllipsis };
            text.Inlines!.Add(new Run(string.Join(", ", group.Select(u => u.Name).Distinct())) { FontWeight = FontWeight.SemiBold });
            text.Inlines.Add(new Run($" · {SensorWord(sensor)} · {Since(group.Min(u => u.Since))}") { Foreground = Dim });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);

            if (SelfTestFolder == null && sensor == Sensor.Microphone && _sensors.TryGetMicrophoneMute(out bool muted))
            {
                var button = NotchButton.Pill(muted ? RedBrush : null);
                button.Label = muted ? L10n.T("Unmute") : L10n.T("Mute");
                button.VerticalAlignment = VerticalAlignment.Center;
                ToolTip.SetTip(button, muted ? L10n.T("The microphone is muted for every app") : L10n.T("Mute the microphone for every app"));
                button.Click += () =>
                {
                    _sensors.SetMicrophoneMute(!muted);
                    Diag.Log(muted ? "Microphone unmuted" : "Microphone muted");
                };
                Grid.SetColumn(button, 2);
                row.Children.Add(button);
            }
            _privacyRows.Children.Add(row);
        }
        if (resize && _hovered && _state == NotchState.Expanded) ApplyState(animate: true);
    }

    /// <summary>"just now", "for 12 min", "for 1 h 5 min".</summary>
    static string Since(DateTime startUtc)
    {
        var span = DateTime.UtcNow - startUtc;
        if (span < TimeSpan.FromMinutes(1)) return L10n.T("just now");
        int minutes = (int)span.TotalMinutes;
        return minutes < 60 ? L10n.Format("for {0} min", minutes) : L10n.Format("for {0} h {1} min", minutes / 60, minutes % 60);
    }
}
