// Modified for Holm Local by mschr703 (2026).
using System;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Holm.Platform;
using Tmds.DBus.Protocol;

namespace Holm.Platform.Linux;

/// <summary>Only desktop Notify calls on this session bus. No files, launcher badge feeds or actions.</summary>
public sealed class LinuxNotificationsPlatform : INotificationsPlatform
{
    static readonly Regex Markup = new("<[^>]{1,200}>", RegexOptions.NonBacktracking);

    public async Task ListenAsync(bool ask, Action<NotificationAccess> status, Action<SystemNotification> received, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (DBusAddress.Session is not { Length: > 0 } address)
        {
            status(NotificationAccess.Unavailable);
            return;
        }
        using var connection = new DBusConnection(address);
        using var stop = token.Register(connection.Dispose);
        var disconnected = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await connection.ConnectAsync().ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        await connection.BecomeMonitorAsync((error, disposable) =>
        {
            if (error != null) { disconnected.TrySetResult(); return; }
            using (disposable)
            {
                if (!token.IsCancellationRequested && ReadNotify(disposable.Message) is { } item)
                    received(item);
            }
        }, new[]
        {
            new MatchRule { Type = MessageType.MethodCall, Interface = "org.freedesktop.Notifications", Member = "Notify" },
        }).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        status(NotificationAccess.Allowed);
        await disconnected.Task.WaitAsync(token).ConfigureAwait(false);
        if (!token.IsCancellationRequested) status(NotificationAccess.Unavailable);
    }

    internal static string Plain(string value)
        => WebUtility.HtmlDecode(Markup.Replace(value.Length > 2048 ? value[..2048] : value, ""));

    static SystemNotification? ReadNotify(Message message)
    {
        if (message.MessageType != MessageType.MethodCall || message.InterfaceAsString != "org.freedesktop.Notifications"
            || message.MemberAsString != "Notify" || message.SignatureAsString != "susssasa{sv}i") return null;
        try
        {
            var reader = message.GetBodyReader();
            string app = reader.ReadString();
            _ = reader.ReadUInt32();
            _ = reader.ReadString(); // Skip icon without opening a path.
            string summary = reader.ReadString();
            string body = Plain(reader.ReadString());
            return SystemNotification.Create(app, summary, body, DateTimeOffset.UtcNow);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { return null; }
    }
}
