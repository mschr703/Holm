// Modified for Holm Local by mschr703 (2026).
using System;
using System.IO;
using System.Runtime.CompilerServices;

namespace WinNotch.Tests;

/// <summary>
/// Test data stays in a separate directory for each run.
/// </summary>
static class TestSetup
{
    [ModuleInitializer]
    internal static void Init()
    {
        Diag.Folder = Path.Combine(Path.GetTempPath(), "HolmTests", Environment.ProcessId.ToString());
    }
}
