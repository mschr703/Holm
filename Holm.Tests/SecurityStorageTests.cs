// Modified for Holm Local by mschr703 (2026).
using Holm.Platform;

namespace WinNotch.Tests;

/// <summary>Private files and folders, the queue of sends for later, the diagnostic log and the Runtime directory ownership.</summary>
public sealed class SecurityStorageTests : IDisposable
{
    readonly TempFolder _folder = new();

    const UnixFileMode PrivateFile = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    const UnixFileMode PrivateDirectory = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    [Fact]
    public void Writing_a_private_file_leaves_an_existing_folder_as_its_owner_set_it()
    {
        if (!OperatingSystem.IsLinux()) return;
        const UnixFileMode shared = PrivateDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
        string folder = Path.Combine(_folder.Path, "shared");
        Directory.CreateDirectory(folder);
        File.SetUnixFileMode(folder, shared);
        string file = Path.Combine(folder, "usage.json");

        SecurityGuards.WritePrivateFile(file, "{}");

        Assert.Equal(shared, File.GetUnixFileMode(folder)); // Downloads or /tmp keep their permissions
        Assert.Equal(PrivateFile, File.GetUnixFileMode(file)); // the file itself is private
        Assert.Equal("{}", File.ReadAllText(file));
    }

    [Fact]
    public void Private_permissions_never_follow_a_link_to_another_file()
    {
        if (!OperatingSystem.IsLinux()) return;
        string outside = _folder.File("outside.txt", new byte[] { 1 });
        File.SetUnixFileMode(outside, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        string link = Path.Combine(_folder.Path, "link.txt");
        File.CreateSymbolicLink(link, outside);

        SecurityGuards.SetPrivatePermissions(link);

        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead, File.GetUnixFileMode(outside));
        Assert.True(SecurityGuards.IsLink(link));
        Assert.False(SecurityGuards.IsLink(outside));
        Assert.False(SecurityGuards.IsLink(Path.Combine(_folder.Path, "does-not-exist")));
    }

    [Fact]
    public void A_dangling_link_counts_as_a_link_and_is_refused_as_a_private_folder()
    {
        if (!OperatingSystem.IsLinux()) return;
        string link = Path.Combine(_folder.Path, "dangling");
        Directory.CreateSymbolicLink(link, Path.Combine(_folder.Path, "nowhere"));

        Assert.True(SecurityGuards.IsLink(link));
        Assert.Throws<IOException>(() => SecurityGuards.EnsurePrivateDirectory(link));
        Assert.False(Directory.Exists(Path.Combine(_folder.Path, "nowhere")));
    }

    [Fact]
    public void Old_files_in_the_data_folder_are_tightened_without_following_links()
    {
        if (!OperatingSystem.IsLinux()) return;
        string data = Path.Combine(_folder.Path, "data");
        Directory.CreateDirectory(data);
        string settings = Path.Combine(data, "settings.json");
        File.WriteAllText(settings, "{}");
        File.SetUnixFileMode(settings, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        string sub = Path.Combine(data, "gifs");
        Directory.CreateDirectory(sub);
        File.SetUnixFileMode(sub, PrivateDirectory | UnixFileMode.GroupRead | UnixFileMode.GroupExecute);
        string outside = _folder.File("outside.txt", new byte[] { 1 });
        File.SetUnixFileMode(outside, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead);
        File.CreateSymbolicLink(Path.Combine(data, "link"), outside);

        SecurityGuards.SecureDataFolder(data);

        Assert.Equal(PrivateDirectory, File.GetUnixFileMode(data));
        Assert.Equal(PrivateFile, File.GetUnixFileMode(settings));
        Assert.Equal(PrivateDirectory, File.GetUnixFileMode(sub));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherRead, File.GetUnixFileMode(outside));
    }

    [Fact]
    public async Task The_diagnostic_log_takes_lines_from_many_threads_without_mixing_them()
    {
        string marker = "gate-" + Guid.NewGuid().ToString("N");
        await Task.WhenAll(Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < 40; i++) Diag.Error(new InvalidOperationException($"{marker} thread {t} line {i} {new string('x', 200)}"));
        })));

        string log = Path.Combine(Diag.Folder, "error.log");
        string[] mine = File.ReadAllLines(log).Where(l => l.Contains(marker)).ToArray();
        Assert.Equal(8 * 40, mine.Length);
        Assert.All(mine, line => Assert.EndsWith(new string('x', 200), line)); // each line whole
        if (OperatingSystem.IsLinux()) Assert.Equal(PrivateFile, File.GetUnixFileMode(log));
    }

    // ---------- Runtime directory ownership ----------

    [Fact]
    public void A_runtime_directory_counts_only_when_it_is_a_real_directory_of_ours()
    {
        if (!OperatingSystem.IsLinux()) return;
        string real = Path.Combine(_folder.Path, "runtime");
        Directory.CreateDirectory(real);
        string link = Path.Combine(_folder.Path, "runtime-link");
        Directory.CreateSymbolicLink(link, real);
        string file = _folder.File("not-a-folder", new byte[1]);

        Assert.True(UnixDirectory.IsOwnedByCurrentUser(real));
        Assert.False(UnixDirectory.IsOwnedByCurrentUser(link));
        Assert.False(UnixDirectory.IsOwnedByCurrentUser(file));
        Assert.False(UnixDirectory.IsOwnedByCurrentUser(Path.Combine(_folder.Path, "missing")));
        Assert.False(UnixDirectory.IsOwnedByCurrentUser(""));
    }

    public void Dispose() => _folder.Dispose();
}
