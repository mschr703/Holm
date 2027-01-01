using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    // Tests use the actual controls, an isolated profile, generated data and no account, camera or clipboard access.
    async Task SnapshotDesktopAsync(string folder)
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly) throw new InvalidOperationException("Missing isolated profile.");
        void Check(bool ok, string description)
        {
            if (!ok) throw new InvalidOperationException(description);
        }
        SettingsWindow Hub() => _settingsWindow ?? throw new InvalidOperationException("Settings missing.");
        async Task Visit(string page)
        {
            ShowHub(page);
            await Task.Delay(170);
            Hub().UpdateLayout();
            Check(Hub().Page == page, "Missing desktop page " + page);
        }
        async Task HubPicture(string page)
        {
            await Task.Delay(380);
            var hub = Hub();
            hub.UpdateLayout();
            using var picture = new RenderTargetBitmap(new PixelSize((int)hub.Bounds.Width, (int)hub.Bounds.Height));
            picture.Render(hub);
            picture.Save(Path.Combine(folder, "settings-" + page + ".png"), new PngBitmapEncoderOptions());
        }
        void Flip(string name)
        {
            var control = Hub().GetVisualDescendants().OfType<ToggleSwitch>().Single(t => AutomationProperties.GetName(t) == L10n.T(name));
            bool before = control.IsOn;
            control.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Space });
            Check(control.IsOn != before, "Failed to toggle " + name);
        }
        void Click(string tag)
        {
            var button = Hub().GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Tag, tag));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        TextBox Input(string tag) => Hub().GetVisualDescendants().OfType<TextBox>().Single(b => Equals(b.Tag, tag));
        async Task Picture(string name, bool open = true)
        {
            _hovered = open;
            ApplyState(animate: false);
            await Task.Delay(440);
            _hovered = open;
            ApplyState(animate: false);
            FreezeForPicture();
            Snapshot(Path.Combine(folder, name + ".png"));
        }
        Check(!_settings.PingAuthenticator && !_settings.ShowVerity && !_settings.WeatherAutoLocation, "Unexpected automatic opt-in.");
        await Visit("general");
        void ChangeLayout()
        {
            Flip("Separate Discord notch");
            var apply = Hub().GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, L10n.T("Apply")));
            Check(apply.IsEnabled, "Missing pending layout change.");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        ChangeLayout();
        Check(_settings.DiscordDetached && !_settings.DiscordCallOverlay && !_settings.DiscordPreview &&
            _discordNotch == null && !_sensorsRunning, "Position enabled a private integration.");
        await HubPicture("detached");
        ChangeLayout();
        Check(!_settings.DiscordDetached, "Could not restore the inline call.");
        await Visit("desktop");
        foreach (var name in new[] { "VPN indicator", "Low disk space", "Connection status", "USB drives", "Caps Lock", "Volume and media keys" })
            Flip(name);
        Check(!_vpnWatching && !_diskHourly.IsEnabled && !_diskSoon.IsEnabled, "Live desktop observer in test.");
        await HubPicture("desktop");
        await Visit("tools");
        foreach (var name in new[] { "Color picker", "Screenshot preview", "Local text recognition", "Web search", "AI launcher" }) Flip(name);
        Check(_shots == null && _quick.IsVisible, "Tools did not initialize in isolated mode.");
        await HubPicture("tools");
        await Visit("privacy");
        foreach (var name in new[] { "Microphone and camera", "Call controls", "Pause music on calls", "Clear protected copies", "Offline dictation with Handy" })
            Flip(name);
        if (_discordCall != null)
        {
            Flip("Discord call overlay");
            Check(_settings.DiscordCallOverlay && _settings.Calls && !_settings.DiscordPreview, "Discord call switch missed.");
            Flip("Compact Discord participants");
            Check(!_settings.DiscordProfilePictures, "Compact mode opted into profile pictures.");
            Flip("Discord profile pictures");
            Check(_settings.DiscordProfilePictures, "Discord profile pictures did not turn on.");
            Check(!_settings.DiscordBackground, "Local Discord switches enabled StreamKit.");
            Flip("Discord in the background");
            Check(_settings.DiscordBackground, "Discord background switch did not turn on.");
            Check(_settings.DiscordCompactParticipants && !_settings.DiscordDetached && _voiceSession == null,
                "Compact participants must not enable an integration or detach the notch.");
        }
        Check(!_sensorsRunning && _clipHandler == null, "Live private observer in test.");
        await HubPicture("privacy");
        if (_discordCall != null)
        {
            void Press(string caption)
            {
                var button = Hub().GetVisualDescendants().OfType<Button>()
                    .Single(b => b.IsEffectivelyVisible && Equals(b.Content, L10n.T(caption)));
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }
            Press("Set up…");
            Hub().UpdateLayout();
            Check(Hub().GetVisualDescendants().OfType<Button>().Any(b => Equals(b.Content, L10n.T("Open StreamKit"))) &&
                !Hub().GetVisualDescendants().OfType<Button>().Any(b => Equals(b.Content, L10n.T("Paste link"))),
                "Discord setup offered to read the clipboard without an active call.");
            await HubPicture("discord-setup");
            Press("Close");
            Flip("Discord in the background");
            Check(!_settings.DiscordBackground && _settings.DiscordCallOverlay && _settings.DiscordProfilePictures,
                "Disabling StreamKit affected local Discord options.");
            Flip("Discord profile pictures");
            Flip("Compact Discord participants");
            Flip("Discord call overlay");
        }
        Check(!_settings.DiscordCallOverlay, "Discord call switch stayed enabled.");
        await Visit("effects");
        foreach (var name in new[] { "Jelly motion", "Sky colors", "Verity", "Verity in the closed notch" }) Flip(name);
        await HubPicture("effects");
        await Visit("network");
        Click("network-tools");
        Check(_settings.NetworkTools, "Could not enable network panel.");
        await HubPicture("network");
        await Visit("extras");
        SetExtra(Extra.Weather, true);
        Click("automatic-weather");
        Check(_settings.WeatherAutoLocation && _weatherRequest == null, "Unexpected location request.");
        Click("refresh-weather");
        Check(_weatherRequest == null && _weather == null, "Self-test contacted a weather service.");
        var title = Hub().GetVisualDescendants().OfType<TextBlock>().Single(b => Equals(b.Tag, "now-playing"));
        OnMediaChanged(new MediaInfo { Title = "Test title", Artist = "", IsPlaying = false }, true);
        Check(title.Text == L10n.T("Paused") + " · Test title", "A paused track without artist was lost.");
        OnMediaChanged(new MediaInfo { Title = "Another title", Artist = "Player", IsPlaying = true }, true);
        Check(title.Text == L10n.T("Playing") + " · Another title · Player", "Media metadata did not update.");
        OnMediaChanged(null, true);
        Check(title.Text == L10n.T("Waiting for your player to share a title."), "Stale media metadata.");
        Click("automatic-weather");
        SetExtra(Extra.Notifications, true);
        _notificationAccess = NotificationAccess.Allowed;
        await Visit("alerts");
        Check(!_settings.ChatGptAlerts, "ChatGPT alerts must be opt-in.");
        Click("chatgpt");
        Check(_settings.ChatGptAlerts && !_settings.DiscordPreview, "ChatGPT alert switch missed or changed Discord.");
        Click("discord");
        Check(_settings.DiscordPreview, "Discord preview switch missed.");
        Click("badge");
        Click("quiet");
        Click("silent");
        Click("save-alerts");
        Check(_settings.QuietHours && _settings.MutePopOuts && _settings.ClosedNotchMessages, "Alert switches missed.");
        await HubPicture("alerts");
        Click("chatgpt");
        Check(!_settings.ChatGptAlerts && _settings.Notifications && _settings.DiscordPreview,
            "Disabling ChatGPT alerts disrupted other notifications.");
        Click("discord");
        Check(!_settings.DiscordPreview, "Discord preview stayed enabled.");
        await Visit("ping");
        Click("allow-ping");
        Check(_settings.PingAuthenticator, "PingID consent missing.");
        await HubPicture("ping");
        // An in-memory test registration from RFC 6238, Appendix B. No image, value or code is saved.
        string sample = PingRegistration.EncodeBase32("12345678901234567890"u8);
        string form = $"otpauth://totp/Example?secret={sample}&issuer=Example";
        var qr = new ZXing.QrCode.QRCodeWriter().encode(form, ZXing.BarcodeFormat.QR_CODE, 246, 246);
        var pixels = new byte[qr.Width * qr.Height * 4];
        for (int y = 0; y < qr.Height; y++)
            for (int x = 0; x < qr.Width; x++)
            {
                int i = 4 * (y * qr.Width + x);
                pixels[i] = pixels[i + 1] = pixels[i + 2] = qr[x, y] ? (byte)0 : (byte)255;
                pixels[i + 3] = 255;
            }
        var decoded = PingSetupImage.Decode(pixels, qr.Width, qr.Height);
        Array.Clear(pixels);
        Check(decoded == form, "Pairing image did not round-trip.");
        const string samplePhrase = "Example for local self-test";
        var code = Hub().GetVisualDescendants().OfType<TextBlock>().Single(t => Equals(t.Tag, "pairing-code"));
        Input("ping-setup").Text = decoded;
        Input("ping-phrase").Text = samplePhrase;
        Input("ping-repeat").Text = "different";
        Click("ping-save");
        Check(_settings.EncryptedPing == null && !code.IsVisible, "Inconsistent passphrase accepted.");
        Input("ping-repeat").Text = samplePhrase;
        Click("ping-save");
        for (int i = 0; i < 250 && !code.IsVisible; i++) await Task.Delay(50);
        Check(_settings.EncryptedPing != null && code.IsVisible && !string.IsNullOrEmpty(code.Text) &&
            Input("ping-setup").Text == "" && Input("ping-phrase").Text == "" && Input("ping-repeat").Text == "",
            "Pairing or clearing setup fields failed.");
        await Visit("lock");
        Check(!code.IsVisible && code.Text == "", "Pairing survived navigation.");
        await HubPicture("lock");
        const string testPass = "test of the local lock";
        _settings.SettingsLockHash = await Task.Run(() => SettingsLock.Hash(testPass));
        Hub().Close();
        ShowHub("tools");
        await Task.Delay(330);
        Check(Hub().IsLocked && Hub().Page.Length == 0, "Settings lock not applied.");
        ShowHub("effects");
        Check(Hub().Page.Length == 0, "Navigation exposed locked content.");
        await HubPicture("locked");
        var unlock = Input("unlock-password");
        unlock.Text = testPass;
        unlock.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.Enter });
        for (int i = 0; i < 250 && Hub().IsLocked; i++) await Task.Delay(50);
        Check(!Hub().IsLocked && Hub().Page == "effects" && unlock.Text == "", "Could not unlock pending page.");
        _settings.SettingsLockHash = null;
        Hub().Close();
        _settings.TrySetCity(new WeatherPlace("Bremen", "Bremen", 53.08, 8.8));
        _weather = new WeatherNow(16, 2, true, 15, 0.4);
        ShowWeather();
        ShowTool(Tool.None);
        await Picture("desktop");
        Check(_quickLinks.Children.Count >= 6 && _verityLane.IsVisible, "Live tools missing.");
        _pingPanel.IsVisible = true;
        _pingPass.Text = samplePhrase;
        await UnlockPingAsync();
        Check(_pingRegistration != null && _pingPass.Text == "" && _pingCode.Text?.Count(char.IsDigit) == 6, "Local unlock failed.");
        _hidePingAt = Environment.TickCount64 - 1;
        RefreshPing();
        Check(!_pingTick.IsEnabled && !_pingPanel.IsVisible && _pingRegistration == null && _pingCode.Text == "", "Timed code remained visible.");
        _settings.EncryptedPing = null;
        _searchPage.IsVisible = true;
        ShowSearchPage();
        await Picture("search");
        _searchBox.Text = "sample";
        CloseQuickActions();
        Check(_searchBox.Text == "" && !_searchPage.IsVisible, "Search survived collapse.");
        ToggleAssistants();
        await Picture("launchers");
        CloseQuickActions();
        _settings.MutedApps.Add("Muted");
        AddNotice(new SystemNotification("Muted", "Example", "", DateTimeOffset.Now));
        Check(_notices.Count == 0, "Hidden app retained.");
        AddNotice(new SystemNotification("Calendar", "Studio", "", DateTimeOffset.Now));
        Check(_unread == 1 && !_noticePeek, "Quiet alert announced.");
        await Picture("badge", false);
        Check(_noticeBadge.IsVisible, "No closed badge.");
        ToggleNotices();
        Check(_unread == 0, "Badge not reset.");
        SetExtra(Extra.Notifications, false);
        _allSensors =
        [
            new SensorUse(Sensor.Microphone, "Discord", "discord", DateTime.UtcNow.AddSeconds(-105)),
            new SensorUse(Sensor.Camera, "Studio", "studio", DateTime.UtcNow.AddMinutes(-1)),
        ];
        ShowPrivacy();
        await Picture("call");
        Check(_callRow.IsVisible && _privacyRows.IsVisible, "Missing call or privacy rows.");
        _settings.Privacy = false;
        ShowPrivacy();
        Check(_callRow.IsVisible && !_privacyRows.IsVisible, "Privacy switch broke call controls.");
        _settings.Calls = false;
        _allSensors = [new SensorUse(Sensor.Microphone, "Handy", "handy", DateTime.UtcNow)];
        ShowPrivacy();
        Check(_dictating && !_callRow.IsVisible, "Dictation switch was coupled to call controls.");
        _allSensors = [];
        ShowPrivacy();
        _selfTestWinterNow = new DateTime(2026, 12, 12, 9, 41, 0);
        await Visit("winter");
        Flip("Winter effects");
        Check(_shownWinter != WinterFeature.None, "Winter mode unavailable.");
        await HubPicture("winter");
        Hub().Close();
        await Picture("winter");
        _settings.WinterMode = false;
        UpdateWinter();
        Check(_shownWinter == WinterFeature.None, "Winter mode not cleared.");
        _selfTestWinterNow = null;
        _settings.AdditionalUsage = UsageFeed.All.Select(f => f.Id).ToList();
        _metrics["gemini"] = new UsageMetrics(DateTime.UtcNow, [], 5400, null, null);
        _metrics["cursor"] = new UsageMetrics(DateTime.UtcNow, [], 27000, null, 0.32);
        _metrics["antigravity"] = new UsageMetrics(DateTime.UtcNow, [new FeedRate("Gemini", new AiUsageLimit(36, 300, null))], null, null, null);
        _metrics["copilot"] = new UsageMetrics(DateTime.UtcNow, [], null, 42, null);
        _metrics["pi"] = new UsageMetrics(DateTime.UtcNow, [new FeedRate("", new AiUsageLimit(29, null, null), true)], 4200, null, null);
        RefreshToolBar();
        ShowTool(Tool.Ai);
        await Picture("usage-reports");
        _settings.AdditionalUsage.Clear();
        StopUsageFeeds();
        ShowTool(Tool.None);
        _hovered = false;
        HideTask();
        var thumbnail = new RenderTargetBitmap(new PixelSize(108, 72));
        using (var context = thumbnail.CreateDrawingContext())
        {
            context.FillRectangle(Brushes.Teal, new Rect(0, 0, 108, 72));
            context.FillRectangle(Brushes.White, new Rect(14, 14, 62, 8));
            context.FillRectangle(Brushes.White, new Rect(14, 30, 78, 4));
            context.FillRectangle(Brushes.White, new Rect(14, 42, 42, 4));
        }
        ShowScreenshot("sample.png", thumbnail);
        await Picture("screenshot-preview", false);
        Check(_taskThumb.IsVisible && _taskVisible, "Screenshot preview missing.");
        StopScreenshots();
        Check(_shotPath == null && _shotPreview == null && !_taskThumb.IsVisible, "Screenshot survived switch-off.");
        _settings.Weather = false;
        StopWeather();
        _settings.SkyColors = _settings.Jelly = _settings.ShowVerity = _settings.VerityInClosedNotch = false;
        _settings.Privacy = _settings.PauseForCalls = _settings.Dictation = _settings.ClearPasswords = false;
        _settings.ColorPicker = _settings.WebSearch = _settings.ScreenshotText = _settings.Screenshots = false;
        _settings.NetworkTools = _settings.AiLauncher = _settings.PingAuthenticator = false;
        _settings.Vpn = _settings.DiskWarning = _settings.UsbDrives = _settings.CapsLock = false;
        _settings.Connectivity = _settings.NotchOnlyPopups = false;
        ShowVerity();
        RefreshQuickActions();
        Check(!_quick.IsVisible && !_verityLane.IsVisible && !_sensorsRunning && _shots == null && !_vpnWatching,
            "Desktop features survived switch-off.");
        ApplyState(animate: false);
    }
}
