using System.Diagnostics;
using System.Text;

namespace ResourceLens;

/// <summary>
/// Where start-up time goes: a handful of named marks, in milliseconds since the process was created. Always collected
/// (a list append each); `--startup-trace=&lt;file&gt;` writes them to a file once the tray icon is up and again as the
/// recorder reaches its first samples, and `--check` includes them in its report.
/// </summary>
internal static class StartupTrace
{
    static readonly List<(string Name, long Ms)> _marks = new();
    static readonly Stopwatch _sw = Stopwatch.StartNew();
    static readonly long _offset = SinceProcessStart();
    static string? _file;
    static bool _ready;

    static long SinceProcessStart()
    {
        try { using var p = Process.GetCurrentProcess(); return Math.Max(0, (long)(DateTime.Now - p.StartTime).TotalMilliseconds); }
        catch { return 0; }
    }

    public static void Parse(string[] args)
    {
        foreach (var a in args)
            if (a.StartsWith("--startup-trace=", StringComparison.Ordinal)) _file = Path.GetFullPath(a["--startup-trace=".Length..]);
    }

    public static void Mark(string name)
    {
        lock (_marks)
        {
            if (_marks.Count >= 64) return;
            _marks.Add((name, _offset + _sw.ElapsedMilliseconds));
            if (_ready) Write();
        }
    }

    /// <summary>The UI thread is about to start pumping messages: from here on every mark rewrites the trace file.</summary>
    public static void Ready()
    {
        lock (_marks)
        {
            _marks.Add(("ready", _offset + _sw.ElapsedMilliseconds));
            _ready = true;
            Write();
        }
    }

    public static string Report()
    {
        var sb = new StringBuilder();
        lock (_marks)
            foreach (var (name, ms) in _marks) sb.Append(sb.Length > 0 ? ", " : "").Append(name).Append('=').Append(ms);
        return sb.ToString();
    }

    static void Write()
    {
        if (_file is null) return;
        try { File.WriteAllLines(_file, _marks.Select(m => $"{m.Ms,7} ms  {m.Name}")); }
        catch { /* a diagnostic must never get in the way of starting */ }
    }
}
