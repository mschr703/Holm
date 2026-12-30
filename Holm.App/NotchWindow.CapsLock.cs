// Modified for Holm Local by mschr703 (2026).
using Avalonia.Threading;
using Holm.Platform;

namespace Holm.App;

/// <summary>A moment in the notch when Caps Lock goes on or off (the WPF app's MainWindow.CapsLock.cs).</summary>
public sealed partial class NotchWindow
{
    ICapsLockPlatform _capsLock = null!;

    void InitCapsLock(IPlatformServices platform)
    {
        _capsLock = platform.CapsLock;
        _capsLock.Changed += on => Dispatcher.UIThread.Post(() => ShowCapsLock(on));
    }

    void StartCapsLock()
    {
        _capsLock.Stop();
        if (_opened && SelfTestFolder == null && _settings.CapsLock) _capsLock.Start();
    }

    void ShowCapsLock(bool on)
    {
        if (!_opened || !_settings.CapsLock) return;
        ShowPeek(null, on ? L10n.T("Caps Lock on") : L10n.T("Caps Lock off"), on ? "ABC" : "abc", on ? TimerOrange : Dim, seconds: on ? 2 : 1.5);
    }
}
