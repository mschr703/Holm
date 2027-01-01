// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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
    readonly TextBlock _voiceFailure = new()
    {
        IsVisible = false, IsHitTestVisible = false, FontSize = 11, Foreground = Look.Ink,
        Text = L10n.T("Check the control in Discord"), TextTrimming = TextTrimming.CharacterEllipsis,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top,
    };
    readonly DispatcherTimer _voiceFeedback = new() { Interval = TimeSpan.FromSeconds(2) };
    NotchButton _voiceToolBtn = null!, _voiceMic = null!, _voiceAudio = null!;

    static TextBlock VoiceCaption() => new()
    {
        FontSize = 14, FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center, Foreground = Look.Ink,
    };

    static TextBlock VoiceSymbol() => new()
    {
        FontFamily = IconFont, FontSize = 17, Foreground = Look.Ink, VerticalAlignment = VerticalAlignment.Center,
    };

    Control BuildVoiceTab()
    {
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
        // Use the gap above the buttons so feedback never moves the next click target.
        _voiceFailure.Margin = new Thickness(0, -_voicePage.Spacing, 0, 0);
        Grid.SetColumnSpan(_voiceFailure, 3);
        actions.Children.Add(_voiceFailure);
        _voiceFeedback.Tick += (_, _) => VoiceFailure(false);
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

    // The provider supplies only a tiny, already-decoded square. The circular border
    // clips the image brush and owns its bitmap only while attached to a window.
    sealed class VoiceFace(string? avatarBgra) : Border
    {
        const int Side = VoiceParticipant.AvatarSize, Stride = Side * 4, Bytes = Stride * Side;
        WriteableBitmap? _picture;
        IBrush? _initialFill;

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (_picture != null || avatarBgra == null || avatarBgra.Length != (Bytes + 2) / 3 * 4) return;
            var pixels = new byte[Bytes];
            if (!Convert.TryFromBase64String(avatarBgra, pixels, out int count) || count != Bytes) return;
            try
            {
                _picture = new WriteableBitmap(new PixelSize(Side, Side), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                using (var buffer = _picture.Lock())
                {
                    for (int y = 0; y < Side; y++)
                        Marshal.Copy(pixels, y * Stride, buffer.Address + y * buffer.RowBytes, Stride);
                }
                _initialFill = Background;
                Background = new ImageBrush(_picture) { Stretch = Stretch.UniformToFill };
                Child!.IsVisible = false;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { ReleasePicture(); }
        }

        protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
        {
            ReleasePicture();
            base.OnDetachedFromVisualTree(e);
        }

        void ReleasePicture()
        {
            if (_picture == null) return;
            if (_initialFill != null) Background = _initialFill;
            Child!.IsVisible = true;
            _picture.Dispose();
            _picture = null;
        }
    }

    // Keep unchanged portraits attached when a different person starts speaking.
    static void SetVoiceAvatars(Panel panel, IReadOnlyList<VoiceParticipant> people, bool compact)
    {
        var row = panel.Children;
        while (row.Count > people.Count) row.RemoveAt(row.Count - 1);
        for (int i = 0; i < people.Count; i++)
        {
            var person = people[i];
            if (i < row.Count && Equals(row[i].Tag, person)) continue;
            var avatar = VoiceAvatar(person, compact);
            avatar.Tag = person;
            if (i == row.Count) row.Add(avatar);
            else row[i] = avatar;
        }
    }

    static Control VoiceAvatar(VoiceParticipant person, bool compact)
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
        double diameter = compact ? 20 : 48;
        double ringSize = compact ? 26 : 56;
        double size = compact ? 28 : 64;
        bool light = Designs.Contrast(Look.Current.Ink, 0xFF000000) < 4.5;
        var circle = new VoiceFace(person.AvatarBgra)
        {
            Width = diameter, Height = diameter, CornerRadius = new CornerRadius(diameter / 2),
            Background = Look.VerticalGradient((colors.Item1, 0), (colors.Item2, 1)),
            Child = new TextBlock
            {
                Text = initial, FontSize = compact ? 10.5 : 22, FontWeight = FontWeight.SemiBold, Foreground = Brushes.White,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                MaxLines = 1, MaxWidth = compact ? 16 : 36,
            },
        };
        var ring = new Border
        {
            Width = ringSize, Height = ringSize, CornerRadius = new CornerRadius(ringSize / 2),
            BorderBrush = person.Speaking ? Look.Brush(light ? 0xFF038447 : 0xFF58F5A0) : null,
            BorderThickness = new Thickness(person.Speaking ? (compact ? 2 : 2.5) : 0), Child = circle,
        };
        var avatar = new Border
        {
            Width = size, Height = size, CornerRadius = new CornerRadius(size / 2), HorizontalAlignment = HorizontalAlignment.Center,
            Background = person.Speaking ? Look.Brush(0x4457F5A0) : Brushes.Transparent, Child = ring,
        };
        if (compact)
        {
            AutomationProperties.SetName(avatar, person.Speaking ? L10n.Format("{0} is speaking", person.Name) : person.Name);
            return avatar;
        }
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
    CancellationTokenSource? _voiceSession, _voiceRead;
    record VoiceAction(DiscordControl Control, bool Expected, long Expires);
    VoiceAction? _voiceAction;
    TaskCompletionSource? _voiceWake;

    void RenderVoice(DiscordCallSnapshot view)
    {
        if (!_voiceState.People.SequenceEqual(view.People))
        {
            _voicePeople.Columns = Math.Clamp(view.People.Count, 1, 4);
            SetVoiceAvatars(_voicePeople, view.People, compact: false);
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

    // The full panel owns the controls. Only an explicit compact opt-in keeps
    // the roster visible when the pointer leaves the separate notch.
    bool _voiceOpen;
    SensorUse? _voiceSource;
    IDiscordCallPlatform? _voicePictures;
    bool CompactVoice => CanShowSide && DiscordTabEnabled && _settings.DiscordCompactParticipants &&
        _discordNotch is { FinishingFold: false } && !_sideOpen && _sideCall != null && _sideNotice == null;

    void SyncVoiceTab(bool visible)
    {
        var voice = visible ? (_sideOpen ? _sideCall : _call) : CompactVoice ? _sideCall : null;
        bool pictures = voice != null && _settings.DiscordProfilePictures && SelfTestFolder == null && _discordCall != null;
        bool background = voice != null && _settings.DiscordBackground && SelfTestFolder == null && _discordCall != null;
        bool sameCall = _voiceSource == voice && pictures == (_voicePictures != null) && background == _voiceBackground;
        if (_voiceOpen == visible && sameCall) return;
        var keep = voice != null && sameCall ? _voiceState.People : null;
        if (!sameCall)
        {
            StopVoiceWidget();
            _voiceBackground = background;
            _voicePictures = pictures ? _discordCall!.WithProfilePictures() : null;
        }
        _voiceOpen = visible;
        _voiceSource = voice;
        _voiceSession?.Cancel();
        _voiceSession = null;
        _voiceRead = null;
        _voiceAction = null;
        _voiceWake = null;
        VoiceFailure(false);
        _voiceScroller.Offset = default;
        RenderVoice(DiscordCallSnapshot.Empty);
        if (keep is { Count: > 0 })
        {
            var roster = new DiscordCallSnapshot(keep, null, null);
            if (visible) RenderVoice(roster);
            else _voiceState = roster;
        }
        if (SelfTestFolder != null || _discordCall == null || voice == null) return;
        _voiceSession = new CancellationTokenSource();
        _ = PollVoiceAsync(_voicePictures ?? _discordCall, voice.Key, _voiceSession);
    }

    void VoiceFailure(bool show)
    {
        _voiceFeedback.Stop();
        _voiceFailure.IsVisible = show;
        if (show) _voiceFeedback.Start();
    }

    void RequestVoiceAction(DiscordControl control)
    {
        if (_voiceSession == null || _voiceAction != null || !_voiceOpen || !DiscordTabEnabled ||
            (_sideOpen ? _sideCall == null : !DiscordTabAvailable)) return;
        var state = control == DiscordControl.Microphone ? _voiceState.Muted : _voiceState.Deafened;
        if (!state.HasValue || (control == DiscordControl.Microphone && _voiceState.Deafened == true)) return;
        VoiceFailure(false);
        _voiceAction = new(control, state.Value, Environment.TickCount64 + 1500);
        _voiceMic.IsEnabled = _voiceAudio.IsEnabled = false;
        _voiceRead?.Cancel();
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
                    bool sent = false;
                    long remaining = action.Expires - Environment.TickCount64;
                    if (remaining > 0)
                    {
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(TimeSpan.FromMilliseconds(remaining));
                        var clickToken = timeout.Token;
                        try
                        {
                            sent = await Task.Run(() => Environment.TickCount64 < action.Expires &&
                                platform.TryToggle(app, action.Control, action.Expected, clickToken), clickToken)
                                .WaitAsync(clickToken);
                        }
                        catch (Exception ex) when (ex is not OutOfMemoryException) { } // Timeout or provider disappeared.
                    }
                    token.ThrowIfCancellationRequested();
                    _voiceAction = null;
                    if (!sent) VoiceFailure(true);
                }
                DiscordCallSnapshot view;
                bool compact = !_voiceOpen;
                bool background = _voiceBackground;
                DiscordChannel? channel = null;
                using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token))
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));
                    // A click interrupts the optional participant scan. Wait for the worker to
                    // release the provider before invoking, unless the whole read times out.
                    using var read = _voiceRead = CancellationTokenSource.CreateLinkedTokenSource(timeout.Token);
                    var readToken = read.Token;
                    try
                    {
                        var result = await Task.Run(() =>
                        {
                            var local = compact
                                ? new DiscordCallSnapshot(platform.ReadPeople(app, readToken), null, null)
                                : platform.Read(app, readToken);
                            var connection = background && !readToken.IsCancellationRequested
                                ? platform.ReadChannel(app, readToken) : null;
                            return (local, connection);
                        }, readToken).WaitAsync(timeout.Token);
                        (view, channel) = result;
                    }
                    catch (Exception ex) when (ex is not OutOfMemoryException) { view = DiscordCallSnapshot.Empty; }
                    finally { if (_voiceRead == read) _voiceRead = null; }
                }
                token.ThrowIfCancellationRequested();
                if (_voiceAction != null) continue;
                if (background)
                {
                    FollowVoiceWidget(channel, view.People);
                    if (_widgetPeople.Count > 0) view = view with { People = _widgetPeople };
                }
                if (compact)
                {
                    if (!_voiceState.People.SequenceEqual(view.People))
                    {
                        _voiceState = view;
                        SyncDiscordNotch();
                    }
                    await Task.Delay(view.People.Count == 0 ? 2400 : 850, token);
                    continue;
                }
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
