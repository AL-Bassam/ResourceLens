namespace ResourceLens;

/// <summary>
/// "Pause recording": for 15 minutes, an hour, until the app restarts, or until resumed by hand. While paused the
/// sampler keeps running (the live view, alerts and process rules need it) but nothing is written to the history: no
/// sample, no process or application entry, no window title, no event.
/// A timed or manual pause is a setting (<see cref="AppSettings.PausedUntil"/>) and therefore survives a restart;
/// "until restart" lives in this process only — an instance that restarts ITSELF (watchdog, damaged database,
/// "restart as administrator") hands it on, because the user did not ask for recording to come back.
/// </summary>
internal static class RecordingPause
{
    /// <summary>Command-line switch an instance passes to its own successor while paused until restart.</summary>
    public const string CarryOverSwitch = "--paused";

    /// <summary>The longest timed pause offered (1 hour); stored values are clamped to it.</summary>
    public const long LongestTimedMs = 3_600_000;

    static volatile bool _untilRestart;
    static int _epoch;

    /// <summary>Changes with every pause / resume the user makes: a sample spanning a change is not stored.</summary>
    public static int Epoch => Volatile.Read(ref _epoch);

    public static void SetUntilRestart(bool on) => _untilRestart = on;

    public static string CarryOverArgument => _untilRestart ? " " + CarryOverSwitch : "";

    public static bool IsPaused(AppSettings s, long nowMs) => _untilRestart || s.PausedUntil == -1 || s.PausedUntil > nowMs;

    /// <summary>
    /// Applies the user's choice to <paramref name="next"/> (to be saved by the caller).
    /// Modes: "15m", "1h", "restart", "manual", "resume". Returns false for anything else.
    /// </summary>
    public static bool Apply(AppSettings next, string mode)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        switch (mode)
        {
            case "15m": next.PausedUntil = now + 15 * 60_000; _untilRestart = false; break;
            case "1h": next.PausedUntil = now + LongestTimedMs; _untilRestart = false; break;
            case "manual": next.PausedUntil = -1; _untilRestart = false; break;
            case "restart": next.PausedUntil = 0; _untilRestart = true; break;
            case "resume": next.PausedUntil = 0; _untilRestart = false; break;
            default: return false;
        }
        Interlocked.Increment(ref _epoch);
        return true;
    }

    /// <summary>For the dashboard and the tray: paused or not, which kind, and until when (Unix ms) for a timed pause.</summary>
    public static PauseState State(AppSettings s)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (_untilRestart) return new(true, "restart", null);
        if (s.PausedUntil == -1) return new(true, "manual", null);
        if (s.PausedUntil > now) return new(true, "timed", s.PausedUntil);
        return new(false, null, null);
    }
}

/// <param name="Mode">"timed", "manual" or "restart" while paused.</param>
internal sealed record PauseState(bool Paused, string? Mode, long? Until);
