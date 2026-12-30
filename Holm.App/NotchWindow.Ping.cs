using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    readonly StackPanel _pingPanel = new() { IsVisible = false, Margin = new Thickness(0, 7, 0, 0), Spacing = 6 };
    readonly TextBox _pingPass = NotchTextBox();
    readonly TextBlock _pingCode = new() { FontSize = 19, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
    readonly TextBlock _pingHint = new() { FontSize = 11, Foreground = Dim, TextWrapping = TextWrapping.Wrap };
    readonly DispatcherTimer _pingTick = new() { Interval = TimeSpan.FromMilliseconds(250) };
    PingRegistration? _pingRegistration;
    long _hidePingAt, _retryPingAt;
    int _pingVersion, _pingFailures;

    void BuildPing()
    {
        _pingPass.MaxLength = 256;
        _pingPass.PasswordChar = '•';
        _pingPass.IsUndoEnabled = false;
        _pingPass.PlaceholderText = L10n.T("PingID passphrase");
        AutomationProperties.SetName(_pingPass, L10n.T("PingID passphrase"));
        _pingPass.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            _ = UnlockPingAsync();
        };
        AllowTyping(_pingPass);
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var unlock = QuickButton(L10n.T("Unlock"), () => _ = UnlockPingAsync());
        Grid.SetColumn(unlock, 1);
        form.Children.Add(_pingPass);
        form.Children.Add(unlock);
        _pingPanel.Children.Add(form);
        _pingPanel.Children.Add(_pingCode);
        _pingPanel.Children.Add(_pingHint);
        _quick.Children.Add(_pingPanel);
        _pingTick.Tick += (_, _) => RefreshPing();
    }

    void TogglePing()
    {
        if (!_settings.PingAuthenticator) return;
        if (_settings.EncryptedPing == null) { ShowHub("ping"); return; }
        bool show = !_pingPanel.IsVisible;
        CloseQuickActions();
        _pingPanel.IsVisible = show;
        _pingPanel.Children[0].IsVisible = true;
        _pingCode.IsVisible = _pingHint.IsVisible = false;
        ApplyState(animate: true);
        if (show) BeginTyping(_pingPass, untouched: true);
    }

    void LockPing()
    {
        _pingVersion++;
        _pingTick.Stop();
        _pingRegistration?.Dispose();
        _pingRegistration = null;
        if (_pingPanel.IsVisible) EndTyping();
        _pingPass.Text = _pingCode.Text = _pingHint.Text = "";
        _pingPass.IsEnabled = true;
        _pingPanel.IsVisible = false;
    }

    async Task UnlockPingAsync()
    {
        if (!_pingPanel.IsVisible || !_pingPass.IsEnabled || _pingRegistration != null ||
            !_settings.PingAuthenticator || _settings.EncryptedPing is not { } encrypted) return;
        string phrase = _pingPass.Text ?? "";
        _pingPass.Text = "";
        if (_retryPingAt > Environment.TickCount64)
        {
            _pingHint.Text = L10n.Format("Too many attempts. Try again in {0}s.", (_retryPingAt - Environment.TickCount64) / 1000 + 1);
            _pingHint.IsVisible = true;
            ApplyState(animate: false);
            return;
        }
        int version = ++_pingVersion;
        _pingPass.IsEnabled = false;
        var entry = await Task.Run(() => PingRegistration.Unlock(encrypted, phrase));
        if (!_opened || !_hovered || !_pingPanel.IsVisible || version != _pingVersion || !_settings.PingAuthenticator ||
            encrypted != _settings.EncryptedPing)
        {
            entry?.Dispose();
            return;
        }
        _pingPass.IsEnabled = true;
        _pingHint.IsVisible = true;
        if (entry == null)
        {
            _retryPingAt = Environment.TickCount64 + (long)SettingsLock.RetryDelay(++_pingFailures).TotalMilliseconds;
            _pingHint.Text = L10n.T("Could not unlock this PingID registration.");
            ApplyState(animate: true);
            _pingPass.Focus();
            return;
        }
        _pingFailures = 0;
        _pingRegistration = entry;
        _hidePingAt = Environment.TickCount64 + 30000;
        _pingPanel.Children[0].IsVisible = false;
        _pingCode.IsVisible = true;
        EndTyping();
        RefreshPing();
        _pingTick.Start();
        ApplyState(animate: true);
    }

    void RefreshPing()
    {
        if (!_opened || !_hovered || !_settings.PingAuthenticator || Environment.TickCount64 >= _hidePingAt ||
            _pingRegistration == null)
        {
            LockPing();
            if (_opened) ApplyState(animate: false);
            return;
        }
        var (code, seconds) = _pingRegistration.Current();
        _pingCode.Text = PingRegistration.Format(code);
        _pingHint.Text = L10n.Format("PingID · new code in {0}s", seconds);
    }
}
