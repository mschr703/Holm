// Modified for Holm Local by mschr703 (2027).
using System;
using System.Threading;
using System.Threading.Tasks;
using Holm.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    sealed class VoiceActionProbe : IDiscordCallPlatform
    {
        internal readonly TaskCompletionSource Reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal int Attempts;
        bool _first = true, _interrupted, _muted;

        public DiscordCallSnapshot Read(string app, CancellationToken token)
        {
            if (_first)
            {
                _first = false;
                Reading.TrySetResult();
                _interrupted = token.WaitHandle.WaitOne(TimeSpan.FromSeconds(4));
                token.ThrowIfCancellationRequested();
            }
            return new([], _muted, false);
        }

        public bool TryToggle(string app, DiscordControl control, bool expected, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (++Attempts == 3) throw new InvalidOperationException("Simulated unavailable provider.");
            if (Attempts != 1 || !_interrupted || control != DiscordControl.Microphone || expected != _muted)
                return false;
            _muted = true;
            return true;
        }
    }

    async Task CheckVoiceActionsAsync()
    {
        if (SelfTestFolder == null || !AppSettings.ReadOnly || !_sideOpen || !_voiceOpen || _voiceSession != null)
            throw new InvalidOperationException("Expected an isolated, open test call.");

        RenderVoice(new([], false, false));
        var probe = new VoiceActionProbe();
        _voiceSession = new CancellationTokenSource();
        var polling = PollVoiceAsync(probe, "Discord", _voiceSession);
        try
        {
            await probe.Reading.Task.WaitAsync(TimeSpan.FromSeconds(5));
            for (int step = 1; step <= 4; step++)
            {
                RequestVoiceAction(DiscordControl.Microphone);
                if (_voiceAction == null || _voiceMic.IsEnabled || _voiceAudio.IsEnabled)
                    throw new InvalidOperationException("Call controls did not lock during a click.");
                if (step == 4) _voiceAction = _voiceAction with { Expires = Environment.TickCount64 - 1 };
                long deadline = Environment.TickCount64 + 5000;
                while (!_voiceMic.IsEnabled && Environment.TickCount64 < deadline) await Task.Delay(20);
                if (!_voiceMic.IsEnabled || !_voiceAudio.IsEnabled || _voiceState.Muted != true ||
                    _voiceFailure.IsVisible != (step != 1) || probe.Attempts != Math.Min(step, 3))
                    throw new InvalidOperationException($"Unexpected call control state after click {step}.");
            }
            // Closing the view before the continuation runs must discard this last click.
            RequestVoiceAction(DiscordControl.Audio);
        }
        finally
        {
            SetSideOpen(false);
            await polling.WaitAsync(TimeSpan.FromSeconds(5));
        }
        if (probe.Attempts != 3 || _voiceFailure.IsVisible || _voiceAction != null || _voiceSession != null)
            throw new InvalidOperationException("Call control state survived closing the view.");
    }
}
