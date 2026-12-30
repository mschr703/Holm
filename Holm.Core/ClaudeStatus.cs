using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;

namespace WinNotch;

/// <summary>Claude Code's documented statusLine input. Keep only the two limits and the time of the report.</summary>
internal static class ClaudeStatus
{
    internal const string Switch = "--claude-statusline";
    internal static string Cache => Path.Combine(Diag.Folder, "claude-usage.json");

    internal static string SettingsFile
    {
        get
        {
            string? configured = Environment.GetEnvironmentVariable("CLAUDE_CONFIG_DIR");
            string folder = string.IsNullOrEmpty(configured)
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".claude") : configured;
            if (!SecurityGuards.TryNormalizeRevealPath(folder, out string local))
                throw new IOException("Claude Code requires a local configuration folder.");
            return Path.Combine(local, "settings.json");
        }
    }

    // The title of a project, its paths, the session ID and any other fields stay out of our cache and output.
    internal static string Capture(Stream input, string cache, DateTime now)
    {
        using var doc = ParseBounded(input, 256 * 1024);
        var report = UsageReport.Claude(doc.RootElement, now);
        if (report == null) return "Claude Code";
        SecurityGuards.WritePrivateFile(cache, JsonSerializer.Serialize(report));
        return string.Join("  ", report.Limits.Select(l => FormattableString.Invariant(
            $"{(l.WindowMinutes == 300 ? "5h" : "7d")} {l.UsedPercent:0}%")));
    }

    internal static AiUsageSnapshot? Read(string cache, DateTime now)
    {
        if (!File.Exists(cache) || SecurityGuards.IsLink(cache)) return null;
        using var file = new FileStream(cache, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
        using var doc = ParseBounded(file, 8192);
        var report = doc.Deserialize<AiUsageSnapshot>();
        if (report?.Tool != AiTool.ClaudeCode || report.Limits is not { Count: 1 or 2 }
            || report.Limits.Any(l => l == null || l.UsedPercent is < 0 or > 100 || !double.IsFinite(l.UsedPercent)
                || l.WindowMinutes is not (300 or 10080))) return null;
        return report.At(now);
    }

    static JsonDocument ParseBounded(Stream input, int max)
    {
        var buffer = new byte[max + 1];
        int length = input.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
        if (length > max) throw new InvalidDataException("Status input too large.");
        return JsonDocument.Parse(buffer.AsMemory(0, length));
    }

    // Claude invokes a command via the user's shell. Quote absolute executable paths only, no user-controlled flags.
    internal static string Command(string[] executable)
    {
        if (executable.Length is < 1 or > 2) throw new ArgumentException("Expected an executable.");
        string Quote(string path)
        {
            if (!SecurityGuards.TryNormalizeRevealPath(path, out _) || path.Any(c => !char.IsLetterOrDigit(c) && !" _-./\\:()[]+".Contains(c)))
                throw new ArgumentException("Unsupported characters in the app path.");
            path = OperatingSystem.IsWindows() ? path.Replace('\\', '/') : path;
            return "'" + path + "'";
        }
        // Claude Code on Windows uses Git Bash if installed, otherwise PowerShell.
        bool powershell = OperatingSystem.IsWindows()
            && !File.Exists(Environment.GetEnvironmentVariable("CLAUDE_CODE_GIT_BASH_PATH"))
            && !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "bin", "bash.exe"))
            && !File.Exists(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Git", "bin", "bash.exe"));
        return (powershell ? "& " : "") + string.Join(" ", executable.Select(Quote)) + " " + Switch;
    }

    internal enum Change { Connected, Disconnected, Existing, Unavailable }

    /// <summary>
    /// Called only on an explicit settings action. Refuse an existing custom status line. Leave all unrelated JSON
    /// byte-for-byte intact, including formatting. Disconnect removes only the command belonging to this copy.
    /// </summary>
    internal static Change Configure(string file, string command, bool connect)
        => Configure(file, command, connect, out _);

    internal static Change Configure(string file, string command, bool connect, out bool inserted)
    {
        inserted = false;
        try
        {
            var directory = Path.GetDirectoryName(file);
            if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory) || SecurityGuards.IsLink(directory)
                || SecurityGuards.IsLink(file)) return Change.Unavailable;
            if (File.Exists(file) && new FileInfo(file).Length > 1024 * 1024) return Change.Unavailable;
            byte[]? original = File.Exists(file) ? File.ReadAllBytes(file) : null;
            byte[] bytes = original ?? "{}"u8.ToArray();
            int bom = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble) ? Encoding.UTF8.Preamble.Length : 0;
            using var doc = JsonDocument.Parse(bytes.AsMemory(bom));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return Change.Unavailable;
            var properties = doc.RootElement.EnumerateObject().ToList();
            var matches = properties.Where(p => p.NameEquals("statusLine")).ToList();
            if (matches.Count > 1) return Change.Existing;
            if (matches.Count == 1)
            {
                var value = matches[0].Value;
                if (value.ValueKind != JsonValueKind.Object || value.EnumerateObject().Count() != 2
                    || !IsString(value, "type", "command") || !IsString(value, "command", command))
                    return Change.Existing;
                if (connect) return Change.Connected;
            }
            else if (!connect) return Change.Disconnected;

            string updated;
            string text = Encoding.UTF8.GetString(bytes);
            if (connect)
            {
                string setting = JsonSerializer.Serialize(new { type = "command", command });
                updated = text.Insert(text.IndexOf('{') + 1, "\n  \"statusLine\": " + setting + (properties.Count == 0 ? "" : ","));
            }
            else
            {
                // Find the property's exact byte span, even if Claude has since rewritten the file.
                var reader = new Utf8JsonReader(bytes.AsSpan(bom));
                int comma = -1, from = -1, to = -1;
                while (reader.Read())
                {
                    if (reader.TokenType != JsonTokenType.PropertyName || reader.CurrentDepth != 1) continue;
                    bool ours = reader.ValueTextEquals("statusLine");
                    int key = bom + (int)reader.TokenStartIndex;
                    reader.Skip();
                    int end = bom + (int)reader.BytesConsumed;
                    if (!ours) { comma = end; continue; }
                    from = key;
                    to = end;
                    while (to < bytes.Length && char.IsWhiteSpace((char)bytes[to])) to++;
                    if (to < bytes.Length && bytes[to] == ',') to++;
                    else if (comma >= 0) from = comma;
                    else to = end; // preserve whitespace from an otherwise empty object
                    if (from >= 3 && bytes.AsSpan(from - 3, 3).SequenceEqual("\n  "u8)) from -= 3;
                    break;
                }
                if (from < 0 || to < from) return Change.Unavailable;
                updated = Encoding.UTF8.GetString(bytes, 0, from) + Encoding.UTF8.GetString(bytes, to, bytes.Length - to);
            }
            using var verify = JsonDocument.Parse(updated.TrimStart('\uFEFF'));
            if (original == null)
            {
                using var created = SecurityGuards.OpenNewPrivateFile(file);
                created.Write(Encoding.UTF8.GetBytes(updated));
            }
            else
            {
                if (!File.ReadAllBytes(file).AsSpan().SequenceEqual(original)) return Change.Unavailable;
                SecurityGuards.WritePrivateFile(file, updated);
            }
            inserted = connect;
            return connect ? Change.Connected : Change.Disconnected;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException)
        {
            return Change.Unavailable;
        }
    }

    static bool IsString(JsonElement obj, string key, string expected) =>
        obj.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String && value.GetString() == expected;
}
