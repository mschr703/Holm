using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace WinNotch;

internal static class UsageCommands
{
    // Only the two documented status commands. Authentication belongs to each installed CLI.
    internal static async Task<UsageMetrics?> QueryAsync(UsageFeed feed, CancellationToken token)
    {
        string? tool = feed.Id switch { "antigravity" => "agy", "copilot" => "gh", _ => null };
        if (tool == null) return null;
        string? path = CodexUsage.FindTool(Environment.GetEnvironmentVariable("PATH"), tool);
        if (path == null) return null;
        string? report;
        if (tool == "agy")
            report = await RunAsync(path, ["usage", "--json"], token);
        else
        {
            // The personal billing endpoint can only describe the signed-in user's own plan.
            string? name = (await RunAsync(path, ["api", "--hostname", "github.com", "user", "--jq", ".login"], token))?.Trim();
            if (name is not { Length: > 0 and <= 39 } || name.Any(ch => !char.IsAsciiLetterOrDigit(ch) && ch != '-')) return null;
            report = await RunAsync(path, ["api", "--hostname", "github.com",
                "users/" + name + "/settings/billing/ai_credit/usage"], token);
        }
        return report == null ? null : feed.Parse(report, DateTime.UtcNow);
    }

    static async Task<string?> RunAsync(string executable, string[] arguments, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        var start = new ProcessStartInfo
        {
            FileName = executable, WorkingDirectory = Diag.Folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
        };
        start.Environment["GH_PROMPT_DISABLED"] = "1";
        start.Environment["GH_NO_UPDATE_NOTIFIER"] = "1";
        start.Environment["GH_NO_EXTENSION_UPDATE_NOTIFIER"] = "1";
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start);
        if (process == null) return null;
        process.StandardInput.Close();
        var discard = process.StandardError.BaseStream.CopyToAsync(Stream.Null, limit.Token);
        try
        {
            var bytes = await BoundedIo.ReadAllBytesAsync(process.StandardOutput.BaseStream, 1024 * 1024, limit.Token);
            await process.WaitForExitAsync(limit.Token);
            return process.ExitCode == 0 ? Encoding.UTF8.GetString(bytes) : null;
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            limit.Cancel();
            try { await discard; }
            catch (Exception ex) when (ex is IOException or OperationCanceledException) { }
        }
    }
}
