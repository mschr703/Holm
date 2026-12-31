// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using WinNotch;
using static Holm.Platform.Windows.DesktopControls;

namespace Holm.Platform.Windows;

/// <summary>Read the installed Claude app's usage indicator, without opening it or sending any input.</summary>
internal sealed class WindowsClaudeDesktop : IClaudeDesktopPlatform
{
    const string ClaudeFamily = "Claude_pzs8sxrjxfjjc";
    int _reading;
    IntPtr _window;

    public bool IsForeground
    {
        get
        {
            var window = Volatile.Read(ref _window);
            return window != IntPtr.Zero && window == GetForegroundWindow();
        }
    }

    // Windows UI Automation must run on a worker thread. Never queue more work behind a stalled provider.
    public IReadOnlyList<ClaudeMeter> Read(CancellationToken cancellation)
    {
        if (Thread.CurrentThread.GetApartmentState() != ApartmentState.MTA ||
            Interlocked.Exchange(ref _reading, 1) != 0) return [];
        try
        {
            Volatile.Write(ref _window, IntPtr.Zero);
            var processes = Process.GetProcessesByName("claude");
            try
            {
                foreach (var process in processes)
                {
                    if (cancellation.IsCancellationRequested) break;
                    try
                    {
                        var window = process.MainWindowHandle;
                        if (window == IntPtr.Zero) continue;
                        using var handle = OpenProcess(0x1000 /* QUERY_LIMITED_INFORMATION */, false, process.Id);
                        uint length = 128;
                        var family = new StringBuilder((int)length);
                        if (handle.IsInvalid || GetPackageFamilyName(handle, ref length, family) != 0
                            || family.ToString() != ClaudeFamily || GetWindowThreadProcessId(window, out int owner) == 0
                            || owner != process.Id) continue;
                        Volatile.Write(ref _window, window);
                        var readings = FromWindow(window, cancellation);
                        if (readings.Count != 0) return readings;
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { } // App closed, locked, or updated.
                }
            }
            finally { foreach (var process in processes) process.Dispose(); }
        }
        finally { Volatile.Write(ref _reading, 0); }
        return [];
    }

    static IReadOnlyList<ClaudeMeter> FromWindow(IntPtr window, CancellationToken cancellation)
    {
        var automation = (IAutomation)new Automation8();
        var root = automation.ElementFromHandle(window);
        // Let the provider filter by role and accessible name. Never enumerate chats, documents, or input fields.
        var button = automation.And(automation.Property(ControlType, Button),
            automation.Or(automation.Property(Name, "Nutzung: ", MatchSubstring), automation.Property(Name, "Usage: ", MatchSubstring)));
        ICondition? names = null;
        foreach (var title in ClaudeDesktop.MeterNames)
        {
            var name = automation.Property(Name, title, 1 /* IgnoreCase */);
            names = names == null ? name : automation.Or(names, name);
        }
        var meter = automation.And(automation.Property(ControlType, ProgressBar), names!);
        var matches = root.FindAll(Descendants, automation.Or(button, meter));
        int count = matches.Length();
        if (count is < 1 or > 8) return [];
        var result = new List<ClaudeMeter>(2);
        var now = DateTime.UtcNow;
        var zone = TimeZoneInfo.Local;
        for (int i = 0; i < count; i++)
        {
            if (cancellation.IsCancellationRequested) return [];
            var element = matches.GetElement(i);
            if (element.Value(Name) is not string label) continue;
            if (element.Value(ControlType) is Button)
            {
                if (ClaudeDesktop.Button(label, now, zone) is { WindowMinutes: { } windowMinutes } badge)
                {
                    result.RemoveAll(m => m.WindowMinutes == windowMinutes);
                    result.Insert(0, new(windowMinutes, badge.UsedPercent, badge.ResetsAt));
                }
                continue;
            }
            int minutes = ClaudeDesktop.Window(label);
            if (minutes == 0 || result.Exists(m => m.WindowMinutes == minutes)) continue;
            if (element.Value(RangeMinimum) is not 0d || element.Value(RangeMaximum) is not 100d
                || element.Value(RangeValue) is not double percent || !double.IsFinite(percent)
                || percent is < 0 or > 100) continue;
            // Each named meter is immediately preceded by its reset caption inside the usage popover.
            var caption = automation.ControlViewWalker().GetPreviousSiblingElement(element);
            var reset = caption?.Value(ControlType) is Text
                ? ClaudeDesktop.Reset(caption.Value(Name) as string, minutes, now, zone) : null;
            result.Add(new(minutes, percent, reset));
        }
        return result;
    }

    [DllImport("kernel32.dll", ExactSpelling = true)]
    static extern SafeProcessHandle OpenProcess(uint access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
    static extern int GetPackageFamilyName(SafeProcessHandle process, ref uint length, [Out] StringBuilder name);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern uint GetWindowThreadProcessId(IntPtr window, out int processId);

    [DllImport("user32.dll", ExactSpelling = true)]
    static extern IntPtr GetForegroundWindow();
}
