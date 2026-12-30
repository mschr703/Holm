// Modified for Holm Local by mschr703 (2026).
#if HOLM_WINDOWS_TESTS
using System.Reflection;
using System.Runtime.InteropServices;
using Holm.Platform.Windows;

namespace WinNotch.Tests;

public sealed class WindowsSecurityTests
{
    [Fact]
    public void Startup_supports_portable_and_dotnet_hosted_builds()
    {
        Assert.Equal("\"C:\\Holm Local\\Holm.exe\"", WindowsAutostartPlatform.Command([@"C:\Holm Local\Holm.exe"]));
        Assert.Equal("\"C:\\SDK\\dotnet.exe\" \"D:\\My app\\Holm.App.dll\"",
            WindowsAutostartPlatform.Command([@"C:\SDK\dotnet.exe", @"D:\My app\Holm.App.dll"]));
        Assert.Throws<ArgumentException>(() => WindowsAutostartPlatform.Command(["relative.exe"]));
    }

    [Fact]
    public void Explorer_is_resolved_from_the_windows_directory()
    {
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        Assert.Equal(Path.Combine(windows, "explorer.exe"), WindowsShellPlatform.ResolveExplorer(windows));
        Assert.Throws<InvalidOperationException>(() => WindowsShellPlatform.ResolveExplorer(""));
        Assert.Throws<InvalidOperationException>(() => WindowsShellPlatform.ResolveExplorer("   "));
    }

    [Fact]
    public void Windows_backend_defaults_dll_search_to_system32()
    {
        var attribute = typeof(WindowsShellPlatform).Assembly.GetCustomAttribute<DefaultDllImportSearchPathsAttribute>();
        Assert.NotNull(attribute);
        Assert.Equal(DllImportSearchPath.System32, attribute!.Paths);
    }

}
#endif
