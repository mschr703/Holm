using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WinNotch;

/// <summary>
/// The official Codex app-server protocol over a child process's standard streams.
/// No network listener, session creation, prompts, sign-in flow or access to the CLI's stored credentials.
/// </summary>
internal static class CodexUsage
{
    const int MaxReply = 256 * 1024;

    internal static string? FindExecutable(string? path) => FindTool(path, "codex");

    internal static string? FindTool(string? path, string tool)
    {
        if (tool is not ("codex" or "gh" or "agy")) return null;
        // Never consult the working directory, a relative PATH entry or a shell wrapper on Windows.
        string name = OperatingSystem.IsWindows() ? tool + ".exe" : tool;
        foreach (string entry in (path ?? "").Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            try
            {
                if (!SecurityGuards.TryNormalizeRevealPath(entry, out var dir)
                    || StringComparer.OrdinalIgnoreCase.Equals(dir, Environment.CurrentDirectory)) continue;
                string file = Path.Combine(dir, name);
                if (File.Exists(file) && (OperatingSystem.IsWindows() ||
                    (File.GetUnixFileMode(file) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0))
                    return file;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }

    internal static async Task<AiUsageSnapshot?> ReadAsync(string executable, CancellationToken token)
    {
        if (!Path.IsPathFullyQualified(executable)) throw new ArgumentException("Expected an absolute CLI path.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(TimeSpan.FromSeconds(20));
        var start = new ProcessStartInfo
        {
            FileName = executable, WorkingDirectory = Diag.Folder, UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8,
            // Apply these to this child only. A plain server startup can also refresh the plugin catalog.
            ArgumentList =
            {
                "app-server", "--listen", "stdio://",
                "-c", "analytics.enabled=false", "-c", "check_for_update_on_startup=false",
                "-c", "features.plugins=false", "-c", "features.apps=false",
            },
        };
        token.ThrowIfCancellationRequested();
        using var child = Process.Start(start) ?? throw new IOException("Unable to start Codex.");
        var discard = child.StandardError.BaseStream.CopyToAsync(Stream.Null, timeout.Token);
        try
        {
            return await QueryAsync(child.StandardOutput, child.StandardInput, timeout.Token).ConfigureAwait(false);
        }
        finally
        {
            // Give the CLI a chance to shut down normally on EOF, including when a request failed.
            try
            {
                child.StandardInput.Close();
                using var grace = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await child.WaitForExitAsync(grace.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            timeout.Cancel();
            try { await discard.ConfigureAwait(false); }
            catch (Exception ex) when (ex is OperationCanceledException or IOException) { }
        }
    }

    internal static async Task<AiUsageSnapshot?> QueryAsync(TextReader input, TextWriter output, CancellationToken token)
    {
        var replies = new Replies(input);
        var version = System.Reflection.Assembly.GetEntryAssembly()?.GetName().Version?.ToString(3) ?? "1.0.0";
        await Send(new { method = "initialize", id = 1, @params = new { clientInfo = new { name = "holm_local", title = "Holm Local", version } } });
        using var init = await replies.ReadAsync(1, token).ConfigureAwait(false);
        if (init == null) return null;
        await Send(new { method = "initialized", @params = new { } });
        await Send(new { method = "account/rateLimits/read", id = 2 });
        using var reply = await replies.ReadAsync(2, token).ConfigureAwait(false);
        return reply == null ? null : UsageReport.Codex(reply.RootElement.GetProperty("result"), DateTime.UtcNow);

        async Task Send(object message)
        {
            await output.WriteLineAsync(JsonSerializer.Serialize(message).AsMemory(), token).ConfigureAwait(false);
            await output.FlushAsync(token).ConfigureAwait(false);
        }
    }

    // One request in flight. A notification can precede either response. Keep unread bytes across calls.
    sealed class Replies(TextReader input)
    {
        readonly char[] _buffer = new char[4096];
        int _offset, _length;

        internal async Task<JsonDocument?> ReadAsync(int id, CancellationToken token)
        {
            var line = new StringBuilder();
            for (int total = 0; total < MaxReply; total++)
            {
                if (_offset >= _length)
                {
                    _length = await input.ReadAsync(_buffer.AsMemory(), token).ConfigureAwait(false);
                    if (_length == 0) break;
                    _offset = 0;
                }
                char next = _buffer[_offset++];
                if (next != '\n') { line.Append(next); continue; }
                if (line.Length == 0) continue;
                var response = JsonDocument.Parse(line.ToString());
                line.Clear();
                if (UsageReport.Int(UsageReport.Property(response.RootElement, "id")) != id)
                {
                    response.Dispose();
                    continue;
                }
                if (UsageReport.Property(response.RootElement, "result").ValueKind == JsonValueKind.Object)
                    return response;
                response.Dispose();
                return null;
            }
            return null;
        }
    }
}
