// Modified for Holm Local by mschr703 (2026).
using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace WinNotch;

/// <summary>
/// Local path checks and private file storage for the desktop app.
/// </summary>
public static class SecurityGuards
{
    /// <summary>
    /// Validates a local filesystem path for revealing in the file manager: rejects quotes, control characters,
    /// UNC/device paths, and leading '-'; canonicalizes via <see cref="Path.GetFullPath(string)"/> and trims any
    /// non-root trailing separator so Windows Explorer's <c>/select,"path"</c> quoting cannot be broken.
    /// </summary>
    public static bool TryNormalizeRevealPath(string? path, out string normalized)
    {
        normalized = "";
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096) return false;
        foreach (char c in path)
            if (char.IsControl(c) || c == '"') return false;
        string trimmed = path.Trim();
        if (trimmed.Length == 0 || trimmed[0] == '-') return false;
        if (trimmed.StartsWith(@"\\", StringComparison.Ordinal) || trimmed.StartsWith("//", StringComparison.Ordinal)) return false;
        if (!Path.IsPathFullyQualified(trimmed)) return false;

        string full;
        try { full = Path.GetFullPath(trimmed); }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { return false; }

        if (full.Length == 0 || full[0] == '-'
            || full.StartsWith(@"\\", StringComparison.Ordinal) || full.StartsWith("//", StringComparison.Ordinal)
            || full.Contains('"') || full.Any(char.IsControl))
            return false;

        string? root = Path.GetPathRoot(full);
        if (!string.IsNullOrEmpty(root) && full.Length > root.Length)
            full = full.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

        normalized = full;
        return normalized.Length > 0;
    }

    // ───────────── Private Unix directories & files (0700 / 0600) ─────────────

    static readonly UnixFileMode PrivateDirMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    static readonly UnixFileMode PrivateFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    static readonly UnixFileMode GroupOrOtherBits =
        UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute |
        UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

    /// <summary>True when <paramref name="path"/> is a symbolic link or reparse point, also a dangling one; a path that does not exist is not.</summary>
    public static bool IsLink(string path)
    {
        try
        {
            var info = new FileInfo(path);
            return info.LinkTarget != null || (info.Exists && (info.Attributes & FileAttributes.ReparsePoint) != 0)
                || (Directory.Exists(path) && (new DirectoryInfo(path).Attributes & FileAttributes.ReparsePoint) != 0);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return true; // can't tell: don't trust it
        }
    }

    /// <summary>Creates <paramref name="path"/> and enforces mode <c>0700</c> on Unix.</summary>
    public static void EnsurePrivateDirectory(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            if (IsLink(path)) throw new IOException("Refusing to use symlinked private directory.");
            Directory.CreateDirectory(path);
            return;
        }
        if (Directory.Exists(path))
        {
            if (IsLink(path)) throw new IOException("Refusing to use symlinked private directory.");
        }
        else
        {
            if (IsLink(path)) throw new IOException("Refusing to use symlinked private directory."); // dangling link
            Directory.CreateDirectory(path, PrivateDirMode);
        }
        try { File.SetUnixFileMode(path, PrivateDirMode); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
    }

    /// <summary>
    /// Enforces mode <c>0600</c> on <paramref name="path"/> on Unix (no-op on Windows). A link is left alone: chmod would
    /// follow it and change the permissions of whatever it points at.
    /// </summary>
    public static void SetPrivatePermissions(string path)
    {
        if (OperatingSystem.IsWindows() || IsLink(path)) return;
        try { File.SetUnixFileMode(path, PrivateFileMode); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
    }

    /// <summary>Mode <c>0600</c> through the open handle (fchmod): the file that was opened, never one a path was swapped for.</summary>
    public static void SetPrivatePermissions(FileStream stream)
    {
        if (OperatingSystem.IsWindows()) return;
        try { File.SetUnixFileMode(stream.SafeFileHandle, PrivateFileMode); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
    }

    /// <summary>
    /// Tightens what older versions left in Holm's data folder (logs and settings: files to 0600, folders to 0700)
    /// without following links, on Unix. Only the folder's own entries; a no-op on Windows.
    /// </summary>
    public static void SecureDataFolder(string folder)
    {
        if (OperatingSystem.IsWindows()) return;
        try
        {
            EnsurePrivateDirectory(folder);
            foreach (FileSystemInfo entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
            {
                if (entry.LinkTarget != null || (entry.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                try { File.SetUnixFileMode(entry.FullName, entry is DirectoryInfo ? PrivateDirMode : PrivateFileMode); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Atomically writes UTF-8 text to <paramref name="path"/> with <c>0600</c> permissions on Unix.</summary>
    public static void WritePrivateFile(string path, string content)
        => WritePrivateFile(path, Encoding.UTF8.GetBytes(content));

    /// <summary>Atomically writes bytes to <paramref name="path"/> with <c>0600</c> permissions on Unix.</summary>
    public static void WritePrivateFile(string path, byte[] content)
    {
        string? dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir))
        {
            if (!Directory.Exists(dir)) EnsurePrivateDirectory(dir);
            else if (IsLink(dir)) throw new IOException("Refusing to write private file inside a symlinked directory.");
        }
        if (IsLink(path)) throw new IOException("Refusing to overwrite symlinked private file.");
        string temp = path + "." + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant() + ".tmp";
        try
        {
            using (var stream = OpenNewPrivateFile(temp))
            {
                SetPrivatePermissions(stream); // before any byte is written
                stream.Write(content, 0, content.Length);
            }
            File.Move(temp, path, overwrite: true);
            SetPrivatePermissions(path);
        }
        catch
        {
            try { File.Delete(temp); } catch { }
            throw;
        }
    }

    /// <summary>
    /// Creates a brand-new file with <see cref="FileMode.CreateNew"/> and <c>0600</c> permissions on Unix.
    /// </summary>
    public static FileStream OpenNewPrivateFile(string path, bool useAsync = false)
    {
        var options = new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.Write,
            Share = FileShare.None,
            Options = useAsync ? FileOptions.Asynchronous : FileOptions.None,
        };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = PrivateFileMode;
        return new FileStream(path, options);
    }
    /// <summary>
    /// Creates a uniquely named file inside <paramref name="directory"/> using randomized naming,
    /// <see cref="FileMode.CreateNew"/>, and <c>0600</c> permissions on Unix.
    /// </summary>
    public static FileStream CreatePrivateTempFile(string directory, string extension, out string path, string? prefix = null, bool useAsync = false)
    {
        EnsurePrivateDirectory(directory);
        string ext = string.IsNullOrEmpty(extension) ? "" : extension.StartsWith('.') ? extension : "." + extension;
        string namePrefix = string.IsNullOrEmpty(prefix) ? "" : prefix;
        for (int attempt = 0; attempt < 16; attempt++)
        {
            string random = Path.GetRandomFileName().Replace(".", "");
            string candidate = Path.Combine(directory, namePrefix + random + ext);
            try
            {
                var stream = OpenNewPrivateFile(candidate, useAsync);
                path = candidate;
                return stream;
            }
            catch (IOException) when (attempt < 15) { }
        }
        throw new IOException("Couldn't create a private temporary file.");
    }

    /// <summary>
    /// Returns a user-private temporary directory for <paramref name="subFolder"/>.
    /// On Unix, prefers <c>$XDG_RUNTIME_DIR/holm/&lt;subFolder&gt;</c> when verified non-symlink,
    /// mode <c>0700</c>, and owned by the current user; otherwise uses <c>Diag.Folder/tmp/&lt;subFolder&gt;</c> (<c>0700</c>).
    /// </summary>
    public static string GetPrivateTempDirectory(string subFolder)
    {
        if (string.IsNullOrWhiteSpace(subFolder) || subFolder.Contains("..", StringComparison.Ordinal)
            || subFolder.Contains('/') || subFolder.Contains('\\'))
            throw new ArgumentException("Invalid temp subfolder name.", nameof(subFolder));

        if (OperatingSystem.IsWindows())
        {
            string winRoot = Path.Combine(Path.GetTempPath(), "HolmLocal");
            if (IsLink(winRoot)) throw new IOException("Refusing to use symlinked private temp directory.");
            Directory.CreateDirectory(winRoot);
            string winDir = Path.Combine(winRoot, subFolder);
            if (IsLink(winDir)) throw new IOException("Refusing to use symlinked private temp directory.");
            Directory.CreateDirectory(winDir);
            return winDir;
        }

        string? xdg = Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR");
        if (!string.IsNullOrWhiteSpace(xdg) && Path.IsPathRooted(xdg) && IsOwnedPrivateDir(xdg))
        {
            try
            {
                string root = Path.Combine(xdg, "holm-local");
                EnsurePrivateDirectory(root);
                string dir = Path.Combine(root, subFolder);
                EnsurePrivateDirectory(dir);
                return dir;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }

        EnsurePrivateDirectory(Diag.Folder);
        string tmpRoot = Path.Combine(Diag.Folder, "tmp");
        EnsurePrivateDirectory(tmpRoot);
        string fallback = Path.Combine(tmpRoot, subFolder);
        EnsurePrivateDirectory(fallback);
        return fallback;
    }

    /// <summary>Whether a directory is a real directory of this user (the app sets it to <c>UnixDirectory.IsOwnedByCurrentUser</c> on Linux).</summary>
    internal static Func<string, bool>? RuntimeDirectoryOwner { get; set; }

    static bool IsOwnedPrivateDir(string path)
    {
        if (OperatingSystem.IsWindows()) return false;
        try
        {
            if (!Directory.Exists(path)) return false;
            if (IsLink(path)) return false;
            var mode = File.GetUnixFileMode(path);
            if ((mode & GroupOrOtherBits) != 0) return false;
            // Preferred: the owner read from the opened directory (set by the app from the platform layer).
            if (RuntimeDirectoryOwner is { } owner) return owner(path);
            // POSIX chmod(2) succeeds only when the calling process owns the directory (or is root).
            File.SetUnixFileMode(path, mode);
            return true;
        }
        catch
        {
            return false;
        }
    }

}
