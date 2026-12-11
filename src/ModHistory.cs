using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace ResourceLens;

internal static class ModHistoryInit
{
    [ModuleInitializer]
    internal static void Init() => Features.Register(() => new HistoryFeature());
}

/// <summary>history.json: whether the 1-second buffer may run, and whether it runs with the window closed too.</summary>
internal sealed class HistoryConfig
{
    public bool Recent { get; set; } = true;
    /// <summary>"Always keep the last 10 minutes": off by default, so the buffer runs only while the window is shown (s24).</summary>
    public bool Always { get; set; }

    /// <summary>The s24 rule: the buffer runs when allowed and either the window is on screen or the user chose "always".</summary>
    public static bool ShouldRun(bool recent, bool always, bool windowShown) => recent && (always || windowShown);
}

/// <summary>
/// Phase 3, history and analysis: the 1-second buffer of the last 10 minutes (memory only), the 30-day calendar
/// heatmap, the long-term watch of up to 10 programs (features.db, 50 MB cap) and the shared colour thresholds.
/// API prefix "history.", tables "history_*".
/// </summary>
internal sealed class HistoryFeature : IFeature
{
    public string Id => "history";

    FeatureHost _host = null!;
    HistoryConfig _cfg = new();
    RecentSampler? _recent;
    readonly object _gate = new();
    volatile bool _schema;
    /// <summary>Active watches: exe name -> id (read on the collector thread, replaced whole on change).</summary>
    volatile Dictionary<string, long> _watched = new(StringComparer.OrdinalIgnoreCase);
    public HistoryWatch.CapResult? LastCap { get; private set; }

    public void Start(FeatureHost host)
    {
        _host = host;
        _cfg = host.LoadConfig<HistoryConfig>(Id);
        _recent = new RecentSampler(() => _host.Settings, false);
        MainWindowPresence.Changed += OnWindowPresence;
        ApplyRecent();
        host.Store.Cleared += OnHistoryCleared;
        // Watches exist only once the user added one: no features.db work at all before that.
        if (File.Exists(FeatureDb.DbPath))
            Task.Run(() => { try { LoadWatches(); } catch (Exception ex) { Log.Write("history: watches", ex); } });
    }

    public RecentSampler? Recent => _recent;

    void OnWindowPresence(bool _) => ApplyRecent();

    /// <summary>Starts or stops the 1-second buffer by the s24 rule. Stopping empties it, so after the window opens
    /// again the live view fills from that moment.</summary>
    void ApplyRecent()
    {
        bool run;
        lock (_gate) run = HistoryConfig.ShouldRun(_cfg.Recent, _cfg.Always, MainWindowPresence.Shown);
        _recent?.SetRunning(run);
    }

    void EnsureSchema()
    {
        if (_schema) return;
        _host.Db.Write((c, tx) => HistoryWatch.Exec(c, tx, HistoryWatch.Schema));
        _schema = true;
    }

    void LoadWatches()
    {
        using var c = _host.Db.OpenReader();
        if (HistoryWatch.Scalar(c, null, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'history_watch'") == 0) return;
        var map = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        using var q = c.CreateCommand();
        q.CommandText = "SELECT id, name FROM history_watch WHERE active = 1";
        using var r = q.ExecuteReader();
        while (r.Read()) map[r.GetString(1)] = r.GetInt64(0);
        _watched = map;
    }

    public void OnSample(FeatureSample s)
    {
        var watched = _watched;
        if (watched.Count == 0 || !s.Recording) return; // paused: nothing of this sample is written
        var rows = HistoryWatch.Aggregate(watched, s.Procs, s.Ts, s.Dt, s.PerProcessNetwork);
        if (rows.Count == 0) return; // none of the watched programs is running
        EnsureSchema();
        _host.Db.Write((c, tx) => HistoryWatch.Insert(c, tx, rows));
    }

    /// <summary>Hourly. The watch data ignores RetentionDays on purpose; only the 50 MB cap limits it.</summary>
    public void OnMaintain(long cutMs)
    {
        if (!_schema && !File.Exists(FeatureDb.DbPath)) return;
        using (var c = _host.Db.OpenReader())
            if (HistoryWatch.Scalar(c, null, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'history_watch_data'") == 0) return;
        _host.Db.Write((c, tx) =>
        {
            var r = HistoryWatch.Enforce(c, tx, HistoryWatch.CapBytes);
            LastCap = r;
            if (r.Merged > 0 || r.Deleted > 0)
                Log.Write($"history: watch data {r.Before / 1024} KB -> {r.After / 1024} KB (merged {r.Merged} rows, dropped {r.Deleted})");
        });
    }

    /// <summary>The user wiped the history: the watch data goes with it (the list of watched programs stays).</summary>
    void OnHistoryCleared()
    {
        _recent?.Ring.Clear();
        try
        {
            if (!File.Exists(FeatureDb.DbPath)) return;
            EnsureSchema();
            _host.Db.Write((c, tx) => HistoryWatch.Exec(c, tx, "DELETE FROM history_watch_data; DELETE FROM history_meta;"));
        }
        catch (Exception ex) { Log.Write("history: clear", ex); }
    }

    public void Dispose()
    {
        MainWindowPresence.Changed -= OnWindowPresence;
        _recent?.Dispose();
    }

    // ---------------- API ----------------

    public bool TryQuery(string method, JsonElement p, out object? result)
    {
        result = null;
        if (!method.StartsWith("history.", StringComparison.Ordinal)) return false;
        result = method switch
        {
            "history.thresholds" => Thresholds.Table(_host.Settings),
            "history.recent" => RecentView(p),
            "history.setRecent" => SetRecent(p),
            "history.calendar" => Calendar(p),
            "history.watchList" => WatchList(),
            "history.watchAdd" => WatchAdd(p),
            "history.watchSet" => WatchSet(p),
            "history.watchDelete" => WatchDelete(p),
            "history.watchSeries" => WatchSeries(p),
            _ => null,
        };
        return result is not null;
    }

    static object Fail(string code, string? detail = null) => new { ok = false, error = code, detail };

    /// <summary>
    /// Optional integer argument: (true, null) when absent, (true, value) when a whole number in range, (false, _) for
    /// anything else (wrong type, fraction, out of range).
    /// </summary>
    static (bool Ok, long? Value) Int(JsonElement p, string name, long min, long max)
    {
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return (true, null);
        if (v.ValueKind != JsonValueKind.Number || !v.TryGetInt64(out long x) || x < min || x > max) return (false, null);
        return (true, x);
    }

    static (bool Ok, string? Value) Str(JsonElement p, string name)
    {
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty(name, out var v) || v.ValueKind == JsonValueKind.Null) return (true, null);
        return v.ValueKind == JsonValueKind.String ? (true, v.GetString()) : (false, null);
    }

    object RecentView(JsonElement p)
    {
        var (ok, since) = Int(p, "since", 0, long.MaxValue);
        if (!ok) return Fail("invalid", "since");
        var rs = _recent;
        bool enabled, always;
        lock (_gate) { enabled = _cfg.Recent; always = _cfg.Always; }
        bool window = MainWindowPresence.Shown;
        if (rs is null || !rs.Running)
            return new { ok = true, running = false, enabled, always, window, startedAt = 0L, interval = 1000, capacity = RecentSampler.Seconds, bytes = 0L, points = (object?)null };
        return new { ok = true, running = true, enabled, always, window, startedAt = rs.RunningSince, interval = 1000, capacity = rs.Ring.Capacity, bytes = rs.Ring.PayloadBytes, points = rs.Ring.Read(since ?? 0) };
    }

    /// <summary>history.setRecent {on?, always?}: at least one, each a boolean. Saved in history.json.</summary>
    object SetRecent(JsonElement p)
    {
        if (p.ValueKind != JsonValueKind.Object) return Fail("invalid", "on");
        bool? Flag(string name, out bool bad)
        {
            bad = false;
            if (!p.TryGetProperty(name, out var v)) return null;
            if (v.ValueKind is JsonValueKind.True or JsonValueKind.False) return v.GetBoolean();
            bad = true;
            return null;
        }
        bool? on = Flag("on", out bool badOn), always = Flag("always", out bool badAlways);
        if (badOn) return Fail("invalid", "on");
        if (badAlways) return Fail("invalid", "always");
        if (on is null && always is null) return Fail("invalid", "on");
        lock (_gate)
        {
            if (on is { } o) _cfg.Recent = o;
            if (always is { } a) _cfg.Always = a;
            try { _host.SaveConfig(Id, _cfg); } catch (Exception ex) { Log.Write("history: save config", ex); }
        }
        ApplyRecent();
        bool en, al;
        lock (_gate) { en = _cfg.Recent; al = _cfg.Always; }
        return new { ok = true, running = _recent?.Running ?? false, enabled = en, always = al, window = MainWindowPresence.Shown };
    }

    object Calendar(JsonElement p)
    {
        var (okD, days) = Int(p, "days", 1, HistoryCalendar.MaxDays);
        if (!okD) return Fail("invalid", "days");
        var (okM, metric) = Str(p, "metric");
        metric ??= "cpu";
        if (!okM || !HistoryCalendar.Metrics.Contains(metric)) return Fail("invalid", "metric");
        using var h = _host.Store.OpenReader();
        using var f = File.Exists(FeatureDb.DbPath) ? _host.Db.OpenReader() : null;
        return HistoryCalendar.Build(h, f, metric, (int)(days ?? HistoryCalendar.DefaultDays),
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), TimeZoneInfo.Local);
    }

    object WatchList()
    {
        var items = new List<object>();
        long bytes = 0, rows = 0;
        bool measured = false;
        if (File.Exists(FeatureDb.DbPath))
        {
            using var c = _host.Db.OpenReader();
            if (HistoryWatch.Scalar(c, null, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'history_watch'") > 0)
            {
                using (var q = c.CreateCommand())
                {
                    q.CommandText = """
                        SELECT w.id, w.name, w.since, w.active, COUNT(d.ts), MIN(d.ts), MAX(d.ts)
                        FROM history_watch w LEFT JOIN history_watch_data d ON d.wid = w.id
                        GROUP BY w.id ORDER BY w.name COLLATE NOCASE
                        """;
                    using var r = q.ExecuteReader();
                    while (r.Read())
                        items.Add(new
                        {
                            id = r.GetInt64(0), name = r.GetString(1), since = r.GetInt64(2), active = r.GetInt64(3) == 1,
                            rows = r.GetInt64(4), first = r.IsDBNull(5) ? (long?)null : r.GetInt64(5), last = r.IsDBNull(6) ? (long?)null : r.GetInt64(6),
                        });
                }
                (bytes, rows, measured) = HistoryWatch.Size(c, null);
            }
        }
        return new { ok = true, max = HistoryWatch.MaxWatches, capBytes = HistoryWatch.CapBytes, bytes, rows, measured, items };
    }

    object WatchAdd(JsonElement p)
    {
        var (okN, raw) = Str(p, "name");
        string? name = okN ? HistoryWatch.CleanName(raw) : null;
        if (name is null) return Fail("invalid", "name");
        EnsureSchema();
        string? error = null;
        lock (_gate)
            _host.Db.Write((c, tx) =>
            {
                if (HistoryWatch.Scalar(c, tx, "SELECT COUNT(*) FROM history_watch WHERE name = $n", ("$n", name)) > 0)
                {
                    HistoryWatch.Exec(c, tx, "UPDATE history_watch SET active = 1 WHERE name = $n", ("$n", name));
                    return;
                }
                if (HistoryWatch.Scalar(c, tx, "SELECT COUNT(*) FROM history_watch") >= HistoryWatch.MaxWatches) { error = "full"; return; }
                HistoryWatch.Exec(c, tx, "INSERT INTO history_watch(name, since, active) VALUES ($n, $s, 1)",
                    ("$n", name), ("$s", DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            });
        if (error is not null) return Fail(error);
        LoadWatches();
        return WatchList();
    }

    object WatchSet(JsonElement p)
    {
        var (okI, id) = Int(p, "id", 1, long.MaxValue);
        if (!okI || id is null) return Fail("invalid", "id");
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("active", out var a) || a.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            return Fail("invalid", "active");
        EnsureSchema();
        int n = 0;
        lock (_gate)
            _host.Db.Write((c, tx) => n = HistoryWatch.Exec(c, tx, "UPDATE history_watch SET active = $a WHERE id = $i", ("$a", a.GetBoolean() ? 1 : 0), ("$i", id.Value)));
        if (n == 0) return Fail("not-found");
        LoadWatches();
        return WatchList();
    }

    object WatchDelete(JsonElement p)
    {
        var (okI, id) = Int(p, "id", 1, long.MaxValue);
        if (!okI || id is null) return Fail("invalid", "id");
        EnsureSchema();
        int n = 0;
        lock (_gate)
            _host.Db.Write((c, tx) =>
            {
                n = HistoryWatch.Exec(c, tx, "DELETE FROM history_watch WHERE id = $i", ("$i", id.Value));
                HistoryWatch.Exec(c, tx, "DELETE FROM history_watch_data WHERE wid = $i", ("$i", id.Value));
            });
        if (n == 0) return Fail("not-found");
        LoadWatches();
        return WatchList();
    }

    /// <summary>A watched program's long-term series, averaged into at most <c>points</c> buckets.</summary>
    object WatchSeries(JsonElement p)
    {
        var (okI, id) = Int(p, "id", 1, long.MaxValue);
        if (!okI || id is null) return Fail("invalid", "id");
        var (okF, from) = Int(p, "from", 0, long.MaxValue);
        var (okT, to) = Int(p, "to", 0, long.MaxValue);
        var (okP, points) = Int(p, "points", 10, 3000);
        if (!okF) return Fail("invalid", "from");
        if (!okT) return Fail("invalid", "to");
        if (!okP) return Fail("invalid", "points");
        if (!File.Exists(FeatureDb.DbPath)) return Fail("not-found");
        using var c = _host.Db.OpenReader();
        if (HistoryWatch.Scalar(c, null, "SELECT COUNT(*) FROM sqlite_master WHERE name = 'history_watch_data'") == 0) return Fail("not-found");
        if (HistoryWatch.Scalar(c, null, "SELECT COUNT(*) FROM history_watch WHERE id = $i", ("$i", id.Value)) == 0) return Fail("not-found");
        long f = from ?? HistoryWatch.Scalar(c, null, "SELECT COALESCE(MIN(ts), 0) FROM history_watch_data WHERE wid = $i", ("$i", id.Value));
        long t = to ?? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + 1;
        if (t <= f) return Fail("invalid", "to");
        long step = Math.Max(1000, (t - f) / (points ?? 600));
        var ts = new List<long>(); var cpu = new List<double?>(); var mem = new List<long?>(); var io = new List<double?>();
        var net = new List<double?>(); var gpu = new List<double?>(); var cnt = new List<int?>();
        using (var q = c.CreateCommand())
        {
            q.CommandText = """
                SELECT ts / $s * $s AS b, SUM(cpu * dt) / SUM(dt), CAST(SUM(mem * dt) / SUM(dt) AS INTEGER),
                    (SUM(io_r) + SUM(io_w)) * 1000.0 / SUM(dt), (SUM(net_rx) + SUM(net_tx)) * 1000.0 / SUM(dt), MAX(gpu), MAX(cnt)
                FROM history_watch_data WHERE wid = $i AND ts >= $f AND ts < $t GROUP BY b ORDER BY b
                """;
            q.Parameters.AddWithValue("$s", step);
            q.Parameters.AddWithValue("$i", id.Value);
            q.Parameters.AddWithValue("$f", f);
            q.Parameters.AddWithValue("$t", t);
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                ts.Add(r.GetInt64(0));
                cpu.Add(r.IsDBNull(1) ? null : Math.Round(r.GetDouble(1), 2));
                mem.Add(r.IsDBNull(2) ? null : r.GetInt64(2));
                io.Add(r.IsDBNull(3) ? null : Math.Round(r.GetDouble(3)));
                net.Add(r.IsDBNull(4) ? null : Math.Round(r.GetDouble(4)));
                gpu.Add(r.IsDBNull(5) ? null : Math.Round(r.GetDouble(5), 1));
                cnt.Add(r.IsDBNull(6) ? null : r.GetInt32(6));
            }
        }
        return new { ok = true, id = id.Value, from = f, to = t, step, t = ts, cpu, mem, io, net, gpu, cnt };
    }
}
