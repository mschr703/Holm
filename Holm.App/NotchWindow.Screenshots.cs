// Modified for Holm Local by mschr703 (2026).
using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    const string ScreenshotGlyph = "";
    readonly Border _taskThumb = new() { Width = 54, Height = 36, CornerRadius = new CornerRadius(6), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center, IsVisible = false, Cursor = new Cursor(StandardCursorType.Hand), ClipToBounds = true };
    readonly DispatcherTimer _shotSettle = new() { Interval = TimeSpan.FromMilliseconds(400) };
    FileSystemWatcher? _shots;
    string? _pendingShot, _shotPath;
    int _shotTries;

    Bitmap? _shotPreview;
    int _ocrVersion;

    void InitScreenshots()
    {
        ToolTip.SetTip(_taskThumb, L10n.T("Show in folder"));
        _taskThumb.PointerReleased += (_, e) =>
        {
            if (e.InitialPressMouseButton != MouseButton.Left || _shotPath is not { } path) return;
            e.Handled = true;
            HideTask();
            if (SelfTestFolder == null && _settings.Screenshots) Try(() => _shell.Reveal(path));
        };
        _taskView.Children.Add(_taskThumb);
        _shotSettle.Tick += (_, _) => { _shotSettle.Stop(); CheckShot(); };
    }

    void StartScreenshots()
    {
        StopScreenshots();
        if (!_settings.Screenshots || !_opened || SelfTestFolder != null) return;
        try
        {
            if (!SecurityGuards.TryNormalizeRevealPath(_shell.ScreenshotsFolder(), out string folder)
                || !Directory.Exists(folder) || SecurityGuards.IsLink(folder))
            {
                ShotFolderUnavailable();
                return;
            }
            var watcher = _shots = new FileSystemWatcher(folder, "*.png")
            {
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite, IncludeSubdirectories = false,
            };
            void Schedule(object sender, FileSystemEventArgs e) => Dispatcher.UIThread.Post(() =>
            {
                if (watcher == _shots && _opened && _settings.Screenshots && Path.GetFileName(e.Name)?.StartsWith('.') == false
                    && e.FullPath.EndsWith(".png", StringComparison.OrdinalIgnoreCase))
                    SeenShot(e.FullPath);
            });
            watcher.Created += Schedule;
            watcher.Renamed += Schedule;
            watcher.EnableRaisingEvents = true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { StopScreenshots(); ShotFolderUnavailable(); }
    }

    void ShotFolderUnavailable()
    {
        if (_settingsWindow != null)
            _settingsWindow.ShowDialog(L10n.T("Screenshot preview"),
                L10n.T("Screenshot folder unavailable. Save a PNG screenshot, then turn the preview on again."), ("OK", () => { }));
    }

    void StopScreenshots()
    {
        _shots?.Dispose();
        _shots = null;
        _shotSettle.Stop();
        _pendingShot = null;
        if (_shotPath != null)
        {
            if (_opened) HideTask();
            else ResetPreview();
        }
    }

    void ResetPreview()
    {
        if (_shotPath == null) return;
        _shotPath = null;
        _ocrVersion++;
        _taskThumb.IsVisible = false;
        _taskThumb.Background = null;
        _taskIconCircle.IsVisible = true;
        _shotPreview?.Dispose();
        _shotPreview = null;
    }

    void SeenShot(string path)
    {
        if (Path.GetFileName(path).StartsWith('.')) return;
        _pendingShot = path;
        _shotTries = 0;
        _shotSettle.Stop();
        _shotSettle.Start();
    }


    void CheckShot()
    {
        if (_pendingShot is not { } path || !_settings.Screenshots || !_opened) return;
        _pendingShot = null;
        if (_hovered || _taskVisible || _hiddenForFullscreen || HiddenByChoice || _picking || _settingsWindow?.IsActive == true) return;
        using var file = LocalPng.Open(path, out int width, out int height);
        if (file == null)
        {
            if (++_shotTries < 10) { _pendingShot = path; _shotSettle.Start(); }
            return;
        }
        try
        {
            var thumbnail = width > height ? Bitmap.DecodeToWidth(file, Math.Min(160, width)) : Bitmap.DecodeToHeight(file, Math.Min(120, height));
            if (thumbnail != null) ShowScreenshot(path, thumbnail);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    void ShowScreenshot(string path, Bitmap thumbnail)
    {
        ShowTask(ScreenshotGlyph, ActionAccent, L10n.T("Screenshot"), L10n.T("Saved"),
            (L10n.T("Shelf"), () => { HideTask(); if (_settings.Screenshots && SelfTestFolder == null) AddToShelf([path]); }),
            _settings.ScreenshotText ? (L10n.T("Copy text"), () => _ = ReadShotTextAsync(path, true)) : null);
        _shotPath = path;
        _shotPreview = thumbnail;
        _taskThumb.Background = new ImageBrush(thumbnail) { Stretch = Stretch.UniformToFill };
        _taskThumb.IsVisible = true;
        _taskIconCircle.IsVisible = false;
        _taskHide.Interval = TimeSpan.FromSeconds(7);
        _taskHide.Start();
    }

    void SyncOcr()
    {
        _ocrVersion++;
        if (_shotPath != null) HideTask();
        RefreshQuickActions();
    }

    static async Task<string?> PickPngAsync(TopLevel owner, string title)
    {
        if (!owner.StorageProvider.CanOpen) return null;
        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title, AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("PNG") { Patterns = ["*.png"], MimeTypes = ["image/png"] }],
        });
        if (files.Count == 0) return null;
        using var file = files[0];
        return file.TryGetLocalPath();
    }

    async Task ReadShotTextAsync(string? path, bool preview)
    {
        if (!_settings.ScreenshotText || SelfTestFolder != null || !_opened) return;
        int version = ++_ocrVersion;
        bool Active() => _opened && version == _ocrVersion && _settings.ScreenshotText &&
            (!preview || (_settings.Screenshots && _shotPath == path && _taskVisible));
        string result;
        try
        {
            if (preview)
            {
                _taskHide.Stop();
                _taskSubtitle.Text = L10n.T("Reading…");
            }
            else
            {
                CloseFromInside();
                path = await PickPngAsync(this, L10n.T("Read text from a PNG"));
                if (path == null || !Active()) return;
            }
            using var valid = LocalPng.Open(path!, out _, out _);
            string? text = valid == null || !_screen.CanReadText ? null : await _screen.ReadTextAsync(path!);
            if (!Active()) return;
            if (valid == null) result = L10n.T("Choose a local PNG up to 32 MB.");
            else if (text == null) result = OperatingSystem.IsWindows()
                ? L10n.T("Windows can't read text: add a language with OCR")
                : L10n.T("Install tesseract to read text from pictures");
            else if (string.IsNullOrWhiteSpace(text)) result = L10n.T("No text found");
            else if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(text);
                result = L10n.T("Text copied");
            }
            else result = L10n.T("Clipboard busy, try again");
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { result = L10n.T("Couldn't read the text"); }
        if (!Active()) return;
        if (preview) HideTask();
        ShowPeek(ScreenshotGlyph, result, "", null, seconds: 5);
    }
}
