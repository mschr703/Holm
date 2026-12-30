// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using Holm.Platform;

namespace Holm.Platform.Linux;

/// <summary>Only hold X11 keys while the notch can handle them. Keys owned by the desktop stay there.</summary>
public sealed class LinuxMediaKeysPlatform : IMediaKeysPlatform
{
    const string X11 = "libX11.so.6";
    const int KeyPress = 2;

    /// <summary>The XF86 keysyms of each key (X11/XF86keysym.h).</summary>
    internal static readonly (int Keysym, MediaKey Key)[] Keys =
    {
        (0x1008FF12, MediaKey.VolumeMute),
        (0x1008FF11, MediaKey.VolumeDown),
        (0x1008FF13, MediaKey.VolumeUp),
        (0x1008FF17, MediaKey.NextTrack),
        (0x1008FF16, MediaKey.PreviousTrack),
        (0x1008FF15, MediaKey.StopMedia),
        (0x1008FF14, MediaKey.PlayPause),
    };

    readonly object _gate = new();
    readonly Dictionary<int, MediaKey> _grabbed = new();
    IntPtr _display;
    int _requested;
    Func<MediaKey, bool>? _takes;
    Action<MediaKey>? _press;

    public bool IsSupported => Environment.GetEnvironmentVariable("DISPLAY") is { Length: > 0 };

    public bool Start(Func<MediaKey, bool> takes, Action<MediaKey> press)
    {
        lock (_gate)
        {
            StopLocked();
            IntPtr display = IntPtr.Zero;
            bool listening = false;
            try
            {
                if (XInitThreads() == 0) return false;
                display = XOpenDisplay(IntPtr.Zero);
                if (display == IntPtr.Zero) return false;
                X11Grab.InstallErrorHandler();
                _display = display;
                _takes = takes;
                _press = press;
                Refresh();
                if (_requested != 0 && _grabbed.Count == 0) return false;
                new Thread(() => Listen(display)) { IsBackground = true, Name = "Holm media keys" }.Start();
                listening = true;
                return true;
            }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }
            finally
            {
                if (!listening && display != IntPtr.Zero)
                {
                    StopLocked();
                    X11EventWait.XCloseDisplay(display);
                }
            }
        }
    }

    // Called on the UI thread after player, visibility and fullscreen changes.
    public void Refresh()
    {
        lock (_gate)
        {
            if (_display == IntPtr.Zero || _takes == null) return;
            int requested = 0;
            foreach (var (_, key) in Keys) if (_takes(key)) requested |= 1 << (int)key;
            if (_requested == requested) return;
            _requested = requested;
            foreach (var (keysym, key) in Keys)
            {
                int code = XKeysymToKeycode(_display, keysym);
                if (code == 0) continue;
                if ((requested & (1 << (int)key)) == 0)
                {
                    if (_grabbed.TryGetValue(code, out var owner) && owner == key)
                    {
                        X11Grab.Ungrab(_display, code, 0);
                        _grabbed.Remove(code);
                    }
                }
                else if (!_grabbed.ContainsKey(code) && X11Grab.TryGrab(_display, code, 0))
                    _grabbed[code] = key;
            }
            XFlush(_display);
        }
    }

    public void Stop() { lock (_gate) StopLocked(); }

    void StopLocked()
    {
        _takes = null;
        _press = null;
        _requested = 0;
        if (_display == IntPtr.Zero) return;
        foreach (int code in _grabbed.Keys) X11Grab.Ungrab(_display, code, 0);
        XFlush(_display);
        _grabbed.Clear();
        _display = IntPtr.Zero;
    }

    void Listen(IntPtr display)
    {
        var e = new int[48];
        try
        {
            while (true)
            {
                lock (_gate) if (display != _display) return;
                if (!X11EventWait.Wait(display)) return;
                lock (_gate)
                {
                    if (display != _display) return;
                    if (X11EventWait.XPending(display) == 0) continue;
                    if (XNextEvent(display, e) != 0) return;
                    if (e[0] == KeyPress && _grabbed.TryGetValue(KeyCode(e), out var key)) _press?.Invoke(key);
                }
            }
        }
        finally
        {
            lock (_gate) if (_display == display) StopLocked();
            X11EventWait.XCloseDisplay(display);
        }
    }

    /// <summary>XKeyEvent.keycode on 64-bit Linux: byte 84, after type, serial, send_event, display, four windows/time, four coordinates and state.</summary>
    internal static int KeyCode(int[] e) => e[21];

    [DllImport(X11)] static extern int XInitThreads();
    [DllImport(X11)] static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(X11)] static extern int XKeysymToKeycode(IntPtr display, int keysym);
    [DllImport(X11)] static extern int XFlush(IntPtr display);
    [DllImport(X11)] static extern int XNextEvent(IntPtr display, int[] e);
}
