// Modified for Holm Local by mschr703 (2027).
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    Control _normalToolEnd = null!;
    NotchButton _detachVoice = null!;
    DiscordNotch? _discordNotch;
    DiscordNoticeCard? _sideNotice;
    bool _sideOpen;
    readonly DispatcherTimer _sideExpiry = new() { Interval = TimeSpan.FromSeconds(4.5) };
    bool CanShowSide => _opened && _settings.DiscordDetached && !_hiddenForFullscreen && !HiddenByChoice;

    void SetDiscordDetached(bool detached)
    {
        if (detached == _settings.DiscordDetached) return;
        bool saved = _settings.ChangeSwitch(_settings.DiscordDetached, detached, v => _settings.DiscordDetached = v);
        if (!saved) UnsavedExtra(detached);
        if (_settings.DiscordDetached != detached) return;
        // A move never replays text or keeps a pending control action alive.
        if (ShowingDiscord) EndPeek();
        DismissDiscordSide();
        ShowPrivacy();
        ApplyState(animate: true);
    }

    NotchButton DiscordDockButton(bool detach)
    {
        string label = detach ? L10n.T("Detach Discord") : L10n.T("Reattach Discord");
        var icon = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse(detach
                ? "M 3,9 V3 H9 M 3,3 L9,9 M 21,15 V21 H15 M 21,21 L15,15"
                : "M 9,3 V9 H3 M 9,9 L2,2 M 15,21 V15 H21 M 15,15 L22,22"),
            Stroke = Look.InkA(0xDB), StrokeThickness = 2, StrokeLineCap = PenLineCap.Round,
            StrokeJoin = PenLineJoin.Round, Width = 24, Height = 24,
        };
        var button = new NotchButton(new Viewbox { Width = 17, Height = 17, Child = icon })
        {
            Width = 30, Height = 30, Rest = Look.InkA(0x17), CornerRadius = new CornerRadius(15),
        };
        AutomationProperties.SetName(button, label);
        ToolTip.SetTip(button, label);
        button.Click += () =>
        {
            SetDiscordDetached(detach);
            if (_settings.DiscordDetached != detach) return;
            if (detach) CloseFromInside();
            else if (DiscordTabAvailable && !_hovered) SetExpanded(true);
        };
        return button;
    }

    void ShowDiscordSideNotice(SystemNotification item)
    {
        if (!CanShowSide || _sideOpen) return;
        _sideNotice = new DiscordNoticeCard(item);
        _sideExpiry.Stop();
        _sideExpiry.Start();
        SyncDiscordNotch();
        WatchClicksAway();
    }

    void ClearDiscordSideNotice()
    {
        if (_sideNotice == null) return;
        _sideExpiry.Stop();
        _sideNotice = null;
        SyncDiscordNotch();
        WatchClicksAway();
    }

    void SetSideOpen(bool open)
    {
        if (open == _sideOpen || (open && (!CanShowSide || _sideCall == null || _sideNotice != null))) return;
        _sideOpen = open;
        SyncVoiceTab(open);
        SyncDiscordNotch();
        WatchClicksAway();
    }

    void DismissDiscordSide()
    {
        ClearDiscordSideNotice();
        SetSideOpen(false);
    }

    void CloseDiscordNotch()
    {
        _sideExpiry.Stop();
        _sideNotice = null;
        if (_sideOpen)
        {
            _sideOpen = false;
            SyncVoiceTab(false);
        }
        if (_discordNotch is not { } window) return;
        _discordNotch = null;
        if (!_voiceOpen) SyncVoiceTab(false);
        window.SetParticipants([]);
        window.ReleasePage();
        window.Close();
        ApplyHitRegion();
        if (_opened) WatchClicksAway();
    }

    void SyncDiscordNotch()
    {
        if (!CanShowSide || (_sideCall == null && _sideNotice == null))
        {
            CloseDiscordNotch();
            return;
        }
        if (_sideNotice != null && (!_settings.DiscordPreview || !_settings.Notifications ||
            _notificationAccess != NotificationAccess.Allowed || _taskVisible || _settings.MutePopOuts))
        {
            ClearDiscordSideNotice();
            return;
        }
        if (_discordNotch == null)
        {
            _discordNotch = new DiscordNotch(this);
            if (_sideCall != null)
            {
                var elapsed = DateTime.UtcNow - _sideCall.Since;
                _discordNotch.SetDuration(FormatTime(elapsed < TimeSpan.Zero ? TimeSpan.Zero : elapsed));
            }
        }
        if (!_voiceOpen) SyncVoiceTab(false);
        _discordNotch.SetParticipants(CompactVoice ? _voiceState.People : []);
        _discordNotch.Present(_sideNotice, _sideOpen);
        PositionDiscordNotch(_backdrop.Width);
    }

    // Use the live outline, not the wider transparent window or its animation margin.
    void PositionDiscordNotch(double span)
    {
        if (_discordNotch is not { } window || !CanShowSide || !double.IsFinite(span) ||
            ChosenScreen() is not { } screen) return;
        var bounds = screen.Bounds;
        double dpi = screen.Scaling;
        double centre = Position.X + (Width / 2 + _positionShift.X) * dpi;
        double radius = span * _notchScale.ScaleX * dpi / 2;
        double scale = (_sideOpen ? ExpandedScale : CollapsedScale) * dpi;
        int bottom = Position.Y + (int)Math.Ceiling(_island.Height * _notchScale.ScaleY * dpi);
        var target = CompanionPlacement.Fit(bounds.X, Position.Y, bounds.Right, bounds.Bottom,
            (int)Math.Floor(centre - radius), (int)Math.Ceiling(centre + radius), bottom,
            (int)Math.Ceiling(window.Shape.Width * scale), (int)Math.Ceiling(window.Shape.Height * scale),
            (int)Math.Ceiling(6 * dpi), (_settings.NotchPosition ?? 0.5) > 0.5);
        if (window.Place(target, dpi)) ApplyHitRegion();
    }

    /// <summary>A second, non-activating surface. All data and consent stay with the main window.</summary>
    sealed class DiscordNotch : Window
    {
        readonly NotchWindow _main;
        readonly Viewbox _box = new() { Stretch = Stretch.Fill, VerticalAlignment = VerticalAlignment.Top };
        internal readonly Panel Shape = new() { Background = Brushes.Transparent };
        internal readonly Panel Backdrop = new() { IsHitTestVisible = false };
        readonly SkyLayer _sky = CreateSkyLayer();
        readonly Avalonia.Controls.Shapes.Path _edge = NotchEdge();
        readonly PrismGlass? _prismRim = Look.Prism ? new() { IsHitTestVisible = false } : null;
        readonly Border _glow = new() { Background = DiscordNoticeCard.Glow, IsHitTestVisible = false };
        readonly Border _notice = new() { Margin = new Thickness(MaxEar, 0) };
        readonly Border _page = new();
        readonly StackPanel _openView = new() { Margin = new Thickness(MaxEar + 16, 11, MaxEar + 16, 13), Spacing = 9 };
        readonly StackPanel _compact = new()
        {
            Orientation = Orientation.Horizontal, Spacing = 9, VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        readonly TextBlock _smallTime = Duration(), _largeTime = Duration();
        readonly Border _compactDot = Dot();
        internal readonly StackPanel Participants = new()
        {
            Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
        };
        internal readonly TextBlock Overflow = new()
        {
            FontSize = 11, FontWeight = FontWeight.SemiBold, Foreground = Look.InkA(0xCD),
            VerticalAlignment = VerticalAlignment.Center, IsVisible = false,
        };
        readonly DispatcherTimer _hover = new() { Interval = TimeSpan.FromMilliseconds(140) };
        readonly DispatcherTimer _leave = new() { Interval = TimeSpan.FromMilliseconds(290) };
        readonly ScaleTransform _grow = new();
        internal CompanionPlacement Placement { get; private set; }
        double _dpi;
        bool _animateNext;
        bool _below;

        static TextBlock Duration() => new()
        {
            FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = Look.Ink,
            VerticalAlignment = VerticalAlignment.Center,
        };

        static Border Dot() => new()
        {
            Width = 6, Height = 6, CornerRadius = new CornerRadius(3),
            Background = SensorInk(0xFF53EDAA, 0xFF027852), VerticalAlignment = VerticalAlignment.Center,
        };

        // Share the existing blurred cover, shade and crossfade. No second decoder or animation clock.
        static Border MirrorArt(Border source)
        {
            var shade = new Border { Background = Brushes.Black };
            shade[!OpacityProperty] = ((Border)source.Child!)[!OpacityProperty];
            var layer = new Border { IsHitTestVisible = false, Child = shade };
            layer[!Border.BackgroundProperty] = source[!Border.BackgroundProperty];
            layer[!OpacityProperty] = source[!OpacityProperty];
            layer[!ZIndexProperty] = source[!ZIndexProperty];
            return layer;
        }

        public DiscordNotch(NotchWindow main)
        {
            _main = main;
            Title = "Holm Local · Discord";
            CanResize = ShowInTaskbar = ShowActivated = Focusable = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            Topmost = true;
            WindowDecorations = WindowDecorations.None;
            WindowStartupLocation = WindowStartupLocation.Manual;
            TransparencyLevelHint = new[] { WindowTransparencyLevel.Transparent };
            X11Properties.SetNetWmWindowType(this, Avalonia.Controls.Platform.X11NetWmWindowType.Dock);
            Background = Brushes.Transparent;
            Foreground = Look.Ink;
            FontFamily = Look.Font;
            Fonts.ApplyRendering(this);

            _sky[!OpacityProperty] = main._sky[!OpacityProperty];
            main.BuildNotchBackdrop(Backdrop, _sky, MirrorArt(main._artLayerA), MirrorArt(main._artLayerB));
            Backdrop.Children.Add(_edge);
            if (_prismRim != null) Backdrop.Children.Add(_prismRim);
            _compact.Children.AddRange([DiscordNoticeCard.Badge(20), _compactDot, Participants, Overflow, _smallTime]);
            Closed += (_, _) => SetParticipants([]);
            var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            var identity = new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center,
            };
            var title = VoiceCaption();
            title.Text = "Discord";
            title.Margin = new Thickness(0, 0, 3, 0);
            _largeTime.Foreground = Look.InkA(0xDA);
            identity.Children.AddRange([DiscordNoticeCard.Badge(24), title, Dot(), _largeTime]);
            var join = main.DiscordDockButton(detach: false);
            Grid.SetColumn(join, 1);
            header.Children.AddRange([identity, join]);
            _openView.Children.AddRange([header, _page]);
            Shape.Children.AddRange([Backdrop, _glow, _notice, _compact, _openView]);
            _box.Child = Shape;
            _box.RenderTransform = _grow;
            Content = _box;

            _hover.Tick += (_, _) =>
            {
                _hover.Stop();
                if (IsPointerOver && !_main._menuOpen) _main.SetSideOpen(true);
            };
            _leave.Tick += (_, _) =>
            {
                _leave.Stop();
                if (!IsPointerOver && !Placement.Below) _main.SetSideOpen(false);
            };
            PointerEntered += (_, _) =>
            {
                if (SelfTestFolder != null) return;
                _leave.Stop();
                if (!_main._sideOpen && _main._sideNotice == null) _hover.Start();
            };
            PointerExited += (_, _) =>
            {
                _hover.Stop();
                if (_main._sideOpen && SelfTestFolder == null) _leave.Start();
            };
            _compact.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                _hover.Stop();
                _main.SetSideOpen(true);
                e.Handled = true;
            };
            _notice.PointerPressed += (_, e) =>
            {
                if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                _main.ClearDiscordSideNotice();
            };
            SizeChanged += (_, _) => SetRegion();
            ScalingChanged += (_, _) => Dispatcher.UIThread.Post(() =>
            {
                if (_main._discordNotch == this) _main.PositionDiscordNotch(_main._backdrop.Width);
            });
        }

        public void SetDuration(string text)
        {
            if (_smallTime.Text == text) return;
            _smallTime.Text = _largeTime.Text = text;
        }

        public void SetParticipants(IReadOnlyList<VoiceParticipant> people)
        {
            const int limit = 5;
            // Give speakers a place even in a large call, keeping the visible avatars in channel order.
            var visible = people.Count <= limit ? people : people.Select((person, index) => (person, index))
                .OrderByDescending(entry => entry.person.Speaking).Take(limit)
                .OrderBy(entry => entry.index).Select(entry => entry.person).ToArray();
            var row = Participants.Children;
            while (row.Count > visible.Count) row.RemoveAt(row.Count - 1);
            for (int i = 0; i < visible.Count; i++)
            {
                var person = visible[i];
                if (i < row.Count && Equals(row[i].Tag, person)) continue;
                var avatar = VoiceAvatar(person, compact: true);
                avatar.Tag = person;
                if (i == row.Count) row.Add(avatar);
                else row[i] = avatar;
            }
            _compactDot.IsVisible = row.Count == 0;
            Participants.IsVisible = row.Count > 0;
            int extra = people.Count - row.Count;
            Overflow.IsVisible = extra > 0;
            Overflow.Text = extra > 0 ? "+" + extra : null;
        }

        public void ReleasePage()
        {
            _hover.Stop();
            _leave.Stop();
            _main.StopTween(this, "reveal");
            _box.Opacity = _grow.ScaleX = _grow.ScaleY = 1;
            _notice.Child = null;
            if (_page.Child == null) return;
            _page.Child = null;
            _main._voiceHost.Child = _main._voicePage;
            _main._voiceFallbackHeader.IsVisible = true;
            _main._voiceFallback.Height = 90;
        }

        public void Present(DiscordNoticeCard? notice, bool open)
        {
            bool changed = !IsVisible || _notice.Child != notice || _openView.IsVisible != open;
            if (open && _page.Child == null)
            {
                _main._voiceHost.Child = null;
                _main._voiceFallbackHeader.IsVisible = false;
                _main._voiceFallback.Height = 42;
                _page.Child = _main._voicePage;
            }
            else if (!open && _page.Child != null) ReleasePage();

            _notice.Child = notice;
            _notice.IsVisible = _glow.IsVisible = notice != null;
            _compact.IsVisible = notice == null && !open;
            _openView.IsVisible = open;
            if (_sky.Look != _main._sky.Look) _sky.Look = _main._sky.Look;
            double compactWidth = 110 + 28 * Participants.Children.Count + (Overflow.IsVisible ? 34 : 0);
            Shape.Width = 2 * MaxEar + (open || notice != null ? 372 : compactWidth);
            if (open)
            {
                _openView.Measure(new Size(Shape.Width, double.PositiveInfinity));
                Shape.Height = Math.Ceiling(_openView.DesiredSize.Height);
            }
            else Shape.Height = notice != null ? 68 : 32;
            _animateNext |= changed && _main._settings.Animations && SelfTestFolder == null;
        }

        public bool Place(CompanionPlacement placement, double dpi)
        {
            if (Placement == placement && dpi == _dpi && !_animateNext && IsVisible) return false;
            Placement = placement;
            _dpi = dpi;
            double radius = _main._sideOpen ? 28 : _notice.IsVisible ? 25 : 16;
            if (_below != placement.Below || _lastShape != (Shape.Width, Shape.Height))
            {
                _below = placement.Below;
                _lastShape = (Shape.Width, Shape.Height);
                var rect = new Rect(MaxEar, 0, Shape.Width - 2 * MaxEar, Shape.Height);
                Geometry outline = _below ? new RectangleGeometry(rect) { RadiusX = radius, RadiusY = radius }
                    : NotchOutline(rect.Width, rect.Height, radius, MaxEar);
                Shape.Clip = outline;
                if (_edge.IsVisible) _edge.Data = outline;
                _prismRim?.ApplyOutline(outline, Shape.Height);
            }
            // Let the viewbox drive both axes. Updating Window.Width/Height as well
            // could restore the old compact client size during a native resize.
            _box.Width = placement.Width / dpi;
            _box.Height = placement.Height / dpi;
            Position = new PixelPoint(placement.Left, placement.Top);
            if (!IsVisible)
            {
                Show();
                if (TryGetPlatformHandle() is { } handle) _main._platform.MakeOverlay(handle.Handle);
                Position = new PixelPoint(placement.Left, placement.Top);
            }
            if (IsVisible) UpdateLayout();
            SetRegion();
            if (_animateNext)
            {
                _animateNext = false;
                _box.RenderTransformOrigin = new RelativePoint(placement.OnLeft ? 1 : 0, 0, RelativeUnit.Relative);
                _main.Animate(this, "reveal", t =>
                {
                    _box.Opacity = 0.64 + 0.36 * t;
                    _grow.ScaleX = 0.93 + 0.07 * t;
                    _grow.ScaleY = 0.84 + 0.16 * t;
                }, 0, 1, 180, 0, QuadOut);
            }
            return true;
        }

        (double, double) _lastShape;

        void SetRegion()
        {
            if (IsVisible && TryGetPlatformHandle() is { } handle)
                _main._platform.SetHitRegion(handle.Handle, 0, 0, Placement.Width, Placement.Height);
        }
    }
}
