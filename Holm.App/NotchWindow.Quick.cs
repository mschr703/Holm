using System;
using System.Diagnostics;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Holm.App.Controls;
using WinNotch;

namespace Holm.App;

public sealed partial class NotchWindow
{
    readonly StackPanel _quick = new() { IsVisible = false, Margin = new Thickness(0, 7, 0, 0) };
    readonly WrapPanel _quickLinks = new() { Margin = new Thickness(-3, 0, -3, 0) };
    readonly WrapPanel _assistants = new() { IsVisible = false, Margin = new Thickness(-3, 4, -3, 0) };

    // The browser receives a query only on Enter. The launcher sends no text or files.
    bool OpenWebsite(string address)
    {
        if (SelfTestFolder != null || !Uri.TryCreate(address, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || !uri.IsDefaultPort || uri.UserInfo.Length != 0
            || uri.Host is not ("www.google.com" or "duckduckgo.com" or "www.bing.com" or "www.ecosia.org"
                or "search.brave.com" or "claude.ai" or "gemini.google.com" or "chatgpt.com"
                or "copilot.microsoft.com" or "github.com" or "docs.pingidentity.com" or "streamkit.discord.com")) return false;
        try
        {
            Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            return true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return false; }
    }

    static NotchButton QuickButton(string label, Action click, string? tip = null)
    {
        var button = NotchButton.Pill();
        button.Label = label;
        button.Margin = new Thickness(3);
        button.Click += click;
        if (tip != null) ToolTip.SetTip(button, tip);
        return button;
    }

    void BuildQuickActions()
    {
        _liveSection.Children.Add(_quick);
        _quick.Children.Add(_quickLinks);
        _quick.Children.Add(BuildSearchPage());
        BuildPing();
        _quick.Children.Add(_assistants);
        RefreshQuickActions();
    }

    void RefreshQuickActions()
    {
        CloseQuickActions();
        _quickLinks.Children.Clear();
        if (!_settings.ColorPicker) _picker?.Close();
        if (_settings.ColorPicker)
            _quickLinks.Children.Add(QuickButton(L10n.T("Color"), () => _ = PickColorAsync(),
                L10n.T("Pick a color from the screen (Esc cancels)")));
        if (_settings.WebSearch)
            _quickLinks.Children.Add(QuickButton(L10n.T("Search"), () =>
            {
                bool open = !_searchPage.IsVisible;
                CloseQuickActions();
                if (open && _settings.WebSearch)
                {
                    _searchPage.IsVisible = true;
                    ShowSearchPage();
                }
                ApplyState(animate: true);
                if (_searchPage.IsVisible) BeginTyping(_searchBox, untouched: true);
            }));
        if (_settings.AiLauncher)
        {
            var favorite = AiPresets.FirstOrDefault(p => p.Key == _settings.Ai);
            if (favorite != null) _quickLinks.Children.Add(QuickButton(favorite.Name, () => LaunchAssistant(favorite)));
            _quickLinks.Children.Add(QuickButton(L10n.T("AI apps"), ToggleAssistants));
        }
        if (_settings.ScreenshotText)
            _quickLinks.Children.Add(QuickButton(L10n.T("Image text"), () => _ = ReadShotTextAsync(null, false),
                L10n.T("Read text from a PNG")));
        if (_settings.NetworkTools)
            _quickLinks.Children.Add(QuickButton(L10n.T("Network"), () =>
                Dispatcher.UIThread.Post(() => ShowHub("network"), DispatcherPriority.Background)));
        if (_settings.PingAuthenticator)
            _quickLinks.Children.Add(QuickButton("PingID", TogglePing, L10n.T("Show a PingID code")));
        _quick.IsVisible = _quickLinks.Children.Count > 0;
    }

    void CloseQuickActions()
    {
        if (_pingPanel.IsVisible) LockPing();
        if (_searchPage.IsVisible)
        {
            EndTyping();
            _searchBox.Text = "";
            _searchPage.IsVisible = false;
        }
        _assistants.IsVisible = false;
    }

    sealed record AiPreset(string Key, string Name, string Web);

    static readonly AiPreset[] AiPresets =
    {
        new("claude", "Claude", "https://claude.ai/new"),
        new("gemini", "Gemini", "https://gemini.google.com/app"),
        new("chatgpt", "ChatGPT", "https://chatgpt.com/"),
        new("copilot", "Microsoft Copilot", "https://copilot.microsoft.com/"),
        new("github-copilot", "GitHub Copilot", "https://github.com/copilot"),
    };


    void ToggleAssistants()
    {
        bool open = !_assistants.IsVisible;
        CloseQuickActions();
        if (open && _settings.AiLauncher)
        {
            _assistants.Children.Clear();
            foreach (var preset in AiPresets)
                _assistants.Children.Add(QuickButton(preset.Name, () => LaunchAssistant(preset), preset.Web));
            _assistants.IsVisible = true;
        }
        ApplyState(animate: true);
    }

    void LaunchAssistant(AiPreset preset)
    {
        if (!_settings.AiLauncher || !OpenWebsite(preset.Web)) return;
        _settings.Ai = preset.Key;
        _settings.Save();
        CloseFromInside();
        RefreshQuickActions();
    }
}
