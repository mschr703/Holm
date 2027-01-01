// Modified for Holm Local by mschr703 (2026).
using System;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Holm.App.Controls;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    readonly IDiscordCallPlatform? _discordCall;
    bool DiscordTabEnabled => _settings.DiscordCallOverlay && (_discordCall != null || SelfTestFolder != null);
    bool DiscordTabAvailable => DiscordTabEnabled && !_settings.DiscordDetached && _call != null && Calls.IsDiscord(_call.Key);

    readonly Border _voiceHost = new() { IsVisible = false };
    readonly StackPanel _voicePage = new() { Spacing = 16, Margin = new Thickness(0, 0, 0, 2) };
    readonly Border _voiceWash = new() { IsVisible = false, IsHitTestVisible = false };
    readonly UniformGrid _voicePeople = new() { Columns = 4 };
    readonly ScrollViewer _voiceScroller = new()
    {
        MaxHeight = 186, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
    };
    readonly StackPanel _voiceFallback = new() { Spacing = 5, Height = 90, HorizontalAlignment = HorizontalAlignment.Center };
    readonly StackPanel _voiceFallbackHeader = new()
    {
        Orientation = Orientation.Horizontal, Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center,
        Margin = new Thickness(0, 10, 0, 3),
    };
    readonly TextBlock _voiceDuration = new() { FontSize = 14, Foreground = LiveIndicator, VerticalAlignment = VerticalAlignment.Center };
    readonly TextBlock _voiceMicText = VoiceCaption(), _voiceAudioText = VoiceCaption();
    readonly TextBlock _voiceMicIcon = VoiceSymbol(), _voiceAudioIcon = VoiceSymbol();
    NotchButton _voiceToolBtn = null!, _voiceMic = null!, _voiceAudio = null!;

    static TextBlock VoiceCaption() => new()
    {
        FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Look.Ink,
    };

    static TextBlock VoiceSymbol() => new()
    {
        FontFamily = IconFont, FontSize = 17, Foreground = Look.Ink, VerticalAlignment = VerticalAlignment.Center,
    };

    static void PaintVoiceWash(Border surface)
    {
        bool light = Designs.Contrast(Look.Current.Ink, 0xFF000000) < 4.5;
        surface.Background = new LinearGradientBrush
        {
            StartPoint = new(0, 0, RelativeUnit.Relative), EndPoint = new(1, 0, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.FromUInt32(light ? 0xFFE1D5FF : 0xFF7852B9), 0),
                new GradientStop(Color.FromUInt32(light ? 0xFFE4DEFA : 0xFF54468B), 0.41),
                new GradientStop(Color.FromUInt32(light ? 0xFFC9EFEB : 0xFF226371), 0.83),
                new GradientStop(Color.FromUInt32(light ? 0xFFA8E9D9 : 0xFF157566), 1),
            },
        }.ToImmutable();
        surface.Child = new Border
        {
            Background = light
                ? Look.VerticalGradient((0xFFF9F8FF, 0), (0xB8F8FAFC, 0.35), (0x00F8FAFC, 1))
                : Look.VerticalGradient((0xFF0D0D18, 0), (0xCF101123, 0.25), (0x6011112C, 0.63), (0x00121026, 1)),
        };
    }

    Control BuildVoiceTab()
    {
        PaintVoiceWash(_voiceWash);
        _voiceScroller.Content = _voicePeople;
        _voicePage.Children.Add(_voiceScroller);

        var title = VoiceCaption();
        title.Text = "Discord";
        title.FontSize = 16;
        _voiceFallbackHeader.Children.AddRange([DiscordNoticeCard.Badge(34), title, _voiceDuration]);
        _voiceFallback.Children.Add(_voiceFallbackHeader);
        _voiceFallback.Children.Add(new TextBlock
        {
            Text = L10n.T("No visible participant list in Discord"), FontSize = 13, Foreground = Look.InkA(0xD5),
            TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
        });
        _voicePage.Children.Add(_voiceFallback);

        NotchButton ActionButton(TextBlock icon, TextBlock caption, DiscordControl control)
        {
            var content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { icon, caption } };
            var button = new NotchButton(new Viewbox { Child = content, StretchDirection = StretchDirection.DownOnly }, 0.97)
            {
                Height = 42, Padding = new Thickness(10, 0), CornerRadius = new CornerRadius(21),
            };
            ToolTip.SetShowOnDisabled(button, true);
            button.Click += () => RequestVoiceAction(control);
            return button;
        }
        var actions = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        _voiceMic = ActionButton(_voiceMicIcon, _voiceMicText, DiscordControl.Microphone);
        _voiceAudio = ActionButton(_voiceAudioIcon, _voiceAudioText, DiscordControl.Audio);
        Grid.SetColumn(_voiceAudio, 2);
        actions.Children.Add(_voiceMic);
        actions.Children.Add(_voiceAudio);
        _voicePage.Children.Add(actions);
        // The scroll viewer can finish measuring after the participant list changes.
        // Resize the detached window once the new rows have actually been arranged.
        _voicePage.SizeChanged += (_, _) =>
        {
            if (_sideOpen) Dispatcher.UIThread.Post(() =>
            {
                if (_sideOpen) SyncDiscordNotch();
            }, DispatcherPriority.Loaded);
        };
        _voiceHost.Child = _voicePage;
        return _voiceHost;
    }

    static Control VoiceAvatar(VoiceParticipant person)
    {
        // Initials stay local. Keep a combining sequence or emoji together.
        var initial = StringInfo.GetNextTextElement(person.Name).ToUpperInvariant();
        uint hue = 0;
        foreach (var ch in person.Name) hue = unchecked(hue * 31 + ch);
        var colors = (hue % 6) switch
        {
            0 => (0xFFB098FF, 0xFF5743AE),
            1 => (0xFF55C6CA, 0xFF136282),
            2 => (0xFFFF9E79, 0xFFAA354B),
            3 => (0xFFED91C7, 0xFF833D88),
            4 => (0xFF8FBAFF, 0xFF3454A6),
            _ => (0xFFF6C77C, 0xFFA95134),
        };
        var circle = new Border
        {
            Width = 48, Height = 48, CornerRadius = new CornerRadius(24),
            Background = Look.VerticalGradient((colors.Item1, 0), (colors.Item2, 1)),
            Child = new TextBlock
            {
                Text = initial, FontSize = 22, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                MaxLines = 1, MaxWidth = 36,
            },
        };
        var ring = new Border
        {
            Width = 56, Height = 56, CornerRadius = new CornerRadius(28),
            BorderBrush = person.Speaking ? Look.Brush(Designs.Contrast(Look.Current.Ink, 0xFF000000) < 4.5
                ? 0xFF038447 : 0xFF58F5A0) : Brushes.Transparent,
            BorderThickness = new Thickness(2.5), Child = circle,
        };
        var avatar = new Border
        {
            Width = 64, Height = 64, CornerRadius = new CornerRadius(32), HorizontalAlignment = HorizontalAlignment.Center,
            Background = person.Speaking ? Look.Brush(0x4457F5A0) : Brushes.Transparent, Child = ring,
        };
        var label = new TextBlock
        {
            Text = person.Name, TextAlignment = TextAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis,
            FontSize = 13, FontWeight = person.Speaking ? FontWeight.Bold : FontWeight.Medium,
            Foreground = person.Speaking ? Look.Ink : Look.InkA(0xD1), Margin = new Thickness(4, 2, 4, 7), MaxLines = 1,
        };
        if (person.Speaking) AutomationProperties.SetName(label, L10n.Format("{0} is speaking", person.Name));
        return new StackPanel { Children = { avatar, label } };
    }

    DiscordCallSnapshot _voiceState = DiscordCallSnapshot.Empty;
    CancellationTokenSource? _voiceSession;
    record VoiceAction(DiscordControl Control, bool Expected, long Expires);
    VoiceAction? _voiceAction;
    TaskCompletionSource? _voiceWake;

    void RenderVoice(DiscordCallSnapshot view)
    {
        if (!_voiceState.People.SequenceEqual(view.People))
        {
            _voicePeople.Children.Clear();
            _voicePeople.Columns = Math.Clamp(view.People.Count, 1, 4);
            foreach (var person in view.People) _voicePeople.Children.Add(VoiceAvatar(person));
        }
        _voiceState = view;
        _voiceScroller.IsVisible = view.People.Count != 0;
        _voiceFallback.IsVisible = !_voiceScroller.IsVisible;
        bool muted = view.Muted == true, deaf = view.Deafened == true;
        _voiceMicText.Text = muted ? L10n.T("Unmute") : L10n.T("Mute");
        _voiceAudioText.Text = deaf ? L10n.T("Undeafen") : L10n.T("Deafen");
        _voiceMicIcon.Text = muted ? MutedMicGlyph : MicGlyph;
        _voiceAudioIcon.Text = "\uE7F6";
        void State(NotchButton button, bool active, bool enabled, string tip)
        {
            button.Rest = active ? Look.Brush(Designs.Contrast(Look.Current.Ink, 0xFF000000) < 4.5
                ? 0x4ACE3258 : 0x99BC3056) : Look.InkA(0x27);
            button.IsEnabled = enabled && _voiceAction == null;
            button.Child!.Opacity = button.IsEnabled ? 1 : 0.65;
            AutomationProperties.SetName(button, tip);
            ToolTip.SetTip(button, tip);
        }
        State(_voiceMic, muted, view.Muted.HasValue && !deaf, deaf ? L10n.T("Restore Discord audio first") :
            !view.Muted.HasValue ? L10n.T("In Discord, press Ctrl+Shift+M to toggle the microphone") :
            muted ? L10n.T("Unmute in Discord") : L10n.T("Mute in Discord"));
        State(_voiceAudio, deaf, view.Deafened.HasValue, !view.Deafened.HasValue ?
            L10n.T("In Discord, press Ctrl+Shift+D to toggle audio") :
            deaf ? L10n.T("Restore audio in Discord") : L10n.T("Mute audio and microphone in Discord"));
    }

    // Both layouts share one session. Leaving the call view or switching calls
    // drops all names and cancels queued input.
    bool _voiceOpen;

    void SyncVoiceTab(bool visible)
    {
        if (_voiceOpen == visible) return;
        _voiceOpen = visible;
        _voiceWash.IsVisible = visible && !_sideOpen;
        _voiceSession?.Cancel();
        _voiceSession = null;
        _voiceAction = null;
        _voiceWake = null;
        _voiceScroller.Offset = default;
        RenderVoice(DiscordCallSnapshot.Empty);
        var voice = _sideOpen ? _sideCall : _call;
        if (!visible || SelfTestFolder != null || _discordCall == null || voice == null) return;
        _voiceSession = new CancellationTokenSource();
        _ = PollVoiceAsync(_discordCall, voice.Key, _voiceSession);
    }

    void RequestVoiceAction(DiscordControl control)
    {
        if (_voiceSession == null || _voiceAction != null || !_voiceOpen || !DiscordTabEnabled ||
            (_sideOpen ? _sideCall == null : !DiscordTabAvailable)) return;
        var state = control == DiscordControl.Microphone ? _voiceState.Muted : _voiceState.Deafened;
        if (!state.HasValue || (control == DiscordControl.Microphone && _voiceState.Deafened == true)) return;
        _voiceAction = new(control, state.Value, Environment.TickCount64 + 1500);
        _voiceMic.IsEnabled = _voiceAudio.IsEnabled = false;
        _voiceWake?.TrySetResult();
    }

    // Read and invoke serially on an MTA worker. A slow accessibility provider
    // must not freeze the notch or turn an old click into a later toggle.
    async Task PollVoiceAsync(IDiscordCallPlatform platform, string app, CancellationTokenSource session)
    {
        var token = session.Token;
        try
        {
            while (!token.IsCancellationRequested)
            {
                var action = _voiceAction;
                if (action != null)
                {
                    long remaining = action.Expires - Environment.TickCount64;
                    if (remaining > 0)
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(TimeSpan.FromMilliseconds(remaining));
                        var clickToken = timeout.Token;
                        try
                        {
                            await Task.Run(() => platform.TryToggle(app, action.Control, action.Expected, clickToken), clickToken)
                                .WaitAsync(clickToken);
                        }
                        catch (OperationCanceledException) when (!token.IsCancellationRequested) { }
                    }
                    token.ThrowIfCancellationRequested();
                    _voiceAction = null;
                }
                DiscordCallSnapshot view;
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    var readToken = timeout.Token;
                    try { view = await Task.Run(() => platform.Read(app, readToken), readToken).WaitAsync(readToken); }
                    catch (OperationCanceledException) when (!token.IsCancellationRequested) { view = DiscordCallSnapshot.Empty; }
                }
                token.ThrowIfCancellationRequested();
                bool resize = view.People.Count != _voiceState.People.Count;
                if (action != null || view.Muted != _voiceState.Muted || view.Deafened != _voiceState.Deafened ||
                    !_voiceState.People.SequenceEqual(view.People))
                {
                    RenderVoice(view);
                    if (resize)
                    {
                        if (_sideOpen) SyncDiscordNotch();
                        else ApplyState(animate: true);
                    }
                }
                if (_voiceAction != null) continue;
                _voiceWake = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                int pause = view.People.Count == 0 ? (view.Muted.HasValue ? 1000 : 2000) : 650;
                await Task.WhenAny(_voiceWake.Task, Task.Delay(pause, token));
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        finally
        {
            if (_voiceSession == session) _voiceSession = null;
            session.Dispose();
        }
    }
}
