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
/// client files, private protocols, screen capture, audio input or synthesized keystrokes.</summary>
internal sealed class WindowsDiscordCall : IDiscordCallPlatform
{
    const int Enabled = 30010, Offscreen = 30022, ItemStatus = 30026, CanInvoke = 30031, CanToggle = 30041, ToggleState = 30086;
    const int CheckBox = 50002, ListItem = 50007, List = 50008, Toolbar = 50021, Group = 50026, DataItem = 50029, Pane = 50033;
    const int IgnoreCase = 1;

    [ComImport, Guid("fb377fbe-8ea6-46d5-9c73-6499642d3059"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IInvoke { void Invoke(); }

    [ComImport, Guid("94cf8058-9b8d-4ab9-8bfd-4cd0a33c8c70"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IToggle { void Toggle(); }

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr window, out int owner);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr window);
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
        ["Mikrofon stummschalten"] = (DiscordControl.Microphone, false), ["Mikrofon aktivieren"] = (DiscordControl.Microphone, true),
        ["Deafen"] = (DiscordControl.Audio, false), ["Undeafen"] = (DiscordControl.Audio, true),
        ["Taub stellen"] = (DiscordControl.Audio, false), ["Taubheit aufheben"] = (DiscordControl.Audio, true),
        ["Ton ausschalten"] = (DiscordControl.Audio, false), ["Ton einschalten"] = (DiscordControl.Audio, true),
        ["Sound deaktivieren"] = (DiscordControl.Audio, false), ["Sound aktivieren"] = (DiscordControl.Audio, true),
    };

    sealed record ControlState(IElement Element, bool Active, bool Toggle);
    sealed record Pair(ControlState Mic, ControlState Audio);
    int _busy;

    public DiscordCallSnapshot Read(string app, CancellationToken token) =>
        WithWindow(app, token, DiscordCallSnapshot.Empty, (ui, root) => ReadPanel(ui, root, token));

    internal static DiscordCallSnapshot ReadPanel(IAutomation ui, IElement root, CancellationToken token)
    {
        if (token.IsCancellationRequested) return DiscordCallSnapshot.Empty;
        var pair = FindPair(ui, root, token);
        IReadOnlyList<VoiceParticipant> people;
        try { people = ReadParticipants(ui, root, token); }
        catch (COMException) { people = []; }
        return new DiscordCallSnapshot(people, pair?.Mic.Active, pair?.Audio.Active);
    }

    public bool TryToggle(string app, DiscordControl control, bool expected, CancellationToken token) =>
        WithWindow(app, token, false, (ui, root) => TogglePanel(ui, root, control, expected, token));

    internal static bool TogglePanel(IAutomation ui, IElement root, DiscordControl control, bool expected, CancellationToken token)
    {
        // Resolve the pair again on every click, never hold live UI handles between polls.
        if (token.IsCancellationRequested || control is not (DiscordControl.Microphone or DiscordControl.Audio)) return false;
        var pair = FindPair(ui, root, token);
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

    T WithWindow<T>(string app, CancellationToken token, T fallback, Func<IAutomation, IElement, T> run)
    {
        if (!Calls.IsDiscord(app) || token.IsCancellationRequested ||
            Thread.CurrentThread.GetApartmentState() != ApartmentState.MTA || Interlocked.Exchange(ref _busy, 1) != 0)
            return fallback;
        try
        {
            var processes = Process.GetProcessesByName(app);
            try
            {
                foreach (var process in processes)
                {
                    if (token.IsCancellationRequested) break;
                    var window = process.MainWindowHandle;
                    if (window == IntPtr.Zero || IsIconic(window) || !IsWindowVisible(window) ||
                        GetWindowThreadProcessId(window, out int owner) == 0 || process.Id != owner) continue;
                    var ui = (IAutomation)new Automation8();
                    return run(ui, ui.ElementFromHandle(window));
                }
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // Provider gone or unavailable.
        finally { Volatile.Write(ref _busy, 0); }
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

    static Pair? FindPair(IAutomation ui, IElement root, CancellationToken token)
    {
        // Only a matching microphone and audio control inside the same local control strip.
        // Never invoke a person's context menu or a button from the chat area.
        var panels = root.FindAll(Descendants, ui.And(Roles(ui, Group, Pane, Toolbar), Named(ui, UserPanels)));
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

    static IReadOnlyList<VoiceParticipant> ReadParticipants(IAutomation ui, IElement root, CancellationToken token)
    {
        if (token.IsCancellationRequested) return [];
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
