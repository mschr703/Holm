// Modified for Holm Local by mschr703 (2027).
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    const string StreamKitSetup = "https://streamkit.discord.com/overlay";
    int _discordSetupVersion;

    void SyncDiscordSetup()
    {
        _discordSetupVersion++;
        if (SelfTestFolder != null || AppSettings.ReadOnly) return;
        if (_settings.DiscordBackground) ShowDiscordSetup();
        else ForgetVoiceWidget();
    }

    SensorUse? SetupVoiceCall() => _settings.DiscordBackground && _settings.DiscordCallOverlay &&
        (_sideCall ?? _call) is { } call && Calls.IsDiscord(call.Key) ? call : null;

    void ShowDiscordSetup()
    {
        if (_settingsWindow is not { IsLocked: false } hub || _discordCall == null) return;
        int version = ++_discordSetupVersion;
        var call = SetupVoiceCall();
        string info = L10n.T("In StreamKit, choose “Install for OBS” and approve access in Discord. Until then, Holm uses the local call view.") + "\n\n" +
            (call == null ? L10n.T("Enable the Discord call overlay and background access, then join a server voice channel.") :
                L10n.T("Holm detects the channel automatically. If that fails, copy the Voice Widget link for this channel and paste it here. The link stays in memory."));
        var actions = new List<(string, Action)> { (L10n.T("Close"), () => { }) };
        if (call != null)
            actions.Add((L10n.T("Paste link"), () => _ = PasteVoiceWidgetAsync(hub, call, version)));
        actions.Add((L10n.T("Open StreamKit"), () =>
        {
            if (SelfTestFolder != null || AppSettings.ReadOnly) return;
            if (OpenWebsite(StreamKitSetup)) ShowDiscordSetup();
            else hub.ShowDialog("Discord StreamKit", L10n.T("Could not open StreamKit. Open this address in your browser.") +
                "\n" + StreamKitSetup, ("OK", () => { }));
        }));
        hub.ShowDialog("Discord StreamKit", info, actions.ToArray());
    }

    // Only the explicit paste button can read a link. Never echo its contents or
    // keep the clipboard text. Recheck the live connection after the async read.
    async Task PasteVoiceWidgetAsync(SettingsWindow hub, SensorUse call, int version)
    {
        if (SelfTestFolder != null || AppSettings.ReadOnly || _discordCall is not { } platform) return;
        bool Current() => version == _discordSetupVersion && _settingsWindow == hub && hub.IsVisible &&
            !hub.IsLocked && hub.Page == "privacy" && SetupVoiceCall() == call;
        if (!Current()) return;
        void Result(string message)
        {
            if (Current()) hub.ShowDialog("Discord StreamKit", message, ("OK", () => { }));
        }
        string noCall = L10n.T("Holm could not verify the current call. Join a server voice channel and try again.");
        string noLink = L10n.T("Copy the Voice Widget link for this channel from StreamKit, then try again.");
        try
        {
            uint sequence = _clipboardPlatform.Sequence;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            var token = timeout.Token;
            Task<DiscordChannel?> Read() => Task.Run(() => platform.ReadChannel(call.Key, token), token).WaitAsync(token);
            var channel = await Read();
            if (!Current()) return;
            if (channel == null) { Result(noCall); return; }
            if (channel.Key != null)
            {
                Result(L10n.T("Holm detected your channel. No link is needed."));
                return;
            }
            if (hub.Clipboard is not { } clipboard || sequence != _clipboardPlatform.Sequence) { Result(noLink); return; }
            string? key;
            using (var data = await clipboard.TryGetDataAsync())
            {
                if (!Current()) return;
                key = data == null ? null : platform.ParseWidget(await data.TryGetTextAsync());
            }
            if (key == null || sequence != _clipboardPlatform.Sequence) { Result(noLink); return; }
            if (!Current()) return;
            var confirmed = await Read();
            if (!Current()) return;
            if (confirmed != channel) { Result(noCall); return; }
            BindVoiceWidget(channel.Label, key);
            Result(L10n.T("Channel linked for this session. Without Discord approval, the local call view stays active."));
        }
        catch (OperationCanceledException) { Result(noCall); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { Result(noLink); }
    }
}
