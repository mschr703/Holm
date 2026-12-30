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
    sealed record Copy(uint Sequence, nint Owner, nuint Time);
    volatile Copy? _copy;
    uint _serial;
    public uint Sequence => _copy?.Sequence ?? 0;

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
                    while (!stop.Token.WaitHandle.WaitOne(120))
                    {
                        bool copied = false;
                        while (!stop.IsCancellationRequested && XPending(connection) > 0)
                        {
                            XNextEvent(connection, out var e);
                            if (e.Type == eventBase && e.SendEvent == 0 && e.Selection == clipboard && !stop.IsCancellationRequested)
                            {
                                _copy = new Copy(Interlocked.Increment(ref _serial), e.Owner, e.SelectionTimestamp);
                                copied = true;
                            }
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

    public void Stop()
    {
        Interlocked.Exchange(ref _stop, null)?.Cancel();
        _copy = null;
    }

    public bool ClearPrivate(uint sequence)
    {
        var copy = _copy;
        if (_stop == null || copy == null || sequence == 0 || copy.Sequence != sequence || copy.Time == 0 || copy.Owner == 0)
            return false;
        var display = XOpenDisplay(IntPtr.Zero);
        if (display == IntPtr.Zero) return false;
        try
        {
            var clipboard = XInternAtom(display, "CLIPBOARD", true);
            if (clipboard == 0 || XGetSelectionOwner(display, clipboard) != copy.Owner || copy != _copy) return false;
            // X11 rejects an old selection timestamp if a newer copy wins between these two calls.
            XSetSelectionOwner(display, clipboard, 0, copy.Time);
            return XGetSelectionOwner(display, clipboard) == 0;
        }
        finally { XCloseDisplay(display); }
    }

    [StructLayout(LayoutKind.Sequential, Size = 192)] // XEvent is a 24-long union.
    struct SelectionEvent
    {
        public int Type;
        public nuint Serial;
        public int SendEvent;
        public nint Display, Window;
        public int Subtype;
        public nint Owner, Selection;
        public nuint Timestamp, SelectionTimestamp;
    }

    [DllImport(X11)] static extern nint XGetSelectionOwner(nint display, nint selection);
    [DllImport(X11)] static extern int XSetSelectionOwner(nint display, nint selection, nint owner, nuint time);

    [DllImport(X11)] static extern int XPending(IntPtr display);
    [DllImport(X11)] static extern int XInitThreads();
    [DllImport(X11)] static extern IntPtr XOpenDisplay(IntPtr name);
    [DllImport(X11)] static extern int XCloseDisplay(IntPtr display);
    [DllImport(X11)] static extern IntPtr XInternAtom(IntPtr display, [MarshalAs(UnmanagedType.LPStr)] string name, bool onlyIfExists);
    [DllImport(X11)] static extern IntPtr XDefaultRootWindow(IntPtr display);
    [DllImport(X11)] static extern int XFlush(IntPtr display);
    [DllImport(X11)] static extern int XNextEvent(IntPtr display, out SelectionEvent e);
    [DllImport(Xfixes)] static extern int XFixesQueryExtension(IntPtr display, out int eventBase, out int errorBase);
    [DllImport(Xfixes)] static extern void XFixesSelectSelectionInput(IntPtr display, IntPtr window, IntPtr selection, ulong mask);
}
