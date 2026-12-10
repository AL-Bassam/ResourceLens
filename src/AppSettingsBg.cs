namespace ResourceLens;

/// <summary>Where the desktop widget was left on one monitor: offset from that monitor's top-left corner (device pixels).</summary>
public sealed class WidgetPos
{
    public int X { get; set; }
    public int Y { get; set; }
}

/// <summary>Phase 4 settings (live tray icon, hover card, desktop widget, "show the window" hotkey). Kept apart from the main file.</summary>
public sealed partial class AppSettings
{
    /// <summary>The tray icon shows the CPU load as a number. Off = the plain application icon.</summary>
    public bool LiveTrayIcon { get; set; } = true;

    /// <summary>Hovering the tray icon opens a card with CPU, memory, disk, network, GPU and temperature.</summary>
    public bool TrayCard { get; set; } = true;

    /// <summary>The desktop widget: a small movable panel, independent of the gaming overlay.</summary>
    public bool WidgetEnabled { get; set; } = false;

    /// <summary>Same catalogue as the overlay's items (<see cref="OverlayWindow.AllItems"/>), chosen separately.</summary>
    public List<string> WidgetItems { get; set; } = new() { "cpu", "gpu", "ram", "net" };

    /// <summary>Background opacity in percent.</summary>
    public int WidgetOpacity { get; set; } = 85;

    /// <summary>Text size in percent.</summary>
    public int WidgetScale { get; set; } = 100;

    /// <summary>Clicks pass through the widget to what is under it (it can then no longer be moved or clicked).</summary>
    public bool WidgetClickThrough { get; set; } = false;

    /// <summary>Above other windows. Off = an ordinary window level (other windows may cover it).</summary>
    public bool WidgetOnTop { get; set; } = false;

    /// <summary>The monitor the widget was last on (Screen.DeviceName). Set by the app, never by the settings page.</summary>
    public string WidgetMonitor { get; set; } = "";

    /// <summary>Position per monitor (Screen.DeviceName). Set by the app, never by the settings page.</summary>
    public Dictionary<string, WidgetPos> WidgetPositions { get; set; } = new();

    /// <summary>Global shortcut that shows the dashboard, like "Ctrl+Alt+R". Empty = none (there is no default).</summary>
    public string ShowHotkey { get; set; } = "";

    public const int MaxWidgetMonitors = 16;

    void NormalizeBg()
    {
        WidgetItems = (WidgetItems ?? new()).Where(i => OverlayWindow.AllItems.Contains(i)).Distinct().ToList();
        WidgetOpacity = Math.Clamp(WidgetOpacity, 10, 100);
        WidgetScale = Math.Clamp(WidgetScale, 60, 200);
        WidgetMonitor = CleanMonitorKey(WidgetMonitor) ?? "";
        var clean = new Dictionary<string, WidgetPos>();
        foreach (var (k, v) in WidgetPositions ?? new())
        {
            if (clean.Count >= MaxWidgetMonitors) break;
            if (CleanMonitorKey(k) is not { } key || v is null) continue;
            clean[key] = new WidgetPos { X = Math.Clamp(v.X, -100_000, 100_000), Y = Math.Clamp(v.Y, -100_000, 100_000) };
        }
        WidgetPositions = clean;
        ShowHotkey = HotkeySpec.TryParse(ShowHotkey, out _, out _, out string canonical) ? canonical : "";
    }

    static string? CleanMonitorKey(string? key) =>
        key is { Length: > 0 and <= 64 } && !key.Any(char.IsControl) ? key : null;

    /// <summary>What the app owns and the settings page must never overwrite (it may hold an older copy).</summary>
    internal void KeepAppOwned(AppSettings now)
    {
        WidgetMonitor = now.WidgetMonitor;
        WidgetPositions = now.WidgetPositions;
    }
}
