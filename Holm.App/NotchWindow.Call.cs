// Modified for Holm Local by mschr703 (2026).
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using WinNotch;

namespace Holm.App;

/// <summary>
/// A call as a live activity: while Discord, Teams, Zoom, WhatsApp or a call in the browser uses the microphone,
/// the notch shows the app and how long the call runs, with a red mark when the microphone is muted; open, it has
/// a button to mute it. A pop-out says when the call ended. And the music pauses for it and plays on after, if
/// Holm paused it (the WPF app's MainWindow.Call.cs and MainWindow.CallPause.cs; CallPause and Calls linked).
/// </summary>
public sealed partial class NotchWindow
{
    const string PhoneGlyph = "", MutedMicGlyph = "", PausedGlyph = "";

    SensorUse? _call, _sideCall;
    string? _shownCallTime;
    readonly DispatcherTimer _callTick = new() { Interval = TimeSpan.FromSeconds(1) };
    readonly CallPause _callPause = new();

    readonly Grid _callView = new() { Margin = new Thickness(9, 0, 14, 0) };
    readonly Border _callLogoHost = new() { Width = 20, Height = 20, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _callMutedIcon = new()
    {
        Text = MutedMicGlyph, FontFamily = IconFont, FontSize = 12, Foreground = SensorInk(0xFFFF645A, 0xFFAF2100),
        VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0), IsVisible = false,
    };
    readonly TextBlock _callTime = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, Foreground = LiveIndicator, VerticalAlignment = VerticalAlignment.Center };

    readonly Grid _callRow = new() { Margin = new Thickness(2, 12, 2, 0), IsVisible = false, ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };
    readonly Border _callRowLogoHost = new() { Width = 28, Height = 28, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _callRowTitle = new() { FontSize = 13, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    readonly TextBlock _callRowTime = new() { FontSize = 12, Foreground = LiveIndicator, Margin = new Thickness(0, 1, 0, 0) };
    readonly NotchButton _callMuteBtn = NotchButton.Pill();

    void BuildCall()
    {
        _callView.Children.Add(_callLogoHost);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        right.Children.Add(_callMutedIcon);
        right.Children.Add(_callTime);
        _callView.Children.Add(right);
        MakeStatusRoom(_callView, right);
        _callView.Opacity = 0;
        _callView.IsHitTestVisible = false;
        _islandContent.Children.Add(_callView);

        _callRow.Children.Add(_callRowLogoHost);
        var texts = new StackPanel { Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        texts.Children.Add(_callRowTitle);
        texts.Children.Add(_callRowTime);
        Grid.SetColumn(texts, 1);
        _callRow.Children.Add(texts);
        _callMuteBtn.VerticalAlignment = VerticalAlignment.Center;
        _callMuteBtn.Click += () =>
        {
            bool muted = SelfTestFolder == null && _sensors.TryGetMicrophoneMute(out bool m) && m;
            if (SelfTestFolder == null) _sensors.SetMicrophoneMute(!muted);
            Diag.Log(muted ? "Microphone unmuted" : "Microphone muted");
        };
        Grid.SetColumn(_callMuteBtn, 2);
        _callRow.Children.Add(_callMuteBtn);
        _callTick.Tick += (_, _) => UpdateCallTime();
    }

    /// <summary>Called whenever the apps using the microphone or its mute change.</summary>
    void ShowCall()
    {
        var (call, side) = Calls.ForNotches(AllSensors, _settings.Calls, DiscordTabEnabled, _settings.DiscordDetached);
        if (side?.Key != _sideCall?.Key || side?.Since != _sideCall?.Since)
        {
            _sideCall = side;
            // End an expanded call at its current size. Collapsing first would
            // flash the compact timer and restart polling for the old channel.
            if (_sideOpen && side != null) SetSideOpen(false);
            else SyncDiscordNotch(callEnded: side == null);
        }
        bool voice = DiscordTabEnabled && call != null && Calls.IsDiscord(call.Key);
        if (call?.Key != _call?.Key || call?.Since != _call?.Since || voice != _voiceToolBtn.IsVisible)
        {
            var ended = _call;
            if (!_sideOpen) SyncVoiceTab(false);
            _call = call;
            _shownCallTime = null;
            if (call != null)
            {
                _callLogoHost.Child = CallLogo(call, 20);
                _callRowLogoHost.Child = CallLogo(call, 28);
                _callRowTitle.Text = L10n.Format(Calls.IsBrowser(call.Key) ? "Call in {0}" : "{0} call", call.Name);
            }
            else if (ended != null && _settings.Calls && !(side != null && Calls.IsDiscord(ended.Key)))
            {
                Diag.Log("Call ended");
                ShowPeek(PhoneGlyph, L10n.T("Call ended"), FormatTime(DateTime.UtcNow - ended.Since), Dim);
            }
            _callRow.IsVisible = call != null && !voice;
            RefreshToolBar();
            ApplyState(animate: true);
        }
        if (_call == null)
        {
            UpdateCallTime();
            return;
        }

        bool muted = SelfTestFolder == null && _sensors.TryGetMicrophoneMute(out bool m) && m;
        bool changed = _callMutedIcon.IsVisible != muted;
        _callMutedIcon.IsVisible = muted;
        _callMuteBtn.Label = muted ? L10n.T("Unmute") : L10n.T("Mute");
        _callMuteBtn.Rest = muted ? RedBrush : NotchButton.PillRest;
        ToolTip.SetTip(_callMuteBtn, muted ? L10n.T("Your microphone is muted for every app") : L10n.T("Mute your microphone for every app"));
        UpdateCallTime();
        if (changed && HasNotchStatus && _state == NotchState.Call) ApplyState(animate: true);
    }

    /// <summary>How long the call runs; the next tick comes right when the shown second changes.</summary>
    void UpdateCallTime()
    {
        var now = DateTime.UtcNow;
        if (_sideCall != null)
        {
            var duration = now - _sideCall.Since;
            if (duration < TimeSpan.Zero) duration = TimeSpan.Zero;
            _discordNotch?.SetDuration(FormatTime(duration));
            if (_call == null)
            {
                _callTime.Text = _callRowTime.Text = _callRowTitle.Text = "";
                ScheduleCallTick(duration);
                return;
            }
        }
        if (_call is not { } call)
        {
            _callTick.Stop();
            _callRowTitle.Text = _callTime.Text = _callRowTime.Text = "";
            return;
        }
        var elapsed = now - call.Since;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        string text = FormatTime(elapsed);
        if (text != _shownCallTime)
        {
            bool wider = text.Length > (_shownCallTime?.Length ?? 0);
            _shownCallTime = text;
            _callTime.Text = _callRowTime.Text = _voiceDuration.Text = text;
            if (wider && HasNotchStatus && _state == NotchState.Call) ApplyState(animate: true);
        }
        ScheduleCallTick(elapsed);
    }

    void ScheduleCallTick(TimeSpan elapsed)
    {
        _callTick.Interval = TimeSpan.FromMilliseconds(1000 - elapsed.TotalMilliseconds % 1000 + 15);
        if (!_callTick.IsEnabled) _callTick.Start();
    }

    Control CallLogo(SensorUse call, double size)
    {
        if (DiscordTabEnabled && Calls.IsDiscord(call.Key)) return DiscordNoticeCard.Badge(size);
        return PhoneLogo(size);
    }

    static Control PhoneLogo(double size) => new Border
    {
        Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), Background = LiveIndicator,
        Child = new TextBlock
        {
            Text = PhoneGlyph, FontFamily = IconFont, FontSize = size * 0.5, Foreground = Look.InkOn(LiveIndicator),
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        },
    };

    /// <summary>Whenever the call or the music changes. Works whether or not the call shows in the notch.</summary>
    void UpdateCallPause()
    {
        if (!_opened || SelfTestFolder != null || !_settings.MediaControls || !_settings.PauseForCalls) { _callPause.Reset(); return; }
        var call = Calls.Current(AllSensors);
        string player = _info?.AppId is { Length: > 0 } id ? id : _info?.App ?? "";
        _callPause.Update(call?.Key, _info?.IsPlaying == true, player, out bool pause, out bool resume);
        if (pause)
        {
            Diag.Log("Music paused for a call");
            _media.Pause();
            ShowPeek(PausedGlyph, L10n.T("Music paused for the call"), "", null);
        }
        else if (resume)
        {
            Diag.Log("Music resumed after the call");
            _media.Play();
        }
    }
}
