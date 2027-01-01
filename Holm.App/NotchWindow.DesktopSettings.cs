using System;
using System.Collections.Generic;
using Avalonia.Media;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    SettingsSwitch DesktopSwitch(string label, string glyph, string help, Func<AppSettings, bool> get,
        Action<bool> assign, Action? sync = null, string? action = null, Action? run = null)
        => Switch(L10n.T(label), glyph, L10n.T(help), get, on =>
        {
            bool saved = _settings.ChangeSwitch(get(_settings), on, assign);
            if (saved || !on)
            {
                sync?.Invoke();
                ApplyState(animate: true);
            }
            if (!saved) UnsavedExtra(on);
        }, action == null ? null : L10n.T(action), run);

    void UnsavedExtra(bool on) => _settingsWindow?.ShowDialog(L10n.T("Extras"),
        on ? L10n.T("Could not save your choice. The previous setting is still active.")
           : L10n.T("Off for this session. Could not save the setting for next time."), ("OK", () => { }));

    IEnumerable<SettingsGroup> DesktopGroups()
    {
        string direct = L10n.T("Each switch takes effect immediately.");
        yield return new("desktop", L10n.T("System"), "\uE7F8", Color.FromRgb(0x24, 0x85, 0xAF), direct,
        [
            DesktopSwitch("Connection status", "\uE701", "Tell me when the internet drops or comes back.",
                s => s.Connectivity, v => _settings.Connectivity = v, StartConnectivity),
            DesktopSwitch("VPN indicator", "\uE72E", "Recognize common VPN adapters locally. The indicator cannot verify your traffic.",
                s => s.Vpn, v => _settings.Vpn = v, StartVpn),
            DesktopSwitch("USB drives", "\uE88E", "Show connected removable drives. Open or eject them from the notch.",
                s => s.UsbDrives, v => _settings.UsbDrives = v, StartUsb),
            DesktopSwitch("Low disk space", "\uEDA2", "Warn me when space on my drive runs low.",
                s => s.DiskWarning, v => _settings.DiskWarning = v, StartDiskSpace),
            DesktopSwitch("Caps Lock", "\uE765", "Show when Caps Lock turns on or off.",
                s => s.CapsLock, v => _settings.CapsLock = v, StartCapsLock),
            DesktopSwitch("Volume and media keys", "\uE767", "Handle these keys in Holm to avoid duplicate system pop-ups on supported desktops.",
                s => s.NotchOnlyPopups, v => _settings.NotchOnlyPopups = v, StartMediaKeys),
        ]);
        yield return new("tools", L10n.T("Tools"), "\uE8EF", Color.FromRgb(0x26, 0x87, 0xAB), direct,
        [
            DesktopSwitch("Color picker", "\uEF3C", "Click Color, then a pixel to copy its HEX value. Esc cancels the one-time screen capture.",
                s => s.ColorPicker, v => _settings.ColorPicker = v, RefreshQuickActions),
            DesktopSwitch("Screenshot preview", "\uE722", "Preview new PNG files in your Screenshots folder. Click the preview to show the file or place it on your shelf.",
                s => s.Screenshots, v => _settings.Screenshots = v, StartScreenshots),
            DesktopSwitch("Local text recognition", "\uE8D2", "Copy text from a preview or a PNG you choose. Uses Windows OCR or Tesseract on Linux.",
                s => s.ScreenshotText, v => _settings.ScreenshotText = v, SyncOcr),
            DesktopSwitch("Web search", "\uE721", "Choose a search engine in the notch. Press Enter to open results in your browser.",
                s => s.WebSearch, v => _settings.WebSearch = v, RefreshQuickActions),
            DesktopSwitch("AI launcher", "\uE734", "Open an AI website in your browser. The last choice also gets its own shortcut.",
                s => s.AiLauncher, v => _settings.AiLauncher = v, RefreshQuickActions),
        ]);
        yield return new("privacy", L10n.T("Privacy"), "\uE72E", Color.FromRgb(0x22, 0x9B, 0x66), direct,
        [
            DesktopSwitch("Microphone and camera", "\uE720", "Show which apps are using them and let me mute the microphone.",
                s => s.Privacy, v => _settings.Privacy = v, SyncSensors),
            DesktopSwitch("Call controls", "\uE717", "Estimate call duration from microphone use in calling apps. Show mute controls.",
                s => s.Calls, v => _settings.Calls = v, SyncSensors),
            .. (_discordCall == null ? Array.Empty<SettingsSwitch>() : new[] {
                DesktopSwitch("Discord call overlay", "\uE95B", "Detect Discord microphone use. While the call tab is open, use visible Discord controls and participant names from Windows accessibility.",
                    s => s.DiscordCallOverlay, v => _settings.DiscordCallOverlay = v, SyncSensors),
                DesktopSwitch("Compact Discord participants", "\uE95B", "Keep participants visible without hovering. Only active speakers get a green ring.",
                    s => s.DiscordCompactParticipants, v => _settings.DiscordCompactParticipants = v),
                DesktopSwitch("Discord profile pictures", "\uE95B", "Show pictures from Discord’s sidebar or, if enabled, StreamKit. Holm keeps them in memory only.",
                    s => s.DiscordProfilePictures, v => _settings.DiscordProfilePictures = v),
                DesktopSwitch("Discord in the background", "\uE95B", "Use StreamKit to show new participants and speakers while Discord is minimized. Sends server and channel IDs to Discord.",
                    s => s.DiscordBackground, v => _settings.DiscordBackground = v, SyncDiscordSetup,
                    "Set up…", ShowDiscordSetup),
            }),
            DesktopSwitch("Pause music on calls", "\uE769", "Watch for calls independently. Resume only playback paused by Holm.",
                s => s.PauseForCalls, v => _settings.PauseForCalls = v, SyncSensors),
            DesktopSwitch("Offline dictation with Handy", "\uE720", "Run Handy and use its shortcut. Holm shows the listening indicator while Handy uses your microphone.",
                s => s.Dictation, v => _settings.Dictation = v, SyncSensors, "Handy",
                () => OpenWebsite("https://github.com/cjpais/Handy/releases/latest")),
            DesktopSwitch("Clear protected copies", "\uE77F", "Clear a copy marked private by the sending app after 30 seconds if unchanged. Works independently of history.",
                s => s.ClearPasswords, v => _settings.ClearPasswords = v, SyncClipboard),
        ]);
        yield return new("effects", L10n.T("Effects"), "\uE790", Color.FromRgb(0x82, 0x6C, 0xE2), direct,
        [
            DesktopSwitch("Sky colors", "\uE706", "Tint the open notch by time and available weather when no music is playing. Requires a design with color gradients.",
                s => s.SkyColors, v => _settings.SkyColors = v),
            DesktopSwitch("Jelly motion", "\uE945", "Let the notch and controls stretch a little as they move. Requires animations.",
                s => s.Jelly, v => _settings.Jelly = v, ApplyBounce),
            DesktopSwitch("Verity", "\uE76E", "Keep a tiny pet in the open notch. Pet or feed her and watch her dance.",
                s => s.ShowVerity, v => _settings.ShowVerity = v, ShowVerity),
            DesktopSwitch("Verity in the closed notch", "\uE76E", "Also show your pet next to the clock or music when Verity is on.",
                s => s.VerityInClosedNotch, v => _settings.VerityInClosedNotch = v, ShowVerity),
        ]);
    }
}
