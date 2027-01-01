// Modified for Holm Local by mschr703 (2026).
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WinNotch;

internal enum Extra { Weather, Lyrics, Clipboard, Notifications }

internal sealed class AppSettings
{
    public string Language { get; set; } = "system";
    public bool Animations { get; set; } = true;
    /// <summary>The notch and its parts spring into place with a bounce; off, they glide in without overshooting.</summary>
    public bool Bounce { get; set; } = true;
    /// <summary>How far the bounce swings: 1 is normal, 0.5 subtle, up to 1.5 lively.</summary>
    public double BounceLevel { get; set; } = 1;
    /// <summary>The equalizer bars follow the sound that plays (read from the output, nothing is recorded or kept).</summary>
    public bool ReactiveEqualizer { get; set; }
    public bool MiniIdle { get; set; }
    public bool NotchClock { get; set; }
    public bool NotchBattery { get; set; }
    /// <summary>Allow moving the notch along the selected display's top edge.</summary>
    public bool Draggable { get; set; }
    /// <summary>Horizontal centre on the chosen display. Null centres it, 0 and 1 pin it to either edge.</summary>
    public double? NotchPosition { get; set; }
    /// <summary>Shrink to the mini pill while a maximized browser is in front, so the tabs under the notch can be clicked.</summary>
    public bool HideOverBrowsers { get; set; }
    /// <summary>Show media artwork and controls, and allow sleep timer actions. On by default.</summary>
    public bool MediaControls { get; set; } = true;
    /// <summary>Device name of the display the notch sits on; null means the main display.</summary>
    public string? Monitor { get; set; }
    public bool BluetoothBatteries { get; set; }
    /// <summary>Downloads in the Downloads folder show in the notch.</summary>
    public bool Downloads { get; set; }
    /// <summary>Files and folders parked on the shelf, oldest first (only their paths).</summary>
    public List<string> Shelf { get; set; } = new();
    /// <summary>The moon in the open player that sets the sleep timer (it pauses the music after 15, 30 or 60 minutes).</summary>
    public bool SleepTimer { get; set; } = true;
    /// <summary>The notes tool in the open notch.</summary>
    public bool Notes { get; set; } = true;
    /// <summary>The note itself. It stays on this PC.</summary>
    public string NoteText { get; set; } = "";
    /// <summary>Reminders typed into the open notch ("20 min laundry").</summary>
    public bool Reminders { get; set; } = true;
    /// <summary>The reminders waiting; they stay on this PC.</summary>
    public List<Reminder> ReminderList { get; set; } = new();
    /// <summary>The calculator in the open notch.</summary>
    public bool Calculator { get; set; } = true;
    /// <summary>The calculator as a keypad, as on a phone: a big number, round keys, = again repeats. Off: you type the sum.</summary>
    public bool CalculatorKeypad { get; set; }
    /// <summary>Scientific keys in the calculator: √, x², xʸ, 1/x, π, brackets, sin, cos, tan, ln, log, n!.</summary>
    public bool CalculatorScientific { get; set; }
    /// <summary>The mixer in the open notch: a slider per app.</summary>
    public bool AppVolume { get; set; } = true;
    /// <summary>The open notch's start page from top to bottom (<see cref="HomeLayout"/>); empty for Holm's usual order.</summary>
    public List<string> HomeSections { get; set; } = new();
    /// <summary>Sections of the start page you hid: the tool bar, the two cards, or the battery and volume.</summary>
    public List<string> HomeHidden { get; set; } = new();
    /// <summary>Sections of the start page with their two sides swapped (the volume on the left, say).</summary>
    public List<string> HomeSwapped { get; set; } = new();
    /// <summary>The tools in the open notch's bar from left to right; empty for Holm's usual order.</summary>
    public List<string> HomeTools { get; set; } = new();
    /// <summary>Tools hidden from the open notch's bar, independent of their feature switches.</summary>
    public List<string> HomeHiddenTools { get; set; } = new();
    /// <summary>Custom width (in DIPs) of the expanded desktop notch (420–820, default 520).</summary>
    public double ExpandedWidth { get; set; } = DefaultExpandedWidth;

    internal const double DefaultExpandedWidth = 520, MinExpandedWidth = 420, MaxExpandedWidth = 820;

    internal static double ClampExpandedWidth(double width)
        => double.IsFinite(width) && width > 0 ? Math.Clamp(width, MinExpandedWidth, MaxExpandedWidth) : DefaultExpandedWidth;
    /// <summary>The keyboard shortcut (<see cref="HotKeyCombo"/>) opens and closes the notch from anywhere.</summary>
    public bool HotKey { get; set; }
    /// <summary>The shortcut, as "Ctrl+Alt+N" (Holm.Platform HotKeyCombo); Ctrl+H unless chosen in Settings › General.</summary>
    public string HotKeyCombo { get; set; } = "Ctrl+H";
    /// <summary>
    /// The notch stays out of sight, its pop-outs too, and the mouse doesn't open it: only the shortcut shows it and
    /// hides it again. Off by default; this computer only.
    /// </summary>
    public bool HideNotch { get; set; }
    /// <summary>The instrument look (black, white ink, small corners, tool words) in place of the classic one. Applies at the next start.</summary>
    public bool InstrumentLook { get; set; }
    /// <summary>The design's id (<see cref="Designs"/>); empty means Classic, or Instrument when <see cref="InstrumentLook"/> is on. Applies at the next start.</summary>
    public string Design { get; set; } = "";
    /// <summary>The accent colour as "#RRGGBB", or empty for the design's own. Applies at the next start.</summary>
    public string AccentColor { get; set; } = "";
    public bool Calls { get; set; }
    public bool PauseForCalls { get; set; }
    public bool Privacy { get; set; }
    public bool Dictation { get; set; }
    public bool Vpn { get; set; }
    public bool ClearPasswords { get; set; }
    public bool ColorPicker { get; set; }
    public bool WebSearch { get; set; }
    public bool Screenshots { get; set; }
    public bool ScreenshotText { get; set; }
    public bool NotchOnlyPopups { get; set; }
    public bool Connectivity { get; set; }
    public bool CapsLock { get; set; }
    public bool DiskWarning { get; set; }
    public bool DiskWarned { get; set; }
    public bool UsbDrives { get; set; }
    public bool Jelly { get; set; }
    public bool SkyColors { get; set; }
    public bool ShowVerity { get; set; }
    public bool VerityInClosedNotch { get; set; }
    // Older Holm test profiles may contain a numeric WinterMode. Keep their choices dormant.
    [JsonPropertyName("WinterEffectsEnabled")]
    public bool WinterMode { get; set; }
    public bool WinterSidebarHat { get; set; } = true;
    public WinterFeature WinterFeatures { get; set; } = Winter.Defaults;
    public DateOnly? WinterSleighSeen { get; set; }
    public bool WeatherAutoLocation { get; set; }
    public bool QuietHours { get; set; }
    public bool MutePopOuts { get; set; }
    public bool ClosedNotchMessages { get; set; }
    /// <summary>Show status cards for ChatGPT desktop alerts without revealing chat text.</summary>
    public bool ChatGptAlerts { get; set; }
    /// <summary>Allow Discord titles and text on the closed notch. Other apps stay private.</summary>
    public bool DiscordPreview { get; set; }
    /// <summary>Show the Discord voice tab and its accessible controls only when requested.</summary>
    public bool DiscordCallOverlay { get; set; }
    /// <summary>Show enabled Discord activities alongside the main notch. No additional permissions.</summary>
    public bool DiscordDetached { get; set; }
    /// <summary>Keep reading the active call's roster while the separate notch is compact.</summary>
    public bool DiscordCompactParticipants { get; set; }
    /// <summary>Read the current voice channel's visible avatars locally on Windows.</summary>
    public bool DiscordProfilePictures { get; set; }
    /// <summary>Allow Discord's StreamKit voice widget for the current channel.</summary>
    public bool DiscordBackground { get; set; }
    public bool AiLauncher { get; set; }
    public bool NetworkTools { get; set; }
    public bool PingAuthenticator { get; set; }
    public string? EncryptedPing { get; set; }
    public string SearchEngine { get; set; } = "google";
    public string? Ai { get; set; }
    public string? SettingsLockHash { get; set; }
    public DateTime? VerityFedAt { get; set; }
    public string QuietFrom { get; set; } = "22:00";
    public string QuietUntil { get; set; } = "07:00";
    public List<string> QuietVips { get; set; } = new();
    public List<string> MutedApps { get; set; } = new();
    public List<string> AdditionalUsage { get; set; } = new();
    public Dictionary<string, string> ReportFiles { get; set; } = new();
    public bool Weather { get; set; }
    public WeatherPlace? WeatherCity { get; set; }
    public bool Lyrics { get; set; }
    public bool ClipboardHistory { get; set; }
    public bool Notifications { get; set; }
    public bool CodexUsage { get; set; }
    public bool ClaudeUsage { get; set; }
    public bool ClaudeDesktopUsage { get; set; }
    [JsonIgnore] public bool AiUsage => CodexUsage || ClaudeUsage || (ClaudeDesktopUsage && OperatingSystem.IsWindows())
        || AdditionalUsage is { Count: > 0 };
    public bool AiRings { get; set; } = true;
    // Display preferences only. Hiding a ring keeps the provider connected on the usage page.
    public bool ClaudeRing { get; set; } = true;
    public bool CodexRing { get; set; } = true;
    /// <summary>Large clock view: show seconds next to the time.</summary>
    public bool ClockShowSeconds { get; set; } = true;
    /// <summary>Large clock view: show the date under the time.</summary>
    public bool ClockShowDate { get; set; } = true;
    /// <summary>Large clock view: show compact music controls at the bottom (on by default).</summary>
    public bool ClockShowMedia { get; set; } = true;
    /// <summary>Large clock view typography: "light", "bold" or "mono".</summary>
    public string ClockStyle { get; set; } = BigClock.StyleLight;
    /// <summary>Large clock view digit colour: "white", "sky", "amber", "cyan", "green" or "rose".</summary>
    public string ClockColor { get; set; } = BigClock.ColorWhite;
    double? _collapsedScale, _expandedScale;
    double _legacyScale = 1;

    /// <summary>Size of the notch while collapsed; 1 is normal.</summary>
    public double CollapsedScale
    {
        get => _collapsedScale ?? _legacyScale;
        set => _collapsedScale = value;
    }

    /// <summary>Size of the expanded notch; 1 is normal.</summary>
    public double ExpandedScale
    {
        get => _expandedScale ?? _legacyScale;
        set => _expandedScale = value;
    }

    // Read the old shared size as a fallback for either missing setting, regardless of JSON order.
    // Returning null keeps it out of new saves, which always contain the two independent sizes.
    [JsonPropertyName("Scale")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? LegacyScale
    {
        get => null;
        set => _legacyScale = value ?? 1;
    }

    static string FilePath => Path.Combine(Diag.Folder, "settings.json");
    static readonly object SaveGate = new();

    /// <summary>Set while posing for screenshots, which change settings that must never reach your settings file.</summary>
    internal static bool ReadOnly;

    public static AppSettings Load()
    {
        try
        {
            if (Directory.Exists(Diag.Folder)) SecurityGuards.EnsurePrivateDirectory(Diag.Folder);
            if (SecurityGuards.IsLink(FilePath)) return new();
            if (!File.Exists(FilePath)) return new();
            SecurityGuards.SetPrivatePermissions(FilePath);
            var settings = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new();
            settings.MutedApps = NotificationRules.Clean(settings.MutedApps);
            settings.QuietVips = NotificationRules.Clean(settings.QuietVips);
            settings.ReportFiles ??= new();
            settings.AdditionalUsage = NotificationRules.Clean(settings.AdditionalUsage);
            settings.AdditionalUsage.RemoveAll(id => !Array.Exists(UsageFeed.All, f => f.Id == id));
            return settings;
        }
        catch (Exception ex)
        {
            // Defaults are saved over the file soon: keep the unreadable one (for example, your notes) beside it.
            Diag.Log("Settings unreadable, kept as settings.json.corrupt: " + ex.Message);
            try { File.Copy(FilePath, FilePath + ".corrupt", overwrite: true); } catch { }
            return new();
        }
    }

    public void Save() => TrySave();
    internal bool Persist() => ReadOnly || TrySave();

    internal bool Enabled(Extra feature) => feature switch
    {
        Extra.Weather => Weather,
        Extra.Lyrics => Lyrics,
        Extra.Clipboard => ClipboardHistory,
        Extra.Notifications => Notifications,
        _ => throw new ArgumentOutOfRangeException(nameof(feature)),
    };

    internal bool TrySetExtra(Extra feature, bool enabled, string? folder = null)
    {
        bool previous = Enabled(feature);
        void Set(bool value)
        {
            switch (feature)
            {
                case Extra.Weather: Weather = value; break;
                case Extra.Lyrics: Lyrics = value; break;
                case Extra.Clipboard: ClipboardHistory = value; break;
                case Extra.Notifications: Notifications = value; break;
            }
        }
        Set(enabled);
        if (ReadOnly || TrySave(folder)) return true;
        // Never start without a successful opt-in. An off switch still stops the service for this session.
        if (enabled) Set(previous);
        return false;
    }

    internal bool TrySetCity(WeatherPlace? place, string? folder = null)
    {
        if (place != null && (!Weather || !place.IsValid)) return false;
        var previous = WeatherCity;
        WeatherCity = place;
        if (ReadOnly || TrySave(folder)) return true;
        WeatherCity = previous;
        return false;
    }
    // Do not turn on a listener if the opt-in failed to persist. Stopping always takes effect.
    internal bool ChangeSwitch(bool before, bool on, Action<bool> assign, string? folder = null)
    {
        if (before == on) return true;
        assign(on);
        if (ReadOnly || TrySave(folder)) return true;
        if (on) assign(before);
        return false;
    }
    internal bool TrySetUsage(AiTool tool, bool enabled, string? folder = null)
    {
        bool codex = CodexUsage, claude = ClaudeUsage, desktop = ClaudeDesktopUsage;
        switch (tool)
        {
            case AiTool.Codex: CodexUsage = enabled; break;
            case AiTool.ClaudeCode: ClaudeUsage = enabled; break;
            case AiTool.ClaudeDesktop: ClaudeDesktopUsage = enabled; break;
            default: return false;
        }
        if (ReadOnly || TrySave(folder)) return true;
        CodexUsage = codex;
        ClaudeUsage = claude;
        ClaudeDesktopUsage = desktop;
        return false;
    }

    bool TrySave(string? folder = null)
    {
        if (ReadOnly) return false;
        lock (SaveGate)
        {
            try
            {
                folder ??= Diag.Folder;
                SecurityGuards.EnsurePrivateDirectory(folder);
                SecurityGuards.WritePrivateFile(Path.Combine(folder, "settings.json"), JsonSerializer.Serialize(this));
                return true;
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Diag.Log("Settings save: " + ex.GetType().Name);
                return false;
            }
        }
    }
}

internal static class Diag
{
    public static bool Enabled;
    /// <summary>Holm's data: settings, notes and reminders. The tests point it at a folder of their own (Holm.Tests/TestSetup.cs).
    /// Create: without it .NET answers "" when ~/.config doesn't exist yet (a fresh Linux account), and Holm quit without a word.</summary>
    public static string Folder { get; internal set; } = DevFolder ?? Path.Combine(Environment.GetFolderPath(OperatingSystem.IsWindows() ? Environment.SpecialFolder.LocalApplicationData : Environment.SpecialFolder.ApplicationData, Environment.SpecialFolderOption.Create), "HolmLocal");

    /// <summary>Dev and bench builds only: HOLM_DATA=folder runs Holm on test data beside your own Holm (measurements, snapshots).</summary>
    public static string? DevFolder =>
#if DEBUG || BENCH
        Environment.GetEnvironmentVariable("HOLM_DATA") is { Length: > 0 } folder ? folder :
#endif
        null;

    public static void Log(string message)
    {
        if (Enabled) Write("diag.log", message);
    }

    public static void Error(Exception ex) => Write("error.log", ex.ToString());

    static readonly object WriteGate = new();

    /// <summary>
    /// One writer at a time (log lines from several threads never interleave). The log is created private, 0600 on
    /// Unix, before the first line goes in, through the open handle; a link in its place is refused, not followed.
    /// </summary>
    static void Write(string file, string message)
    {
        try
        {
            lock (WriteGate)
            {
                SecurityGuards.EnsurePrivateDirectory(Folder);
                string logPath = Path.Combine(Folder, file);
                if (SecurityGuards.IsLink(logPath)) return;
                var options = new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.ReadWrite | FileShare.Delete };
                if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
                using var stream = new FileStream(logPath, options);
                SecurityGuards.SetPrivatePermissions(stream);
                byte[] line = new System.Text.UTF8Encoding(false).GetBytes($"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}");
                stream.Write(line, 0, line.Length);
            }
        }
        catch { }
    }
}
