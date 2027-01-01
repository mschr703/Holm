// Modified for Holm Local by mschr703 (2026).
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using System.Threading.Tasks;

namespace WinNotch;

/// <summary>A portable profile. Only actual preferences cross the file boundary, in either direction.</summary>
internal sealed record SettingsBackup(int Version, bool StartAtSignIn, AppSettings Settings, JsonElement? CustomDesign)
{
    internal const int MaxBytes = 256 * 1024;
    const int CurrentVersion = 1;

    // Share the settings wire format without ever serializing local content, keys, paths or account data.
    // New switches are preferences by default. Other additions need an explicit decision here.
    static bool Portable(JsonPropertyInfo p) => p.Get != null && p.Set != null && (
        p.PropertyType == typeof(bool) && p.Name != nameof(AppSettings.DiskWarned) ||
        p.Name is nameof(AppSettings.Language) or nameof(AppSettings.Design) or nameof(AppSettings.AccentColor)
            or nameof(AppSettings.BounceLevel) or nameof(AppSettings.CollapsedScale) or nameof(AppSettings.ExpandedScale)
            or nameof(AppSettings.ExpandedWidth) or nameof(AppSettings.Monitor) or nameof(AppSettings.NotchPosition)
            or nameof(AppSettings.HomeSections) or nameof(AppSettings.HomeHidden) or nameof(AppSettings.HomeSwapped)
            or nameof(AppSettings.HomeTools) or nameof(AppSettings.HomeHiddenTools) or nameof(AppSettings.HotKeyCombo)
            or nameof(AppSettings.SearchEngine) or nameof(AppSettings.Ai) or nameof(AppSettings.AdditionalUsage)
            or nameof(AppSettings.ClockColor) or nameof(AppSettings.ClockStyle) or nameof(AppSettings.WinterFeatures)
            or nameof(AppSettings.QuietFrom) or nameof(AppSettings.QuietUntil) or nameof(AppSettings.QuietVips)
            or nameof(AppSettings.MutedApps) or nameof(AppSettings.WeatherCity));

    static readonly JsonSerializerOptions Options = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver().WithAddedModifier(info =>
        {
            if (info.Type != typeof(AppSettings)) return;
            foreach (var p in info.Properties.ToArray())
            {
                if (!Portable(p)) info.Properties.Remove(p);
                // Version 1 was first exported by test build 15. A newer opt-in
                // missing from that file must start disabled, not block restore.
                else p.IsRequired = p.Name is not (nameof(AppSettings.DiscordBackground) or nameof(AppSettings.ChatGptAlerts));
            }
        }),
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8,
        WriteIndented = true,
    };

    internal static byte[] Export(AppSettings settings, bool startAtSignIn, string? designs = null)
    {
        JsonElement? custom = null;
        if (settings.Design.StartsWith("custom-", StringComparison.Ordinal))
        {
            var selected = Designs.LoadImported(designs ?? Designs.Folder).FirstOrDefault(d => d.Id == settings.Design);
            custom = Theme(selected ?? throw new InvalidDataException());
        }
        var backup = new SettingsBackup(CurrentVersion, startAtSignIn, settings, custom);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(backup, Options);
        Parse(bytes); // Never offer a backup which cannot be restored.
        return bytes;
    }

    internal static void Write(string? path, AppSettings settings, bool startAtSignIn)
    {
        string data = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Diag.Folder)) + Path.DirectorySeparatorChar;
        if (!SecurityGuards.TryNormalizeRevealPath(path, out string file)
            || !Path.GetExtension(file).Equals(".json", StringComparison.OrdinalIgnoreCase)
            || file.StartsWith(data, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new IOException();
        SecurityGuards.WritePrivateFile(file, Export(settings, startAtSignIn));
    }

    internal static async Task<SettingsBackup> ReadAsync(string path)
    {
        if (SecurityGuards.IsLink(path)) throw new InvalidDataException();
        await using var file = File.OpenRead(path);
        return Parse(await BoundedIo.ReadAllBytesAsync(file, MaxBytes));
    }

    internal static SettingsBackup Parse(byte[] bytes)
    {
        if (bytes.Length > MaxBytes) throw new InvalidDataException();
        var backup = JsonSerializer.Deserialize<SettingsBackup>(bytes, Options);
        if (backup is not { Version: CurrentVersion }) throw new InvalidDataException();
        var s = backup.Settings;
        static bool Label(string? value) => value == null || value.Length <= 256 && !value.Any(char.IsControl);
        if (!Label(s.Monitor) || !Label(s.Language) || !Label(s.Ai) || !Label(s.HotKeyCombo)
            || s.BounceLevel is < 0 or > Spring.MaxBounce || s.NotchPosition is < 0 or > 1
            || s.CollapsedScale is < 0.7 or > 1.5 || s.ExpandedScale is < 0.7 or > 1.5
            || s.ExpandedWidth != AppSettings.ClampExpandedWidth(s.ExpandedWidth)
            || s.AccentColor.Length != 0 && !Designs.TryColor(s.AccentColor, out _)
            || BigClock.NormalizeStyle(s.ClockStyle) != s.ClockStyle || BigClock.NormalizeColor(s.ClockColor) != s.ClockColor
            || WebSearch.Find(s.SearchEngine).Id != s.SearchEngine || s.WeatherCity is { IsValid: false }
            || QuietHours.Parse(s.QuietFrom) == null || QuietHours.Parse(s.QuietUntil) == null
            || !s.QuietVips.SequenceEqual(NotificationRules.Clean(s.QuietVips))
            || !s.MutedApps.SequenceEqual(NotificationRules.Clean(s.MutedApps))
            || !s.AdditionalUsage.SequenceEqual(NotificationRules.Clean(s.AdditionalUsage))
            || s.AdditionalUsage.Any(id => !UsageFeed.All.Any(feed => feed.Id == id)))
            throw new InvalidDataException();
        HomeLayout.Read(s).Write(s);
        if (backup.CustomDesign is { } custom)
        {
            if (!Designs.Parse(custom.GetRawText(), out var theme, out _) || theme == null || theme.Id != s.Design)
                throw new InvalidDataException();
            return backup with { CustomDesign = Theme(theme) };
        }
        if (s.Design != "" && !Designs.BuiltIn.Any(d => d.Id == s.Design)) throw new InvalidDataException();
        return backup;
    }

    // Reconstruct from the parsed theme, so its original path, comments and arbitrary extra fields stay local.
    static JsonElement Theme(Design d)
    {
        static string Color(uint c) => $"#{c:X8}";
        return JsonSerializer.SerializeToElement(new
        {
            name = d.Name, description = d.Description, layout = d.Instrument ? "instrument" : "classic",
            coverColors = d.Wash, coverShade = d.Shade, fill = d.Fill.Select(Color), fillKind = d.FillKind,
            edge = Color(d.Edge), edgeWidth = d.EdgeWidth, glow = d.Glow, ink = Color(d.Ink),
            accent = Color(d.Accent), toggle = Color(d.ToggleColor), panel = Color(d.Panel), sidebar = Color(d.Sidebar),
            card = Color(d.CardColor), cardStrong = Color(d.CardStrongColor), hover = Color(d.HoverColor),
            selected = Color(d.SelectedColor), line = Color(d.LineColor), windowEdge = Color(d.WindowEdgeColor),
            dim = Color(d.DimColor), faint = Color(d.FaintColor), shadow = Color(d.Shadow),
            corners = d.Corners, glass = d.Glass, font = d.Font, caps = d.Caps,
        });
    }

    static void CopyPreferences(AppSettings from, AppSettings to)
    {
        foreach (var p in Options.GetTypeInfo(typeof(AppSettings)).Properties)
            p.Set!(to, p.Get!(from));
    }

    /// <summary>Apply to the live profile so a last save at shutdown cannot overwrite the import.</summary>
    internal bool Restore(AppSettings target, Func<bool> persist, string? designs = null)
    {
        var before = new AppSettings();
        CopyPreferences(target, before);
        string? changed = null;
        string? previous = null;
        bool saved = false;
        try
        {
            if (CustomDesign is { } custom)
            {
                designs ??= Designs.Folder;
                SecurityGuards.EnsurePrivateDirectory(designs);
                // Only use the id generated by the design parser, never an input path.
                if (!Designs.Parse(custom.GetRawText(), out var d, out _) || d == null || d.Id != Settings.Design)
                    throw new InvalidDataException();
                var existing = Designs.LoadImported(designs).FirstOrDefault(t => t.Id == d.Id);
                // Preserve comments, metadata and the user's original filename when
                // the installed design already produces the exact requested look.
                if (existing == null || !JsonElement.DeepEquals(Theme(existing), custom))
                {
                    string path = Path.Combine(designs, d.Id + ".json");
                    if (SecurityGuards.IsLink(path)) throw new IOException();
                    if (File.Exists(path))
                    {
                        if (new FileInfo(path).Length > Designs.MaxFileBytes) throw new IOException();
                        // Preserve the old design even after a successful import. The
                        // .bak extension keeps it out of the list of active designs.
                        previous = path + "." + Guid.NewGuid().ToString("N") + ".bak";
                        SecurityGuards.WritePrivateFile(previous, File.ReadAllBytes(path));
                    }
                    SecurityGuards.WritePrivateFile(path, custom.GetRawText());
                    changed = path;
                    if (Designs.LoadImported(designs).FirstOrDefault(t => t.Id == d.Id)?.Source != path)
                        throw new IOException();
                }
            }
            CopyPreferences(Settings, target);
            return saved = persist();
        }
        finally
        {
            if (!saved)
            {
                CopyPreferences(before, target);
                if (changed != null)
                {
                    if (previous == null) File.Delete(changed);
                    else File.Move(previous, changed, overwrite: true);
                }
            }
        }
    }
}
