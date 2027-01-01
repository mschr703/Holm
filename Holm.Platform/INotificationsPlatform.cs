// Modified for Holm Local by mschr703 (2026).
using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Holm.Platform;

public enum NotificationAccess { Off, Checking, Allowed, Denied, Unavailable }

/// <summary>Short, plain text previews. Do not retain actions, images, profile IDs or links to open.</summary>
public sealed record SystemNotification(string App, string Title, string Body, DateTimeOffset Time)
{
    // Keep only the source check. Never forward a platform identifier to the UI.
    public bool FromChatGptDesktop { get; init; }

    public static SystemNotification? Create(string? app, string? title, string? body, DateTimeOffset time)
    {
        static string Short(string? text, int limit) =>
            string.IsNullOrWhiteSpace(text) ? "" : new string(text.Take(limit)
                .Select(c => char.IsControl(c) ? ' ' : c).ToArray()).Trim();
        string heading = Short(title, 160), content = Short(body, 500);
        return heading.Length == 0 && content.Length == 0 ? null
            : new SystemNotification(Short(app, 64), heading, content, time);
    }
}

/// <summary>Session-scoped observation of new desktop notifications. No dismissal or history import.</summary>
public interface INotificationsPlatform
{
    Task ListenAsync(bool ask, Action<NotificationAccess> status, Action<SystemNotification> received, CancellationToken token);
    bool CanOpenSettings => false;
    void OpenSettings() { }
}

public sealed class NoNotificationsPlatform : INotificationsPlatform
{
    public Task ListenAsync(bool ask, Action<NotificationAccess> status, Action<SystemNotification> received, CancellationToken token)
    {
        status(NotificationAccess.Unavailable);
        return Task.CompletedTask;
    }
}
