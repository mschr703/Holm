// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Linq;

namespace WinNotch;

/// <summary>Tells a call from other recording: a call app (or a browser, for Meet and the like) using the microphone.</summary>
internal static class Calls
{
    static readonly HashSet<string> Apps = new(StringComparer.OrdinalIgnoreCase)
    {
        "Discord", "DiscordPTB", "DiscordCanary", "Teams", "ms-teams", "Zoom", "slack", "Telegram", "Signal", "Skype",
        "WhatsApp", "WhatsApp.Root", "CiscoCollabHost", "webexmta", "Webex",
    };

    static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
    {
        "chrome", "msedge", "firefox", "brave", "opera", "librewolf", "vivaldi",
    };

    /// <summary>Parts of Store app package names.</summary>
    static readonly string[] Packages = { "WhatsAppDesktop", "MSTeams", "MicrosoftTeams", "SkypeApp", "TelegramDesktop", "Zoom" };

    public static bool IsCallApp(string key)
        => Apps.Contains(key) || Browsers.Contains(key) || Packages.Any(p => key.Contains(p, StringComparison.OrdinalIgnoreCase));

    public static bool IsBrowser(string key) => Browsers.Contains(key);

    public static bool IsDiscord(string key) => key.ToLowerInvariant() is "discord" or "discordptb" or "discordcanary";

    public static SensorUse? ForNotch(IEnumerable<SensorUse> uses, bool calls, bool discordOverlay)
    {
        if (discordOverlay && uses.Where(u => u.Sensor == Sensor.Microphone && IsDiscord(u.Key))
            .OrderBy(u => u.Since).FirstOrDefault() is { } discord) return discord;
        return calls ? Current(uses) : null;
    }

    /// <summary>Detaching routes all Discord clients away from the main notch while the overlay is enabled.</summary>
    internal static (SensorUse? Main, SensorUse? Side) ForNotches(IEnumerable<SensorUse> uses, bool calls, bool discordOverlay, bool detached)
    {
        // Both views must select their calls from the same observation.
        if (calls && discordOverlay && uses is not IReadOnlyCollection<SensorUse>) uses = uses.ToArray();
        if (!detached || !discordOverlay) return (ForNotch(uses, calls, discordOverlay), null);

        var side = ForNotch(uses, calls: false, discordOverlay: true);
        var main = calls ? Current(uses.Where(u => !IsDiscord(u.Key))) : null;
        return (main, side);
    }

    /// <summary>The call going on: a call app before a browser, the longest running first. Null if there is none.</summary>
    public static SensorUse? Current(IEnumerable<SensorUse> uses)
        => uses.Where(u => u.Sensor == Sensor.Microphone && IsCallApp(u.Key))
               .OrderBy(u => IsBrowser(u.Key) ? 1 : 0)
               .ThenBy(u => u.Since)
               .FirstOrDefault();

    /// <summary>"Discord call", "Call in Chrome".</summary>
    public static string Title(SensorUse call) => IsBrowser(call.Key) ? $"Call in {call.Name}" : $"{call.Name} call";
}
