// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;

namespace Holm.App;

/// <summary>One switch in the settings: its words, an icon, and how to read and apply it.</summary>
sealed record SettingsSwitch(string Header, string Glyph, string? Help, Func<bool> Get, Action<bool> Set, bool Default, string? ActionLabel = null, Action? RunAction = null)
{
    public Func<IBrush, double, Control>? Icon { get; init; }
    public Func<WinNotch.AppSettings, bool>? Read { get; init; }
}

/// <summary>A page of switches.</summary>
sealed record SettingsGroup(string Key, string Title, string Glyph, Color Color, string Subtitle, IReadOnlyList<SettingsSwitch> Switches,
                            Geometry? SidebarIcon = null);

/// <summary>Settings with a custom layout, rebuilt on navigation.</summary>
abstract class HubView : Border
{
    /// <summary>The page is no longer shown: stop listening for events.</summary>
    public virtual void Detach() { }
}

/// <summary>An entry in the Holm window's sidebar.</summary>
/// <param name="Build">Makes the page, each time it's opened.</param>
sealed record HubPage(string Key, string Glyph, string Title, string Subtitle, Func<HubView> Build, bool Top = false, Geometry? Icon = null);

sealed partial class SettingsWindow : Window
{
    readonly SantaHat _brandHat = new()
    {
        Width = 38, Height = 25, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(-8, -15, 0, 0), RenderTransform = new ScaleTransform(-1, 1),
        RenderTransformOrigin = RelativePoint.Center, IsHitTestVisible = false, IsVisible = false,
    };

    readonly Snowfall _winterEffects;
    WinterScene _winterScene;

    internal void SetWinterAppearance(WinterScene scene, bool showHat)
    {
        _brandHat.IsVisible = showHat;
        _winterScene = scene;
        RefreshWinterEffects();
    }

    void RefreshWinterEffects()
        => _winterEffects.SetScene(IsVisible && WindowState != WindowState.Minimized ? _winterScene : default);

    static readonly IBrush Panel = HubTheme.Panel, Sidebar = HubTheme.Sidebar, Edge = HubTheme.Edge, Card = HubTheme.Card,
        Hover = HubTheme.Hover, Selected = HubTheme.Selected, Line = HubTheme.Line, Dim = HubTheme.Dim, Accent = HubTheme.Accent,
        OnAccent = HubTheme.OnAccent;

    readonly List<(SettingsSwitch Setting, ToggleSwitch Toggle)> _rows = new();
    readonly Dictionary<string, (Border Item, Control Icon)> _navItems = new();
    readonly IReadOnlyList<HubPage> _extra;
    HubView? _shownView;
    Control _footer = null!;
    readonly Dictionary<string, Control> _pages = new();
    readonly Dictionary<string, (string Title, string Subtitle)> _titles = new();
    readonly TextBlock _pageTitle = new DotTextBlock { FontSize = 24, FontWeight = FontWeight.SemiBold };
    // The instrument look drops the subtitle under the page title: the rows say what the page holds.
    readonly TextBlock _pageSubtitle = new() { Foreground = Dim, FontSize = 13, Margin = new Thickness(0, 2, 0, 0), IsVisible = !Look.Instrument };
    readonly Border _pageHost = new() { Focusable = true };
    readonly Button _apply;
    readonly Border _surface, _dialog, _backButton;
    readonly Stack<string> _history = new();
    readonly Func<bool> _animations;
    bool _allowClose;
    static int _unlockFailures;
    static DateTimeOffset _unlockLockedUntil = DateTimeOffset.MinValue;
    Border? _lockOverlay;
    string? _pendingPage;
    public bool IsLocked => _lockOverlay?.IsVisible == true;

    public string Page { get; private set; } = "";
    internal bool HasChanges => _rows.Any(r => r.Setting.Get() != r.Toggle.IsOn);

    public SettingsWindow(INotchWindowPlatform platform, IReadOnlyList<SettingsGroup> groups, string versionLabel, Func<bool> animations,
                          string start, IReadOnlyList<HubPage> extra, Func<string, bool>? verifyPassword = null)
    {
        // Navigate detaches a page when another opens; closing the window must too, or its timers and handlers live on.
        Closed += (_, _) => { _shownView?.Detach(); _shownView = null; };
        _extra = extra;
        _animations = animations;
        Title = "Holm Local";
        WindowDecorations = WindowDecorations.None;
        // Glass designs blur what's behind where the system can (Windows); elsewhere the panel is see-through.
        var design = Look.Current;
        TransparencyLevelHint = Look.Prism
            ? new[] { WindowTransparencyLevel.Blur, WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Transparent }
            : design.Glass
                ? new[] { WindowTransparencyLevel.AcrylicBlur, WindowTransparencyLevel.Blur, WindowTransparencyLevel.Transparent }
                : new[] { WindowTransparencyLevel.Transparent };
        Background = Brushes.Transparent;
        CanResize = true;
        MinWidth = 720;
        MinHeight = 520;
        Width = 980;
        Height = 740;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        FontFamily = Look.Font;
        FontSize = 13;
        Foreground = Look.Ink;
        Fonts.ApplyRendering(this);

        // ── sidebar ──
        var nav = new StackPanel();
        var sidebar = new DockPanel { Margin = new Thickness(14, 16, 10, 16) };
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6, 4, 0, 18), Background = Brushes.Transparent };
        var brandIcon = new Grid();
        brandIcon.Children.Add(new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(HubTheme.Round(8)), Background = Look.NotchFill(),
            BorderBrush = Edge, BorderThickness = new Thickness(1),
            Child = new Border { Width = 16, Height = 6, CornerRadius = new CornerRadius(3), Background = Look.Ink, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 6, 0, 0) },
        });
        brandIcon.Children.Add(_brandHat);
        brand.Children.Add(brandIcon);
        var brandText = new StackPanel { Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        brandText.Children.Add(new TextBlock { Text = "Holm Local", FontSize = 16, FontWeight = FontWeight.SemiBold });
        brandText.Children.Add(new TextBlock { Text = versionLabel, FontSize = 11, Foreground = Dim });
        brand.Children.Add(brandText);
        brand.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        DockPanel.SetDock(brand, Dock.Top);
        sidebar.Children.Add(brand);
        sidebar.Children.Add(Scroller(nav));

        nav.Children.Add(Caption(L10n.T("Settings")));
        void AddExtra(HubPage page)
        {
            _titles[page.Key] = (page.Title, page.Subtitle);
            nav.Children.Add(NavItem(page.Key, page.Glyph, page.Title, page.Icon));
        }
        foreach (var page in _extra.Where(p => p.Top)) AddExtra(page);
        foreach (var group in groups)
        {
            _titles[group.Key] = (group.Title, group.Subtitle);
            nav.Children.Add(NavItem(group.Key, group.Glyph, group.Title, group.SidebarIcon));
            _pages[group.Key] = GroupPage(group);
        }
        foreach (var page in _extra.Where(p => !p.Top)) AddExtra(page);
        const double prismSidebarInset = 12;
        double corners = Look.Prism ? design.Corners + prismSidebarInset : design.Glass ? 0 : design.Corners;
        Action? roundWindow = null;
        if (Look.Prism)
        {
            // The native blur fills the window, so clip it as well as the painted surface.
            void RoundWindow()
            {
                if (TryGetPlatformHandle() is { } handle)
                {
                    int radius = WindowState == WindowState.Maximized ? 0 : (int)Math.Round(corners * RenderScaling);
                    platform.SetRoundedWindowRegion(handle.Handle, radius);
                }
            }
            roundWindow = RoundWindow;
            Opened += (_, _) => RoundWindow();
            SizeChanged += (_, _) => RoundWindow();
            // On Windows the DPI notification arrives before the native window is resized.
            ScalingChanged += (_, _) => Dispatcher.UIThread.Post(RoundWindow);
        }
        var sideBackdrop = new Grid { IsHitTestVisible = false };
        if (Look.Aero) sideBackdrop.Children.Add(new AeroScenery(sidebar: true));
        DesignDetail.AddTo(sideBackdrop, design);
        if (DotTextBlock.Enabled) sideBackdrop.Children.Add(new Avalonia.Controls.Shapes.Rectangle { Fill = DotMatrix.Grid(design.Ink, 0x14), IsHitTestVisible = false });
        var sideBorder = new Border
        {
            Background = Look.Prism ? PrismGlass.FloatingSurface(design.Sidebar, design.Ink) : Sidebar,
            CornerRadius = Look.Prism ? new CornerRadius(design.Corners) : new CornerRadius(corners, 0, 0, corners),
            Margin = Look.Prism ? new Thickness(prismSidebarInset, prismSidebarInset, 0, prismSidebarInset) : default,
            BoxShadow = Look.Prism ? new BoxShadows(new BoxShadow { OffsetY = 4, Blur = 15, Color = Color.FromArgb(0x55, 0, 0, 0) }) : default,
            ClipToBounds = Look.Aero, Child = sideBackdrop,
        };
        var sideContent = new Grid { Margin = sideBorder.Margin, ClipToBounds = Look.Aero, Children = { sidebar } };
        if (Look.Prism) sideContent.Children.Add(new PrismGlass(design.Corners) { IsHitTestVisible = false });

        // ── content ──
        var content = new DockPanel { Margin = new Thickness(28, 18, 22, 20) };
        var header = new Grid { Background = Brushes.Transparent, Margin = new Thickness(0, 0, 0, 16), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        header.PointerPressed += (_, e) =>
        {
            if (e.ClickCount == 2 && e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
            else if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                BeginMoveDrag(e);
        };
        _backButton = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Card, Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 3, 12, 0), Child = Glyph("\uE72B", 12),
        };
        ToolTip.SetTip(_backButton, L10n.T("Back (Esc)"));
        _backButton.PointerEntered += (_, _) => _backButton.Background = Edge;
        _backButton.PointerExited += (_, _) => _backButton.Background = Card;
        _backButton.PointerPressed += (_, e) => e.Handled = true;
        _backButton.PointerReleased += (_, e) => { e.Handled = true; GoBack(); };
        header.Children.Add(_backButton);

        var titles = new StackPanel();
        titles.Children.Add(_pageTitle);
        titles.Children.Add(_pageSubtitle);
        Grid.SetColumn(titles, 1);
        header.Children.Add(titles);

        var windowButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Top };
        var maximize = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Card, Cursor = new Cursor(StandardCursorType.Hand),
            Child = Glyph("\uE740", 11),
        };
        ToolTip.SetTip(maximize, L10n.T("Maximize / Restore"));
        maximize.PointerEntered += (_, _) => maximize.Background = Edge;
        maximize.PointerExited += (_, _) => maximize.Background = Card;
        maximize.PointerPressed += (_, e) => e.Handled = true;
        maximize.PointerReleased += (_, e) => { e.Handled = true; WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized; };
        windowButtons.Children.Add(maximize);

        var close = new Border
        {
            Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Card, Cursor = new Cursor(StandardCursorType.Hand),
            Child = Glyph("", 11),
        };
        ToolTip.SetTip(close, L10n.T("Close (Esc)"));
        close.PointerEntered += (_, _) => close.Background = Edge;
        close.PointerExited += (_, _) => close.Background = Card;
        close.PointerPressed += (_, e) => e.Handled = true; // not the start of a drag
        close.PointerReleased += (_, _) => Close();
        windowButtons.Children.Add(close);
        Grid.SetColumn(windowButtons, 2);
        header.Children.Add(windowButtons);
        DockPanel.SetDock(header, Dock.Top);
        content.Children.Add(header);

        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var reset = Action(L10n.T("Reset to defaults"));
        reset.Margin = new Thickness(0, 0, 10, 0);
        _apply = Action(L10n.T("Apply"), primary: true);
        _apply.Padding = new Thickness(20, 6, 20, 6);
        reset.Click += (_, _) => ShowDialog(L10n.T("Reset settings?"), L10n.T("Restore the switches to their defaults? Click Apply afterwards to save them."),
            (L10n.T("Cancel"), () => { }), (L10n.T("Reset to defaults"), ResetDefaults));
        _apply.Click += (_, _) => ApplyChanges();
        footer.Children.Add(reset);
        footer.Children.Add(_apply);
        _footer = footer;
        DockPanel.SetDock(footer, Dock.Bottom);
        content.Children.Add(footer);
        content.Children.Add(_pageHost);

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("232,*") };
        columns.Children.Add(sideBorder);
        columns.Children.Add(sideContent);
        Grid.SetColumn(content, 1);
        columns.Children.Add(content);
        _winterEffects = new Snowfall { CornerRadius = corners, LightInset = 70 };
        Closed += (_, _) => _winterEffects.SetScene(default);
        Grid.SetColumnSpan(_winterEffects, 2);
        columns.Children.Add(_winterEffects);

        Control surfaceContent = Look.Prism
            ? new Grid { Children = { columns, new PrismGlass(corners) { IsHitTestVisible = false } } }
            : columns;
        var surfaceMargin = new Thickness(design.Glass ? 0 : 16);
        var surfaceCorners = new CornerRadius(corners);
        _surface = new Border
        {
            Background = Panel, BorderBrush = Edge, BorderThickness = new Thickness(Look.Prism ? 0 : design.Edge != 0 ? design.EdgeWidth : 1),
            CornerRadius = surfaceCorners, Margin = surfaceMargin, Child = surfaceContent,
            // A hard shadow in the designs that have one (Brutalist, Pocket), else a soft one.
            BoxShadow = Look.Prism ? default : new BoxShadows(design.Shadow != 0
                ? new BoxShadow { OffsetX = 7, OffsetY = 7, Color = Color.FromUInt32(design.Shadow) }
                : new BoxShadow { OffsetY = 4, Blur = 28, Color = Color.FromArgb(0x80, 0, 0, 0) }),
        };
        _dialog = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(100, 0, 0, 0)), CornerRadius = surfaceCorners, Margin = surfaceMargin,
            IsVisible = false,
        };
        var resizeLayer = new Grid { Margin = surfaceMargin };
        AddResizeGrips(resizeLayer);
        var layers = new Grid();
        layers.Children.Add(_surface);
        layers.Children.Add(_dialog);
        if (verifyPassword != null)
        {
            _surface.IsVisible = false;
            var pwBox = HubTheme.Field(L10n.T("Password"));
            pwBox.Tag = "unlock-password";
            pwBox.MaxLength = 256;
            pwBox.IsUndoEnabled = false;
            Closed += (_, _) => pwBox.Text = "";
            pwBox.PasswordChar = '•';
            pwBox.Width = 280;
            var pwError = new TextBlock { FontSize = 12, Foreground = HubTheme.Red, HorizontalAlignment = HorizontalAlignment.Center, IsVisible = false };
            var unlockBtn = Action(L10n.T("Unlock"), primary: true);
            unlockBtn.Padding = new Thickness(24, 7, 24, 7);
            bool verifying = false;
            async Task TryUnlockAsync()
            {
                if (verifying) return;
                var now = DateTimeOffset.UtcNow;
                if (now < _unlockLockedUntil)
                {
                    int waitSeconds = Math.Max(1, (int)Math.Ceiling((_unlockLockedUntil - now).TotalSeconds));
                    pwError.Text = L10n.Format("Too many attempts. Try again in {0}s.", waitSeconds);
                    pwError.IsVisible = true;
                    return;
                }
                string candidate = pwBox.Text ?? "";
                verifying = true;
                pwBox.Text = "";
                pwBox.IsEnabled = false;
                unlockBtn.IsEnabled = false;
                bool ok = false;
                try
                {
                    ok = await Task.Run(() => verifyPassword(candidate));
                }
                finally
                {
                    verifying = false;
                    pwBox.IsEnabled = true;
                    unlockBtn.IsEnabled = true;
                }
                if (!IsVisible) return;
                if (ok)
                {
                    _unlockFailures = 0;
                    _unlockLockedUntil = DateTimeOffset.MinValue;
                    _lockOverlay!.IsVisible = false;
                    _surface.IsVisible = true;
                    pwBox.Text = "";
                    pwError.IsVisible = false;
                    if (_pendingPage is { } pending)
                    {
                        _pendingPage = null;
                        Navigate(pending, recordHistory: false);
                    }
                }
                else
                {
                    _unlockFailures++;
                    var delay = WinNotch.SettingsLock.RetryDelay(_unlockFailures);
                    if (delay > TimeSpan.Zero)
                    {
                        _unlockLockedUntil = DateTimeOffset.UtcNow + delay;
                        pwError.Text = L10n.Format("Too many attempts. Try again in {0}s.", (int)delay.TotalSeconds);
                    }
                    else
                    {
                        pwError.Text = L10n.T("Incorrect password.");
                    }
                    pwError.IsVisible = true;
                    pwBox.Text = "";
                    pwBox.Focus();
                }
            }
            pwBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; _ = TryUnlockAsync(); } };
            unlockBtn.Click += (_, _) => _ = TryUnlockAsync();
            var cancelBtn = Action(L10n.T("Close"));
            cancelBtn.Click += (_, _) => Close();
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
            btnRow.Children.Add(cancelBtn);
            btnRow.Children.Add(unlockBtn);

            var lockCard = new Border
            {
                Background = Card,
                BorderBrush = Edge,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(HubTheme.Round(16)),
                Padding = new Thickness(28, 26),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Child = new StackPanel
                {
                    Spacing = 12,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Children =
                    {
                        new Border
                        {
                            Width = 48, Height = 48, CornerRadius = new CornerRadius(24),
                            Background = HubTheme.ActionSurface, BorderBrush = Edge, BorderThickness = new Thickness(1),
                            HorizontalAlignment = HorizontalAlignment.Center,
                            Child = Glyph("\uE72E", 20, Look.Accent),
                        },
                        new TextBlock { Text = L10n.T("Settings locked"), FontSize = 20, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center },
                        new TextBlock { Text = L10n.T("Enter your password to open Holm Settings."), FontSize = 13, Foreground = Dim, HorizontalAlignment = HorizontalAlignment.Center },
                        pwBox,
                        pwError,
                        btnRow,
                    },
                },
            };

            var lockClose = new Border
            {
                Width = 30, Height = 30, CornerRadius = new CornerRadius(15), Background = Card,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 18, 22, 0), Cursor = new Cursor(StandardCursorType.Hand),
                Child = Glyph("\uE711", 11),
            };
            ToolTip.SetTip(lockClose, L10n.T("Close (Esc)"));
            lockClose.PointerEntered += (_, _) => lockClose.Background = Edge;
            lockClose.PointerExited += (_, _) => lockClose.Background = Card;
            lockClose.PointerPressed += (_, e) => e.Handled = true;
            lockClose.PointerReleased += (_, _) => Close();

            var lockGrid = new Grid { Background = Brushes.Transparent };
            lockGrid.Children.Add(lockCard);
            lockGrid.Children.Add(lockClose);
            lockGrid.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed && ReferenceEquals(e.Source, lockGrid)) BeginMoveDrag(e); };

            _lockOverlay = new Border
            {
                Background = Panel,
                BorderBrush = Edge,
                BorderThickness = _surface.BorderThickness,
                CornerRadius = surfaceCorners,
                Margin = surfaceMargin,
                BoxShadow = _surface.BoxShadow,
                ClipToBounds = true,
                Child = lockGrid,
            };
            layers.Children.Add(_lockOverlay);
            Opened += (_, _) => Dispatcher.UIThread.Post(() => pwBox.Focus(), DispatcherPriority.Background);
        }
        layers.Children.Add(resizeLayer);
        Content = layers;
        InitJellyMotion(platform);
        PropertyChanged += (_, change) =>
        {
            if (change.Property == WindowStateProperty || change.Property == IsVisibleProperty)
                RefreshWinterEffects();
        };
        PropertyChanged += (_, change) =>
        {
            if (change.Property == WindowStateProperty)
            {
                bool maxed = WindowState == WindowState.Maximized;
                var m = maxed ? default : surfaceMargin;
                var c = maxed ? default : surfaceCorners;
                _surface.Margin = _dialog.Margin = resizeLayer.Margin = m;
                _surface.CornerRadius = _dialog.CornerRadius = c;
                if (_lockOverlay != null) { _lockOverlay.Margin = m; _lockOverlay.CornerRadius = c; }
                resizeLayer.IsVisible = !maxed;
                roundWindow?.Invoke();
            }
        };

        string initialPage = start != null && _titles.ContainsKey(start) ? start : groups[0].Key;
        Navigate(initialPage, recordHistory: false);
        RefreshApplyState();
        AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (e.GetCurrentPoint(this).Properties.IsXButton1Pressed) { e.Handled = true; GoBack(); }
        }, RoutingStrategies.Tunnel);
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Left && e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                e.Handled = true;
                if (!_dialog.IsVisible) GoBack();
                return;
            }
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            if (_dialog.IsVisible) HideDialog(); else Close();
        };
        Activated += (_, _) =>
        {
            if (!HasChanges && !_dialog.IsVisible) Refresh();
        };
        Closing += (_, e) =>
        {
            if (IsLocked || _allowClose || !HasChanges && !_dialog.IsVisible) return;
            e.Cancel = true;
            if (_dialog.IsVisible) return;
            ShowDialog(L10n.T("Unapplied changes"), L10n.T("Your changes have not been applied. Apply them before closing, or discard them?"),
                (L10n.T("Keep editing"), () => { }),
                (L10n.T("Discard"), () => { _allowClose = true; Close(); }),
                (L10n.T("Apply and close"), () => { ApplyChanges(); if (!HasChanges) Close(); }));
        };
    }

    void AddResizeGrips(Grid layers)
    {
        const double edge = 6, corner = 12;
        Border Grip(WindowEdge which, StandardCursorType cursor, HorizontalAlignment ha, VerticalAlignment va, double w = double.NaN, double h = double.NaN, Thickness margin = default)
        {
            var g = new Border
            {
                Background = Brushes.Transparent, Cursor = new Cursor(cursor),
                HorizontalAlignment = ha, VerticalAlignment = va, Margin = margin,
            };
            if (!double.IsNaN(w)) g.Width = w;
            if (!double.IsNaN(h)) g.Height = h;
            g.PointerPressed += (_, e) =>
            {
                if (WindowState == WindowState.Maximized || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
                e.Handled = true;
                BeginResizeDrag(which, e);
            };
            return g;
        }
        layers.Children.Add(Grip(WindowEdge.West, StandardCursorType.SizeWestEast, HorizontalAlignment.Left, VerticalAlignment.Stretch, w: edge, margin: new Thickness(0, corner, 0, corner)));
        layers.Children.Add(Grip(WindowEdge.East, StandardCursorType.SizeWestEast, HorizontalAlignment.Right, VerticalAlignment.Stretch, w: edge, margin: new Thickness(0, corner, 0, corner)));
        layers.Children.Add(Grip(WindowEdge.North, StandardCursorType.SizeNorthSouth, HorizontalAlignment.Stretch, VerticalAlignment.Top, h: edge, margin: new Thickness(corner, 0, corner, 0)));
        layers.Children.Add(Grip(WindowEdge.South, StandardCursorType.SizeNorthSouth, HorizontalAlignment.Stretch, VerticalAlignment.Bottom, h: edge, margin: new Thickness(corner, 0, corner, 0)));
        layers.Children.Add(Grip(WindowEdge.NorthWest, StandardCursorType.TopLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Top, w: corner, h: corner));
        layers.Children.Add(Grip(WindowEdge.NorthEast, StandardCursorType.TopRightCorner, HorizontalAlignment.Right, VerticalAlignment.Top, w: corner, h: corner));
        layers.Children.Add(Grip(WindowEdge.SouthWest, StandardCursorType.BottomLeftCorner, HorizontalAlignment.Left, VerticalAlignment.Bottom, w: corner, h: corner));
        layers.Children.Add(Grip(WindowEdge.SouthEast, StandardCursorType.BottomRightCorner, HorizontalAlignment.Right, VerticalAlignment.Bottom, w: corner, h: corner));
    }

    public void GoBack()
    {
        if (_history.Count > 0) Navigate(_history.Pop(), recordHistory: false);
        else Close();
    }

    public void Navigate(string key, bool recordHistory = true)
    {
        if (!_titles.ContainsKey(key)) return;
        if (IsLocked) { _pendingPage = key; return; }
        if (recordHistory && Page.Length > 0 && Page != key) _history.Push(Page);
        _shownView?.Detach();
        _shownView = null;
        bool settings = _pages.TryGetValue(key, out var page);
        if (!settings && _extra.FirstOrDefault(p => p.Key == key) is { } extra) page = _shownView = extra.Build();
        Page = key;
        _pageHost.Child = page;
        (_pageTitle.Text, _pageSubtitle.Text) = (Look.Heading(_titles[key].Title), _titles[key].Subtitle);
        _pageSubtitle.IsVisible = !Look.Instrument && !string.IsNullOrEmpty(_pageSubtitle.Text);
        _footer.IsVisible = settings && !Immediate(key);
        ToolTip.SetTip(_backButton, _history.Count > 0 && _titles.TryGetValue(_history.Peek(), out var prev)
            ? L10n.Format("Back to {0} (Alt+Left)", prev.Title) : L10n.T("Back (Esc)"));
        foreach (var (k, item) in _navItems)
        {
            bool on = k == key;
            item.Item.Background = on ? Selected : Brushes.Transparent;
            var ink = on ? Accent : Dim;
            if (item.Icon is TextBlock glyph) glyph.Foreground = ink;
            if (item.Icon is Avalonia.Controls.Shapes.Path path) path.Stroke = ink;
        }
    }


    /// <summary>Shows each switch as the setting stands now.</summary>
    public void Refresh()
    {
        foreach (var (setting, toggle) in _rows) toggle.Set(setting.Get(), animate: false);
        RefreshApplyState();
    }

    /// <summary>Reflects a setting changed outside this window while preserving other edits.</summary>
    public void RefreshSwitch(string header)
    {
        foreach (var (setting, toggle) in _rows)
            if (setting.Header == header) toggle.Set(setting.Get(), animate: false);
        RefreshApplyState();
    }

    void RefreshApplyState()
    {
        _apply.IsEnabled = HasChanges;
        _apply.Background = HasChanges ? HubTheme.ActionFill : HubTheme.ActionSurface;
        if (!Look.Instrument && !Look.Aero && Look.Current.IsDark) return;
        _apply.Foreground = HasChanges ? OnAccent : Dim;
        foreach (string state in new[] { "PointerOver", "Pressed", "Disabled" }) _apply.Resources["ButtonForeground" + state] = _apply.Foreground;
    }

    Border NavItem(string key, string glyph, string title, Geometry? vector = null)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("28,*") };
        Control icon = vector == null ? Glyph(glyph, 15, Dim) : new Avalonia.Controls.Shapes.Path
        {
            Data = vector, Width = 15, Height = 15, Stretch = Stretch.Uniform,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Stroke = Dim, StrokeThickness = 1.15, StrokeLineCap = PenLineCap.Round, StrokeJoin = PenLineJoin.Round,
        };
        grid.Children.Add(icon);
        var label = new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center, FontSize = 13.5 };
        Grid.SetColumn(label, 1);
        grid.Children.Add(label);
        var item = new Border
        {
            CornerRadius = new CornerRadius(Look.Prism ? 18 : HubTheme.Round(8)), Padding = new Thickness(10, 8, 10, 8), Margin = new Thickness(0, 0, 0, 2),
            Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), Child = grid,
        };
        item.PointerEntered += (_, _) => { if (Page != key) item.Background = Hover; };
        item.PointerExited += (_, _) => { if (Page != key) item.Background = Brushes.Transparent; };
        item.PointerReleased += (_, _) => Navigate(key);
        _navItems[key] = (item, icon);
        return item;
    }

    Control GroupPage(SettingsGroup group)
    {
        var rows = new StackPanel();
        for (int i = 0; i < group.Switches.Count; i++)
        {
            var setting = group.Switches[i];
            if (Look.Instrument) rows.Children.Add(new Border { Height = 1, Background = Line });
            else if (i > 0) rows.Children.Add(new Border { Height = 1, Background = Line, Margin = new Thickness(58, 0, 0, 0) });
            rows.Children.Add(Row(setting, group.Color, Immediate(group.Key), first: i == 0, last: i == group.Switches.Count - 1));
        }
        // The instrument look: a plain list between hairlines, no card behind it.
        var card = Look.Instrument
            ? new Border { Child = rows, VerticalAlignment = VerticalAlignment.Top }
            : new Border { Background = Card, BorderBrush = Look.Aero ? Line : null, BorderThickness = new Thickness(Look.Aero ? 1 : 0),
                CornerRadius = new CornerRadius(HubTheme.Round(12)), Child = rows, VerticalAlignment = VerticalAlignment.Top };
        return Scroller(card);
    }

    static bool Immediate(string key) => key is "desktop" or "privacy" or "effects" or "winter" or "tools";

    Control Row(SettingsSwitch setting, Color color, bool immediate, bool first, bool last)
    {
        var toggle = new ToggleSwitch { Focusable = true, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(16, 0, 0, 0) };
        Avalonia.Automation.AutomationProperties.SetName(toggle, setting.Header);
        toggle.Set(setting.Get(), animate: false);
        if (!immediate) _rows.Add((setting, toggle));

        var row = new Grid { Background = Brushes.Transparent, Cursor = new Cursor(StandardCursorType.Hand), MinHeight = setting.Help == null ? 40 : 56 };
        double round = HubTheme.Round(12);
        var hover = Look.Instrument ? new Border() : new Border { CornerRadius = new CornerRadius(first ? round : 0, first ? round : 0, last ? round : 0, last ? round : 0) };
        row.Children.Add(hover);
        var content = new Grid { Margin = Look.Pick(new Thickness(2, 11, 4, 11), new Thickness(14, 10, 16, 10)), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
        if (!Look.Instrument) // the instrument look has no icon in front of each row
        {
            var tile = HubTheme.IconTile(setting.Glyph, color, icon: setting.Icon);
            tile.Margin = new Thickness(0, 0, 14, 0);
            tile.VerticalAlignment = VerticalAlignment.Center;
            content.Children.Add(tile);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(new TextBlock { Text = setting.Header, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        if (setting.Help != null)
            words.Children.Add(new TextBlock { Text = setting.Help, Foreground = Dim, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
        Grid.SetColumn(words, 1);
        content.Children.Add(words);
        if (setting.RunAction != null && setting.ActionLabel != null)
        {
            content.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Auto));
            var reset = Action(setting.ActionLabel);
            reset.Padding = new Thickness(10, 3, 10, 3);
            reset.MinHeight = 28;
            reset.Height = 28;
            reset.Margin = new Thickness(8, 0, 12, 0);
            reset.VerticalAlignment = VerticalAlignment.Center;
            reset.Click += (_, _) => setting.RunAction();
            // Keep the action button separate from the row toggle.
            reset.AddHandler(PointerReleasedEvent, (_, e) => e.Handled = true, Avalonia.Interactivity.RoutingStrategies.Bubble);
            Grid.SetColumn(reset, 2);
            content.Children.Add(reset);
            Grid.SetColumn(toggle, 3);
        }
        else Grid.SetColumn(toggle, 2);
        content.Children.Add(toggle);
        row.Children.Add(content);

        row.PointerEntered += (_, _) => hover.Background = Hover;
        row.PointerExited += (_, _) => hover.Background = null;
        void Flip()
        {
            if (immediate)
            {
                setting.Set(!setting.Get());
                toggle.Set(setting.Get(), _animations());
                return;
            }
            toggle.Set(!toggle.IsOn, _animations());
            RefreshApplyState();
        }
        row.PointerReleased += (_, e) =>
        {
            if (!e.Handled && e.InitialPressMouseButton == MouseButton.Left) Flip();
        };
        toggle.KeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Space or Key.Enter)) return;
            Flip();
            e.Handled = true;
        };
        return row;
    }

    internal void ApplyChanges()
    {
        foreach (var (setting, toggle) in _rows)
        {
            if (setting.Get() == toggle.IsOn) continue;
            try { setting.Set(toggle.IsOn); }
            catch (Exception ex) { WinNotch.Diag.Error(ex); }
        }
        Refresh();
    }

    void ResetDefaults()
    {
        foreach (var (setting, toggle) in _rows) toggle.Set(setting.Default, animate: false);
        RefreshApplyState();
    }

    /// <summary>A question over the window; each choice closes it and runs.</summary>
    internal void ShowDialog(string title, string message, params (string Label, Action Run)[] choices)
    {
        var content = new StackPanel();
        content.Children.Add(new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.SemiBold });
        content.Children.Add(new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = Dim, Margin = new Thickness(0, 10, 0, 20) });
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        foreach (var (label, run) in choices)
        {
            var button = Action(label);
            button.Padding = new Thickness(12, 6, 12, 6);
            button.Margin = new Thickness(6, 0, 0, 0);
            button.Click += (_, _) => { HideDialog(); run(); };
            actions.Children.Add(button);
        }
        content.Children.Add(actions);
        _dialog.Child = new Border
        {
            Background = HubTheme.Raised, BorderBrush = Edge, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(HubTheme.Round(12)), Padding = new Thickness(22), Width = 460,
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            BoxShadow = new BoxShadows(new BoxShadow { OffsetY = 4, Blur = 24, Color = Color.FromArgb(0x73, 0, 0, 0) }), Child = content,
        };
        _surface.Effect = new BlurEffect { Radius = 5 };
        _surface.IsEnabled = false;
        _dialog.IsVisible = true;
    }

    void HideDialog()
    {
        _dialog.IsVisible = false;
        _dialog.Child = null;
        _surface.Effect = null;
        _surface.IsEnabled = true;
    }

    static TextBlock Glyph(string glyph, double size, IBrush? foreground = null) => new()
    {
        Text = glyph, FontFamily = Fonts.Icons, FontSize = size, Foreground = foreground ?? Look.Ink,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    static TextBlock Caption(string title) => new()
    {
        Text = title.ToUpperInvariant(), Foreground = Dim, FontSize = 11, FontWeight = FontWeight.SemiBold, Margin = new Thickness(4, 0, 0, 6),
    };

    static ScrollViewer Scroller(Control content) => new()
    {
        Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Padding = new Thickness(0, 0, 6, 0),
    };

    /// <summary>The WPF app's action button (HubTheme's).</summary>
    static Button Action(string label, bool primary = false) => HubTheme.Action(label, primary);
}

/// <summary>
/// An on/off switch (the WPF app's ToggleSwitch): a pill that turns green with the knob sliding to the right, or in the
/// instrument look a square outline with a square knob, both white when on.
/// </summary>
sealed class ToggleSwitch : Control
{
    public static readonly StyledProperty<double> PositionProperty = AvaloniaProperty.Register<ToggleSwitch, double>(nameof(Position));

    static readonly Color Off = Look.Aero ? Color.FromUInt32(0xFF5584A0)
        : Look.Pick(Color.FromRgb(0x5C, 0x5E, 0x63), Color.FromUInt32(WinNotch.Designs.WithAlpha(Look.Current.Ink, 0x40))),
        On = Color.FromUInt32(Look.Current.ToggleColor);
    static readonly IBrush AeroSheen = Look.VerticalGradient((0x9EFFFFFF, 0), (0x36FFFFFF, 1));
    static readonly IBrush AeroKnob = Look.VerticalGradient((0xFFFFFFFF, 0), (0xFFE5FAFF, 0.55), (0xFFA8DBF0, 1));
    static readonly IPen AeroRim = new Pen(Look.Brush(0xB02B5E7B), 1);

    static ToggleSwitch() => AffectsRender<ToggleSwitch>(PositionProperty);

    double Position { get => GetValue(PositionProperty); set => SetValue(PositionProperty, value); }

    public bool IsOn { get; private set; }

    public void Set(bool on, bool animate)
    {
        IsOn = on;
        Transitions = animate
            ? new Transitions { new DoubleTransition { Property = PositionProperty, Duration = TimeSpan.FromMilliseconds(240), Easing = new BackEaseOut() } }
            : null;
        Position = on ? 1 : 0;
    }

    protected override Size MeasureOverride(Size availableSize) => Look.Instrument ? new(32, 18) : new(40, 24);

    public override void Render(DrawingContext dc)
    {
        double t = Math.Clamp(Position, 0, 1);
        if (Look.Instrument)
        {
            var ink = new SolidColorBrush(Color.FromRgb(
                (byte)(Off.R + (On.R - Off.R) * t), (byte)(Off.G + (On.G - Off.G) * t), (byte)(Off.B + (On.B - Off.B) * t)));
            dc.DrawRectangle(null, new Pen(ink, 1.5), new RoundedRect(new Rect(0.75, 0.75, 30.5, 16.5), 2));
            dc.DrawRectangle(ink, null, new Rect(3.5 + 14 * Position, 3.5, 11, 11));
            return;
        }
        var track = new SolidColorBrush(Color.FromArgb(
            (byte)(Off.A + (On.A - Off.A) * t), (byte)(Off.R + (On.R - Off.R) * t),
            (byte)(Off.G + (On.G - Off.G) * t), (byte)(Off.B + (On.B - Off.B) * t)));
        var center = new Point(12 + 16 * Position, 12);
        if (Look.Prism)
        {
            var rail = new Rect(3, 6.5, 34, 11);
            dc.DrawRectangle(track, null, rail, 5.5, 5.5);
            PrismGlass.DrawLens(dc, new Rect(1.5 + 14 * t, 1.5, 23, 21), rail, track);
            return;
        }
        if (Look.Aero)
        {
            dc.DrawRectangle(track, AeroRim, new RoundedRect(new Rect(0.5, 0.5, 39, 23), 11.5));
            dc.DrawRectangle(AeroSheen, null, new RoundedRect(new Rect(3, 2, 34, 9), 4.5));
            dc.DrawEllipse(AeroKnob, AeroRim, center, 9.5, 9.5);
            return;
        }
        dc.DrawRectangle(track, null, new RoundedRect(new Rect(0, 0, 40, 24), 12));
        dc.DrawEllipse(Brushes.White, null, center, 10, 10);
    }
}
