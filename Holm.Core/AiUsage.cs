// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace WinNotch;

internal enum AiTool { ClaudeCode, Codex, ClaudeDesktop }

internal sealed record AiUsageLimit(double UsedPercent, int? WindowMinutes, DateTime? ResetsAt);

/// <summary>Only the provider's numeric limits and timestamps. No session text or account identifiers.</summary>
internal sealed record AiUsageSnapshot(AiTool Tool, DateTime ReportedAt, IReadOnlyList<AiUsageLimit> Limits)
{
    internal static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(15);
    internal bool IsStale { get; init; }
    internal double? Percent => Limits.FirstOrDefault()?.UsedPercent;

    // The short and weekly windows reset independently. Never show an expired reading as the next window's usage.
    internal AiUsageSnapshot? At(DateTime now)
    {
        if (ReportedAt > now.AddMinutes(1) || now - ReportedAt > TimeSpan.FromDays(7)) return null;
        var active = Limits.Where(limit => limit.ResetsAt == null || limit.ResetsAt > now).ToArray();
        return active.Length == 0 ? null : this with { Limits = active, IsStale = now - ReportedAt > MaxAge };
    }
}

internal static class UsageReport
{
    internal static AiUsageSnapshot? Codex(JsonElement result, DateTime now)
    {
        // Prefer the named Codex bucket. Other product buckets are not interchangeable with it.
        var byId = Property(result, "rateLimitsByLimitId");
        var limits = Property(byId, "codex");
        if (limits.ValueKind != JsonValueKind.Object)
        {
            limits = Property(result, "rateLimits");
            var id = Property(limits, "limitId");
            if (id.ValueKind == JsonValueKind.String && id.GetString() != "codex") return null;
        }
        var values = new List<AiUsageLimit>(2);
        foreach (var key in new[] { "primary", "secondary" })
        {
            var window = Property(limits, key);
            int? minutes = Int(Property(window, "windowDurationMins")) is > 0 and <= int.MaxValue and var duration
                ? (int)duration : null;
            Add(values, Property(window, "usedPercent"), Property(window, "resetsAt"), minutes);
        }
        return new AiUsageSnapshot(AiTool.Codex, now, values).At(now);
    }

    internal static AiUsageSnapshot? Claude(JsonElement status, DateTime now)
    {
        var limits = Property(status, "rate_limits");
        var values = new List<AiUsageLimit>(2);
        foreach (var (key, minutes) in new[] { ("five_hour", 300), ("seven_day", 10080) })
        {
            var window = Property(limits, key);
            Add(values, Property(window, "used_percentage"), Property(window, "resets_at"), minutes);
        }
        return new AiUsageSnapshot(AiTool.ClaudeCode, now, values).At(now);
    }

    internal static JsonElement Property(JsonElement obj, string key) =>
        obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(key, out var value) ? value : default;

    internal static long? Int(JsonElement value) =>
        value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out long n) ? n : null;

    static void Add(List<AiUsageLimit> result, JsonElement usage, JsonElement reset, int? minutes)
    {
        if (usage.ValueKind != JsonValueKind.Number || !usage.TryGetDouble(out double percent)
            || !double.IsFinite(percent) || percent < 0 || percent > 100) return;

        DateTime? when = null;
        if (reset.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null))
        {
            if (Int(reset) is not (>= 0 and <= 253402300799 and var seconds)) return;
            when = DateTimeOffset.FromUnixTimeSeconds(seconds).UtcDateTime;
        }
        result.Add(new AiUsageLimit(percent, minutes, when));
    }
}
