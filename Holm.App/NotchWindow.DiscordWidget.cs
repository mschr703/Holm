// Modified for Holm Local by mschr703 (2027).
using System;
using System.Collections.Generic;
using System.Linq;
using Holm.Platform;

namespace Holm.App;

public sealed partial class NotchWindow
{
    bool _voiceBackground;
    IDiscordVoiceOverlay? _voiceWidget;
    DiscordChannel? _widgetChannel, _manualWidget;
    IReadOnlyList<VoiceParticipant> _widgetPeople = [], _localPeople = [];

    // A manually pasted widget is specific to the connected channel. Never export its IDs.
    void BindVoiceWidget(string label, string key) => _manualWidget = new(label, key);

    void ForgetVoiceWidget()
    {
        _manualWidget = null;
        StopVoiceWidget();
    }

    void StopVoiceWidget()
    {
        var old = _voiceWidget;
        _voiceWidget = null;
        _widgetChannel = null;
        _widgetPeople = _localPeople = [];
        old?.Dispose();
    }

    void FollowVoiceWidget(DiscordChannel? current, IReadOnlyList<VoiceParticipant> local)
    {
        if (current is { Key: null } && _manualWidget?.Label == current.Label) current = _manualWidget;
        if (current?.Key == null || _discordCall == null || SelfTestFolder != null)
        {
            StopVoiceWidget();
            return;
        }
        if (_widgetChannel == current)
        {
            _localPeople = local;
            return;
        }
        StopVoiceWidget();
        _widgetChannel = current;
        _localPeople = local;
        IDiscordVoiceOverlay? widget = null;
        widget = _discordCall.CreateOverlay(_settings.DiscordProfilePictures, people =>
        {
            if (widget == null || _voiceWidget != widget || _voiceSource == null || !_voiceBackground ||
                !_settings.DiscordBackground || !_settings.DiscordCallOverlay) return;
            _widgetPeople = people.Select(person =>
            {
                if (person.AvatarBgra != null || !_settings.DiscordProfilePictures ||
                    people.Count(p => p.Name == person.Name) != 1) return person;
                // While a newly joined person's image loads, keep a known, unambiguous
                // portrait. Never transfer a previous speaking flag to the new snapshot.
                var previous = _localPeople.Where(p => p.Name == person.Name).Take(2).ToArray();
                return previous.Length == 1 ? person with { AvatarBgra = previous[0].AvatarBgra } : person;
            }).ToArray();
            var roster = people.Count == 0 ? _localPeople : _widgetPeople;
            if (_voiceState.People.SequenceEqual(roster)) return;
            var view = _voiceState with { People = roster };
            if (_voiceOpen)
            {
                bool resize = roster.Count != _voiceState.People.Count;
                RenderVoice(view);
                if (resize)
                {
                    if (_sideOpen) SyncDiscordNotch();
                    else ApplyState(animate: true);
                }
            }
            else if (CompactVoice)
            {
                _voiceState = view;
                SyncDiscordNotch();
            }
        });
        _voiceWidget = widget;
        widget?.Start(current.Key);
    }
}
