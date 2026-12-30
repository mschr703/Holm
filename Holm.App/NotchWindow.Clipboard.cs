// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

/// <summary>Listen only while opted in. Text, compressed images and previews never leave process memory.</summary>
public sealed partial class NotchWindow
{
    const string ClipboardGlyph = "\uE77F";
    const int MaxClipPixels = 12_000_000;
    readonly ClipboardHistory _clips = new();
    readonly Dictionary<string, Bitmap> _clipThumbs = new();
    readonly StackPanel _clipboardPage = new() { IsVisible = false };
    readonly StackPanel _clipRows = new();
    readonly TextBlock _clipEmpty = new()
    {
        Text = L10n.T("Copy text or an image to see it here."),
        FontSize = 13, Foreground = Faint, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2, 4, 2, 8),
    };
    readonly TextBlock _clipHint = new() { FontSize = 11, Foreground = Dim, Margin = new Thickness(4, 4, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    NotchButton _clipboardToolBtn = null!, _clipClearBtn = null!;
    IClipboardPlatform _clipboardPlatform = null!;
    readonly DispatcherTimer _clipDelay = new() { Interval = TimeSpan.FromMilliseconds(120) };
    Action? _clipHandler;
    int _clipVersion;
    bool _clipUnavailable;
    bool _capturingClip, _clipQueued;

    readonly ClipboardWipe _wipe = new();
    readonly DispatcherTimer _wipeTimer = new() { Interval = ClipboardWipe.After };
    bool ClipNeeded => _settings.ClipboardHistory || _settings.ClearPasswords;

    void DisarmWipe()
    {
        _wipeTimer.Stop();
        _wipe.Disarm();
    }

    void SyncClipboard()
    {
        if (!_settings.ClearPasswords) DisarmWipe();
        if (!ClipNeeded) { StopClipboard(); return; }
        if (!_settings.ClipboardHistory) ClearClips();
        StartClipboard();
    }

    void StartClipboard()
    {
        if (!ClipNeeded || SelfTestFolder != null || _clipHandler != null) return;
        _clipUnavailable = false;
        Action? changed = null;
        changed = () => Dispatcher.UIThread.Post(() =>
        {
            if (_clipHandler != changed || !ClipNeeded || !_opened) return;
            DisarmWipe();
            _clipVersion++;
            _clipDelay.Stop();
            _clipDelay.Start();
        });
        _clipHandler = changed;
        _clipboardPlatform.Changed += changed;
        if (_clipboardPlatform.Start()) return;
        StopClipboard();
        _clipUnavailable = true;
    }

    void StopClipboard()
    {
        DisarmWipe();
        if (_clipHandler != null)
        {
            _clipboardPlatform.Changed -= _clipHandler;
            _clipHandler = null;
            _clipboardPlatform.Stop();
        }
        _clipUnavailable = false;
        ClearClips();
    }

    Control BuildClipboardPage()
    {
        _wipeTimer.Tick += (_, _) =>
        {
            _wipeTimer.Stop();
            uint stamp = _clipboardPlatform.Sequence;
            if (!_wipe.TakeDue(stamp) || SelfTestFolder != null || !_opened || !_settings.ClearPasswords || _clipHandler == null) return;
            _clipboardPlatform.ClearPrivate(stamp);
        };
        _clipDelay.Tick += (_, _) => { _clipDelay.Stop(); _ = CaptureClipAsync(); };
        var header = new Grid { Margin = new Thickness(2, 0, 0, 6) };
        header.Children.Add(new TextBlock { Text = L10n.T("Clipboard"), FontSize = 11, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center });
        _clipClearBtn = new NotchButton(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 11, Foreground = Dim })
        {
            Width = 24, Height = 24, HorizontalAlignment = HorizontalAlignment.Right,
        };
        ToolTip.SetTip(_clipClearBtn, L10n.T("Clear the list"));
        _clipClearBtn.Click += ClearClips;
        header.Children.Add(_clipClearBtn);
        _clipboardPage.Children.Add(header);
        _clipboardPage.Children.Add(_clipEmpty);
        _clipboardPage.Children.Add(new ScrollViewer
        {
            MaxHeight = 236, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, Content = _clipRows,
        });
        _clipboardPage.Children.Add(_clipHint);
        return _clipboardPage;
    }

    async Task CaptureClipAsync()
    {
        if (_clipHandler == null || !ClipNeeded || Clipboard is not { } clipboard) return;
        if (_capturingClip) { _clipQueued = true; return; }
        _capturingClip = true;
        int version = _clipVersion;
        uint sequence = _clipboardPlatform.Sequence;
        bool Current() => _opened && version == _clipVersion && ClipNeeded && sequence == _clipboardPlatform.Sequence;
        try
        {
            using var data = await clipboard.TryGetDataAsync();
            if (data == null || !Current()) return;
            if (_settings.ClearPasswords && sequence != 0 &&
                ClipboardFormats.Judge(data.Formats.Select(f => f.Identifier)) == ClipPrivacy.Private)
            {
                _wipe.Arm(sequence);
                _wipeTimer.Stop();
                _wipeTimer.Start();
                return;
            }
            bool AllowHistory() => Current() && _settings.ClipboardHistory && !_pingPanel.IsVisible
                && _settingsWindow is not { IsLocked: true } and not { Page: "lock" or "ping" };
            if (AllowHistory()) await CaptureTransferAsync(data, AllowHistory);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // Clipboard changed owner, or format not supported.
        finally
        {
            _capturingClip = false;
            if (_clipQueued && _clipHandler != null) { _clipQueued = false; _clipDelay.Start(); }
        }
    }

    async Task CaptureTransferAsync(IAsyncDataTransfer data, Func<bool> current)
    {
        if (!current()) return;
        var formats = data.Formats.Select(f => f.Identifier).ToArray();
        if (ClipboardFormats.Judge(formats) != ClipPrivacy.Keep) return;
        const string history = "CanIncludeInClipboardHistory";
        if (formats.Contains(history, StringComparer.OrdinalIgnoreCase))
        {
            var value = await data.TryGetValueAsync(DataFormat.CreateBytesPlatformFormat(history));
            if (!current() || value is not { Length: >= 4 } || BitConverter.ToInt32(value, 0) == 0) return;
        }
        var text = await data.TryGetTextAsync();
        if (!current()) return;
        if (text != null)
        {
            if (!ClipboardHistory.Worth(text)) return;
            string key = ClipboardHistory.TextKey(text);
            if (!_clips.Bump(key, DateTime.UtcNow))
                ForgetClips(_clips.Add(new ClipEntry { Key = key, Text = text, CopiedAt = DateTime.UtcNow }));
        }
        else
        {
            using var image = await data.TryGetBitmapAsync();
            if (image == null || !current()) return;
            int width = image.PixelSize.Width, height = image.PixelSize.Height;
            if (width <= 0 || height <= 0 || (long)width * height > MaxClipPixels) return;
            var entry = await Task.Run(() => ImageEntry(image, width, height));
            if (entry == null || !current()) return;
            if (!_clips.Bump(entry.Key, DateTime.UtcNow))
            {
                double scale = Math.Min(1, Math.Min(128.0 / width, 56.0 / height));
                // Some platform bitmaps are drawable but cannot be resized directly by Skia.
                var size = new PixelSize(Math.Max(1, (int)(width * scale)), Math.Max(1, (int)(height * scale)));
                var preview = new RenderTargetBitmap(size);
                try
                {
                    using var context = preview.CreateDrawingContext();
                    context.DrawImage(image, new Rect(preview.Size));
                }
                catch { preview.Dispose(); throw; }
                _clipThumbs[entry.Key] = preview;
                ForgetClips(_clips.Add(entry));
            }
        }
        ShowClipRows();
    }

    static ClipEntry? ImageEntry(Bitmap image, int width, int height)
    {
        using var buffer = new MemoryStream();
        image.Save(buffer, new PngBitmapEncoderOptions());
        if (buffer.Length > ClipboardHistory.MaxPngBytes) return null;
        byte[] png = buffer.ToArray();
        return new ClipEntry { Key = ClipboardHistory.ImageKey(png, width, height), Png = png,
            Width = width, Height = height, CopiedAt = DateTime.UtcNow };
    }

    async void RestoreClip(ClipEntry entry)
    {
        if (!_settings.ClipboardHistory || !_clips.Items.Contains(entry) || SelfTestFolder != null || Clipboard is not { } clipboard) return;
        try
        {
            if (entry.Text != null) await clipboard.SetTextAsync(entry.Text);
            else if (entry.Png != null)
            {
                using var stream = new MemoryStream(entry.Png);
                using var image = new Bitmap(stream);
                await clipboard.SetBitmapAsync(image);
                await clipboard.FlushAsync();
            }
            if (_settings.ClipboardHistory) _clipHint.Text = L10n.Format("Copied – paste it with {0}", "Ctrl+V");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_settings.ClipboardHistory) _clipHint.Text = L10n.T("Clipboard busy, try again");
        }
    }

    void ForgetClips(List<ClipEntry> gone)
    {
        foreach (var entry in gone)
            if (_clipThumbs.Remove(entry.Key, out var thumb)) thumb.Dispose();
    }

    void ClearClips()
    {
        _clipVersion++;
        _clipQueued = false;
        _clipDelay.Stop();
        _clipHint.Text = "";
        _clipRows.Children.Clear();
        ForgetClips(_clips.Clear());
        if (_opened) ShowClipRows();
    }

    void ShowClipboardPage()
    {
        _clipHint.Text = "";
        ShowClipRows();
    }

    void ShowClipRows()
    {
        if (_tool != Tool.Clipboard) return;
        _clipEmpty.Text = _clipUnavailable ? L10n.T("Clipboard changes unavailable on this desktop.")
            : L10n.T("Copy text or an image to see it here.");
        _clipRows.Children.Clear();
        var now = DateTime.UtcNow;
        foreach (var entry in _clips.Items)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4), ColumnDefinitions = new ColumnDefinitions("*,Auto") };

            var content = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            if (_clipThumbs.TryGetValue(entry.Key, out var thumb))
            {
                var picture = new StackPanel { Orientation = Orientation.Horizontal };
                picture.Children.Add(new Border
                {
                    CornerRadius = new CornerRadius(4), ClipToBounds = true, Height = 28, MaxWidth = 64, HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new Image { Source = thumb, Stretch = Stretch.Uniform, Height = 28 },
                });
                picture.Children.Add(new TextBlock { Text = L10n.Format("Picture · {0} × {1}", entry.Width, entry.Height), FontSize = 12, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
                content.Children.Add(picture);
            }
            else
                content.Children.Add(new TextBlock { Text = ClipboardHistory.Preview(entry.Text ?? ""), FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            var when = new TextBlock { Text = L10n.T(ClipboardHistory.Ago(entry.CopiedAt, now)), FontSize = 11, Foreground = Dim, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) };
            Grid.SetColumn(when, 1);
            content.Children.Add(when);

            var pick = NotchButton.Row(content);
            content.HorizontalAlignment = HorizontalAlignment.Stretch;
            ToolTip.SetTip(pick, L10n.T("Copy again"));
            pick.Click += () => RestoreClip(entry);
            row.Children.Add(pick);

            var remove = new NotchButton(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 9, Foreground = Dim })
            {
                Width = 24, Height = 24, Margin = new Thickness(6, 0, 0, 0),
            };
            ToolTip.SetTip(remove, L10n.T("Remove"));
            string key = entry.Key;
            remove.Click += () =>
            {
                HoldOpenAfterUiRebuild();
                if (_clips.Remove(key) is { } gone) ForgetClips(new List<ClipEntry> { gone });
                ShowClipRows();
            };
            Grid.SetColumn(remove, 1);
            row.Children.Add(remove);
            _clipRows.Children.Add(row);
        }
        _clipEmpty.IsVisible = _clips.Items.Count == 0;
        _clipClearBtn.IsVisible = _clips.Items.Count > 0;
        if (_state == NotchState.Expanded) ApplyState(animate: true);
    }
}
