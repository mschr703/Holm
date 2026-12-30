// Modified for Holm Local by mschr703 (2026).
using Holm.Platform;

namespace Holm.Platform.Linux;

public sealed class LinuxPlatformServices : IPlatformServices
{
    public INotchWindowPlatform NotchWindow { get; } = new LinuxNotchWindowPlatform();
    public IMediaPlatform Media { get; } = new LinuxMediaPlatform();
    public IAudioPlatform Audio { get; } = new LinuxAudioPlatform();
    public IPowerPlatform Power { get; } = new LinuxPowerPlatform();
    public IBluetoothPlatform Bluetooth { get; } = new LinuxBluetoothPlatform();
    public IAutostartPlatform Autostart { get; } = new LinuxAutostartPlatform();
    public IAppVolumePlatform AppVolumes { get; } = new LinuxAppVolumePlatform();
    public IShellPlatform Shell { get; } = new LinuxShellPlatform();
    public IHotKeyPlatform HotKey { get; } = new LinuxHotKeyPlatform();
    public IClickAwayPlatform ClickAway { get; } = new LinuxClickAwayPlatform();
    public IForegroundPlatform Foreground { get; } = new LinuxForegroundPlatform();
    public ISoundPlatform Sound { get; } = new LinuxSoundPlatform();
    public ISensorPlatform CreateSensors() => new LinuxSensorPlatform();
    public IConnectivityPlatform Connectivity { get; } = new LinuxConnectivityPlatform();
    public ICapsLockPlatform CapsLock { get; } = new LinuxCapsLockPlatform();
    public ILocationPlatform Location { get; } = new LinuxLocationPlatform();
    public IMediaKeysPlatform MediaKeys { get; } = new LinuxMediaKeysPlatform();
    public IRemovableDrivesPlatform Drives { get; } = new LinuxRemovableDrivesPlatform();
    public IScreenPlatform Screen { get; } = new LinuxScreenPlatform();
    public IClipboardPlatform Clipboard { get; } = new LinuxClipboardPlatform();
    public INotificationsPlatform Notifications { get; } = new LinuxNotificationsPlatform();
}
