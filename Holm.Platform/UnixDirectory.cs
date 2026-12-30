using System;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Holm.Platform;


/// <summary>Ownership check for the private Linux runtime directory.</summary>
public static class UnixDirectory
{
    // open(2) flags. Only O_DIRECTORY and O_NOFOLLOW differ between the x86 and the ARM kernels.
    const int OpenReadOnly = 0, OpenNonBlock = 0x800, OpenCloseExec = 0x80000;
    static readonly bool ArmFlags = RuntimeInformation.ProcessArchitecture is Architecture.Arm or Architecture.Arm64;
    static int OpenDirectory => ArmFlags ? 0x4000 : 0x10000;
    static int OpenNoFollow => ArmFlags ? 0x8000 : 0x20000;
    const int ENOSYS = 38;
    const int AtEmptyPath = 0x1000;
    const uint StatxBasicStats = 0x7FF;
    const uint FileTypeMask = 0xF000, DirectoryType = 0x4000;

    [DllImport("libc", EntryPoint = "open", SetLastError = true)] static extern int Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mode);
    [DllImport("libc", EntryPoint = "geteuid")] static extern uint GetEffectiveUserId();
    // statx has the same layout on every architecture (struct stat does not: the fork's fixed 144-byte layout is x86_64 only).
    [DllImport("libc", EntryPoint = "statx", SetLastError = true)]
    static extern int Statx(int dirfd, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags, uint mask, byte[] buffer);

    /// <summary>Whether a Linux directory is a real directory (not a link) owned by this effective user (used for XDG_RUNTIME_DIR).</summary>
    public static bool IsOwnedByCurrentUser(string directory)
    {
        if (!OperatingSystem.IsLinux() || string.IsNullOrWhiteSpace(directory) || directory.Contains('\0')) return false;
        try
        {
            int fd = Open(directory, OpenReadOnly | OpenDirectory | OpenNoFollow | OpenNonBlock | OpenCloseExec, 0);
            if (fd < 0) return false;
            using var handle = new SafeFileHandle(new IntPtr(fd), ownsHandle: true);
            return TryStat(handle, out var stat) && stat.IsDirectory && stat.UserId == GetEffectiveUserId();
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    readonly record struct StatInfo(uint Mode, uint UserId)
    {
        public bool IsDirectory => (Mode & FileTypeMask) == DirectoryType;
    }

    static bool TryStat(SafeFileHandle handle, out StatInfo stat)
    {
        stat = default;
        try
        {
            var buffer = new byte[256];
            int fd = checked((int)handle.DangerousGetHandle());
            if (Statx(fd, "", AtEmptyPath, StatxBasicStats, buffer) != 0)
            {
                int error = Marshal.GetLastPInvokeError();
                if (error == ENOSYS) return false;
                throw new IOException("Couldn't inspect the runtime directory.", error);
            }
            uint mask = BitConverter.ToUInt32(buffer, 0);
            const uint TypeAndMode = 0x1 | 0x2, Uid = 0x8;
            if ((mask & TypeAndMode) != TypeAndMode || (mask & Uid) == 0) return false;
            stat = new StatInfo(BitConverter.ToUInt16(buffer, 28), BitConverter.ToUInt32(buffer, 20));
            return true;
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            return false;
        }
    }

}
