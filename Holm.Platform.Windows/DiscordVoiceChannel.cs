// Modified for Holm Local by mschr703 (2026).
using System;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using static Holm.Platform.Windows.DesktopControls;

namespace Holm.Platform.Windows;

/// <summary>Read the current voice connection without opening a link or selecting a channel.</summary>
internal static class DiscordVoiceChannel
{
    const int Hyperlink = 50005, ListItem = 50007, Enabled = 30010, ClassName = 30012,
        Offscreen = 30022, Value = 30045, IgnoreCase = 1;

    internal static bool Valid(string? key)
    {
        if (key == null || key.Length is < 31 or > 41) return false;
        int split = key.IndexOf('/');
        return split > 0 && Id(key.AsSpan(0, split)) && Id(key.AsSpan(split + 1));

        static bool Id(ReadOnlySpan<char> value) =>
            value.Length is >= 15 and <= 20 && value[0] != '0' && !value.ContainsAnyExceptInRange('0', '9') &&
            ulong.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out _);
    }

    internal static string? Parse(string? url)
    {
        // Check the literal route before any URI normalization. No redirects, escaped
        // delimiters, user info, queries, message links or direct message conversations.
        const string scheme = "https://", route = "/channels/";
        if (url == null || url.Length > 96 || !url.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) return null;
        int start = url.IndexOf('/', scheme.Length);
        if (start < 0 || !url.AsSpan(start).StartsWith(route, StringComparison.Ordinal)) return null;
        if (url[scheme.Length..start].ToLowerInvariant() is not ("discord.com" or "discordapp.com" or
            "ptb.discord.com" or "ptb.discordapp.com" or "canary.discord.com" or "canary.discordapp.com")) return null;
        string key = url[(start + route.Length)..];
        return Valid(key) ? key : null;
    }

    internal static string? Active(IAutomation ui, IElement root, IElement? strip, CancellationToken token,
        Func<string, string?>? linked = null)
    {
        if (strip == null || token.IsCancellationRequested) return null;
        try
        {
            // UserStrip has already verified the local settings button. Also require an
            // active connection and exactly one hyperlink inside that same strip.
            if (!Module(strip, "panels") || strip.Value(Offscreen) is not false) return null;
            var buttons = strip.FindAll(Descendants, ui.And(ui.Property(ControlType, Button),
                ui.Or(ui.Property(Name, "Disconnect", IgnoreCase), ui.Property(Name, "Verbindung trennen", IgnoreCase))));
            if (buttons.Length() != 1 || !Available(buttons.GetElement(0)) || token.IsCancellationRequested) return null;
            var links = strip.FindAll(Descendants, ui.Property(ControlType, Hyperlink));
            if (links.Length() != 1) return null;
            var link = links.GetElement(0);
            if (!Available(link) || link.Value(Name) is not string label || token.IsCancellationRequested) return null;
            string? href = link.Value(Value) as string;
            // A channel switch while walking the sidebar invalidates both the link
            // and its label. Do not emit a stale label to the setup callback.
            bool current = false;
            string? Confirm(string anchor)
            {
                if (!Available(link) || (link.Value(Name) as string) != label || (link.Value(Value) as string) != href ||
                    !Available(buttons.GetElement(0)) || token.IsCancellationRequested) return null;
                current = true;
                return linked?.Invoke(anchor);
            }
            string? key = Resolve(label, href, server => Sidebar(ui, root, label, server, token), Confirm, token);
            return current && !token.IsCancellationRequested ? key : null;
        }
        catch (COMException) { return null; }
    }

    internal static string? Resolve(string label, string? href, Func<string, (bool Ambiguous, string? Href)> sidebar,
        Func<string, string?>? linked, CancellationToken token)
    {
        if (token.IsCancellationRequested || string.IsNullOrWhiteSpace(label) || label.Length > 256 ||
            label.Contains("://", StringComparison.Ordinal) || label.Any(char.IsControl)) return null;

        if (string.IsNullOrEmpty(href))
        {
            // A bare channel name may exist on multiple servers. Only a fully qualified
            // connection label may select either a sidebar row or an explicit association.
            int split = label.IndexOf(" / ", StringComparison.Ordinal);
            if (split <= 0 || split != label.LastIndexOf(" / ", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(label[..split]) || string.IsNullOrWhiteSpace(label[(split + 3)..])) return null;
            var result = sidebar(label[(split + 3)..]);
            if (result.Ambiguous || token.IsCancellationRequested) return null;
            href = result.Href;
        }
        bool hasLink = !string.IsNullOrEmpty(href);
        string? key = Parse(href);
        if (hasLink && key == null) return null;
        // Report the confirmed label for setup too. A user association must never
        // override a link supplied by Discord or resolve an ambiguous match.
        var associated = linked?.Invoke(label);
        if (token.IsCancellationRequested) return null;
        return key ?? (Valid(associated) ? associated : null);
    }

    static (bool Ambiguous, string? Href) Sidebar(IAutomation ui, IElement root, string anchor, string server, CancellationToken token)
    {
        var links = root.FindAll(Descendants, ui.And(ui.Property(ControlType, Hyperlink),
            ui.Or(ui.Property(Name, " (Sprachkanal)", MatchSubstring),
                  ui.Property(Name, " (Voice Channel)", MatchSubstring | IgnoreCase))));
        int count = links.Length();
        if (count > 300) return (true, null);
        var walker = ui.ControlViewWalker();
        IElement? match = null;
        for (int i = 0; i < count; i++)
        {
            if (token.IsCancellationRequested) return (true, null);
            var link = links.GetElement(i);
            if (!WindowsDiscordCall.MatchesChannel(anchor, link.Value(Name) as string) ||
                !Module(link, "link") || !Available(link)) continue;
            var row = walker.GetParentElement(link);
            if (row?.Value(ControlType) is not ListItem || !Module(row, "containerDefault")) continue;
            // The currently browsed server need not be the one hosting the call.
            // Never use its links solely because a channel name matches.
            var parent = walker.GetParentElement(row);
            for (int depth = 0; depth < 8 && parent != null && !token.IsCancellationRequested; depth++)
            {
                if (parent.Value(Name) is string name && (name == server || name == server + " (Server)") &&
                    (Module(parent, "container") || Module(parent, "sidebar")) && parent.Value(Offscreen) is false)
                {
                    if (match != null) return (true, null);
                    match = link;
                    break;
                }
                parent = walker.GetParentElement(parent);
            }
        }
        return (false, match?.Value(Value) as string);
    }

    static bool Module(IElement element, string module) =>
        WindowsDiscordCall.HasModule(element.Value(ClassName) as string, module);

    static bool Available(IElement element) => element.Value(Offscreen) is false && element.Value(Enabled) is true;
}
