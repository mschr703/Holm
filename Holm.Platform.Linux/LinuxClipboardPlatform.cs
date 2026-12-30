// Modified for Holm Local by mschr703 (2026).
using System;
using System.Runtime.InteropServices;
using System.Threading;
using Holm.Platform;

namespace Holm.Platform.Linux;

/// <summary>
/// XFixes tells whenever the CLIPBOARD selection gets a new owner, which is what copying does. A thread of its own
/// waits on a connection of its own for that event (blocking, not polling). Under Wayland the app runs through
/// XWayland, which hands Wayland's clipboard over to X the same way.
/// </summary>
public sealed class LinuxClipboardPlatform : IClipboardPlatform
{
    const string X11 = "libX11.so.6", Xfixes = "libXfixes.so.3";
    const ulong SetSelectionOwnerNotifyMask = 1;

    CancellationTokenSource? _stop;

    public event Action? Changed;

    public bool Start()
    {
        if (_stop != null) return true;
        IntPtr display = IntPtr.Zero;
        try
        {
            if (XInitThreads() == 0 || (display = XOpenDisplay(IntPtr.Zero)) == IntPtr.Zero) return false;
            if (XFixesQueryExtension(display, out int eventBase, out _) == 0) return false;
            IntPtr clipboard = XInternAtom(display, "CLIPBOARD", false);
            XFixesSelectSelectionInput(display, XDefaultRootWindow(display), clipboard, SetSelectionOwnerNotifyMask);
            XFlush(display);
            var connection = display;
            var stop = _stop = new CancellationTokenSource();
            var changed = Changed;
            new Thread(() =>
            {
                try
                {
                    // XNextEvent alone could block past Stop. A cancellable wait releases the X connection even
                    // when the user never copies anything else. Each subscription owns exactly one connection.
                    var e = new long[24];
                    while (!stop.Token.WaitHandle.WaitOne(120))
                    {
                        bool copied = false;
                        while (!stop.IsCancellationRequested && XPending(connection) > 0)
                        {
                            XNextEvent(connection, e);
                            if ((int)e[0] == eventBase) copied = true;
                        }
                        if (copied && !stop.IsCancellationRequested) changed?.Invoke();
                    }
                }
                finally
                {
                    XCloseDisplay(connection);
                    stop.Dispose();
                }
            }) { Name = "Holm clipboard", IsBackground = true }.Start();
            display = IntPtr.Zero;
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException) { return false; }
        finally { if (display != IntPtr.Zero) XCloseDisplay(display); }
    }

    public void Stop() => Interlocked.Exchange(ref _stop, null)?.Cancel();

    [DllImport(X11)] static extern int XPending(IntPtr display);
    [DllImport(X11)] static extern int XInitThreads();
    [DllImport(X11)] static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(X11)] static extern int XCloseDisplay(IntPtr display);
    [DllImport(X11)] static extern IntPtr XInternAtom(IntPtr display, [MarshalAs(UnmanagedType.LPStr)] string name, bool onlyIfExists);
    [DllImport(X11)] static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport(X11)] static extern int XFlush(IntPtr display);
    [DllImport(X11)] static extern int XNextEvent(IntPtr display, long[] e);
    [DllImport(Xfixes)] static extern int XFixesQueryExtension(IntPtr display, out int eventBase, out int errorBase);
    [DllImport(Xfixes)] static extern void XFixesSelectSelectionInput(IntPtr display, IntPtr window, IntPtr selection, ulong mask);
}
