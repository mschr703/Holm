// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using static Holm.Platform.Windows.DesktopControls;

namespace Holm.Platform.Windows;

/// <summary>One opt-in call view. No desktop DC, client files, network or disk cache.</summary>
internal sealed class DiscordPortraits
{
    internal readonly record struct Row(IElement Member, IElement Label);
    internal readonly record struct Box(int X, int Y, int Width, int Height);
    readonly record struct Entry(string Name, string Id);
    readonly record struct Sample(int Index, Entry Key, Box Area);
    const int RuntimeId = 30000, Bounds = 30001;
    Dictionary<Entry, string> _photos = [];
    string? _channel;
    nint _window;

    internal void Clear()
    {
        _photos.Clear();
        _window = 0;
        _channel = null;
    }

    // Only the gap immediately before the first label in a verified voiceUser row.
    // Typical layout at 100%: 8 px padding, 24 px portrait, 8 px padding.
    internal static Box? Region(double[]? row, double[]? label, int clientX, int clientY, int width, int height)
    {
        if (row is not [var x, var y, var w, var h] || label is not [var left, var top, var lw, var lh] ||
            !(h >= 18 && h <= 128 && w >= h * 2 && left - x >= h * 1.12 && left - x <= h * 1.4 &&
              lw > 0 && lh > 0 && lh <= h && top >= y - 1 && top + lh <= y + h + 1 &&
              Math.Abs(top + lh / 2 - y - h / 2) <= h / 5 && x >= clientX && y >= clientY &&
              left < clientX + width / 2 && left - clientX < 1024 && y + h <= clientY + height)) return null;
        return new((int)x - clientX, (int)y - clientY, (int)(left - x) - 1, (int)h);
    }

    internal void Apply(nint window, string channel, List<Row> rows, List<VoiceParticipant> people, CancellationToken token)
    {
        if (window != _window || channel != _channel) Clear();
        _window = window;
        _channel = channel;
        // A minimized Electron window can still report the roster but renders no new pixels.
        // Reuse only the portrait, never the speaking state, for a matching accessible member.
        var previous = _photos;
        _photos = [];
        var samples = new List<Sample>();
        var origin = new Point();
        Rect bounds = default;
        bool visible = !IsIconic(window) && ClientToScreen(window, ref origin) && GetClientRect(window, out bounds)
            && bounds.Bottom is > 0 and <= 8192;
        for (int i = 0; i < rows.Count && !token.IsCancellationRequested; i++)
        {
            var row = rows[i];
            try
            {
                if (row.Member.Value(RuntimeId) is not int[] { Length: > 0 and < 64 } id) continue;
                var key = new Entry(people[i].Name, string.Join(".", id));
                if (previous.TryGetValue(key, out string? photo))
                {
                    _photos[key] = photo;
                    people[i] = people[i] with { AvatarBgra = photo };
                }
                if (visible && Region(row.Member.Value(Bounds) as double[], row.Label.Value(Bounds) as double[],
                    origin.X, origin.Y, bounds.Right, bounds.Bottom) is { } area)
                    samples.Add(new(i, key, area));
            }
            catch (COMException) { } // A single disappearing row must not hide the rest of the call.
        }
        if (samples.Count == 0 || token.IsCancellationRequested || IsHungAppWindow(window)) return;
        Render(window, origin, bounds, samples, rows, people, token);
    }

    // Chromium ignores a DC's viewport offset. Ask only the Discord HWND to paint into a
    // transient client buffer ending at the last avatar column, never across the chat area.
    // Copy out just the validated tiles. Discard the buffer before processing their contents.
    void Render(nint window, Point origin, Rect bounds, List<Sample> samples, List<Row> rows, List<VoiceParticipant> people,
        CancellationToken token)
    {
        int width = 0, height = 0;
        foreach (var (_, _, area) in samples)
        {
            width = Math.Max(width, area.X + area.Width);
            height = Math.Max(height, area.Y + area.Height);
        }
        var dc = CreateCompatibleDC(0);
        if (dc == 0) return;
        var header = new Header { Size = 40, Width = width, Height = -height, Planes = 1, Depth = 32 };
        nint bitmap = 0, old = 0;
        var tiles = new List<int[]>(samples.Count);
        try
        {
            bitmap = CreateDIBSection(dc, ref header, 0, out nint bits, 0, 0);
            if (bitmap == 0 || bits == 0) return;
            old = SelectObject(dc, bitmap);
            if (old == 0 || token.IsCancellationRequested || IsIconic(window) ||
                !PrintWindow(window, dc, 3 /* PW_CLIENTONLY | PW_RENDERFULLCONTENT */) || !GdiFlush()) return;
            Point after = default;
            if (!ClientToScreen(window, ref after) || after.X != origin.X || after.Y != origin.Y || IsIconic(window)) return;
            foreach (var (_, _, area) in samples)
            {
                var pixels = new int[area.Width * area.Height];
                for (int y = 0; y < area.Height; y++)
                    Marshal.Copy(bits + ((area.Y + y) * width + area.X) * 4, pixels, y * area.Width, area.Width);
                tiles.Add(pixels);
            }
        }
        finally
        {
            if (old != 0) SelectObject(dc, old);
            if (bitmap != 0) DeleteObject(bitmap);
            DeleteDC(dc);
        }
        for (int j = 0; j < samples.Count && !token.IsCancellationRequested; j++)
        {
            var (i, key, area) = samples[j];
            if (Portrait(tiles[j], area.Width, area.Height, out bool ring) is not { } photo) continue;
            try
            {
                // A scroll or channel change during painting invalidates this particular crop.
                var row = rows[i];
                if (Region(row.Member.Value(Bounds) as double[], row.Label.Value(Bounds) as double[],
                        origin.X, origin.Y, bounds.Right, bounds.Bottom) != area ||
                    WindowsDiscordCall.Participant(row.Label.Value(Name) as string, null)?.Name != key.Name) continue;
            }
            catch (COMException) { continue; }
            _photos[key] = photo;
            people[i] = people[i] with { AvatarBgra = photo, Speaking = people[i].Speaking || ring };
        }
    }

    internal static string? Portrait(ReadOnlySpan<int> pixels, int width, int height, out bool ring)
    {
        ring = false;
        if (height is < 18 or > 128 || width < height || width > height * 2 || pixels.Length != width * height) return null;
        // Fit the painted circle inside the gap. A flat tile, text, or a clipped row isn't a portrait.
        int bg = pixels[0] & 0xFFFFFF;
        int left = width, right = 0, top = height, bottom = 0, count = 0;
        for (int y = 0; y < height; y++)
        for (int x = 0; x < width; x++)
        {
            if ((pixels[y * width + x] & 0xFFFFFF) == bg) continue;
            left = Math.Min(x, left);
            right = Math.Max(x, right);
            top = Math.Min(y, top);
            bottom = Math.Max(y, bottom);
            count++;
        }
        int w = right - left + 1, h = bottom - top + 1;
        if (h < 0.63 * height || h > 0.98 * height || Math.Abs(w - h) > 2 ||
            Math.Abs(left + right - width) > height * 0.16 || Math.Abs(top + bottom - height) > height * 0.14 ||
            count < h * w * 0.48 || count > h * w * 0.91) return null;
        double cx = (right + left + 1) * 0.5, cy = (bottom + top + 1) * 0.5;
        double radius = Math.Min(w, h) * 0.5;
        // A speaking halo must encircle the avatar outside the normal 24/32 diameter.
        // A green image or presence dot inside the portrait is not a voice signal.
        if (h >= height * 0.83)
        {
            int green = 0;
            for (int i = 0; i < 32; i++)
            {
                double angle = i * Math.PI / 16;
                int x = (int)(cx + Math.Cos(angle) * radius * 0.92);
                int y = (int)(cy + Math.Sin(angle) * radius * 0.92);
                int p = pixels[y * width + x], r = (p >> 16) & 255, g = (p >> 8) & 255, b = p & 255;
                if (g >= 130 && g - r > 55 && g - b > 32 && b > r && b > 50) green++;
            }
            ring = green >= 28;
            if (!ring) return null;
        }

        // Retain only the inner disc. Strip any native ring before caching the portrait.
        const int size = VoiceParticipant.AvatarSize;
        var bgra = new byte[size * size * 4];
        double diameter = Math.Min(2 * radius, 0.75 * height) - 1;
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            double u = (x + 0.5) / size - 0.5, v = (y + 0.5) / size - 0.5;
            if (u * u + v * v > 0.25) continue;
            int pixel = pixels[(int)(cy + v * diameter) * width + (int)(cx + u * diameter)];
            int offset = (y * size + x) * 4;
            bgra[offset] = (byte)pixel;
            bgra[offset + 1] = (byte)(pixel >> 8);
            bgra[offset + 2] = (byte)(pixel >> 16);
            bgra[offset + 3] = 255;
        }
        return Convert.ToBase64String(bgra);
    }

    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Header
    {
        public int Size, Width, Height;
        public ushort Planes, Depth;
        public int Compression, Bytes, Horizontal, Vertical, Colors, Important;
    }

    [DllImport("user32.dll")] static extern bool IsIconic(nint window);
    [DllImport("user32.dll")] static extern bool IsHungAppWindow(nint window);
    [DllImport("user32.dll")] static extern bool ClientToScreen(nint window, ref Point origin);
    [DllImport("user32.dll")] static extern bool GetClientRect(nint window, out Rect bounds);
    [DllImport("user32.dll")] static extern bool PrintWindow(nint window, nint dc, uint flags);
    [DllImport("gdi32.dll")] static extern bool GdiFlush();
    [DllImport("gdi32.dll")] static extern nint CreateCompatibleDC(nint dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(nint dc);
    [DllImport("gdi32.dll")] static extern nint CreateDIBSection(nint dc, ref Header header, int usage, out nint bits, nint file, int offset);
    [DllImport("gdi32.dll")] static extern nint SelectObject(nint dc, nint obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(nint obj);
}
