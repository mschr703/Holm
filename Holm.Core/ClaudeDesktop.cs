// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.RegularExpressions;

namespace WinNotch;

/// <summary>Keep a second meter briefly after the flyout closes. A badge refresh cannot extend its lifetime.</summary>
internal sealed class ClaudeReadings
{
    AiUsageSnapshot? _flyout;

    internal AiUsageSnapshot? Update(IReadOnlyList<AiUsageLimit> limits, DateTime now)
    {
        var current = new AiUsageSnapshot(AiTool.ClaudeDesktop, now, limits).At(now);
        if (current?.Limits.Count == 1 && _flyout?.At(now) is { IsStale: false, Limits.Count: 2 } previous)
        {
            var badge = current.Limits[0];
            // A different percentage or reset can mean the user switched accounts or the window rolled over.
            int index = previous.Limits[0] == badge ? 0 : previous.Limits[1] == badge ? 1 : -1;
            if (index >= 0)
                return current with { Limits = [badge, previous.Limits[1 - index]], ReportedAt = previous.ReportedAt };
        }
        _flyout = current?.Limits.Count == 2 ? current : null;
        return current;
    }

    internal void Clear() => _flyout = null;

    // The terminal and desktop may be signed into different accounts. Never mix their windows.
    internal static AiUsageSnapshot? Select(AiUsageSnapshot? terminal, AiUsageSnapshot? desktop) =>
        terminal is { IsStale: false } ? terminal : desktop ?? terminal;
}

/// <summary>Claude Desktop's German and English usage controls. Ignore context, spend and model-specific limits.</summary>
internal static partial class ClaudeDesktop
{
    internal static readonly string[] MeterNames =
    [
        "5-Stunden-Limit", "5-hour limit", "Current session", "Aktuelle Sitzung",
        "Wöchentlich · alle Modelle", "Weekly · all models", "Weekly (all models)",
    ];

    internal static int Window(string? title)
    {
        if (title is not { Length: > 0 and <= 80 }) return 0;
        string name = title.Replace('\u2011', '-').Replace('\u2010', '-').Replace('\u00a0', ' ').Trim();
        return name.ToLowerInvariant() switch
        {
            "5-stunden-limit" or "5-hour limit" or "current session" or "aktuelle sitzung" => 300,
            "wöchentlich · alle modelle" or "weekly · all models" or "weekly (all models)" => 10080,
            _ => 0,
        };
    }

    [GeneratedRegex(@"^(?:Nutzung|Usage):\s*([^:]+):\s*(\d{1,3}(?:[.,]\d{1,2})?)\s*%(?:\s*(?:used|genutzt|verbraucht))?(?:,\s*(.+))?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ButtonFormat();

    internal static AiUsageLimit? Button(string? label, DateTime utc, TimeZoneInfo zone)
    {
        if (label is not { Length: > 0 and <= 320 }) return null;
        // The Code tab appends a separate context/compaction indicator, sometimes with its own percentage.
        // Keep only the plan portion of the button. Never interpret context as another quota.
        int percent = label.IndexOf('%');
        if (percent < 0) return null;
        string separator = label.StartsWith("Nutzung:", StringComparison.OrdinalIgnoreCase) ? " und " : " and ";
        int context = label.IndexOf(separator, percent, StringComparison.OrdinalIgnoreCase);
        if (context > percent) label = label[..context];
        var match = ButtonFormat().Match(label);
        if (!match.Success || Window(match.Groups[1].Value) is not (> 0 and var minutes)
            || !double.TryParse(match.Groups[2].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out double used) || used is < 0 or > 100) return null;
        return new(used, minutes, Reset(match.Groups[3].Value, minutes, utc, zone));
    }

    [GeneratedRegex(@"^(?:Wird |Zurücksetzung |Resets? )(?:(?:am|on) )?(?:(Mo|Di|Mi|Do|Fr|Sa|So|Mon|Tue|Wed|Thu|Fri|Sat|Sun)\.?,?\s+)?(?:(?:um|at) )?(\d{1,2}):(\d{2})(?:\s*(AM|PM|Uhr))?(?: zurückgesetzt)?$",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ClockFormat();

    internal static DateTime? Reset(string? text, int minutes, DateTime utc, TimeZoneInfo zone)
    {
        if (text is not { Length: > 0 and <= 100 } || minutes is not (300 or 10080)) return null;
        var match = ClockFormat().Match(text.Trim().Replace('\u202f', ' ').Replace('\u00a0', ' '));
        if (!match.Success || !int.TryParse(match.Groups[2].Value, out int hour) || hour > 23
            || !int.TryParse(match.Groups[3].Value, out int minute) || minute > 59) return null;
        string period = match.Groups[4].Value.ToUpperInvariant();
        if (period is "AM" or "PM")
        {
            if (hour is < 1 or > 12) return null;
            hour = hour % 12 + (period == "PM" ? 12 : 0);
        }
        int day = match.Groups[1].Value.ToLowerInvariant() switch
        {
            "so" or "sun" => 0, "mo" or "mon" => 1, "di" or "tue" => 2, "mi" or "wed" => 3,
            "do" or "thu" => 4, "fr" or "fri" => 5, "sa" or "sat" => 6, _ => -1,
        };
        if (minutes == 10080 && day < 0) return null;
        var local = TimeZoneInfo.ConvertTimeFromUtc(utc, zone);
        var next = DateTime.SpecifyKind(local.Date.AddHours(hour).AddMinutes(minute), DateTimeKind.Unspecified);
        if (day >= 0) next = next.AddDays((day + 7 - (int)local.DayOfWeek) % 7);
        if (next <= local) next = next.AddDays(day >= 0 ? 7 : 1);
        if (zone.IsInvalidTime(next) || zone.IsAmbiguousTime(next)) return null;
        var reset = TimeZoneInfo.ConvertTimeToUtc(next, zone);
        return reset > utc && reset - utc <= TimeSpan.FromMinutes(minutes + (minutes == 10080 ? 60 : 1)) ? reset : null;
    }
}
