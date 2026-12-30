// Modified for Holm Local by mschr703 (2026).
namespace Holm.Platform;

/// <summary>
/// Local downloads and showing a selected path in the system file manager.
/// (Windows: Explorer; Linux: the desktop's file manager).
/// </summary>
public interface IShellPlatform
{
    /// <summary>The user's Downloads folder.</summary>
    string DownloadsFolder();
    string? ScreenshotsFolder() => null;
    string SystemDrive() => "/";
    void OpenDrive(string root) { }
    void OpenStorage() { }

    /// <summary>Shows a file selected in its folder.</summary>
    void Reveal(string path);
}

/// <summary>For systems without a backend yet: ~/Downloads, and nothing opens.</summary>
public sealed class NoShellPlatform : IShellPlatform
{
    public string DownloadsFolder() => System.IO.Path.Combine(System.Environment.GetFolderPath(System.Environment.SpecialFolder.UserProfile), "Downloads");
    public void Reveal(string path) { }
}
