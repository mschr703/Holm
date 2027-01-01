// Modified for Holm Local by mschr703 (2027).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using WinNotch;

namespace Holm.Platform.Windows;

/// <summary>One authorized StreamKit voice widget, attached only to a verified live Discord call.
/// The widget handles the Discord connection. Holm reads its displayed voice rows only.</summary>
internal sealed class DiscordStreamKit(bool pictures, Action<IReadOnlyList<VoiceParticipant>> changed) : IDiscordVoiceOverlay
{
    const string Prefix = "https://streamkit.discord.com/overlay/voice/";
    readonly CancellationTokenSource _stop = new();
    CoreWebView2Controller? _controller;
    nint _host;
    long _lastUpdate;
    bool _disposed;
    string? _url;

    internal static string? WidgetKey(string? url)
    {
        if (url == null || url.Length > 2048) return null;
        url = url.Trim();
        if (!url.StartsWith(Prefix, StringComparison.Ordinal) || url.Any(char.IsControl)) return null;
        int end = url.IndexOf('?');
        string key = url[Prefix.Length..(end < 0 ? url.Length : end)];
        return DiscordVoiceChannel.Valid(key) ? key : null;
    }

    public void Start(string key)
    {
        if (_disposed || _url != null || !DiscordVoiceChannel.Valid(key) ||
            Thread.CurrentThread.GetApartmentState() != ApartmentState.STA || SynchronizationContext.Current == null) return;
        _url = Prefix + key;
        _ = RunAsync(_url, _stop.Token);
    }

    async Task RunAsync(string url, CancellationToken token)
    {
        try
        {
            // A private browser profile, separate from the user's web browser. No sign-in data is supplied.
            var folder = Path.Combine(Diag.Folder, "VoiceWidget");
            SecurityGuards.EnsurePrivateDirectory(folder);
            var env = await CoreWebView2Environment.CreateAsync(null, folder);
            if (token.IsCancellationRequested) return;
            _host = CreateWindowExW(0x08000080, "STATIC", "", 0x88000000, 0, 0, 500, 600, 0, 0, 0, 0);
            if (_host == 0) return;
            var options = env.CreateCoreWebView2ControllerOptions();
            options.IsInPrivateModeEnabled = true;
            options.ProfileName = "HolmVoice";
            var ctl = await env.CreateCoreWebView2ControllerAsync(_host, options);
            if (token.IsCancellationRequested) { ctl.Close(); return; }
            _controller = ctl;
            ctl.Bounds = new System.Drawing.Rectangle(0, 0, 500, 600);
            ctl.IsVisible = true;
            var web = ctl.CoreWebView2;
            web.IsMuted = true;
            web.Settings.AreHostObjectsAllowed = false;
            web.Settings.AreDefaultContextMenusEnabled = false;
            web.Settings.AreDevToolsEnabled = false;
            web.Settings.AreDefaultScriptDialogsEnabled = false;
            web.Settings.IsGeneralAutofillEnabled = false;
            web.Settings.IsPasswordAutosaveEnabled = false;
            web.NewWindowRequested += (_, e) => e.Handled = true;
            web.DownloadStarting += (_, e) => e.Cancel = true;
            // The authorized widget talks to the desktop client on this PC. Never grant
            // microphone, camera, LAN, clipboard or other permissions to the browser.
            web.PermissionRequested += (_, e) =>
            {
                e.SavesInProfile = false;
                e.State = !token.IsCancellationRequested && web.Source == url &&
                    (e.Uri == url || e.Uri is "https://streamkit.discord.com/" or "https://streamkit.discord.com") &&
                    e.PermissionKind == CoreWebView2PermissionKind.LoopbackNetwork
                    ? CoreWebView2PermissionState.Allow : CoreWebView2PermissionState.Deny;
            };
            web.NavigationStarting += (_, e) => e.Cancel = e.Uri != url;
            web.NavigationCompleted += async (_, e) =>
            {
                if (token.IsCancellationRequested || !e.IsSuccess) return;
                try
                {
                    if (web.Source == url) await web.ExecuteScriptAsync(Observe(pictures));
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { } // Browser closed during startup.
            };
            web.WebMessageReceived += (_, e) =>
            {
                if (token.IsCancellationRequested || e.Source != url) return;
                try
                {
                    if (Parse(e.WebMessageAsJson, pictures) is not { } roster) return;
                    _lastUpdate = Environment.TickCount64;
                    changed(roster);
                }
                catch (COMException) { }
            };
            web.Navigate(url);
            // A suspended or failed widget must not leave the last speaking indicator lit.
            while (!token.IsCancellationRequested)
            {
                await Task.Delay(750, token);
                if (_lastUpdate != 0 && Environment.TickCount64 - _lastUpdate > 4500)
                {
                    _lastUpdate = 0;
                    changed([]);
                }
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { } // Runtime unavailable or view closed.
        finally { Dispose(); }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stop.Cancel();
        _stop.Dispose();
        try { _controller?.Close(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
        _controller = null;
        if (_host != 0) DestroyWindow(_host);
        _host = 0;
    }

    internal static IReadOnlyList<VoiceParticipant>? Parse(string json, bool pictures)
    {
        if (json.Length > 420000) return null;
        try
        {
            using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 3 });
            if (doc.RootElement.ValueKind != JsonValueKind.Array || doc.RootElement.GetArrayLength() > 64) return null;
            var people = new List<VoiceParticipant>();
            foreach (var item in doc.RootElement.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || !item.TryGetProperty("name", out var name) ||
                    name.ValueKind != JsonValueKind.String || name.GetString()?.Trim() is not { Length: > 0 and <= 64 } label ||
                    label.Contains("://") || label.Any(char.IsControl) ||
                    !item.TryGetProperty("talking", out var talking) ||
                    talking.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
                string? avatar = null;
                const int bytes = VoiceParticipant.AvatarSize * VoiceParticipant.AvatarSize * 4;
                if (pictures && item.TryGetProperty("portrait", out var image) && image.ValueKind == JsonValueKind.String &&
                    image.GetString() is { } data && data.Length == (bytes + 2) / 3 * 4 &&
                    Convert.TryFromBase64String(data, new byte[bytes], out var count) && count == bytes)
                    avatar = data;
                people.Add(new(label, talking.GetBoolean(), avatar));
            }
            return people;
        }
        catch (JsonException) { return null; }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    static extern nint CreateWindowExW(uint exStyle, string cls, string name, uint style, int x, int y, int width, int height,
        nint parent, nint menu, nint instance, nint param);
    [DllImport("user32.dll")] static extern bool DestroyWindow(nint hwnd);

    // Observe the visible widget only. No account data, web storage, page internals or Discord API calls.
    internal static string Observe(bool pictures) => """
        (() => {
            if (window.__holmVoice) return;
            window.__holmVoice = true;
            const showPictures = __PICTURES__;
            const cache = new Map();
            const send = data => window.chrome.webview.postMessage(data);
            let queued = false;
            function schedule() {
                if (queued) return;
                queued = true;
                queueMicrotask(() => { queued = false; refresh(); });
            }
            function portrait(src) {
                if (!showPictures || !/^https:\/\/(?:cdn\.discordapp\.com|media\.discordapp\.net)\/(?:avatars\/|guilds\/\d+\/users\/\d+\/avatars\/|embed\/avatars\/)/.test(src)) return null;
                if (cache.has(src)) return cache.get(src);
                cache.set(src, null);
                const image = new Image();
                image.crossOrigin = 'anonymous';
                image.referrerPolicy = 'no-referrer';
                image.onload = () => {
                    if (!cache.has(src)) return;
                    try {
                        const c = document.createElement('canvas');
                        c.width = c.height = 32;
                        const g = c.getContext('2d');
                        g.drawImage(image, 0, 0, 32, 32);
                        const p = g.getImageData(0, 0, 32, 32).data;
                        for (let n = 0; n < p.length; n += 4) {
                            const r = p[n]; p[n] = p[n + 2]; p[n + 2] = r; p[n + 3] = 255;
                        }
                        cache.set(src, btoa(String.fromCharCode(...p)));
                        schedule();
                    } catch { /* Cross-origin restrictions leave initials in place. */ }
                };
                image.onerror = () => { if (cache.has(src)) setTimeout(() => cache.delete(src), 15000); };
                image.src = src;
                return null;
            }
            function refresh() {
                if (!navigator.onLine) { send([]); return; }
                const keep = new Set(), people = [];
                for (const row of document.querySelectorAll('li.voice_state,li.voice-state,li[class*="voiceState_"]')) {
                    if (people.length === 64) break;
                    const face = row.querySelector('img.voice_avatar,img.avatar,img[class*="avatar_"]');
                    const label = row.querySelector('.voice_username,.voice_name,.name,span[class*="name_"]');
                    const name = label?.textContent?.trim() || face?.alt?.trim();
                    if (!name || name.length > 64 || !row.getClientRects().length) continue;
                    const talking = [row, face].some(e => e && [...e.classList].some(k =>
                        k === 'wrapper_speaking' || k === 'speaking' || k === 'voice_avatar_speaking' || k.startsWith('speaking_')));
                    const src = face?.currentSrc || face?.src || '';
                    keep.add(src);
                    people.push({name, talking, portrait:portrait(src)});
                }
                for (const key of cache.keys()) if (!keep.has(key)) cache.delete(key);
                send(people);
            }
            new MutationObserver(schedule).observe(document.body, {
                subtree:true, childList:true, characterData:true, attributes:true, attributeFilter:['class','src','alt']
            });
            window.addEventListener('offline', () => send([]));
            window.addEventListener('online', schedule);
            setInterval(refresh, 1800);
            refresh();
        })();
        """.Replace("__PICTURES__", pictures ? "true" : "false");
}
