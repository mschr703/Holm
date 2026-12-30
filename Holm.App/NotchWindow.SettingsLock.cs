using System;
using System.Threading.Tasks;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    static TextBox MaskedField(string label, string tag, int maxLength = 256)
    {
        var field = HubTheme.Field(label);
        field.PasswordChar = '•';
        field.Tag = tag;
        field.MaxLength = maxLength;
        field.IsUndoEnabled = false;
        AutomationProperties.SetName(field, label);
        return field;
    }

    HubView BuildLockPage()
    {
        bool detached = false, busy = false;
        var panel = new StackPanel { Spacing = 12 };
        var detail = new StackPanel { Spacing = 10 };
        var old = MaskedField(L10n.T("Current password"), "lock-current");
        var first = MaskedField(L10n.T("New password"), "lock-new");
        var repeat = MaskedField(L10n.T("Repeat password"), "lock-confirm");
        var save = HubTheme.Action(L10n.T("Save password"), primary: true);
        var remove = HubTheme.Action(L10n.T("Remove password"));
        var status = OptionHint("");
        var description = OptionHint("");
        save.Tag = "lock-save";
        remove.Tag = "lock-remove";
        detail.Children.Add(description);
        detail.Children.Add(old);
        detail.Children.Add(first);
        detail.Children.Add(repeat);
        var actions = new WrapPanel();
        actions.Children.Add(save);
        remove.Margin = new Avalonia.Thickness(8, 0, 0, 0);
        actions.Children.Add(remove);
        detail.Children.Add(actions);
        detail.Children.Add(status);
        panel.Children.Add(OptionCard(detail));
        panel.Children.Add(OptionHint(L10n.T("This protects the settings window on this computer. The local settings file stays readable. There is no online recovery.")));
        void Clear()
        {
            old.Text = first.Text = repeat.Text = "";
        }
        void Refresh()
        {
            bool enabled = !string.IsNullOrEmpty(_settings.SettingsLockHash);
            old.IsVisible = remove.IsVisible = enabled;
            description.Text = enabled ? L10n.T("Settings are locked each time you reopen the window.")
                : L10n.T("Set a password with at least eight characters. The lock starts the next time you open Settings.");
        }
        async Task Update(bool clear)
        {
            if (busy || detached) return;
            var before = _settings.SettingsLockHash;
            string password = old.Text ?? "", next = first.Text ?? "";
            if (!clear && (string.IsNullOrWhiteSpace(next) || next.Length < 8 || next != repeat.Text))
            {
                status.Text = L10n.T("Enter the same password of at least eight characters twice.");
                return;
            }
            Clear();
            busy = true;
            actions.IsEnabled = false;
            status.Text = L10n.T("Checking…");
            try
            {
                if (!string.IsNullOrEmpty(before) && !await Task.Run(() => SettingsLock.Verify(before, password)))
                {
                    status.Text = L10n.T("Incorrect password.");
                    return;
                }
                string? hash = clear ? null : await Task.Run(() => SettingsLock.Hash(next));
                if (detached || _settings.SettingsLockHash != before) return;
                _settings.SettingsLockHash = hash;
                if (!_settings.Persist())
                {
                    _settings.SettingsLockHash = before;
                    status.Text = L10n.T("Could not save your choice. The previous setting is still active.");
                    return;
                }
                Refresh();
                status.Text = clear ? L10n.T("Password removed.") : L10n.T("Password saved.");
            }
            finally
            {
                busy = false;
                actions.IsEnabled = true;
            }
        }
        save.Click += (_, _) => _ = Update(false);
        remove.Click += (_, _) => _ = Update(true);
        Refresh();
        return new ExtrasView(() => { detached = true; Clear(); }) { Child = HubTheme.Scroller(panel) };
    }
}
