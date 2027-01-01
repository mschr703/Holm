// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Holm.Platform;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace Holm.Platform.Windows;

/// <summary>Use the Windows listener only with consent. Portable builds cannot rely on its change event.</summary>
public sealed class WindowsNotificationsPlatform : INotificationsPlatform
{
    public bool CanOpenSettings => true;

    public void OpenSettings()
    {
        try { Process.Start(new ProcessStartInfo("ms-settings:privacy-notifications") { UseShellExecute = true })?.Dispose(); }
        catch (Exception ex) when (ex is not OutOfMemoryException) { }
    }

    public async Task ListenAsync(bool ask, Action<NotificationAccess> status, Action<SystemNotification> received, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // RequestAccessAsync needs the UI thread and a deliberate switch action, never an app startup.
        var listener = UserNotificationListener.Current;
        var permission = ask ? await listener.RequestAccessAsync() : listener.GetAccessStatus();
        if (token.IsCancellationRequested) return;
        if (permission != UserNotificationListenerAccessStatus.Allowed)
        {
            status(NotificationAccess.Denied);
            return;
        }

        var since = DateTimeOffset.UtcNow;
        var previous = new HashSet<(uint, DateTimeOffset)>();
        bool ready = false;
        while (!token.IsCancellationRequested)
        {
            if (listener.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed)
            {
                status(NotificationAccess.Denied);
                return;
            }
            var notifications = await listener.GetNotificationsAsync(NotificationKinds.Toast).AsTask(token);
            token.ThrowIfCancellationRequested();
            if (!ready) { status(NotificationAccess.Allowed); ready = true; }
            var current = new HashSet<(uint, DateTimeOffset)>();
            foreach (var item in notifications.OrderBy(n => n.CreationTime))
            {
                token.ThrowIfCancellationRequested();
                if (item.CreationTime < since) continue;
                var key = (item.Id, item.CreationTime);
                if (!current.Add(key) || previous.Contains(key)) continue;
                if (Preview(item) is { } preview) received(preview);
            }
            previous = current;
            await Task.Delay(TimeSpan.FromSeconds(3), token);
        }
    }

    static SystemNotification? Preview(UserNotification notification)
    {
        try
        {
            var fields = notification.Notification?.Visual?.GetBinding(KnownNotificationBindings.ToastGeneric)
                ?.GetTextElements().Select(t => t.Text ?? "").Take(3).ToArray();
            if (fields == null || fields.Length == 0) return null;
            string? app = null;
            try { app = notification.AppInfo?.DisplayInfo?.DisplayName; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            var notice = SystemNotification.Create(app, fields[0], string.Join(" ", fields.Skip(1)), notification.CreationTime);
            if (notice == null) return null;
            try
            {
                if (IsChatGptDesktop(notification.AppInfo?.AppUserModelId))
                    return notice with { App = notice.App.Length == 0 ? "ChatGPT" : notice.App, FromChatGptDesktop = true };
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { }
            return notice;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }

    internal static bool IsChatGptDesktop(string? identity) =>
        string.Equals(identity, "OpenAI.Codex_2p2nqsd0c76g0!App", StringComparison.OrdinalIgnoreCase);
}
