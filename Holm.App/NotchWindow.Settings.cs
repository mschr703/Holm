// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WinNotch;

namespace Holm.App;

/// <summary>
/// Settings… in the right-click menu opens the on/off switches in a window of their own (SettingsWindow), as in the
/// WPF app (MainWindow.Settings.cs): the same groups, icons and words, for the features this app has so far.
/// Customize › Bounce picks how much the springs swing while Bouncy motion is on.
/// </summary>
public sealed partial class NotchWindow
{
    static readonly (string Name, double Level)[] BounceLevels = { ("Subtle", 0.5), ("Normal", 1), ("Lively", Spring.MaxBounce) };

    SettingsWindow? _settingsWindow;

    SettingsSwitch Switch(string header, string glyph, string? help, Func<AppSettings, bool> get, Action<bool> set, string? actionLabel = null, Action? runAction = null)
        => new(header, glyph, help, () => get(_settings), set, get(new AppSettings()), actionLabel, runAction) { Read = get };

    SettingsSwitch[] StartPageSwitches() => new[]
    {
        Switch(L10n.T("Media controls"), "\uE8D6", null, s => s.MediaControls, on =>
        {
            _settings.MediaControls = on;
            _settings.Save();
            if (!on)
            {
                CancelSleep();
                _media.Stop();
                _artBrush = null;
                _bigArt.Background = _clockMediaArt.Background = ArtFallback;
                _titleText.Text = _artistText.Text = _appText.Text = "";
                _clockMediaTitle.Text = _clockMediaArtist.Text = "";
            }
            else if (SelfTestFolder == null) _ = _media.StartAsync();
            RefreshMediaUi();
            ShowSleep();
            ApplyState(animate: true);
        }),
        Switch(L10n.T("Calculator keypad"), "", L10n.T("The calculator as a keypad, as on a phone: a big number over round keys, × before +, and = again repeats the last step. Off, you type the sum."),
            s => s.CalculatorKeypad, on => SetCalculatorLayout(s => s.CalculatorKeypad = on)),
        Switch(L10n.T("Scientific calculator"), "", L10n.T("More keys in the calculator: √, x², xʸ, 1/x, π, brackets, sin, cos, tan (in radians), ln, log and n!."),
            s => s.CalculatorScientific, on => SetCalculatorLayout(s => s.CalculatorScientific = on)),
    };

    List<SettingsGroup> SettingsGroups()
    {
        void Save() => _settings.Save();
        var groups = new List<SettingsGroup>
        {
            new("general", L10n.T("General"), "", Color.FromRgb(0x63, 0x63, 0x66), "", new[]
            {
                Switch(L10n.T("Animations"), "", null, s => s.Animations,
                    on => { _settings.Animations = on; Save(); ApplyState(animate: false); }),
                Switch(L10n.T("Bouncy motion"), "", L10n.T("Adjust the bounce under Customize › Bounce."),
                    s => s.Bounce, on => { _settings.Bounce = on; Save(); ApplyBounce(); }),
                Switch(L10n.T("Equalizer follows the music"), "", L10n.T("Reads volume without recording audio."),
                    s => s.ReactiveEqualizer, on => { _settings.ReactiveEqualizer = on; Save(); UpdateEqualizer(); }),
                Switch(L10n.T("Drag notch position"), "\uE7C2", L10n.T("Drag the top edge left or right."),
                    s => s.Draggable, SetDraggable, L10n.T("Reset Position"), () => SetNotchPosition(null)),
                Switch(L10n.T("Separate Discord notch"), "\uE7F4", L10n.T("Show enabled Discord previews and calls beside the main notch. It disappears when idle."),
                    s => s.DiscordDetached, SetDiscordDetached),
                Switch(L10n.T("Minimize when idle"), "\uE921", null, s => s.MiniIdle,
                    on => { _settings.MiniIdle = on; Save(); ApplyState(animate: true); }),
                Switch(L10n.T("Pin time to the notch"), "\uE823", L10n.T("Keep the clock visible alongside weather, music and timers."),
                    s => s.NotchClock, on => { _settings.NotchClock = on; Save(); ApplyState(animate: true); }),
                Switch(L10n.T("Pin battery level to the notch"), "\uE7F8", L10n.T("Show the computer’s battery percentage and power indicator."),
                    s => s.NotchBattery, on => { _settings.NotchBattery = on; Save(); ApplyState(animate: true); }),
                // Not a setting of the file: the system's own sign-in list, so its default is "off".
                new SettingsSwitch(OperatingSystem.IsWindows() ? L10n.T("Start with Windows") : L10n.T("Start at sign-in"), "",
                    null, () => _autostart.IsEnabled,
                    on => _autostart.Set(on), false),
                Switch(L10n.T("Keyboard shortcut opens and closes the notch"), "\uE765",
                    L10n.Format("Press {0} anywhere to open or close the notch. Reserves {0} across all apps.", Shortcut),
                    s => s.HotKey, SetHotKey, L10n.T("Change…"), ChangeShortcut),
                Switch(L10n.T("Hide the notch"), "\uE8F8",
                    L10n.Format("Hides the notch and its pop-outs until you press {0}.", Shortcut),
                    s => s.HideNotch, SetHideNotch),
                Switch(L10n.T("Minimize over browser tabs"), "\uE774", L10n.T("Keeps tabs clickable in maximized browsers."),
                    s => s.HideOverBrowsers, on => { _settings.HideOverBrowsers = on; Save(); WatchFullscreen(); }),
            }),
            new("local", L10n.T("Local features"), "\uEA8F", Color.FromRgb(0xFF, 0x9F, 0x0A), "", new[]
            {
                Switch(L10n.T("Downloads"), "\uE896", L10n.T("Watch the Downloads folder and show completed files in your file manager."), s => s.Downloads, SetDownloads),
                Switch(L10n.T("Bluetooth devices"), BluetoothGlyph, L10n.T("Show battery levels and Bluetooth controls when the notch opens."), s => s.BluetoothBatteries, SetBluetooth),
            }),
        };
        groups.AddRange(DesktopGroups());
        groups.Add(WinterSettings());
        return groups;
    }

    void OpenSettings() => ShowHub(SettingsGroups()[0].Key);

    void ShowHub(string page)
    {
        // The notch closes first, so it can't hide the window.
        CloseFromInside();
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized)
                _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Navigate(page);
            _settingsWindow.Activate();
            return;
        }
        var appAssembly = typeof(NotchWindow).Assembly;
        string version = appAssembly.GetName().Version?.ToString(3) ?? "";
        _settingsWindow = new SettingsWindow(_platform, SettingsGroups(), version, () => _settings.Animations, page,
            new[] { new HubPage("extras", "\uE71D", L10n.T("Extras"), L10n.T("Each switch takes effect immediately."), BuildExtras),
                new HubPage("network", "\uE701", L10n.T("Network"), L10n.T("Wi-Fi, Ethernet and speed test"), BuildNetworkPage),
                new HubPage("alerts", NoticeGlyph, L10n.T("Alerts"), L10n.T("Rules for desktop notifications in Holm."), BuildAlertRules),
                new HubPage("usage", "", L10n.T("AI usage"), L10n.T("Show your account limits in the notch."), BuildUsageSettings, Icon: AiUsageDial),
                new HubPage(StartPage.Key, "\uE8A9", L10n.T("Start page"), L10n.T("Arrange sections and tools."), BuildStartPage),
                new HubPage("language", "", L10n.T("Language"), L10n.T("The language Holm speaks."), LanguagePage, Top: true),
                new HubPage("design", "", L10n.T("Design"), L10n.T("Theme and accent colour."), DesignPage),
                new HubPage("backup", "\uE896", L10n.T("Backup"), L10n.T("Transfer your settings in one JSON file."), BuildBackupPage),
                new HubPage("lock", "\uE72E", L10n.T("Settings lock"), L10n.T("Ask for a password when opening settings."), BuildLockPage),
                new HubPage("ping", "\uE72E", "PingID", L10n.T("Optional local one-time codes."), BuildPingPage) },
            verifyPassword: _settings.SettingsLockHash is { Length: > 0 } hash ? password => SettingsLock.Verify(hash, password) : null);
        if ((Screens.Primary ?? (Screens.All.Count > 0 ? Screens.All[0] : null)) is { } screen)
            _settingsWindow.Height = Math.Min(740, screen.WorkingArea.Height / screen.Scaling - 24);
        _settingsWindow.Closed += (_, _) => { _settingsWindow = null; HandMemoryBackSoon(); };
        _settingsWindow.Show();
        UpdateWinter();
        _settingsWindow.Activate();
    }


    // ───────────── memory ─────────────

    /// <summary>A while after the notch rests (started, closed, music stopped), Holm hands unused memory back, as the WPF app.</summary>
    DispatcherTimer? _trimTimerField;
    DispatcherTimer _trimTimer => _trimTimerField ??= OneShot(6000, () => { if (!_hovered && _settingsWindow == null) _platform.TrimMemory(); });
    DispatcherTimer? _handBack;

    static DispatcherTimer OneShot(double ms, Action act)
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); act(); };
        return timer;
    }

    void HandMemoryBackSoon()
    {
        _handBack ??= OneShot(5000, HandMemoryBack);
        _handBack.Stop();
        _handBack.Start();
    }

    void HandMemoryBack()
    {
        if (_settingsWindow != null) return; // opened again meanwhile
        GC.Collect();
        GC.WaitForPendingFinalizers(); // the pictures' memory goes with their finalizers
        GC.Collect();
        if (!_hovered) _platform.TrimMemory();
    }

    void ApplyBounce()
    {
        Spring.Bounce = _settings.Bounce ? _settings.BounceLevel : 0;
        Spring.Jelly = _settings.Jelly;
        if (!Spring.Jelly)
        {
            _dragLean.Snap(0);
            _dragSkew.AngleX = 0;
        }
    }

    /// <summary>Customize › Bounce: Subtle, Normal or Lively, while Bouncy motion is on.</summary>
    void FillBounceMenu(MenuItem menu)
    {
        menu.Items.Clear();
        menu.IsEnabled = _settings.Bounce;
        foreach (var (name, level) in BounceLevels)
        {
            var item = new MenuItem { Header = L10n.T(name), ToggleType = MenuItemToggleType.Radio, IsChecked = Math.Abs(_settings.BounceLevel - level) < 0.01 };
            item.Click += (_, _) =>
            {
                _settings.BounceLevel = level;
                _settings.Save();
                ApplyBounce();
            };
            menu.Items.Add(item);
        }
    }
}
