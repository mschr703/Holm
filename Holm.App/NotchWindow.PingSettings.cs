using System;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    const string PingGuide = "https://docs.pingidentity.com/pingid/pingid_service_management/pid_configuring_authenticator_app_authentication_for_pid.html";

    HubView BuildPingPage()
    {
        bool detached = false, busy = false;
        int generation = 0;
        PingRegistration? selected = null, pairing = null;
        var panel = new StackPanel { Spacing = 12 };
        var intro = new StackPanel { Spacing = 8 };
        var body = new StackPanel { Spacing = 8 };
        var details = OptionCard(body);
        var setup = MaskedField(L10n.T("Setup key from PingID"), "ping-setup", 4096);
        var phrase = MaskedField(L10n.T("PingID passphrase"), "ping-phrase");
        var repeat = MaskedField(L10n.T("Repeat passphrase"), "ping-repeat");
        var select = HubTheme.Action(L10n.T("Choose QR image…"));
        var save = HubTheme.Action(L10n.T("Save locally and show code"), primary: true);
        var remove = HubTheme.Action(L10n.T("Remove from Holm"));
        var status = OptionHint("");
        var code = new TextBlock { Tag = "pairing-code", Foreground = Look.Ink, FontSize = 26, FontWeight = FontWeight.SemiBold };
        var text = OptionHint("");
        var ticker = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
        long hideAt = 0;

        void HidePairing()
        {
            ticker.Stop();
            code.Text = "";
            code.IsVisible = false;
            pairing?.Dispose();
            pairing = null;
        }

        void ForgetInputs()
        {
            generation++;
            selected?.Dispose();
            selected = null;
            setup.Text = phrase.Text = repeat.Text = "";
            setup.IsVisible = setup.IsEnabled = true;
            HidePairing();
            status.Text = "";
        }

        void ShowStatus(string message)
        {
            status.Text = message;
            status.IsVisible = message.Length > 0;
        }

        void Refresh()
        {
            bool exists = _settings.EncryptedPing != null;
            details.IsVisible = _settings.PingAuthenticator;
            body.IsEnabled = !busy;
            setup.IsVisible = !exists && selected == null;
            select.IsVisible = save.IsVisible = repeat.IsVisible = !exists;
            remove.IsVisible = exists;
            text.Text = exists
                ? L10n.T("The encrypted key is saved on this computer. Open PingID in the notch and unlock it for 30 seconds. Turning off hides it and keeps the key.")
                : L10n.T("In PingID choose Authenticator App. Use its setup key or a PNG of its QR code. Create a separate passphrase of at least 12 characters. You need it to show codes. There is no recovery.");
        }

        void ShowPairing()
        {
            if (pairing == null || detached || !_settings.PingAuthenticator || Environment.TickCount64 >= hideAt)
            {
                HidePairing();
                return;
            }
            var (value, left) = pairing.Current();
            code.IsVisible = true;
            code.Text = PingRegistration.Format(value) + "   ·   " + left + " s";
        }

        ticker.Tick += (_, _) => ShowPairing();
        var enable = OptionRow("allow-ping", L10n.T("My PingID organization allows authenticator apps"),
            L10n.T("Enable only if PingID offers Authenticator App. This adds one TOTP registration. Push approvals stay in PingID."),
            () => _settings.PingAuthenticator, on =>
            {
                bool saved = _settings.ChangeSwitch(_settings.PingAuthenticator, on, v => _settings.PingAuthenticator = v);
                if (saved || !on)
                {
                    ForgetInputs();
                    RefreshQuickActions();
                    Refresh();
                    ApplyState(animate: true);
                }
                if (!saved) UnsavedExtra(on);
            });
        var guide = HubTheme.Action(L10n.T("PingID documentation"));
        guide.Click += (_, _) => OpenWebsite(PingGuide);
        intro.Children.Add(enable);
        intro.Children.Add(guide);
        panel.Children.Add(OptionCard(intro));
        panel.Children.Add(details);
        body.Children.Add(text);
        body.Children.Add(code);
        body.Children.Add(setup);
        body.Children.Add(select);
        body.Children.Add(phrase);
        body.Children.Add(repeat);
        body.Children.Add(save);
        body.Children.Add(remove);
        body.Children.Add(status);
        panel.Children.Add(OptionHint(L10n.T("Treat a setup QR image like a password. Keep a second approved way to sign in. Holm never sends the key or codes anywhere.")));
        select.Tag = "ping-image";
        save.Tag = "ping-save";
        remove.Tag = "ping-remove";

        async Task ChooseImage()
        {
            if (busy || detached || !_settings.PingAuthenticator || _settings.EncryptedPing != null ||
                _settingsWindow is not { } owner || SelfTestFolder != null) return;
            if (selected != null)
            {
                selected.Dispose();
                selected = null;
                ShowStatus("");
                Refresh();
                return;
            }
            int expected = generation;
            busy = true;
            Refresh();
            try
            {
                string? path = await PickPngAsync(owner, L10n.T("Choose the PingID setup QR code (PNG)"));
                if (path == null || detached || generation != expected) return;
                var entry = await Task.Run(() => PingSetupImage.Open(path));
                if (detached || generation != expected) { entry?.Dispose(); return; }
                selected = entry;
                setup.Text = "";
                ShowStatus(entry != null ? L10n.T("QR accepted. Click the image button again to discard it.")
                    : L10n.T("Use the QR code for Authenticator App in PingID."));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { ShowStatus(L10n.T("Could not read the PNG.")); }
            finally { busy = false; Refresh(); }
        }

        async Task Register()
        {
            if (busy || detached || !_settings.PingAuthenticator || _settings.EncryptedPing != null) return;
            string password = phrase.Text ?? "";
            if (password.Length < 12 || string.IsNullOrWhiteSpace(password) || password != repeat.Text)
            {
                ShowStatus(L10n.T("Use the same passphrase of at least 12 characters twice."));
                return;
            }
            var entry = selected ?? PingRegistration.Parse(setup.Text);
            if (entry == null)
            {
                ShowStatus(L10n.T("Use the setup key for Authenticator App in PingID."));
                return;
            }
            selected = null;
            int expected = generation;
            busy = true;
            Refresh();
            try
            {
                var wrapped = await Task.Run(() => entry.Protect(password));
                if (detached || generation != expected || !_settings.PingAuthenticator) return;
                _settings.EncryptedPing = wrapped;
                if (!_settings.Persist())
                {
                    _settings.EncryptedPing = null;
                    ShowStatus(L10n.T("Could not save your choice. The previous setting is still active."));
                    return;
                }
                ForgetInputs();
                pairing = entry;
                hideAt = Environment.TickCount64 + 60000;
                ShowPairing();
                ticker.Start();
                ShowStatus(L10n.T("Enter the code in PingID to finish pairing. The code hides after one minute."));
                RefreshQuickActions();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                ShowStatus(L10n.T("Could not protect this registration."));
            }
            finally
            {
                if (pairing != entry) entry.Dispose();
                phrase.Text = repeat.Text = "";
                busy = false;
                Refresh();
            }
        }

        async Task Forget()
        {
            if (busy || detached || !_settings.PingAuthenticator || _settings.EncryptedPing is not { } encrypted) return;
            int expected = generation;
            string password = phrase.Text ?? "";
            phrase.Text = "";
            busy = true;
            Refresh();
            try
            {
                using var verified = await Task.Run(() => PingRegistration.Unlock(encrypted, password));
                if (detached || generation != expected || encrypted != _settings.EncryptedPing) return;
                if (verified == null) { ShowStatus(L10n.T("Could not unlock this PingID registration.")); return; }
                _settingsWindow?.ShowDialog(L10n.T("Remove from Holm"),
                    L10n.T("This deletes the local key. Make sure you have another sign-in method. The PingID registration stays with your organization."),
                    (L10n.T("Cancel"), () => { }),
                    (L10n.T("Remove"), () =>
                    {
                        if (detached || expected != generation || _settings.EncryptedPing != encrypted) return;
                        _settings.EncryptedPing = null;
                        if (!_settings.Persist()) { _settings.EncryptedPing = encrypted; UnsavedExtra(true); return; }
                        ForgetInputs();
                        RefreshQuickActions();
                        ShowStatus(L10n.T("Removed from this computer."));
                        Refresh();
                    }));
            }
            finally { busy = false; Refresh(); }
        }

        select.Click += (_, _) => _ = ChooseImage();
        save.Click += (_, _) => _ = Register();
        remove.Click += (_, _) => _ = Forget();
        Refresh();
        HidePairing();
        ShowStatus("");
        return new ExtrasView(() => { detached = true; ForgetInputs(); }) { Child = HubTheme.Scroller(panel) };
    }
}
