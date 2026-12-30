// Modified for Holm Local by mschr703 (2026).
#if HOLM_WINDOWS_TESTS
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Holm.Platform.Windows;

namespace WinNotch.Tests;

public sealed class WindowsSecurityTests
{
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
