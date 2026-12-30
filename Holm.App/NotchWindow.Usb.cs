// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

/// <summary>
/// A USB stick or SD card pops out of the notch with "Open" and "Eject", and stays in the open notch while it is
/// plugged in (the WPF app's MainWindow.Usb.cs). The system tells when a drive comes or goes; nothing is polled.
/// </summary>
public sealed partial class NotchWindow
{
    const string UsbGlyph = "";

    readonly StackPanel _usbRows = new() { IsVisible = false };
    readonly List<RemovableDrive> _usb = new();
    IRemovableDrivesPlatform _drives = null!;
    string? _usbShown, _ejecting;

    void InitUsb(IPlatformServices platform)
    {
        _drives = platform.Drives;
        _drives.Arrived += drive => Dispatcher.UIThread.Post(() => UsbArrived(drive));
        _drives.Removed += id => Dispatcher.UIThread.Post(() => UsbRemoved(id));
        // _usbRows joins the activity section of home in the constructor.
    }

    int _usbVersion;
    async void StartUsb()
    {
        int version = ++_usbVersion;
        _drives.Stop();
        if (_usbShown != null) HideTask();
        _usb.Clear();
        ShowUsbRows();
        if (SelfTestFolder != null || !_opened || !_settings.UsbDrives) return;
        try
        {
            _drives.Start();
            var present = await Task.Run(_drives.Present);
            if (version != _usbVersion || !_opened || !_settings.UsbDrives) return;
            foreach (var drive in present) { _usb.RemoveAll(d => d.Id == drive.Id); _usb.Add(drive); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return; }
        ShowUsbRows();
    }

    void UsbArrived(RemovableDrive drive)
    {
        if (!_opened || !_settings.UsbDrives) return;
        _usb.RemoveAll(d => d.Id == drive.Id);
        _usb.Add(drive);
        Diag.Log("USB drive plugged in");
        if (!_taskVisible && !_menuOpen) ShowUsb(drive);
        ShowUsbRows();
    }

    void UsbRemoved(string id)
    {
        _usb.RemoveAll(d => d.Id == id);
        // Pulled out while its pop-out was up: nothing left to open. (After "Eject", "Safe to remove" stays.)
        if (_usbShown == id && _ejecting != id) HideTask();
        ShowUsbRows();
    }

    void ShowUsb(RemovableDrive drive)
    {
        ShowTask(UsbGlyph, ActionAccent, drive.Name, DriveSummary(drive),
                 (L10n.T("Open"), () => { HideTask(); Try(() => _shell.OpenDrive(drive.Root)); }), (L10n.T("Eject"), () => _ = EjectAsync(drive)));
        _usbShown = drive.Id;
        _taskHide.Interval = TimeSpan.FromSeconds(8);
        _taskHide.Start();
    }

    async Task EjectAsync(RemovableDrive drive)
    {
        if (!_opened || !_settings.UsbDrives || _ejecting != null || SelfTestFolder != null) return;
        int version = _usbVersion;
        _ejecting = drive.Id;
        ShowTask(UsbGlyph, ActionAccent, L10n.T("Ejecting ") + drive.Name + "…", "", null, null);
        _usbShown = drive.Id;
        string? problem;
        try { problem = await Task.Run(() => _drives.Eject(drive.Id)); }
        catch (Exception ex)
        {
            Diag.Log("Eject: " + ex.GetType().Name);
            problem = L10n.T("It didn't let go");
        }
        if (!_opened || version != _usbVersion || !_settings.UsbDrives || _usbShown != drive.Id) { _ejecting = null; return; }
        if (problem == null) ShowTask(UsbGlyph, Green, L10n.T("Safe to remove"), drive.Name, null, null);
        else ShowTask(UsbGlyph, Red, L10n.T("Can't eject ") + drive.Name, problem, null, null);
        _usbShown = drive.Id;
        _taskHide.Interval = TimeSpan.FromSeconds(problem == null ? 5 : 8);
        _taskHide.Start();
        _ejecting = null;
    }

    static string DriveSummary(RemovableDrive drive)
        => drive.Total <= 0 ? L10n.T("Removable drive")
            : drive.Free > 0 ? L10n.Format("{0} · {1} free", UsbDrives.Size(drive.Total), UsbDrives.Size(drive.Free))
            : UsbDrives.Size(drive.Total);
    /// <summary>One row per plugged-in drive in the open notch: open it, or eject it.</summary>
    void ShowUsbRows()
    {
        _usbRows.Children.Clear();
        _usbRows.IsVisible = _usb.Count != 0;
        foreach (var drive in _usb)
        {
            var row = new Grid { Margin = new Thickness(2, 12, 2, 0), ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto") };
            row.Children.Add(new TextBlock { Text = UsbGlyph, FontFamily = IconFont, FontSize = 14, Foreground = ActionAccent, VerticalAlignment = VerticalAlignment.Center });
            var text = new StackPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
            text.Children.Add(new TextBlock { Text = drive.Name, FontSize = 12, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
            text.Children.Add(new TextBlock { Text = DriveSummary(drive), FontSize = 11, Foreground = Dim });
            Grid.SetColumn(text, 1);
            row.Children.Add(text);
            var open = NotchButton.Pill();
            open.Label = L10n.T("Open");
            open.VerticalAlignment = VerticalAlignment.Center;
            open.Click += () => Try(() => _shell.OpenDrive(drive.Root));
            Grid.SetColumn(open, 2);
            row.Children.Add(open);
            var eject = NotchButton.Pill();
            eject.Label = L10n.T("Eject");
            eject.Margin = new Thickness(6, 0, 0, 0);
            eject.VerticalAlignment = VerticalAlignment.Center;
            eject.Click += () => _ = EjectAsync(drive);
            Grid.SetColumn(eject, 3);
            row.Children.Add(eject);
            _usbRows.Children.Add(row);
        }
        if (_state == NotchState.Expanded) ApplyState(animate: true);
    }
}
