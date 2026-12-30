using System;
using System.Collections.Generic;
using System.Linq;

namespace WinNotch;

internal enum NotificationMode { Skip, Silent, Announce }

internal static class NotificationRules
{
    internal static List<string> Clean(IEnumerable<string>? input)
        => (input ?? []).Where(v => !string.IsNullOrWhiteSpace(v) && v.Length <= 128 && !v.Any(char.IsControl))
            .Select(v => v.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(100).ToList();

    internal static NotificationMode Decide(AppSettings settings, DateTime now, string app, string title)
    {
        if (!settings.Notifications || settings.MutedApps.Contains(app, StringComparer.OrdinalIgnoreCase))
            return NotificationMode.Skip;
        return settings.MutePopOuts || QuietHours.Silences(settings.QuietHours, settings.QuietFrom, settings.QuietUntil,
            now, app, title, settings.QuietVips) ? NotificationMode.Silent : NotificationMode.Announce;
    }
}
