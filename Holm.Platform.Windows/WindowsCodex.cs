using System;
using System.IO;
using Windows.Management.Deployment;

namespace Holm.Platform.Windows;

public static class WindowsCodex
{
    /// <summary>Prefer the native CLI shipped in the installed desktop package, including after Store updates.</summary>
    public static string? InstalledCli()
    {
        try
        {
            foreach (var package in new PackageManager().FindPackagesForUser("", "OpenAI.Codex_2p2nqsd0c76g0"))
            {
                string cli = Path.Combine(package.InstalledLocation.Path, "app", "resources", "codex.exe");
                if (File.Exists(cli)) return cli;
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // No package catalog in some desktop sessions.
        return null;
    }
}
