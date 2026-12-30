using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.IO;

namespace WinNotch.Tests;

public sealed class UsageFeedTests
{
    static UsageFeed Feed(string id) => UsageFeed.All.Single(x => x.Id == id);
    static readonly DateTime Now = new(2026, 12, 21, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Antigravity_reads_both_group_formats_and_filters_resets()
    {
        const string input = """
            {"command":{"data":{"groups":[{"name":"Sample","buckets":[
              {"id":"gemini-weekly","remaining_fraction":0.92,"reset_time":"2026-12-22T18:00:00Z"},
              {"bucketId":"gemini-5h","remainingFraction":0.77,"resetTime":"2026-12-20T22:30:00Z"},
              {"id":"other","remaining_fraction":null},
              {"id":"bad","remaining_fraction":3}]}]}}}
            """;
        var data = Feed("antigravity").Parse(input, Now);
        Assert.NotNull(data);
        Assert.Equal(2, data.Rates.Count);
        Assert.Equal(300, data.Rates[1].Limit.WindowMinutes);
        var rate = Assert.Single(data.At(Now)!.Rates);
        Assert.Equal(10080, rate.Limit.WindowMinutes);
        Assert.Equal(8d, rate.Limit.UsedPercent, 6);
        Assert.Null(data.At(Now.AddDays(2)));
    }

    [Fact]
    public void Gemini_sums_token_totals_and_does_not_invent_an_account_limit()
    {
        var data = Feed("gemini").Parse("""{"stats":{"models":{"a":{"tokens":{"total":23}},"b":{"tokens":{"total":17}}}}}""", Now);
        Assert.Equal(40L, data!.Tokens);
        Assert.Empty(data.Rates);
    }

    [Fact]
    public void GitHub_reports_credits_separately_from_requests()
    {
        var data = Feed("copilot").Parse("""
            {"usageItems":[{"unitType":"ai-credits","grossQuantity":4.5},
            {"unitType":"requests","grossQuantity":8},{"unitType":"ai-credits","grossQuantity":2}]}
            """, Now);
        Assert.Equal(6.5, data!.Credits);
        Assert.Empty(data.Rates);
    }

    [Fact]
    public void Pi_context_is_explicitly_labelled_and_session_data_stays_numeric()
    {
        var data = Feed("pi").Parse("""{"data":{"tokens":{"total":450},"cost":0.23,"contextUsage":{"percent":7.8}}}""", Now);
        Assert.Equal(450L, data!.Tokens);
        Assert.Equal(0.23, data.Cost);
        Assert.True(Assert.Single(data.Rates).Context);
    }

    [Fact]
    public void Cursor_csv_export_handles_quotes_and_included_events()
    {
        var data = Feed("cursor").Parse("Date,Model,Total Tokens,Cost\n2026-12-21,\"sample, v1\",\"2,000\",Included\n2026-12-20,example,500,$0.09", Now, true);
        Assert.Equal(2500L, data!.Tokens);
        Assert.Equal(0.09, data.Cost);
        Assert.Null(Feed("pi").Parse("Date,Total Tokens\n2026-12-21,100", Now, true));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{broken")]
    [InlineData("""{"provider":"other","used_percent":10}""")]
    [InlineData("""{"used_percent":1000}""")]
    [InlineData("""{"used_percent":-0.01}""")]
    public void Rejects_unknown_and_invalid_reports(string input)
        => Assert.Null(Feed("pi").Parse(input, Now));

    [Fact]
    public async Task Linked_report_can_be_replaced_without_reconnecting()
    {
        string path = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N") + ".json");
        try
        {
            foreach (int value in new[] { 22, 56 })
            {
                await File.WriteAllTextAsync(path, "{\"used_percent\":" + value + "}");
                var snapshot = await Feed("pi").ReadAsync(path, CancellationToken.None);
                Assert.Equal(value, snapshot!.Rates.Single().Limit.UsedPercent);
            }
        }
        finally { File.Delete(path); }
    }
}
