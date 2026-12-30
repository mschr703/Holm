// Modified for Holm Local by mschr703 (2026).
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Holm.Platform;
using WinNotch;

namespace Holm.Platform.Windows;

/// <summary>Downloads through the known folder, Explorer to reveal local files.</summary>
public sealed class WindowsShellPlatform : IShellPlatform
{
    public string DownloadsFolder() => Native.DownloadsFolder();

    public void Reveal(string path)
    {
        if (!SecurityGuards.TryNormalizeRevealPath(path, out string safePath))
            throw new InvalidOperationException("Refused to reveal unsafe path.");
        AllowSetForegroundWindow(-1);
        if (safePath.EndsWith('\\'))
        {
            var start = new ProcessStartInfo(ExplorerPath) { UseShellExecute = false };
            start.ArgumentList.Add(safePath);
            Process.Start(start)?.Dispose();
            return;
        }
        // Explorer wants exactly /select,"path" (quotes around the path only); safePath has no quotes, control chars, or trailing '\'.
        Process.Start(new ProcessStartInfo(ExplorerPath, $"/select,\"{safePath}\"") { UseShellExecute = false })?.Dispose();
    }

    static string ExplorerPath => ResolveExplorer(Environment.GetFolderPath(Environment.SpecialFolder.Windows));

    internal static string ResolveExplorer(string windowsFolder)
    {
        if (string.IsNullOrWhiteSpace(windowsFolder)) throw new InvalidOperationException("The Windows folder is unavailable.");
        return Path.Combine(windowsFolder, "explorer.exe");
    }

    [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int processId);

    public string SystemDrive() => Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
    /// <summary>Win+Print Screen and the Snipping Tool save there (the WPF app's folder).</summary>
    public string? ScreenshotsFolder() => Native.ScreenshotsFolder();

    public void OpenDrive(string root)
    {
        if (root.Length != 3 || !char.IsAsciiLetter(root[0]) || root[1..] != @":\") return;
        Reveal(root);
    }

    public void OpenStorage() =>
        Process.Start(new ProcessStartInfo("ms-settings:storagesense") { UseShellExecute = true })?.Dispose();
}
