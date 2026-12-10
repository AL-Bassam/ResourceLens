namespace ResourceLens;

/// <summary>
/// The one definition of the coloured thresholds (Phase 3). Red is the user's alert threshold from the settings
/// (defaults: memory 90 %, CPU 95 %, temperature 90 °C), so a value turns red exactly where the alert would fire; yellow
/// starts a fixed margin below it. GPU load uses the CPU values. The dashboard reads these through history.thresholds
/// (ui/thresholds.js), the overlay through <see cref="Level"/>; nothing else defines a colour boundary.
/// </summary>
internal static class Thresholds
{
    public const int CpuMargin = 15, MemMargin = 10, TempMargin = 15;

    /// <summary>Yellow and red boundaries for "cpu", "gpu", "mem" or "temp"; null for any other metric.</summary>
    public static (double Warn, double Bad)? For(string metric, AppSettings s) => metric switch
    {
        "cpu" or "gpu" => (s.AlertCpuPercent - CpuMargin, s.AlertCpuPercent),
        "mem" => (s.AlertMemoryPercent - MemMargin, s.AlertMemoryPercent),
        "temp" => (s.AlertTempC - TempMargin, s.AlertTempC),
        _ => null,
    };

    /// <summary>0 = normal, 1 = yellow, 2 = red; -1 when there is no value or no threshold for the metric.</summary>
    public static int Level(string metric, double? value, AppSettings s)
    {
        if (value is not double v || !double.IsFinite(v) || For(metric, s) is not { } t) return -1;
        return v >= t.Bad ? 2 : v >= t.Warn ? 1 : 0;
    }

    /// <summary>The table the dashboard colours with (history.thresholds).</summary>
    public static object Table(AppSettings s) => new
    {
        ok = true,
        margins = new { cpu = CpuMargin, mem = MemMargin, temp = TempMargin },
        cpu = Pair("cpu", s), gpu = Pair("gpu", s), mem = Pair("mem", s), temp = Pair("temp", s),
    };

    static object Pair(string metric, AppSettings s)
    {
        var t = For(metric, s)!.Value;
        return new { warn = t.Warn, bad = t.Bad };
    }
}
