// Modified for Holm Local by mschr703 (2026).
using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    const string SwatchGlyph = ""; // a filled circle
    const string EyedropperGlyph = "";

    IScreenPlatform _screen = null!;
    bool _picking;
    ColorPickerWindow? _picker;

    void InitColorPicker(IPlatformServices platform)
    {
        _screen = platform.Screen;
    }

    async Task<(string? Hex, Color Color)> PickColorAsync()
    {
        if (_picking || SelfTestFolder != null || !_settings.ColorPicker || !_opened) return (null, default);
        _picking = true;
        try
        {
            // Close first, and give the notch a moment to shrink, so what was under it can be picked too.
            EndTyping();
            ShowTool(Tool.None);
            _hovered = false;
            ApplyState(animate: false);
            await Task.Delay(250);

            var (picked, swatch) = await PickFromScreenAsync();
            if (picked == null || !_settings.ColorPicker || !_opened) return (null, default);
            bool copied = false;
            try
            {
                if (Clipboard is { } clipboard) { await clipboard.SetTextAsync(picked); copied = true; }
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Diag.Log("Color picker clipboard: " + ex.GetType().Name); }
            ShowPeek(SwatchGlyph, picked, copied ? L10n.T("copied") : L10n.T("Clipboard busy, try again"), Dim, seconds: 4,
                glyphBrush: new SolidColorBrush(swatch).ToImmutable());
            return (picked, swatch);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_opened) ShowPeek(SwatchGlyph, L10n.T("Can't pick colors right now"), "", null);
            return (null, default);
        }
        finally { _picking = false; _picker = null; }
    }

    /// <summary>Reads the screen once and lets you click a pixel: its hex code and colour, or null when cancelled.</summary>
    async Task<(string? Hex, Color Color)> PickFromScreenAsync()
    {
        var screen = ChosenScreen() ?? Screens.Primary ?? (Screens.All.Count > 0 ? Screens.All[0] : null);
        if (screen == null || !_opened || !_settings.ColorPicker) return (null, default);
        var bounds = screen.Bounds;
        var shot = await _screen.CaptureAsync(bounds.X, bounds.Y, bounds.Width, bounds.Height);
        if (!_opened || !_settings.ColorPicker)
        {
            if (shot != null) Array.Clear(shot.Bgra);
            return (null, default);
        }
        if (shot == null || shot.Width <= 0 || shot.Height <= 0)
        {
            ShowPeek(SwatchGlyph, L10n.T("Can't pick colors right now"), "", null);
            return (null, default);
        }
        var picker = _picker = new ColorPickerWindow(shot, bounds, screen.Scaling);
        var done = new TaskCompletionSource<(string? Hex, Color Color)>(TaskCreationOptions.RunContinuationsAsynchronously);
        picker.Done += (hex, color) => done.TrySetResult((hex, color));
        picker.Show();
        return await done.Task;
    }
}
