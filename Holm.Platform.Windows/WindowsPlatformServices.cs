// Modified for Holm Local by mschr703 (2026).
using Holm.Platform;

namespace Holm.Platform.Windows;

public sealed class WindowsPlatformServices : IPlatformServices
{
    public INotchWindowPlatform NotchWindow { get; } = new WindowsNotchWindowPlatform();
    public IMediaPlatform Media { get; } = new WindowsMediaPlatform();
    public IAudioPlatform Audio { get; } = new WindowsAudioPlatform();
    public IPowerPlatform Power { get; } = new WindowsPowerPlatform();
    public IBluetoothPlatform Bluetooth { get; } = new WindowsBluetoothPlatform();
    public IAutostartPlatform Autostart { get; } = new WindowsAutostartPlatform();
    public IAppVolumePlatform AppVolumes { get; } = new WindowsAppVolumePlatform();
    public IShellPlatform Shell { get; } = new WindowsShellPlatform();
    public IHotKeyPlatform HotKey { get; } = new WindowsHotKeyPlatform();
    public IClickAwayPlatform ClickAway { get; } = new WindowsClickAwayPlatform();
    public IForegroundPlatform Foreground { get; } = new WindowsForegroundPlatform();
    public ISoundPlatform Sound { get; } = new WindowsSoundPlatform();
    public IClipboardPlatform Clipboard { get; } = new WindowsClipboardPlatform();
    public INotificationsPlatform Notifications { get; } = new WindowsNotificationsPlatform();
}
