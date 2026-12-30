// Modified for Holm Local by mschr703 (2026).
using System;
using System.Runtime.InteropServices;

namespace WinNotch;

internal static class Native
{
    public static Guid GUID_BATTERY_PERCENTAGE_REMAINING = new("A7AD8041-B45A-4CAE-87A3-EECBB468A9E1");
    public static Guid GUID_ACDC_POWER_SOURCE = new("5D3E9A59-E9D5-4B00-A6BD-FF34FF516548");

    [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }

    const uint GW_HWNDPREV = 3;
    const int DWMWA_CLOAKED = 14;
    [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, uint command);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out int value, int size);

    /// <summary>
    /// Whether another app's window lies above ours where ours is, so it covers ours. Hidden windows, cloaked ones
    /// (on another desktop) and Holm's own (its menus) don't count.
    /// </summary>
    public static bool IsCovered(IntPtr hwnd)
    {
        if (!GetWindowRect(hwnd, out var mine)) return true;
        uint own = (uint)Environment.ProcessId;
        int looked = 0;
        for (IntPtr above = GetWindow(hwnd, GW_HWNDPREV); above != IntPtr.Zero && looked++ < 1000; above = GetWindow(above, GW_HWNDPREV))
        {
            if (!IsWindowVisible(above) || !GetWindowRect(above, out var r)) continue;
            if (r.Left >= mine.Right || r.Right <= mine.Left || r.Top >= mine.Bottom || r.Bottom <= mine.Top) continue;
            if (GetWindowThreadProcessId(above, out uint pid) != 0 && pid == own) continue;
            if (DwmGetWindowAttribute(above, DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
            return true;
        }
        return false;
    }

    [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint processId);
    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint processId);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr process, int flags, char[] name, ref int size);

    /// <summary>Full path of a process's program, or "" when it can't be asked (gone, or protected).</summary>
    public static string ProcessPath(int processId)
    {
        IntPtr process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, (uint)processId);
        if (process == IntPtr.Zero) return "";
        try
        {
            var buffer = new char[1024];
            int size = buffer.Length;
            return QueryFullProcessImageName(process, 0, buffer, ref size) ? new string(buffer, 0, size) : "";
        }
        finally { CloseHandle(process); }
    }

    static uint _lastPid;
    static string _lastExe = "";

    /// <summary>File name (without .exe) of the program that owns a window; remembers the last answer.</summary>
    public static string ProcessNameOf(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || GetWindowThreadProcessId(hwnd, out uint pid) == 0 || pid == 0) return "";
        if (pid == _lastPid) return _lastExe;
        string exe = "";
        IntPtr process = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, pid);
        if (process != IntPtr.Zero)
        {
            var buffer = new char[1024];
            int size = buffer.Length;
            if (QueryFullProcessImageName(process, 0, buffer, ref size))
                exe = System.IO.Path.GetFileNameWithoutExtension(new string(buffer, 0, size));
            CloseHandle(process);
        }
        (_lastPid, _lastExe) = (pid, exe);
        return exe;
    }

    [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
    [DllImport("user32.dll")] public static extern bool GetCursorPos(out POINT point);
    [DllImport("user32.dll")] public static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
    /// <summary>Whether the left or right mouse button is held (physical buttons, so swapped buttons count too).</summary>
    public static bool MouseButtonDown() => GetAsyncKeyState(0x01) < 0 || GetAsyncKeyState(0x02) < 0;

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    static extern int SHGetKnownFolderPath(ref Guid id, uint flags, IntPtr token, out IntPtr path);

    /// <summary>The user's Downloads folder (wherever they moved it), or the usual place.</summary>
    /// <summary>Where Windows saves screenshots (Win+Print Screen, and the Snipping Tool by default), or null.</summary>
    public static string? ScreenshotsFolder()
    {
        var screenshots = new Guid("B7BEDE81-DF94-4682-A7D8-57A52620B86F");
        int result = SHGetKnownFolderPath(ref screenshots, 0, IntPtr.Zero, out IntPtr path);
        try { return result == 0 ? Marshal.PtrToStringUni(path) : null; }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    public static string DownloadsFolder()
    {
        var downloads = new Guid("374DE290-123F-4565-9164-39C4925E467B");
        if (SHGetKnownFolderPath(ref downloads, 0, IntPtr.Zero, out IntPtr path) == 0)
        {
            try { return Marshal.PtrToStringUni(path) ?? ""; }
            finally { Marshal.FreeCoTaskMem(path); }
        }
        return System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    /// <summary>Asks the shell whether a fullscreen app (game, video, presentation) is in front.</summary>
    [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);

    [StructLayout(LayoutKind.Sequential)]
    public struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] public static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS status);

    // With GUID_BATTERY_PERCENTAGE_REMAINING: fires on every percent (PBT_APMPOWERSTATUSCHANGE does not).
    [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate uint PowerSettingCallback(IntPtr context, uint type, IntPtr setting);
    [StructLayout(LayoutKind.Sequential)] public struct DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS { public PowerSettingCallback Callback; public IntPtr Context; }
    // DEVICE_NOTIFY_CALLBACK = 2: no window needed, Windows calls back on its own thread.
    [DllImport("powrprof.dll")] public static extern uint PowerSettingRegisterNotification(ref Guid setting, uint flags, ref DEVICE_NOTIFY_SUBSCRIBE_PARAMETERS recipient, out IntPtr handle);
    [DllImport("powrprof.dll")] public static extern uint PowerSettingUnregisterNotification(IntPtr handle);
}

internal readonly record struct PowerInfo(bool HasBattery, int Percent, bool OnAc, bool Charging)
{
    public static PowerInfo Read()
    {
        if (!Native.GetSystemPowerStatus(out var s)) return default;
        bool hasBattery = (s.BatteryFlag & 128) == 0 && s.BatteryLifePercent <= 100;
        return new PowerInfo(hasBattery, s.BatteryLifePercent, s.ACLineStatus == 1, s.BatteryFlag != 255 && (s.BatteryFlag & 8) != 0);
    }
}
