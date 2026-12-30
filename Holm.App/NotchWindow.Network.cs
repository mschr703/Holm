using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    HubView BuildNetworkPage()
    {
        NetworkPage? page = null;
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var body = new Border { Margin = new Thickness(0, 12, 0, 0) };
        Grid.SetRow(body, 1);
        var toggle = OptionRow("network-tools", L10n.T("Network details"),
            L10n.T("Read the current connection while this page is open. Start sends test traffic to Cloudflare and can use around 600 MB."),
            () => _settings.NetworkTools, on =>
            {
                bool saved = _settings.ChangeSwitch(_settings.NetworkTools, on, v => _settings.NetworkTools = v);
                if (saved || !on) { Rebuild(); RefreshQuickActions(); ApplyState(animate: true); }
                if (!saved) UnsavedExtra(on);
            });
        grid.Children.Add(OptionCard(toggle));
        grid.Children.Add(body);
        Rebuild();
        return new ExtrasView(() => page?.Detach()) { Child = grid };

        void Rebuild()
        {
            page?.Detach();
            page = _settings.NetworkTools ? new NetworkPage(CurrentNetwork, CopyValueAsync, SelfTestFolder != null) : null;
            body.Child = page;
        }

        NetworkLink? CurrentNetwork()
        {
            try
            {
                if (!_settings.NetworkTools || SelfTestFolder != null || _connectivity.CurrentLink() is not { } link) return null;
                return new NetworkLink(link.IsWifi, link.Ssid, link.SignalBars, link.LinkBitsPerSecond,
                    Guid.TryParse(link.AdapterId, out var id) ? id : null);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
        }

        async Task<bool> CopyValueAsync(string value)
        {
            if (!_settings.NetworkTools || SelfTestFolder != null || Clipboard is not { } clipboard) return false;
            try { await clipboard.SetTextAsync(value); return true; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
        }
    }
}
