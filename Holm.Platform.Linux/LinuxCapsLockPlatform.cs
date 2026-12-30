// Modified for Holm Local by mschr703 (2026).
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Holm.Platform;

namespace Holm.Platform.Linux;

/// <summary>
/// Caps Lock from the X keyboard extension: the server announces each change of the keyboard's indicators (the
/// lights: Caps Lock, Num Lock), which a thread of its own waits for on a connection of its own. Keys themselves
/// are never seen.
/// </summary>
public sealed class LinuxCapsLockPlatform : ICapsLockPlatform
{
    const string X11 = "libX11.so.6";
    const uint UseCoreKeyboard = 0x0100, IndicatorStateNotifyMask = 1 << 4;

    int _generation;
    public event Action<bool>? Changed;

    public void Start()
    {
        int generation = Interlocked.Increment(ref _generation);
        new Thread(() => Listen(generation)) { IsBackground = true, Name = "Holm Caps Lock" }.Start();
    }

    void Listen(int generation)
    {
        IntPtr display = IntPtr.Zero;
        bool Active() => Volatile.Read(ref _generation) == generation;
        try
        {
            if (!Active() || XInitThreads() == 0) return;
            int major = 1, minor = 0;
            display = XkbOpenDisplay(IntPtr.Zero, out int eventBase, out _, ref major, ref minor, out _);
            if (display == IntPtr.Zero) return;
            if (!XkbSelectEvents(display, UseCoreKeyboard, IndicatorStateNotifyMask, IndicatorStateNotifyMask)) return;
            XFlush(display);
            bool CapsOn() => XkbGetIndicatorState(display, UseCoreKeyboard, out uint state) == 0 && (state & 1) != 0;
            bool last = CapsOn();
            var e = new long[24];
            while (Active() && X11EventWait.Wait(display))
            {
                if (!Active() || X11EventWait.XPending(display) == 0) continue;
                if (XNextEvent(display, e) != 0) break;
                if ((int)e[0] != eventBase) continue;
                bool on = CapsOn();
                if (on == last) continue;
                last = on;
                if (Active()) Changed?.Invoke(on);
            }
        }
        catch (DllNotFoundException) { }
        catch (EntryPointNotFoundException) { }
        finally { if (display != IntPtr.Zero) X11EventWait.XCloseDisplay(display); }
    }

    public void Stop() => Interlocked.Increment(ref _generation);

    [DllImport(X11)] static extern int XInitThreads();
    [DllImport(X11)] static extern IntPtr XkbOpenDisplay(IntPtr name, out int eventBase, out int errorBase, ref int major, ref int minor, out int reason);
    [DllImport(X11)] static extern bool XkbSelectEvents(IntPtr display, uint device, ulong affect, ulong values);
    [DllImport(X11)] static extern int XkbGetIndicatorState(IntPtr display, uint device, out uint state);
    [DllImport(X11)] static extern int XFlush(IntPtr display);
    [DllImport(X11)] static extern int XNextEvent(IntPtr display, long[] e);
}
