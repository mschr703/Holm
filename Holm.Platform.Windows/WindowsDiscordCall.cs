// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using WinNotch;
using static Holm.Platform.Windows.DesktopControls;

namespace Holm.Platform.Windows;

/// <summary>Visible voice controls of a running Discord desktop window. No credentials,
/// client files, private protocols, audio input or synthesized keystrokes.
/// The separate portrait option samples the rendered Discord sidebar.</summary>
internal sealed class WindowsDiscordCall : IDiscordCallPlatform
{
    const int Enabled = 30010, Offscreen = 30022, ItemStatus = 30026, CanInvoke = 30031, CanToggle = 30041, ToggleState = 30086;
    const int CheckBox = 50002, ListItem = 50007, List = 50008, Toolbar = 50021, Group = 50026, DataItem = 50029, Pane = 50033;
    const int IgnoreCase = 1, ClassName = 30012, Hyperlink = 50005;

    [ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInvoke { void Invoke(); }

    [ComImport, Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IToggle { void Toggle(); }

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int owner);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr window);

    internal static readonly string[] MemberLists =
    [
        "Call participants", "Voice participants", "Voice channel members", "Participants in call", "Call members",
        "Voice channel participants", "Video call participants", "People in this call", "Participants in this call",
        "Anrufteilnehmer", "Teilnehmer im Anruf", "Teilnehmer des Anrufs", "Mitglieder im Sprachkanal",
        "Teilnehmer im Sprachkanal", "Sprachchat-Teilnehmer",
    ];
    static readonly string[] UserPanels =
    [
        "User area", "User panel", "Voice controls", "Call controls",
        "Benutzerbereich", "Benutzerleiste", "Sprachsteuerung", "Anrufsteuerung",
    ];
    static readonly Dictionary<string, (DiscordControl Control, bool Active)> Actions = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Mute"] = (DiscordControl.Microphone, false), ["Unmute"] = (DiscordControl.Microphone, true),
        ["Mute microphone"] = (DiscordControl.Microphone, false), ["Unmute microphone"] = (DiscordControl.Microphone, true),
        ["Stummschalten"] = (DiscordControl.Microphone, false), ["Stummschaltung aufheben"] = (DiscordControl.Microphone, true),
        ["Stummschalten aufheben"] = (DiscordControl.Microphone, true),
        ["Mikrofon stummschalten"] = (DiscordControl.Microphone, false), ["Mikrofon aktivieren"] = (DiscordControl.Microphone, true),
        ["Deafen"] = (DiscordControl.Audio, false), ["Undeafen"] = (DiscordControl.Audio, true),
        ["Ein- und Ausgabe deaktivieren"] = (DiscordControl.Audio, false),
        ["Ein- und Ausgabe aktivieren"] = (DiscordControl.Audio, true),
        ["Taub stellen"] = (DiscordControl.Audio, false), ["Taubheit aufheben"] = (DiscordControl.Audio, true),
        ["Ton ausschalten"] = (DiscordControl.Audio, false), ["Ton einschalten"] = (DiscordControl.Audio, true),
        ["Sound deaktivieren"] = (DiscordControl.Audio, false), ["Sound aktivieren"] = (DiscordControl.Audio, true),
    };

    sealed record ControlState(IElement Element, bool Active, bool Toggle);
    sealed record Pair(ControlState Mic, ControlState Audio);
    readonly SemaphoreSlim _access;
    readonly DiscordPortraits? _portraits;

    public WindowsDiscordCall() => _access = new(1, 1);
    WindowsDiscordCall(SemaphoreSlim access) => (_access, _portraits) = (access, new DiscordPortraits());
    public IDiscordCallPlatform WithProfilePictures() => new WindowsDiscordCall(_access);

    public DiscordChannel? ReadChannel(string app, CancellationToken token) =>
        WithWindow<DiscordChannel?>(app, token, null, (ui, root, _) =>
        {
            string? label = null;
            string? key = DiscordVoiceChannel.Active(ui, root, UserStrip(ui, root), token,
                anchor => { label = anchor; return null; });
            return token.IsCancellationRequested || label == null ? null : new DiscordChannel(label, key);
        });

    public string? ParseWidget(string? url) => DiscordStreamKit.WidgetKey(url);
    public IDiscordVoiceOverlay CreateOverlay(bool pictures, Action<IReadOnlyList<VoiceParticipant>> changed) =>
        new DiscordStreamKit(pictures, changed);

    public DiscordCallSnapshot Read(string app, CancellationToken token) =>
        WithWindow(app, token, DiscordCallSnapshot.Empty, (ui, root, window) => ReadPanel(ui, root, token, _portraits, window));

    public IReadOnlyList<VoiceParticipant> ReadPeople(string app, CancellationToken token) =>
        WithWindow<IReadOnlyList<VoiceParticipant>>(app, token, [],
            (ui, root, window) => ReadParticipants(ui, root, token, UserStrip(ui, root), _portraits, window));

    internal static DiscordCallSnapshot ReadPanel(IAutomation ui, IElement root, CancellationToken token,
        DiscordPortraits? pictures = null, nint window = 0)
    {
        if (token.IsCancellationRequested) return DiscordCallSnapshot.Empty;
        var panel = UserStrip(ui, root);
        var pair = FindPair(ui, root, token, panel);
        IReadOnlyList<VoiceParticipant> people;
        try { people = ReadParticipants(ui, root, token, panel, pictures, window); }
        catch (COMException) { people = []; }
        return new DiscordCallSnapshot(people, pair?.Mic.Active, pair?.Audio.Active);
    }

    public bool TryToggle(string app, DiscordControl control, bool expected, CancellationToken token) =>
        WithWindow(app, token, false, (ui, root, _) => TogglePanel(ui, root, control, expected, token));

    internal static bool TogglePanel(IAutomation ui, IElement root, DiscordControl control, bool expected, CancellationToken token)
    {
        // Resolve the pair again on every click, never hold live UI handles between polls.
        if (token.IsCancellationRequested || control is not (DiscordControl.Microphone or DiscordControl.Audio)) return false;
        var pair = FindPair(ui, root, token, UserStrip(ui, root));
        if (pair == null || (control == DiscordControl.Microphone && pair.Audio.Active)) return false;
        var target = control == DiscordControl.Microphone ? pair.Mic : pair.Audio;
        if (target.Active != expected || !Available(target.Element)) return false;
        var pattern = target.Element.GetCurrentPattern(target.Toggle ? 10015 : 10000);
        if (State(target.Element, control) != expected || token.IsCancellationRequested) return false;
        if (pattern is IToggle toggle) toggle.Toggle();
        else if (pattern is IInvoke action) action.Invoke();
        else return false;
        return true;
    }

    T WithWindow<T>(string app, CancellationToken token, T fallback, Func<IAutomation, IElement, nint, T> run)
    {
        if (!Calls.IsDiscord(app) || token.IsCancellationRequested ||
            Thread.CurrentThread.GetApartmentState() != ApartmentState.MTA)
            return fallback;
        // A hover may replace a compact session while its final COM call is in flight.
        // Let that call finish rather than reporting an empty roster on every transition.
        try { if (!_access.Wait(500, token)) return fallback; }
        catch (OperationCanceledException) { return fallback; }
        try
        {
            var processes = Process.GetProcessesByName(app);
            try
            {
                foreach (var process in processes)
                {
                    if (token.IsCancellationRequested) break;
                    var window = process.MainWindowHandle;
                    // Electron can keep a fully usable accessibility tree while minimized.
                    // Still require a visible top-level window and available individual controls.
                    if (window == IntPtr.Zero || !IsWindowVisible(window) ||
                        GetWindowThreadProcessId(window, out int owner) == 0 || process.Id != owner) continue;
                    var ui = (IAutomation)new Automation8();
                    return run(ui, ui.ElementFromHandle(window), window);
                }
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // Provider gone or unavailable.
        finally { _access.Release(); }
        return fallback;
    }

    static ICondition Named(IAutomation ui, IEnumerable<string> names) =>
        names.Select(s => ui.Property(Name, s, IgnoreCase)).Aggregate(ui.Or);

    static ICondition Roles(IAutomation ui, params int[] types) =>
        types.Select(type => ui.Property(ControlType, type)).Aggregate(ui.Or);

    static bool Available(IElement e) => e.Value(Offscreen) is false && e.Value(Enabled) is true;

    internal static bool? ActionState(string? label, DiscordControl control, int? toggle)
    {
        if (label == null || !Actions.TryGetValue(label, out var item) || item.Control != control) return null;
        return toggle switch { 0 => false, 1 => true, null => item.Active, _ => null };
    }

    static bool? State(IElement e, DiscordControl control)
    {
        var label = e.Value(Name) as string;
        if (e.Value(CanToggle) is not true) return ActionState(label, control, null);
        // A checkbox can keep the same label while it changes state.
        return e.Value(ToggleState) is int state ? ActionState(label, control, state) : null;
    }

    internal static bool HasModule(string? classes, string module) =>
        classes?.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Any(c => c.StartsWith(module + "_", StringComparison.Ordinal)) == true;

    static bool Module(IElement element, string module) => HasModule(element.Value(ClassName) as string, module);

    // The accessible name of the bottom strip can include the user's status.
    // Check the stable part of the class and the unique local settings button instead.
    static IElement? UserStrip(IAutomation ui, IElement root)
    {
        var strips = root.FindAll(Descendants, ui.And(Roles(ui, Group, Pane, Toolbar),
            ui.Property(ClassName, "panels_", MatchSubstring)));
        if (strips.Length() != 1) return null;
        var strip = strips.GetElement(0);
        if (!Module(strip, "panels") || strip.Value(Offscreen) is not false) return null;
        var settings = strip.FindAll(Descendants, ui.And(ui.Property(ControlType, Button),
            Named(ui, ["User Settings", "Benutzereinstellungen"])));
        return settings.Length() == 1 && Available(settings.GetElement(0)) ? strip : null;
    }

    static Pair? FindPair(IAutomation ui, IElement root, CancellationToken token, IElement? strip)
    {
        // Only a matching microphone and audio control inside the same local control strip.
        // Never invoke a person's context menu or a button from the chat area.
        var buttons = ui.And(Roles(ui, Button, CheckBox), Named(ui, Actions.Keys));
        Pair? In(IElement panel)
        {
            var matches = panel.FindAll(Descendants, buttons);
            ControlState? mic = null, audio = null;
            int n = matches.Length();
            if (n is < 2 or > 6) return null;
            for (int j = 0; j < n; j++)
            {
                var e = matches.GetElement(j);
                if (!Available(e)) continue;
                bool toggle = e.Value(CanToggle) is true;
                if (!toggle && e.Value(CanInvoke) is not true) continue;
                if (State(e, DiscordControl.Microphone) is { } m)
                {
                    if (mic != null) return null;
                    mic = new(e, m, toggle);
                }
                else if (State(e, DiscordControl.Audio) is { } a)
                {
                    if (audio != null) return null;
                    audio = new(e, a, toggle);
                }
            }
            return mic != null && audio != null ? new(mic, audio) : null;
        }
        if (token.IsCancellationRequested) return null;
        if (strip != null) return In(strip);
        var panels = root.FindAll(Descendants, ui.And(Roles(ui, Group, Pane, Toolbar), Named(ui, UserPanels)));
        // Multiple visible matches are ambiguous. A second call window or a stale
        // panel must not let us target the wrong controls.
        int panelCount = panels.Length();
        if (panelCount > 4) return null;
        Pair? selected = null;
        for (int i = 0; i < panelCount && !token.IsCancellationRequested; i++)
        {
            var panel = panels.GetElement(i);
            if (panel.Value(Offscreen) is not false || In(panel) is not { } pair) continue;
            if (selected != null) return null;
            selected = pair;
        }
        if (selected != null || token.IsCancellationRequested || panelCount != 0) return selected;

        // Some client versions leave the local strip unnamed. Restrict the search to
        // the immediate group containing the unique User Settings button.
        var settings = root.FindAll(Descendants, ui.And(ui.Property(ControlType, Button),
            Named(ui, ["User Settings", "Benutzereinstellungen"])));
        if (settings.Length() != 1 || !Available(settings.GetElement(0))) return null;
        var parent = ui.ControlViewWalker().GetParentElement(settings.GetElement(0));
        return parent?.Value(ControlType) is Group or Toolbar or Pane && parent.Value(Offscreen) is false ? In(parent) : null;

    }

    internal static VoiceParticipant? Participant(string? label, string? status)
    {
        var name = label?.Trim();
        if (string.IsNullOrEmpty(name) || name.Length > 96 || name.Any(char.IsControl) || name.Contains("://")) return null;
        bool speaking = status?.Trim().ToLowerInvariant() is "speaking" or "talking" or "spricht" or "active speaker";
        foreach (var suffix in new[] { ", speaking", ", talking", " is speaking", ", spricht", " spricht" })
        {
            if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
            speaking = true;
            name = name[..^suffix.Length].TrimEnd();
            break;
        }
        return name.Length is > 0 and <= 64 ? new(name, speaking) : null;
    }

    internal static bool MatchesChannel(string? anchor, string? heading)
    {
        if (string.IsNullOrWhiteSpace(anchor) || string.IsNullOrWhiteSpace(heading) ||
            anchor.Length > 256 || heading.Length > 512 || anchor.Any(char.IsControl)) return false;
        // The current call link reads "Channel / Server". Its corresponding channel
        // link has a localized role followed by optional status and duration.
        foreach (var role in new[] { " (Sprachkanal)", " (Voice Channel)" })
        {
            int i = heading.IndexOf(role, StringComparison.OrdinalIgnoreCase);
            if (i <= 0 || (heading.Length > i + role.Length && heading[i + role.Length] != ',')) continue;
            string channel = heading[..i];
            if (anchor.Equals(channel, StringComparison.Ordinal) ||
                (anchor.StartsWith(channel + " / ", StringComparison.Ordinal) && anchor.Length > i + 3)) return true;
        }
        return false;
    }

    // Do not enumerate members from other voice channels in the server sidebar.
    static IReadOnlyList<VoiceParticipant> ChannelPeople(IAutomation ui, IElement root, IElement strip,
        CancellationToken token, DiscordPortraits? pictures, nint window)
    {
        var endCall = strip.FindAll(Descendants, ui.And(ui.Property(ControlType, Button),
            Named(ui, ["Disconnect", "Verbindung trennen"])));
        if (endCall.Length() != 1 || !Available(endCall.GetElement(0))) return [];
        var links = strip.FindAll(Descendants, ui.Property(ControlType, Hyperlink));
        if (links.Length() != 1 || links.GetElement(0).Value(Name) is not string anchor || token.IsCancellationRequested) return [];
        var candidates = root.FindAll(Descendants, ui.And(ui.Property(ControlType, Hyperlink),
            ui.Or(ui.Property(Name, " (Sprachkanal)", MatchSubstring),
                  ui.Property(Name, " (Voice Channel)", MatchSubstring | IgnoreCase))));
        IElement? channel = null;
        var walker = ui.ControlViewWalker();
        int count = candidates.Length();
        if (count > 300) return [];
        for (int i = 0; i < count; i++)
        {
            if (token.IsCancellationRequested) return [];
            var link = candidates.GetElement(i);
            if (!MatchesChannel(anchor, link.Value(Name) as string) || !Module(link, "link")) continue;
            var row = walker.GetParentElement(link);
            if (row?.Value(ControlType) is not ListItem || !Module(row, "containerDefault")) continue;
            if (channel != null) return [];
            channel = row;
        }
        if (channel == null || token.IsCancellationRequested) return [];
        var members = channel.FindAll(Descendants, ui.And(ui.Property(ControlType, Group),
            ui.Property(ClassName, "voiceUser_", MatchSubstring)));
        int size = members.Length();
        if (size is < 1 or > 64) return [];
        var results = new List<VoiceParticipant>(size);
        var rows = pictures == null ? null : new List<DiscordPortraits.Row>(size);
        var text = ui.Property(ControlType, Text);
        var indicators = ui.Or(ui.Property(ClassName, "avatarSpeaking_", MatchSubstring),
            ui.Property(ClassName, "speaking_", MatchSubstring));
        for (int i = 0; i < size; i++)
        {
            if (token.IsCancellationRequested) return [];
            var member = members.GetElement(i);
            if (!Module(member, "voiceUser") || member.Value(Offscreen) is not false) continue;
            var labels = member.FindAll(Descendants, text);
            if (labels.Length() < 1) continue;
            var label = labels.GetElement(0);
            if (label.Value(Offscreen) is not false ||
                Participant(label.Value(Name) as string, member.Value(ItemStatus) as string) is not { } person) continue;
            bool speaking = person.Speaking || Module(member, "speaking") || Module(member, "avatarSpeaking");
            if (!speaking && !token.IsCancellationRequested)
            {
                var badges = member.FindAll(Descendants, indicators);
                for (int j = 0; j < Math.Min(4, badges.Length()); j++)
                {
                    var badge = badges.GetElement(j);
                    if (badge.Value(Offscreen) is false && (Module(badge, "avatarSpeaking") || Module(badge, "speaking")))
                    {
                        speaking = true;
                        break;
                    }
                }
            }
            results.Add(person with { Speaking = speaking });
            rows?.Add(new(member, label));
        }
        if (pictures != null && !token.IsCancellationRequested)
            pictures.Apply(window, anchor, rows!, results, token);
        return results;
    }

    static IReadOnlyList<VoiceParticipant> ReadParticipants(IAutomation ui, IElement root, CancellationToken token,
        IElement? strip, DiscordPortraits? pictures, nint window)
    {
        if (token.IsCancellationRequested) return [];
        if (strip != null)
        {
            var peopleInChannel = ChannelPeople(ui, root, strip, token, pictures, window);
            if (peopleInChannel.Count > 0 || token.IsCancellationRequested) return peopleInChannel;
        }
        pictures?.Clear();
        var groups = root.FindAll(Descendants, ui.And(Roles(ui, List, Group, Pane), Named(ui, MemberLists)));
        if (groups.Length() != 1) return [];
        var group = groups.GetElement(0);
        if (group.Value(Offscreen) is not false) return [];
        var people = group.FindAll(Descendants, Roles(ui, ListItem, DataItem));
        int count = people.Length();
        if (count is < 1 or > 64) return [];
        var result = new List<VoiceParticipant>();
        for (int i = 0; i < count && !token.IsCancellationRequested; i++)
        {
            var item = people.GetElement(i);
            if (item.Value(Offscreen) is false && Participant(item.Value(Name) as string, item.Value(ItemStatus) as string) is { } person)
                result.Add(person);
        }
        return result;
    }
}
