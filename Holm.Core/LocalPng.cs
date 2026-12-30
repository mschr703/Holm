using System;
using System.Buffers.Binary;
using System.IO;

namespace WinNotch;

internal static class LocalPng
{
    internal const int MaxBytes = 32 * 1024 * 1024;
    internal static bool Dimensions(ReadOnlySpan<byte> header, out int width, out int height)
    {
        width = height = 0;
        ReadOnlySpan<byte> signature = [137, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82];
        if (header.Length < 24 || !header.StartsWith(signature)) return false;
        width = BinaryPrimitives.ReadInt32BigEndian(header[16..]);
        height = BinaryPrimitives.ReadInt32BigEndian(header[20..]);
        return width is > 0 and <= 16384 && height is > 0 and <= 16384
            && (long)width * height <= 40_000_000;
    }

    // Only the file picked by the user or a new regular file in the screenshot folder.
    internal static FileStream? Open(string path, out int width, out int height)
    {
        width = height = 0;
        if (!SecurityGuards.TryNormalizeRevealPath(path, out string safe) || SecurityGuards.IsLink(safe)
            || !string.Equals(Path.GetExtension(safe), ".png", StringComparison.OrdinalIgnoreCase)) return null;
        FileStream? input = null;
        try
        {
            if (new FileInfo(safe) is not { Exists: true, Length: > 32 and <= MaxBytes }) return null;
            input = new FileStream(safe, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!input.CanSeek || input.Length is <= 32 or > MaxBytes) return null;
            Span<byte> header = stackalloc byte[24];
            input.ReadExactly(header);
            if (!Dimensions(header, out width, out height)) return null;
            input.Position = 0;
            var result = input;
            input = null;
            return result;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return null; }
        finally { input?.Dispose(); }
    }
}
