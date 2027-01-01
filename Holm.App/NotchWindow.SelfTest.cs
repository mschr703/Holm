// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

/// <summary>
/// A run without a person, for CI on each system: <c>HOLM_SELFTEST=folder</c> starts the app as usual, opens the
/// notch by itself, reads what the backend offers, saves a picture of the closed and the open notch into the folder
/// and quits with exit code 0. A native call declared wrong crashes the process instead, and a picture that differs
/// from another system's shows where the look drifted apart.
/// </summary>
public sealed partial class NotchWindow
{
    static readonly string? SelfTestFolder = Environment.GetEnvironmentVariable("HOLM_SELFTEST") is { Length: > 0 } f ? f : null;
    List<long>? _selfTestMotionFrames;

    void StartSelfTest()
    {
        if (SelfTestFolder == null) return;
        _ = RunSelfTestAsync(SelfTestFolder);
    }

    async Task RunSelfTestAsync(string folder)
    {
        int exitCode = 0;
        try
        {
            Directory.CreateDirectory(folder);
            await Task.Delay(2500);
            _hovered = false;
            ApplyState(animate: false);
            if (_expandedView.IsVisible)
                throw new InvalidOperationException("The closed notch still lays out the expanded view.");
            FreezeForPicture();
            Snapshot(Path.Combine(folder, "closed.png"));
            CheckMediaButtonAlignment();
            var motionFrames = new List<long>();
            _selfTestMotionFrames = motionFrames;
            _hovered = true;
            ApplyState(animate: true);
            await Task.Delay(3000);
            _selfTestMotionFrames = null;
            // An actual pointer can enter or leave the notch while the app is posing.
            _hovered = true;
            ApplyState(animate: false);
            // A snap can release the opening headroom. X11 reports the new client width asynchronously.
            if (Math.Abs(ClientSize.Width - Width) * RenderScaling >= 1)
                await Task.Delay(200);
            if (!_expandedView.IsVisible)
                throw new InvalidOperationException("The open notch has the wrong views in layout.");
            FreezeForPicture();
            Snapshot(Path.Combine(folder, "open.png"));
            CheckExpandedVolumeFeedback();
            await CheckWideSpringFrameAsync();
            CheckOpeningContentSteady();
            await CheckEdgePlacementAsync(folder);
            CheckContentWidth();
            CheckReminderListScrolls();
            await SnapshotAiUsageAsync(folder);
            await SnapshotCalculatorAsync(folder);
            ShowTool(Tool.None);
            ApplyState(animate: false);
            await SnapshotHubAsync(folder);

            bool volume = _audio.TryGetVolume(out float level, out bool muted);
            var power = _power;
            var report = string.Join(Environment.NewLine,
                $"system: {Environment.OSVersion} ({System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture})",
                $"backend: {_platform.GetType().Name}",
                $"scaling: {RenderScaling}",
                DescribeMotionFrames(motionFrames),
                $"volume: {(volume ? $"{level:0.00}{(muted ? " muted" : "")}" : "none")}",
                $"meter: {(_audio.MeterWorking ? "follows the sound" : "bounces")}",
                $"battery: {(power.HasBattery ? $"{power.Percent} %{(power.OnAc ? ", plugged in" : "")}" : "none")}",
                $"media: {(_info == null ? "nothing playing" : $"{_info.Title} ({_info.App})")}",
                $"state: {_state}, shape {_shapeW} x {_shapeH}",
                // Where the notch sits in the window: pictures from two systems only match when this does.
                $"window: {Bounds.Width:0.#} x {Bounds.Height:0.#}, root at {_root.TranslatePoint(new Point(0, 0), this)}, island {_island.Bounds}",
                $"corners: {Corners(folder)}");
            File.WriteAllText(Path.Combine(folder, "report.txt"), report + Environment.NewLine);
            Console.WriteLine(report);
        }
        catch (Exception e)
        {
            File.WriteAllText(Path.Combine(folder, "failure.txt"), e.ToString());
            Console.Error.WriteLine("Self-test failed: " + e);
            exitCode = 1;
        }
        Dispatcher.UIThread.Post(() => { Close(); Environment.Exit(exitCode); });
    }
    static string DescribeMotionFrames(List<long> frames)
    {
        if (frames.Count < 2) return "opening frame callbacks: no sample";
        double fps = (frames.Count - 1) / Stopwatch.GetElapsedTime(frames[0], frames[^1]).TotalSeconds;
        var intervals = frames.Zip(frames.Skip(1), (first, next) => Stopwatch.GetElapsedTime(first, next).TotalMilliseconds)
            .OrderBy(ms => ms).ToArray();
        double p90 = intervals[(int)Math.Ceiling(intervals.Length * 0.9) - 1];
        return $"opening frame callbacks: {fps:0.#}/s, 90th percentile interval {p90:0.#} ms ({frames.Count} frames)";
    }

    async Task CheckWideSpringFrameAsync()
    {
        double restingWidth = Width;
        // Put the width spring past its target, as a quick open can do.
        _wSpring.Snap(_shapeW * 1.25);
        _wSpring.Retarget(_shapeW, 0.34, 0.63);
        _motionRunning = true;
        _motionLastTick = System.Diagnostics.Stopwatch.GetTimestamp();
        StepShape(Stopwatch.GetTimestamp());
        _motionRunning = false;
        // X11 reports the new client size asynchronously after the resize request.
        await Task.Delay(200);
        UpdateLayout();
        CheckNotchWidth();

        double reservedWidth = Width, reservedHeight = Height;
        OnShapeSettled();
        if (Width != reservedWidth || Height != reservedHeight)
            throw new InvalidOperationException("The animated overlay resized at the end of opening.");

        // Drive a complete close without real pointer events interrupting it.
        _hovered = false;
        ApplyState(animate: true);
        var closingSurface = (Width, Height, Position);
        for (int frame = 0; _motionRunning && frame < 240; frame++)
            StepShape(_motionLastTick + Stopwatch.Frequency / 60);
        if (_motionRunning || _shapeAnimating || _state == NotchState.Expanded)
            throw new InvalidOperationException("The closing notch did not settle.");
        if ((Width, Height, Position) != closingSurface)
            throw new InvalidOperationException("The animated overlay resized or moved at the end of closing.");
        if (_hitRegionHeight != _shapeH * _shapeScale * 1.15 + 2 || _hitRegionHeight >= Height)
            throw new InvalidOperationException("The closed notch did not release its reserved input area.");

        _hovered = true;
        double displayWidth = _screenWidth;
        _screenWidth = 400;
        ApplyState(animate: false);
        await Task.Delay(200);
        UpdateLayout();
        CheckNotchWidth();
        if (Width > _screenWidth)
            throw new InvalidOperationException("The notch window is wider than its display.");

        _screenWidth = displayWidth;
        ApplyState(animate: false);
        if (Width != restingWidth)
            throw new InvalidOperationException("The notch window did not return to its resting width.");
    }

    /// <summary>The open notch's content stays put while the shape grows around it: rounding it twice moved it a pixel to
    /// and fro each frame, and the opening notch shook.</summary>
    void CheckOpeningContentSteady()
    {
        _hovered = false;
        ApplyState(animate: false);
        _hovered = true;
        ApplyState(animate: true);
        var centres = new List<double>();
        for (int frame = 0; _motionRunning && frame < 240; frame++)
        {
            StepShape(_motionLastTick + Stopwatch.Frequency / 60);
            UpdateLayout();
            // The view's centre: its own opening scale (top centre) doesn't move it.
            if (_expandedView.TranslatePoint(new Point(_expandedView.Bounds.Width / 2, 0), this) is { } centre)
                centres.Add(centre.X);
        }
        if (centres.Count == 0 || centres.Max() - centres.Min() > 0.01)
            throw new InvalidOperationException(
                $"The open notch's content moved sideways while opening: {string.Join(", ", centres.Distinct().Select(x => x.ToString("0.###")))}.");
        ApplyState(animate: false);
    }

    void CheckContentWidth()
    {
        double previous = _settings.ExpandedWidth;
        try
        {
            foreach (double width in new[] { AppSettings.MinExpandedWidth, 460, 520, AppSettings.MaxExpandedWidth })
            {
                _settings.ExpandedWidth = width;
                ApplyState(animate: false);
                UpdateLayout();
                if (Math.Abs(_expandedView.Bounds.Width - (width - 40)) > 1)
                    throw new InvalidOperationException($"Expected 20 px insets at {width}, got {_expandedView.Bounds.Width} px of content.");
            }
        }
        finally
        {
            _settings.ExpandedWidth = previous;
            ApplyState(animate: false);
            UpdateLayout();
        }
    }

    async Task SnapshotCalculatorAsync(string folder)
    {
        bool keypad = _settings.CalculatorKeypad, scientific = _settings.CalculatorScientific; // a self-test never saves them
        _calcBox.Text = "sqrt(2) × 3! + 15%";
        foreach (string key in "1 2 + 3 *".Split(' ')) _keypad.Press(key); // × stays lit
        foreach (var (picture, pad, keys) in new[]
                 {
                     ("calculator.png", false, false), ("calculator-scientific.png", false, true),
                     ("calculator-keypad.png", true, false), ("calculator-keypad-scientific.png", true, true),
                 })
        {
            _settings.CalculatorKeypad = pad;
            _settings.CalculatorScientific = keys;
            ShowTool(Tool.Calculator);
            ApplyState(animate: false);
            await Task.Delay(800); // the page fades in
            FreezeForPicture();
            Snapshot(Path.Combine(folder, picture));
        }
        _settings.CalculatorKeypad = keypad;
        _settings.CalculatorScientific = scientific;
        _calcBox.Text = "";
        _keypad.Press("C");
    }

    void CheckReminderListScrolls()
    {
        var due = DateTime.UtcNow.AddDays(1);
        var added = Enumerable.Range(1, 8).Select(i => _reminders.Add($"Test reminder {i}", due.AddMinutes(i))).ToArray();
        try
        {
            ShowTool(Tool.Reminders);
            ApplyState(animate: false);
            UpdateLayout();
            var scroll = (ScrollViewer)_remindersPage.Children[^1];
            if (_reminderRows.Children.Count != _reminders.Items.Count || scroll.Extent.Height <= scroll.Viewport.Height)
                throw new InvalidOperationException("Additional reminders cannot be reached by scrolling.");
            scroll.Offset = new Vector(0, scroll.Extent.Height);
            if (scroll.Offset.Y <= 0)
                throw new InvalidOperationException("The reminder list would not scroll.");
        }
        finally
        {
            foreach (var reminder in added) _reminders.Remove(reminder.Id);
            ShowTool(Tool.None);
            ShowReminderRows();
        }
    }
    async Task SnapshotAiUsageAsync(string folder)
    {
        var now = DateTime.UtcNow;
        _settings.CodexUsage = _settings.ClaudeUsage = true;
        var samples = new[]
        {
            new AiUsageSnapshot(AiTool.ClaudeCode, now.AddMinutes(-1), new AiUsageLimit[] { new(32, 300, now.AddMinutes(52)), new(68, 10080, now.AddDays(3)) }),
            new AiUsageSnapshot(AiTool.Codex, now, new AiUsageLimit[] { new(74, 300, now.AddMinutes(16)), new(41, 10080, now.AddDays(2)) }),
        };
        _hovered = false;
        // A connected provider must remain discoverable if only Codex has a report.
        ShowAiUsage([samples[1]]);
        ApplyState(animate: false);
        if (!AiWingsShown.Left || !AiWingsShown.Right || _aiLeft?.Number.Text != "–" || _aiRight?.Number.Text != "74%")
            throw new InvalidOperationException("Claude disappeared or showed a made-up percentage.");
        ShowAiUsage([]);
        ApplyState(animate: false);
        if (_aiLeft?.Number.Text != "–" || _aiRight?.Number.Text != "–")
            throw new InvalidOperationException("Expired measurements survived in the notch.");
        _aiRingHot = true;
        OpenFromAiRing();
        if (_tool != Tool.Ai) throw new InvalidOperationException("An empty ring did not open the usage page.");
        ShowTool(Tool.None);
        _settings.CodexUsage = false;
        ShowAiUsage([samples[0] with { Limits = [new(0, 300, now.AddMinutes(22))] }]);
        ApplyState(animate: false);
        if (AiWingsShown.Left || !AiWingsShown.Right || _aiRight?.Number.Text != "0%")
            throw new InvalidOperationException("A real zero must remain visible for Claude alone.");
        _settings.CodexUsage = true;
        if (_claudeDesktop != null)
        {
            _settings.ClaudeDesktopUsage = true;
            ShowAiUsage([new(AiTool.ClaudeDesktop, now, [new(63, 10080, now.AddDays(1))]), samples[1]]);
            ApplyState(animate: false);
            if (!AiWingsShown.Left || _aiLeft?.Number.Text != "63%" || _aiRight?.Number.Text != "74%")
                throw new InvalidOperationException("The Claude Desktop badge must coexist with Codex.");
            _settings.ClaudeRing = false;
            ApplyState(animate: false);
            if (AiWingsShown.Left || !AiWingsShown.Right || !DesktopEnabled || _aiRight?.Number.Text != "74%")
                throw new InvalidOperationException("Hiding the Claude ring changed a desktop connection or hid Codex.");
            _settings.ClaudeRing = true;
            _settings.ClaudeDesktopUsage = false;
        }
        ShowAiUsage(samples);
        ApplyState(animate: false);
        await Task.Delay(350);
        if (!AiWingsShown.Left || !AiWingsShown.Right) throw new InvalidOperationException("The usage rings are missing.");
        FreezeForPicture();
        Snapshot(Path.Combine(folder, "usage-rings.png"));
        await CheckNotchStatusAsync(folder);
        _aiRingHot = true;
        SetExpanded(true);
        ApplyState(animate: false);
        await Task.Delay(650);
        if (_tool != Tool.Ai || !_aiPage.IsVisible) throw new InvalidOperationException("A usage ring did not open the limits.");
        if (_aiPage.Extent.Height > _aiPage.Viewport.Height + 1)
            throw new InvalidOperationException("The four usage limits do not fit together.");
        FreezeForPicture();
        Snapshot(Path.Combine(folder, "usage.png"));
        ShowTool(Tool.None);
        _settings.CodexUsage = _settings.ClaudeUsage = false;
        ShowAiUsage(Array.Empty<AiUsageSnapshot>());
        ApplyState(animate: false);
        if (_aiToolBtn.IsVisible || AiWingsShown.Left || AiWingsShown.Right)
            throw new InvalidOperationException("Usage controls survived disconnect.");

        _info = new MediaInfo
        {
            IsPlaying = true, Title = "Field recordings", Artist = "Local player", App = "Player",
            Duration = TimeSpan.FromMinutes(4), Position = TimeSpan.FromSeconds(81),
            CanSeek = true, CanPlayPause = true, CanPrevious = true, CanNext = true,
            CanShuffle = true, Shuffle = false, CanRepeat = true, Repeat = 0, Accent = Avalonia.Media.Color.FromRgb(84, 180, 236),
        };
        RefreshMediaUi();
        ApplyState(animate: false);
        await Task.Delay(600);
        if (!_mediaPanel.IsVisible) throw new InvalidOperationException("Missing player.");
        FreezeForPicture();
        Snapshot(Path.Combine(folder, "media.png"));
        _info = null;
        RefreshMediaUi();
        ApplyState(animate: false);
    }
    async Task CheckNotchStatusAsync(string folder)
    {
        var savedPower = _power;
        bool weather = _settings.Weather, animations = _settings.Animations;
        _settings.Animations = false;
        _settings.ClaudeRing = false;
        _settings.NotchClock = _settings.NotchBattery = true;
        _settings.Weather = true;
        _weather = new WeatherNow(-12, 2, true, null, 0);
        ShowWeather();

        void Pose()
        {
            _hovered = false;
            ApplyState(animate: false);
            FreezeForPicture();
        }
        void CheckRow(Grid view, params Control[] parts)
        {
            if (_notchStatus.Parent != view || !_notchStatus.IsEffectivelyVisible ||
                _notchTime.Text != "09:41" || !_notchTime.IsVisible || !_notchBattery.IsVisible ||
                _notchPercent.Text != $"{_power.Percent}%" || _notchCell.Charging != _power.OnAc)
                throw new InvalidOperationException("The pinned clock or battery did not follow the active view.");
            double end = 0;
            foreach (var part in parts)
            {
                if (!part.IsEffectivelyVisible || part.Bounds.Width <= 0 ||
                    part.TranslatePoint(default, _islandContent) is not { } at ||
                    at.X < end || at.X + part.Bounds.Width > _islandContent.Bounds.Width + 1)
                    throw new InvalidOperationException($"A closed notch item is missing or overlaps its neighbour in {_state}.");
                end = at.X + part.Bounds.Width;
            }
        }

        Pose();
        await Task.Delay(250);
        Pose();
        if (AiWingsShown.Left || !AiWingsShown.Right || _aiLeft?.Panel.IsHitTestVisible != false ||
            _aiRight?.Number.Text != "74%" || !_settings.ClaudeUsage || _aiUsage.Count != 2 || _idleClock.IsVisible)
            throw new InvalidOperationException("Hiding Claude must preserve its reading and leave only Codex visible.");
        var codex = _aiRight.Value.Panel;
        CheckRow(_idleView, _idleWeather, _notchTime, _notchPercent, _notchCell, codex);
        Snapshot(Path.Combine(folder, "notch-status.png"));

        bool Shows(string name) => _aiPage.GetVisualDescendants().OfType<TextBlock>()
            .Any(t => t.Text?.StartsWith(name, StringComparison.Ordinal) == true);
        _aiRingHot = true;
        SetExpanded(true);
        ApplyState(animate: false);
        FillAiPage();
        FreezeForPicture();
        if (!Shows("Codex") || Shows("Claude"))
            throw new InvalidOperationException("The Codex ring revealed a hidden Claude provider.");
        Snapshot(Path.Combine(folder, "notch-status-usage.png"));
        ShowTool(Tool.None);
        ShowTool(Tool.Ai);
        FreezeForPicture();
        if (!Shows("Codex") || !Shows("Claude"))
            throw new InvalidOperationException("Ring visibility changed the complete usage page.");
        SetExpanded(false);

        _power = new PowerState(true, 100, true, false);
        _info = new MediaInfo { IsPlaying = true, Title = "Field recordings", Artist = "Local player", App = "Player" };
        RefreshMediaUi();
        Pose();
        CheckRow(_compactView, _compactArt, _notchTime, _notchBattery, _eqPanel, codex);
        Snapshot(Path.Combine(folder, "notch-status-media.png"));

        var readings = _aiUsage;
        _settings.ClaudeRing = true;
        ShowAiUsage(readings.Select(r => r with { Limits = [new(100, 300, DateTime.UtcNow.AddMinutes(5))] }).ToArray());
        Pose();
        CheckRow(_compactView, _aiLeft.Value.Panel, _compactArt, _notchTime, _notchBattery, _eqPanel, codex);
        _settings.ClaudeRing = false;
        ShowAiUsage(readings);

        var now = DateTime.UtcNow;
        _timer = new Countdown(TimeSpan.FromMinutes(125), now);
        _timer.Pause(now);
        ShowTimer();
        Pose();
        CheckRow(_compactView, _compactArt, _notchTime, _notchBattery, _compactTimer, codex);
        _info = null;
        RefreshMediaUi();
        _power = new PowerState(true, 0, false, false);
        Pose();
        CheckRow(_timerView, _notchTime, _notchBattery, _timerText, codex);
        Snapshot(Path.Combine(folder, "notch-status-timer.png"));
        _timer = null;
        ShowTimer();

        _download = new WinNotch.Notify.Download
        {
            Name = "A deliberately long file name for the closed notch.zip",
            Bytes = 2_500_000_000, BytesPerSecond = 120_000_000,
        };
        RefreshDownload();
        Pose();
        CheckRow(_downloadView, _downloadName, _downloadSize, _notchTime, _notchBattery);
        _download = null;
        RefreshDownload();
        _dictating = true;
        Pose();
        CheckRow(_listeningView, _listeningView.Children[0], _notchTime, _notchBattery);
        _dictating = false;

        _call = new SensorUse(Sensor.Microphone, "Studio", "studio", now.AddMinutes(-125));
        _callMutedIcon.IsVisible = true;
        UpdateCallTime();
        Pose();
        CheckRow(_callView, _callLogoHost, _notchTime, _notchBattery, _callMutedIcon, _callTime);
        _call = null;
        _callMutedIcon.IsVisible = false;
        UpdateCallTime();

        _power = default;
        Pose();
        if (_notchBattery.IsVisible || !_notchTime.IsVisible || !_idleWeather.IsVisible)
            throw new InvalidOperationException("A missing battery must not display a fictitious value.");
        _power = savedPower;
        _settings.NotchClock = false;
        Pose();
        if (_notchTime.IsVisible || !_notchBattery.IsVisible || !_idleWeather.IsVisible)
            throw new InvalidOperationException("Unpinning time hid the battery or weather.");
        _settings.NotchBattery = false;
        _settings.CodexRing = false;
        Pose();
        if (_notchStatus.IsVisible || AiWingsShown.Left || AiWingsShown.Right || !_settings.AiUsage)
            throw new InvalidOperationException("Unpinning everything changed usage settings or left empty space.");
        _settings.Weather = weather;
        _weather = null;
        ShowWeather();
        _settings.ClaudeRing = true;
        Pose();
        if (!_idleClock.IsVisible || AiWingsShown.Left || _aiRight?.Number.Text != "32%")
            throw new InvalidOperationException("Hiding only Codex lost the idle clock or the Claude reading.");
        _settings.CodexRing = true;
        Pose();
        _settings.Animations = animations;
    }

    void CheckNotchWidth()
    {
        var left = _backdrop.TranslatePoint(new Point(0, 0), this);
        var right = _backdrop.TranslatePoint(new Point(_backdrop.Width, 0), this);
        if (left is null || right is null || left.Value.X < 0 || right.Value.X > ClientSize.Width ||
            left.Value.X < HitCentre - _hitRegionWidth / 2 || right.Value.X > HitCentre + _hitRegionWidth / 2)
            throw new InvalidOperationException(
                $"Notch edges at {left?.X:0.##} and {right?.X:0.##}, client width {ClientSize.Width:0.##}, " +
                $"requested width {Width:0.##}, hit region width {_hitRegionWidth:0.##}.");

    }

    void CheckExpandedVolumeFeedback()
    {
        bool statusShown = _statusSection.IsVisible;
        _statusSection.IsVisible = false;
        OnVolumeChanged(0.6f, muted: false);
        if (!_expandedVolumeView.IsVisible || _state != NotchState.Expanded)
            throw new InvalidOperationException("The open notch did not show the volume with Status hidden.");
        _volumeTimer.Stop();
        _volumePeek = false;
        _statusSection.IsVisible = statusShown;
        ApplyState(animate: false);
    }

    static void CheckMediaButtonAlignment()
    {
        foreach (var (geometry, width, height) in new[] { (PrevGeo, 21, 15), (NextGeo, 21, 15), (PlayGeo, 18, 20), (PauseGeo, 18, 20) })
        {
            var icon = IconPath(geometry, width, height);
            var button = new Controls.NotchButton(icon);
            var size = new Size(42, 42);
            button.Measure(size);
            button.Arrange(new Rect(size));
            var drawn = icon.RenderedGeometry?.Bounds ?? throw new InvalidOperationException("Media icon geometry is missing.");
            var center = icon.Bounds.Position + (Vector)drawn.Center;
            if (Math.Abs(center.X - size.Width / 2) > 0.1 || Math.Abs(center.Y - size.Height / 2) > 0.1)
                throw new InvalidOperationException($"Media icon is drawn at {center} within a {size} button.");
        }
    }

    /// <summary>What differs between machines rather than systems (the time, the volume) is set alike before a picture.</summary>
    /// <summary>The open picture's pixels just outside the notch, left and right, as A,R,G,B: should be see-through.</summary>
    static string Corners(string folder)
    {
        try
        {
            using var picture = new Bitmap(Path.Combine(folder, "open.png"));
            int stride = picture.PixelSize.Width * 4;
            var pixels = new byte[stride * picture.PixelSize.Height];
            var pin = System.Runtime.InteropServices.GCHandle.Alloc(pixels, System.Runtime.InteropServices.GCHandleType.Pinned);
            try { picture.CopyPixels(new PixelRect(picture.PixelSize), pin.AddrOfPinnedObject(), pixels.Length, stride); }
            finally { pin.Free(); }
            string At(int x, int y)
            {
                int o = y * stride + x * 4;
                return $"({x},{y})={pixels[o + 3]},{pixels[o + 2]},{pixels[o + 1]},{pixels[o]}";
            }
            int h = picture.PixelSize.Height, w = picture.PixelSize.Width;
            return string.Join(" ", At(5, h / 2), At(w - 6, h / 2), At(w / 2, h / 2), At(5, 2));
        }
        catch (Exception ex) { return ex.GetType().Name; }
    }

    DateTime SelfTestClock => _selfTestWinterNow ?? new DateTime(2026, 11, 16, 9, 41, 0);
    void FreezeForPicture()
    {
        _minute.Stop();
        _idleClock.Text = _notchTime.Text = _clockBig.Text = "09:41";
        // A minute that turned over just before would leave the big clock mid-roll (faded, shifted) in the picture.
        StopTween(_clockBig, "roll");
        StopTween(_clockBig, "roll-fade");
        _clockBig.RenderTransform = null;
        _clockBig.Opacity = 1;
        _dateText.Text = WinNotch.BigClock.FormatDate(SelfTestClock);
        _volSlider.Value = 0.5;
        _volSlider.Opacity = 1;
        UpdateVolumeIcon(0.5, false);
        UpdateLayout();
    }

    /// <summary>
    /// The notch as drawn, at a scale of 2 on every system so pictures can be laid over each other. The picture is
    /// as high as the notch needs, not as the window is: Windows keeps windows at least 39 px high, which only adds
    /// see-through rows.
    /// </summary>
    void Snapshot(string file)
    {
        const double scale = 2;
        var size = new PixelSize((int)Math.Ceiling(Width * scale), (int)Math.Ceiling(NeededWindowHeight(_shapeH) * scale));
        using var bitmap = new RenderTargetBitmap(size, new Vector(96 * scale, 96 * scale));
        // The window, not the notch's canvas: a Canvas is 0 px high (it doesn't size to what it holds), and rendering
        // it alone gave empty pictures. The bitmap's size cuts the window to the notch.
        // Without a compositor (a bare X server, as in CI) Avalonia fills the window with its fallback colour, black;
        // the notch is what's compared, so the picture keeps the see-through around it on every system.
        // Avalonia paints it on a part of the window's template, so that part is hidden while the picture is taken.
        var fallback = this.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "PART_TransparencyFallback");
        var shown = fallback?.IsVisible ?? false;
        if (fallback != null) fallback.IsVisible = false;
        bitmap.Render(this);
        if (fallback != null) fallback.IsVisible = shown;
        bitmap.Save(file, new PngBitmapEncoderOptions());
    }

    void CheckProviderControls(SettingsWindow hub)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        string file = Path.Combine(Diag.Folder, "test-claude.json");
        const string fixture = "{\"theme\":\"sample\"}";
        File.WriteAllText(file, fixture);

        void Press(Func<Button, bool> match)
        {
            hub.UpdateLayout();
            var button = hub.GetVisualDescendants().OfType<Button>().Single(match);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        void Provider(AiTool tool) => Press(b => Equals(b.Tag, tool));
        void Dialog(string label) => Press(b => b.Tag is not AiTool && Equals(b.Content, L10n.T(label)));

        Provider(AiTool.Codex);
        Dialog("Cancel");
        if (_settings.AiUsage) throw new InvalidOperationException("Cancel connected a provider.");
        if (_claudeDesktop != null)
        {
            Provider(AiTool.ClaudeDesktop);
            Dialog("Cancel");
            if (_settings.AiUsage) throw new InvalidOperationException("Desktop usage opted in on cancel.");
            Provider(AiTool.ClaudeDesktop);
            Dialog("Connect");
            if (!_settings.AiUsage || !DesktopEnabled || _settings.ClaudeUsage || File.ReadAllText(file) != fixture)
                throw new InvalidOperationException("Desktop usage changed terminal settings.");
            Provider(AiTool.ClaudeDesktop);
            if (_settings.AiUsage || DesktopEnabled || _desktopReport != null)
                throw new InvalidOperationException("Desktop usage did not disconnect.");
        }
        Provider(AiTool.Codex);
        Dialog("Connect");
        if (!_settings.CodexUsage || _settings.ClaudeUsage) throw new InvalidOperationException("Incorrect Codex selection.");
        Provider(AiTool.ClaudeCode);
        Dialog("Cancel");
        if (File.ReadAllText(file) != fixture) throw new InvalidOperationException("Cancel changed Claude settings.");
        Provider(AiTool.ClaudeCode);
        Dialog("Connect");
        if (!_settings.ClaudeUsage || !File.ReadAllText(file).Contains(ClaudeStatus.Switch))
            throw new InvalidOperationException("The test status line was not configured.");
        string connected = File.ReadAllText(file);
        var choices = hub.GetVisualDescendants().OfType<CheckBox>().ToList();
        var claude = choices.Single(b => Equals(b.Content, "Claude"));
        var codex = choices.Single(b => Equals(b.Content, "Codex"));
        claude.IsChecked = false;
        if (_settings.ClaudeRing || !_settings.CodexRing || !_settings.ClaudeUsage || !_settings.CodexUsage ||
            File.ReadAllText(file) != connected)
            throw new InvalidOperationException("The Claude visibility switch changed a provider connection.");
        claude.IsChecked = true;
        codex.IsChecked = false;
        if (!_settings.ClaudeRing || _settings.CodexRing || !_settings.CodexUsage)
            throw new InvalidOperationException("The Codex visibility switch changed a provider connection.");
        codex.IsChecked = true;
        Provider(AiTool.Codex);
        if (_settings.CodexUsage || !_settings.ClaudeUsage) throw new InvalidOperationException("Providers are not independent.");
        Provider(AiTool.ClaudeCode);
        Dialog("Disconnect");
        if (_settings.AiUsage || File.ReadAllText(file) != fixture || _usageLifetime != null)
            throw new InvalidOperationException("Disconnect failed to restore the initial state.");
    }

    void CheckBackupReview(SettingsWindow hub, string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        var source = new AppSettings
        {
            Design = "matcha", AccentColor = "#1A3386", NotchPosition = .8, NotchClock = true,
            DiscordCallOverlay = true, DiscordDetached = true, DiscordCompactParticipants = true, DiscordProfilePictures = true,
            CodexUsage = true, ClaudeUsage = true, ClaudeRing = false, Weather = true, ClipboardHistory = true,
        };
        var target = new AppSettings { NoteText = "Local" };
        var backup = SettingsBackup.Parse(SettingsBackup.Export(source, startAtSignIn: true));
        var page = hub.GetVisualDescendants().OfType<BackupView>().Single();
        void Press(string key)
        {
            hub.UpdateLayout();
            page.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, L10n.T(key)))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        bool confirmed = false;
        void Accept() => confirmed = backup.Restore(target, () => true);
        page.Review(backup, Accept);
        Press("Cancel");
        if (confirmed || target.NotchClock) throw new InvalidOperationException("Cancel applied the backup.");
        page.Review(backup, Accept);
        hub.UpdateLayout();
        using var picture = new RenderTargetBitmap(new PixelSize((int)hub.Bounds.Width, (int)hub.Bounds.Height));
        picture.Render(hub);
        picture.Save(Path.Combine(folder, "settings-backup-review.png"), new PngBitmapEncoderOptions());
        Press("Apply and restart");
        if (!confirmed || !backup.StartAtSignIn || !target.NotchClock || !target.DiscordProfilePictures || !target.CodexUsage
            || target.ClaudeRing || target.Design != source.Design || target.AccentColor != source.AccentColor || target.NoteText != "Local")
            throw new InvalidOperationException("Backup review lost settings or changed device-local data.");
    }

    async Task SnapshotHubAsync(string folder)
    {
        foreach (var page in new[] { "general", "backup", "usage", "local", "start", "design", "language", "extras" })
        {
            ShowHub(page);
            await Task.Delay(350);
            if (_settingsWindow is not { } hub || hub.Page != page)
                throw new InvalidOperationException("Missing settings page: " + page);
            using var picture = new RenderTargetBitmap(new PixelSize((int)hub.Bounds.Width, (int)hub.Bounds.Height));
            picture.Render(hub);
            picture.Save(Path.Combine(folder, "settings-" + page + ".png"), new PngBitmapEncoderOptions());
            if (page == "backup") CheckBackupReview(hub, folder);
            if (page == "usage") CheckProviderControls(hub);
            if (page == "extras") await CheckExtraControlsAsync(hub, folder);
        }
        _settingsWindow?.Close();
        await SnapshotExtrasAsync(folder);
        await SnapshotDesktopAsync(folder);
    }
}
