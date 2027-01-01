// Modified for Holm Local by mschr703 (2026).
using System;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using WinNotch;

namespace Holm.App;

/// <summary>
/// Drag the notch along the top edge of the chosen display (the WPF app's MainWindow.Position.cs), persist its
/// display-relative position, and reset it from Settings.
/// </summary>
public sealed partial class NotchWindow
{
    const double DragThreshold = 4;

    bool _positionHeld, _positionMoved;
    IPointer? _positionPointer;
    int _positionStartX, _positionLastX, _positionStartCentre;
    double? _positionBeforeDrag;
    readonly TranslateTransform _positionShift = new();
    double _requestedOffset;

    // Reserve room for the incoming and outgoing views at the same edge as the drawing.
    double HitCentre => Width / 2 + NotchPlacement.HitOffset(_requestedOffset, Width, _hitRegionWidth);

    void UpdatePositionShift(double? frameWidth = null)
    {
        double width = frameWidth ?? _backdrop.Width;
        if (!double.IsFinite(width)) return;
        double available = ClientSize.Width > 0 ? Math.Min(ClientSize.Width, Width) : Width;
        double skew = _dragSkew.AngleX == 0 ? 0 : Math.Abs(Math.Tan(_dragSkew.AngleX * Math.PI / 180)) * _hSpring.Value;
        _positionShift.X = NotchPlacement.FitOffset(_requestedOffset, available,
            (width + 2 * skew) * _notchScale.ScaleX, RenderScaling);
        PositionDiscordNotch(width + 2 * skew);
    }

    void FillPositionMenu(MenuItem menu)
    {
        menu.Items.Clear();
        void Preset(string label, double? fraction)
        {
            var item = new MenuItem
            {
                Header = label, ToggleType = MenuItemToggleType.Radio,
                IsChecked = (_settings.NotchPosition ?? 0.5) == (fraction ?? 0.5),
            };
            item.Click += (_, _) => SetNotchPosition(fraction);
            menu.Items.Add(item);
        }
        Preset(L10n.T("Left"), 0);
        Preset(L10n.T("Centre"), null);
        Preset(L10n.T("Right"), 1);
        menu.Items.Add(new Separator());
        var drag = new MenuItem
        {
            Header = L10n.T("Drag notch position"), ToggleType = MenuItemToggleType.CheckBox, IsChecked = _settings.Draggable,
        };
        drag.Click += (_, _) => SetDraggable(!_settings.Draggable);
        menu.Items.Add(drag);
        var separate = new MenuItem
        {
            Header = L10n.T("Separate Discord notch"), ToggleType = MenuItemToggleType.CheckBox,
            IsChecked = _settings.DiscordDetached,
        };
        separate.Click += (_, _) => SetDiscordDetached(!_settings.DiscordDetached);
        menu.Items.Add(separate);
        if (_discordCall != null || SelfTestFolder != null)
        {
            var people = new MenuItem
            {
                Header = L10n.T("Compact Discord participants"), ToggleType = MenuItemToggleType.CheckBox,
                IsChecked = _settings.DiscordCompactParticipants,
                IsEnabled = _settings.DiscordDetached && DiscordTabEnabled,
            };
            people.Click += (_, _) =>
            {
                bool on = !_settings.DiscordCompactParticipants;
                if (!_settings.ChangeSwitch(!on, on, v => _settings.DiscordCompactParticipants = v)) UnsavedExtra(on);
                SyncDiscordNotch();
            };
            menu.Items.Add(people);
        }
    }

    void SetDraggable(bool on)
    {
        FinishPositionDrag();
        _settings.Draggable = on;
        _settings.Save();
    }

    void InitPositionDrag()
    {
        AddHandler(PointerPressedEvent, PositionDragDown, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, PositionDragMove, RoutingStrategies.Tunnel);
        AddHandler(PointerReleasedEvent, PositionDragUp, RoutingStrategies.Tunnel);
        _island.PointerCaptureLost += (_, _) => FinishPositionDrag();
        AddHandler(KeyDownEvent, (_, e) =>
        {
            if (!_positionHeld || e.Key != Key.Escape) return;
            _settings.NotchPosition = _positionBeforeDrag;
            _positionMoved = false;
            FinishPositionDrag();
            PositionWindow();
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
    }

    void PositionDragDown(object? sender, PointerPressedEventArgs e)
    {
        if (!_settings.Draggable || !_island.IsPointerOver || _menuOpen || !_opened) return;
        if (!e.GetCurrentPoint(_island).Properties.IsLeftButtonPressed) return;
        var point = e.GetPosition(_island);
        if (point.Y < 0 || point.Y > 8) return;
        e.Pointer.Capture(_island);
        if (!Equals(e.Pointer.Captured, _island)) return;
        _positionPointer = e.Pointer;
        _positionHeld = true;
        _positionMoved = false;
        _positionStartX = ScreenX(e);
        _positionLastX = _positionStartCentre = Position.X + (int)Math.Round((Width / 2 + _positionShift.X) * RenderScaling);
        _positionBeforeDrag = _settings.NotchPosition;
        _expandDelay.Stop();
        _collapseDelay.Stop();
        SetHoverBoost(false);
    }

    int ScreenX(PointerEventArgs e) => Position.X + (int)Math.Round(e.GetPosition(this).X * RenderScaling);

    void PositionDragMove(object? sender, PointerEventArgs e)
    {
        if (!_positionHeld || e.Pointer != _positionPointer) return;
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) { FinishPositionDrag(); return; }
        var screen = ChosenScreen();
        if (screen == null) { FinishPositionDrag(); return; }
        int delta = ScreenX(e) - _positionStartX;
        if (!_positionMoved && Math.Abs(delta) < DragThreshold * screen.Scaling) return;
        int width = (int)Math.Ceiling(_backdrop.Width * _notchScale.ScaleX * screen.Scaling) + 2;
        int x = _positionStartCentre + delta;
        _settings.NotchPosition = NotchPlacement.Fraction(screen.Bounds.X, screen.Bounds.Right, width, x - width / 2);
        _positionMoved = true;
        if (_settings.Jelly && _settings.Animations && x != _positionLastX)
            LeanWhileDragging(Math.Clamp((_positionLastX - x) / screen.Scaling * 3, -18, 18));
        _positionLastX = x;
        PositionWindow();
        e.Handled = true;
    }

    void PositionDragUp(object? sender, PointerReleasedEventArgs e)
    {
        if (!_positionHeld || e.Pointer != _positionPointer) return;
        bool moved = _positionMoved;
        FinishPositionDrag();
        if (moved) e.Handled = true;
    }

    void FinishPositionDrag()
    {
        if (!_positionHeld) return;
        _positionHeld = false;
        if (_positionPointer != null && Equals(_positionPointer.Captured, _island)) _positionPointer.Capture(null);
        _positionPointer = null;
        if (_dragLean.Target != 0) LeanWhileDragging(0);
        if (_positionMoved) _settings.Save();
        _positionMoved = false;
        if (_hovered && !PinnedClockOpen && !_island.IsPointerOver) _collapseDelay.Start();
    }

    void SetNotchPosition(double? position)
    {
        FinishPositionDrag();
        _settings.NotchPosition = position;
        _settings.Save();
        PositionWindow();
    }
}
