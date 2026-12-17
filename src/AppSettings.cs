using System.Text.Json;
using System.Text.Json.Serialization;

namespace ResourceLens;

public sealed partial class AppSettings
{
    /// <summary>Seconds between snapshots (1 - 600).</summary>
    public int IntervalSeconds { get; set; } = 5;

    public bool TrackCpu { get; set; } = true;
    public bool TrackMemory { get; set; } = true;
    public bool TrackDisk { get; set; } = true;
    public bool TrackNetwork { get; set; } = true;
    public bool TrackGpu { get; set; } = true;

    /// <summary>Temperatures, clock speeds, power, fans and GPU memory.</summary>
    public bool TrackSensors { get; set; } = true;

    /// <summary>Record per-process history (top consumers each snapshot).</summary>
    public bool TrackProcesses { get; set; } = true;

    /// <summary>Per-process network via ETW. Needs administrator rights.</summary>
    public bool PerProcessNetwork { get; set; } = true;

    /// <summary>How many top processes (per metric) are stored each snapshot.</summary>
    public int TopProcesses { get; set; } = 20;

    /// <summary>How many individual processes (PIDs) are stored per metric each snapshot.</summary>
    public int TopInstances { get; set; } = 30;

    /// <summary>
    /// The ACPI thermal zone as a CPU-temperature source. null = automatic: off on a PC with a battery (reading it
    /// wakes the embedded controller on laptops), on otherwise. true / false = the user's explicit choice.
    /// </summary>
    public bool? AcpiThermal { get; set; }

    /// <summary>
    /// The one-time notice for PCs whose only CPU temperature came from ACPI before it became optional:
    /// 0 = not decided yet, 1 = to be shown, 2 = settled. Set by the app, never by the settings page.
    /// </summary>
    public int AcpiNotice { get; set; }

    /// <summary>Record the title of the window in the foreground with every snapshot.</summary>
    public bool RecordWindowTitles { get; set; } = true;

    /// <summary>Applications (executable names) whose window titles are never read or recorded.</summary>
    public List<string> TitleExcludedApps { get; set; } = new();

    /// <summary>
    /// Recording paused: 0 = recording, -1 = until resumed by hand, otherwise the Unix time (ms) it resumes at.
    /// ("Until restart" is not stored: it ends with the process.) Set by the app, never by the settings page.
    /// </summary>
    public long PausedUntil { get; set; }

    /// <summary>Days during which every snapshot is kept as-is before being compacted to 1-minute averages.</summary>
    public int FullResolutionDays { get; set; } = 7;

    /// <summary>Run in Windows "efficiency mode" (EcoQoS) while the dashboard is closed.</summary>
    public bool EfficiencyMode { get; set; } = true;

    public int RetentionDays { get; set; } = 30;

    /// <summary>
    /// Start with Windows (the per-user Run entry). The 1.4.x option "start with Windows as administrator"
    /// (autostartElevated) is gone: a stored value is no longer read, and is dropped at the next save.
    /// </summary>
    public bool Autostart { get; set; } = true;

    /// <summary>
    /// The one-time notice about the elevated logon task an earlier version left: 0 = not seen yet, 1 = to be shown,
    /// 2 = answered (or the task is gone). Set by the app, never by the settings page.
    /// </summary>
    public int LegacyTaskNotice { get; set; }

    public bool AlertsEnabled { get; set; } = true;
    public int AlertMemoryPercent { get; set; } = 90;
    public int AlertCpuPercent { get; set; } = 95;
    public int AlertSustainSeconds { get; set; } = 60;
    public int AlertTempC { get; set; } = 90;

    /// <summary>
    /// Dashboard items the user chose to hide ("page:perf", "insights:leaks", "moments:temp", …).
    /// Display only: recording is never affected.
    /// </summary>
    public List<string> Hidden { get; set; } = new();

    // ---- Gaming overlay (always-on-top, click-through mini panel) ----
    public bool OverlayEnabled { get; set; } = false;
    /// <summary>tl, tr, bl, br</summary>
    public string OverlayCorner { get; set; } = "tl";
    public List<string> OverlayItems { get; set; } = new() { "cpu", "cpuTemp", "cpuClock", "gpu", "gpuTemp", "ram", "vram", "time" };
    /// <summary>Background opacity in percent.</summary>
    public int OverlayOpacity { get; set; } = 65;
    /// <summary>Text size in percent.</summary>
    public int OverlayScale { get; set; } = 100;
    /// <summary>Ctrl+Shift+O shows / hides the overlay.</summary>
    public bool OverlayHotkey { get; set; } = true;

    /// <summary>Animated (smooth) wheel scrolling in the dashboard. Off = the page follows the wheel instantly.</summary>
    public bool SmoothScrolling { get; set; } = false;

    /// <summary>
    /// Lets `ResourceLens.exe --mcp` answer an AI client over stdio (read-only; see McpServer). Off until the user
    /// turns it on in Settings → Privacy: with it off the mode refuses at once and reads nothing.
    /// </summary>
    public bool McpEnabled { get; set; } = false;

    public string Language { get; set; } = DefaultLanguage;
    /// <summary>Arabic on Arabic Windows, English otherwise (the installer sets the same on first install).</summary>
    static string DefaultLanguage => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "ar" ? "ar" : "en";
    public string Theme { get; set; } = "dark";

    /// <summary>History/settings folder. RESOURCELENS_DATADIR overrides it (used for side-by-side test runs).</summary>
    [JsonIgnore] public static string DataDir { get; } =
        Environment.GetEnvironmentVariable("RESOURCELENS_DATADIR") is { Length: > 0 } custom
            ? custom
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ResourceLens");

    /// <summary>A test run on its own data folder: it must never touch the real install's autostart entry.</summary>
    [JsonIgnore] public static bool IsTestDataDir => Environment.GetEnvironmentVariable("RESOURCELENS_DATADIR") is { Length: > 0 };

    [JsonIgnore] static string FilePath => Path.Combine(DataDir, "settings.json");

    static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public void Normalize()
    {
        IntervalSeconds = Math.Clamp(IntervalSeconds, 1, 600);
        TopProcesses = Math.Clamp(TopProcesses, 5, 100);
        RetentionDays = Math.Clamp(RetentionDays, 1, 365);
        TopInstances = Math.Clamp(TopInstances, 5, 200);
        FullResolutionDays = Math.Clamp(FullResolutionDays, 1, 365);
        AlertMemoryPercent = Math.Clamp(AlertMemoryPercent, 50, 99);
        AlertCpuPercent = Math.Clamp(AlertCpuPercent, 50, 100);
        AlertSustainSeconds = Math.Clamp(AlertSustainSeconds, 0, 3600);
        AlertTempC = Math.Clamp(AlertTempC, 60, 110);
        Hidden = (Hidden ?? new()).Where(h => !string.IsNullOrWhiteSpace(h) && !h.StartsWith("page:overview") && !h.StartsWith("page:settings"))
            .Distinct().Take(200).ToList();
        if (OverlayCorner is not ("tl" or "tr" or "bl" or "br")) OverlayCorner = "tl";
        OverlayItems = (OverlayItems ?? new()).Where(i => OverlayWindow.AllItems.Contains(i)).Distinct().ToList();
        OverlayOpacity = Math.Clamp(OverlayOpacity, 0, 100);
        OverlayScale = Math.Clamp(OverlayScale, 60, 200);
        if (Language is not ("ar" or "en")) Language = DefaultLanguage;
        if (Theme is not ("dark" or "light" or "system")) Theme = "dark";
        AcpiNotice = Math.Clamp(AcpiNotice, 0, 2);
        LegacyTaskNotice = Math.Clamp(LegacyTaskNotice, 0, 2);
        TitleExcludedApps = (TitleExcludedApps ?? new()).Select(ExeName).Where(n => n is not null).Select(n => n!)
            .Distinct(StringComparer.OrdinalIgnoreCase).Take(MaxTitleExcludedApps).ToList();
        // A timed pause is never longer than the longest one offered: a damaged value or a clock set back cannot
        // silently switch recording off for good. One that has run out is simply "recording".
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (PausedUntil < -1 || (PausedUntil > 0 && PausedUntil <= now)) PausedUntil = 0;
        else if (PausedUntil > now + RecordingPause.LongestTimedMs) PausedUntil = now + RecordingPause.LongestTimedMs;
        NormalizeBg(); // tray icon, widget, hotkey (AppSettingsBg.cs)
        NormalizeUpdate(); // the optional update notice (AppSettingsUpdate.cs)
    }

    public const int MaxTitleExcludedApps = 200;

    /// <summary>"C:\Apps\KeePass.exe", " keepass " -> "KeePass.exe" / "keepass.exe"; null when it cannot be a process name.</summary>
    public static string? ExeName(string? text)
    {
        string name = (text ?? "").Trim().Trim('"').Trim();
        int slash = name.LastIndexOfAny(new[] { '\\', '/' });
        if (slash >= 0) name = name[(slash + 1)..];
        if (name.Length is 0 or > 100 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || name.Any(char.IsControl)) return null;
        return name.Contains('.') ? name : name + ".exe";
    }

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOpts) ?? new AppSettings();
                s.Normalize();
                return s;
            }
        }
        catch { /* corrupt file: fall back to defaults */ }
        var d = new AppSettings();
        d.Save();
        return d;
    }

    /// <summary>
    /// The settings file as it is, or the defaults: never writes (<see cref="Load"/> creates the file when it is missing).
    /// The MCP mode uses it, because that mode must not create or change anything in the data folder.
    /// </summary>
    public static AppSettings LoadReadOnly()
    {
        try
        {
            if (File.Exists(FilePath))
            {
                var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOpts) ?? new AppSettings();
                s.Normalize();
                return s;
            }
        }
        catch { /* corrupt file: the defaults, which keep MCP off */ }
        return new AppSettings();
    }

    public void Save()
    {
        Normalize();
        Directory.CreateDirectory(DataDir);
        var tmp = FilePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, JsonOpts));
        File.Move(tmp, FilePath, true);
    }

    public AppSettings Clone() =>
        JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(this, JsonOpts), JsonOpts)!;

    public JsonElement ToJson() => JsonSerializer.SerializeToElement(this, JsonOpts);

    public static AppSettings FromJson(JsonElement e)
    {
        var s = e.Deserialize<AppSettings>(JsonOpts) ?? new AppSettings();
        s.Normalize();
        return s;
    }
}
