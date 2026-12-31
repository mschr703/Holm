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
    public ISensorPlatform CreateSensors() => new WindowsSensorPlatform();
    public IConnectivityPlatform Connectivity { get; } = new WindowsConnectivityPlatform();
    public ICapsLockPlatform CapsLock { get; } = new WindowsCapsLockPlatform();
    public ILocationPlatform Location { get; } = new WindowsLocationPlatform();
    public IMediaKeysPlatform MediaKeys { get; } = new WindowsMediaKeysPlatform();
    public IRemovableDrivesPlatform Drives { get; } = new WindowsRemovableDrivesPlatform();
    public IScreenPlatform Screen { get; } = new WindowsScreenPlatform();
    public IClipboardPlatform Clipboard { get; } = new WindowsClipboardPlatform();
    public INotificationsPlatform Notifications { get; } = new WindowsNotificationsPlatform();
    public IClaudeDesktopPlatform ClaudeDesktop { get; } = new WindowsClaudeDesktop();
    public IDiscordCallPlatform DiscordCall { get; } = new WindowsDiscordCall();
}
