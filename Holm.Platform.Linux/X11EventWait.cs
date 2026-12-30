using System;
using System.Runtime.InteropServices;

namespace Holm.Platform.Linux;

/// <summary>Wait for the X server, waking periodically to notice Stop. One reader per display.</summary>
internal static class X11EventWait
{
    const string X11 = "libX11.so.6";
    [StructLayout(LayoutKind.Sequential)]
    struct PollFd { public int Fd; public short Events, Returned; }

    [DllImport(X11)] static extern int XConnectionNumber(IntPtr display);
    [DllImport(X11)] internal static extern int XPending(IntPtr display);
    [DllImport(X11)] internal static extern int XCloseDisplay(IntPtr display);
    [DllImport("libc", SetLastError = true)] static extern int poll(ref PollFd fds, nuint count, int timeout);

    internal static bool Wait(IntPtr display)
    {
        if (XPending(display) > 0) return true;
        var fd = new PollFd { Fd = XConnectionNumber(display), Events = 1 };
        int n = poll(ref fd, 1, 200);
        return n < 0 ? Marshal.GetLastPInvokeError() == 4 : (fd.Returned & 0x38) == 0;
    }
}
