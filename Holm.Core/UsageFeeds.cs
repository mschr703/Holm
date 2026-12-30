using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualBasic.FileIO;
using static WinNotch.UsageReport;

namespace WinNotch;

// Additional sources stay separate from the two live account rings.
// A token or credit count is never inferred to be an account percentage.
internal sealed record UsageFeed(string Id, string Name, bool Command = false)
{
    internal static readonly UsageFeed[] All =
    [
        new("gemini", "Gemini CLI"), new("antigravity", "Antigravity", true),
        new("copilot", "GitHub Copilot", true), new("pi", "Pi"), new("cursor", "Cursor"),
    ];

    internal bool Enabled(AppSettings settings) => settings.AdditionalUsage.Contains(Id);

    internal const int MaxReportSize = 8 * 1024 * 1024;
    internal bool Allows(string path) => Path.GetExtension(path).Equals(".json", StringComparison.OrdinalIgnoreCase)
        || (Id == "cursor" && Path.GetExtension(path).Equals(".csv", StringComparison.OrdinalIgnoreCase));

    internal async Task<UsageMetrics?> ReadAsync(string path, CancellationToken token)
    {
        if (!SecurityGuards.TryNormalizeRevealPath(path, out var file) || !Allows(file) || SecurityGuards.IsLink(file))
            return null;
        var info = new FileInfo(file);
        if (!info.Exists || info.Length is <= 0 or > MaxReportSize) return null;
        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete,
            16384, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (!stream.CanSeek) return null;
        byte[] bytes = await BoundedIo.ReadAllBytesAsync(stream, MaxReportSize, token);
        token.ThrowIfCancellationRequested();
        return Parse(Encoding.UTF8.GetString(bytes).TrimStart('\uFEFF'), info.LastWriteTimeUtc,
            file.EndsWith(".csv", StringComparison.OrdinalIgnoreCase));
    }

    internal UsageMetrics? Parse(string report, DateTime stamp, bool csv = false)
    {
        if (report.Length is 0 or > MaxReportSize || string.IsNullOrWhiteSpace(report)) return null;
        try
        {
            if (csv) return Id == "cursor" ? CursorUsage(report, stamp) : null;
            using var json = JsonDocument.Parse(report, new JsonDocumentOptions { MaxDepth = 28 });
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (Text(root, "provider") is { } provider && !provider.Equals(Id, StringComparison.OrdinalIgnoreCase)) return null;
            var rates = new List<FeedRate>();
            double? credits = null, cost = null;
            long? tokens = Count(root, "total_tokens");
            stamp = When(root, "reported_at") ?? stamp;
            if (Percent(root, "used_percent") is { } percent)
                rates.Add(new("", new(percent, Minutes(root), When(root, "resets_at"))));
            foreach (var window in Items(root, "limits").Take(8))
            {
                if (Percent(window, "used_percent") is { } amount)
                    rates.Add(new("", new(amount, Minutes(window), When(window, "resets_at"))));
            }
            if (Id is "antigravity" or "gemini")
            {
                var data = Property(Property(root, "command"), "data");
                if (data.ValueKind != JsonValueKind.Object) data = Property(root, "response");
                if (data.ValueKind != JsonValueKind.Object) data = Property(root, "data");
                if (data.ValueKind != JsonValueKind.Object) data = root;
                foreach (var group in Items(data, "groups").Take(4))
                {
                    string name = Text(group, "name") ?? Text(group, "displayName") ?? "";
                    AddBuckets(group, name);
                }
                AddBuckets(data, "");
                void AddBuckets(JsonElement parent, string group)
                {
                    foreach (var bucket in Items(parent, "buckets").Take(10))
                    {
                        if (rates.Count >= 8) break;
                        double? fraction = Number(bucket, "remaining_fraction") ?? Number(bucket, "remainingFraction");
                        if (fraction is not (>= 0 and <= 1)) continue;
                        var id = Text(bucket, "window") ?? Text(bucket, "id") ?? Text(bucket, "bucketId") ?? "";
                        int? minutes = id.EndsWith("weekly", StringComparison.OrdinalIgnoreCase) ? 10080 :
                            id.EndsWith("5h", StringComparison.OrdinalIgnoreCase) ? 300 :
                            id.EndsWith("daily", StringComparison.OrdinalIgnoreCase) ? 1440 : null;
                        var reset = When(bucket, "reset_time") ?? When(bucket, "resetTime");
                        if (reset == DateTime.UnixEpoch && fraction == 1) reset = null;
                        rates.Add(new(group, new((1 - fraction.Value) * 100, minutes, reset)));
                    }
                }
            }
            if (Id == "gemini" && Property(Property(root, "stats"), "models") is { ValueKind: JsonValueKind.Object } models)
            {
                long? total = null;
                foreach (var model in models.EnumerateObject())
                    if (Count(Property(model.Value, "tokens"), "total") is { } used)
                        total = checked((total ?? 0) + used);
                tokens ??= total;
            }
            if (Id == "pi")
            {
                var stats = Property(root, "data");
                if (stats.ValueKind != JsonValueKind.Object) stats = root;
                tokens ??= Count(Property(stats, "tokens"), "total");
                cost = Number(stats, "cost");
                if (Percent(Property(stats, "contextUsage"), "percent") is { } context)
                    rates.Add(new("Context", new(context, null, null), Context: true));
            }
            if (Id == "copilot")
            {
                foreach (var item in Items(root, "usageItems"))
                {
                    if (Text(item, "unitType") == "ai-credits" && Number(item, "grossQuantity") is { } count)
                        credits = (credits ?? 0) + count;
                }
            }
            if (tokens == null && cost == null && credits == null && rates.Count == 0) return null;
            return new UsageMetrics(stamp, rates, tokens, credits, cost);
        }
        catch (Exception ex) when (ex is JsonException or OverflowException or FormatException or MalformedLineException or ArgumentException)
        { return null; }
    }

    static IEnumerable<JsonElement> Items(JsonElement obj, string key) =>
        Property(obj, key) is { ValueKind: JsonValueKind.Array } array ? array.EnumerateArray() : [];
    static string? Text(JsonElement obj, string key) => Property(obj, key) is { ValueKind: JsonValueKind.String } value &&
        value.GetString() is { Length: > 0 and <= 64 } text && !text.Any(char.IsControl) ? text : null;
    static long? Count(JsonElement obj, string key) => Int(Property(obj, key)) is >= 0 and <= 1_000_000_000_000_000 and var v ? v : null;
    static int? Minutes(JsonElement obj) => Count(obj, "window_minutes") is > 0 and <= 525600 and var v ? (int)v : null;
    static double? Number(JsonElement obj, string key) => Property(obj, key) is { ValueKind: JsonValueKind.Number } value
        && value.TryGetDouble(out double n) && n is >= 0 and <= 1_000_000_000_000 ? n : null;
    static double? Percent(JsonElement obj, string key) => Number(obj, key) is <= 100 and var n ? n : null;
    static DateTime? When(JsonElement obj, string key)
    {
        if (Property(obj, key) is { ValueKind: JsonValueKind.String } stamp && stamp.TryGetDateTimeOffset(out var value))
            return value.UtcDateTime;
        return Count(obj, key) is <= 253402300799 and var v ? DateTimeOffset.FromUnixTimeSeconds(v).UtcDateTime : null;
    }

    static UsageMetrics? CursorUsage(string text, DateTime stamp)
    {
        using var parser = new TextFieldParser(new StringReader(text)) { HasFieldsEnclosedInQuotes = true };
        parser.SetDelimiters(",");
        if (parser.ReadFields() is not { Length: > 1 and <= 80 } labels) return null;
        static int Index(string[] labels, params string[] names) =>
            Array.FindIndex(labels, x => names.Contains(x.Trim(), StringComparer.OrdinalIgnoreCase));
        int total = Index(labels, "Total Tokens", "TotalTokens", "Tokens");
        int cost = Index(labels, "Cost", "Cost ($)", "Cost (USD)");
        int[] counts = [Index(labels, "Input (w/ Cache Write)", "Input Tokens", "Input"), Index(labels, "Input (w/o Cache Write)"),
            Index(labels, "Cache Read", "Cache Read Tokens"), Index(labels, "Output Tokens", "Output")];
        if (total < 0 && cost < 0 && counts.All(i => i < 0)) return null;
        long? tokens = null;
        double? price = null;
        int rows = 0;
        while (!parser.EndOfData)
        {
            if (++rows > 100000 || parser.ReadFields() is not { } row || row.Length != labels.Length) return null;
            foreach (int i in total >= 0 ? new[] { total } : counts)
                if (i >= 0 && long.TryParse(row[i], NumberStyles.Integer | NumberStyles.AllowThousands,
                    CultureInfo.InvariantCulture, out long value) && value >= 0) tokens = checked((tokens ?? 0) + value);
            if (cost >= 0 && double.TryParse(row[cost].Trim().TrimStart('$'), NumberStyles.Number,
                CultureInfo.InvariantCulture, out double usd) && usd is >= 0 and <= 1000000)
                price = (price ?? 0) + usd;
        }
        return tokens == null && price == null ? null : new UsageMetrics(stamp, [], tokens, null, price);
    }
}

internal sealed record FeedRate(string Group, AiUsageLimit Limit, bool Context = false);

internal sealed record UsageMetrics(DateTime Stamp, IReadOnlyList<FeedRate> Rates, long? Tokens, double? Credits, double? Cost)
{
    internal UsageMetrics? At(DateTime now)
    {
        if (Stamp > now.AddMinutes(1)) return null;
        var active = Rates.Where(r => r.Limit.ResetsAt == null || r.Limit.ResetsAt > now).ToArray();
        return active.Length == 0 && Tokens == null && Credits == null && Cost == null ? null : this with { Rates = active };
    }
}
