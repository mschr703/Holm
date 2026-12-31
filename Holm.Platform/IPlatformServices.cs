// Modified for Holm Local by mschr703 (2026).
namespace Holm.Platform;

/// <summary>Everything the shared app asks of the system it runs on. One implementation per OS.</summary>
public interface IPlatformServices
{
    INotchWindowPlatform NotchWindow { get; }
    IMediaPlatform Media { get; }
    IAudioPlatform Audio { get; }
    IPowerPlatform Power { get; }
    IBluetoothPlatform Bluetooth { get; }
    IAutostartPlatform Autostart { get; }
    IAppVolumePlatform AppVolumes { get; }
    IShellPlatform Shell { get; }
    IHotKeyPlatform HotKey { get; }
    IClickAwayPlatform ClickAway { get; }
    IForegroundPlatform Foreground { get; }
    ISoundPlatform Sound { get; }
    ISensorPlatform CreateSensors();
    IConnectivityPlatform Connectivity { get; }
    ICapsLockPlatform CapsLock { get; }
    ILocationPlatform Location { get; }
    IMediaKeysPlatform MediaKeys { get; }
    IRemovableDrivesPlatform Drives { get; }
    IScreenPlatform Screen { get; }
    IClipboardPlatform Clipboard { get; }
    INotificationsPlatform Notifications { get; }
    IClaudeDesktopPlatform? ClaudeDesktop => null;
    IDiscordCallPlatform? DiscordCall => null;
}

/// <summary>For systems without a backend yet: the app runs, with nothing from the system in it.</summary>
public sealed class NoPlatformServices : IPlatformServices
{
    public INotchWindowPlatform NotchWindow { get; } = new NoNotchWindowPlatform();
    public IMediaPlatform Media { get; } = new NoMediaPlatform();
    public IAudioPlatform Audio { get; } = new NoAudioPlatform();
    public IPowerPlatform Power { get; } = new NoPowerPlatform();
    public IBluetoothPlatform Bluetooth { get; } = new NoBluetoothPlatform();
    public IAutostartPlatform Autostart { get; } = new NoAutostartPlatform();
    public IAppVolumePlatform AppVolumes { get; } = new NoAppVolumePlatform();
    public IShellPlatform Shell { get; } = new NoShellPlatform();
    public IHotKeyPlatform HotKey { get; } = new NoHotKeyPlatform();
    public IClickAwayPlatform ClickAway { get; } = new NoClickAwayPlatform();
    public IForegroundPlatform Foreground { get; } = new NoForegroundPlatform();
    public ISoundPlatform Sound { get; } = new NoSoundPlatform();
    public ISensorPlatform CreateSensors() => new NoSensorPlatform();
    public IConnectivityPlatform Connectivity { get; } = new NoConnectivityPlatform();
    public ICapsLockPlatform CapsLock { get; } = new NoCapsLockPlatform();
    public ILocationPlatform Location { get; } = new NoLocationPlatform();
    public IMediaKeysPlatform MediaKeys { get; } = new NoMediaKeysPlatform();
    public IRemovableDrivesPlatform Drives { get; } = new NoRemovableDrivesPlatform();
    public IScreenPlatform Screen { get; } = new NoScreenPlatform();
    public IClipboardPlatform Clipboard { get; } = new NoClipboardPlatform();
    public INotificationsPlatform Notifications { get; } = new NoNotificationsPlatform();
}
