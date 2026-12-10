using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace ResourceLens;

/// <summary>
/// Long-term watch of up to <see cref="MaxWatches"/> programs (Phase 3), in features.db. One row per watched program per
/// recorded sample while it runs (all its processes summed), kept beyond RetentionDays but under a
/// <see cref="CapBytes"/> total: when the data grows past it, the oldest full-resolution rows are merged into
/// 1-minute rows, and if that is not enough the oldest rows are dropped. Static and connection-based, so --selftest
/// runs the same code on a temporary database.
/// </summary>
internal static partial class HistoryWatch
{
    public const int MaxWatches = 10;
    public const long CapBytes = 50L * 1024 * 1024;
    public const long Minute = 60_000, Day = 86_400_000;
    /// <summary>Fallback size per row when dbstat is unavailable (measured on 1-minute and 5-second rows: 40–60 bytes).</summary>
    public const int RowBytesEstimate = 64;

    public const string Schema = """
        CREATE TABLE IF NOT EXISTS history_watch(id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE,
            since INTEGER NOT NULL, active INTEGER NOT NULL DEFAULT 1);
        CREATE TABLE IF NOT EXISTS history_watch_data(wid INTEGER NOT NULL, ts INTEGER NOT NULL, dt INTEGER NOT NULL,
            cnt INTEGER, cpu REAL, mem INTEGER, io_r INTEGER, io_w INTEGER, net_rx INTEGER, net_tx INTEGER, gpu REAL,
            PRIMARY KEY(wid, ts)) WITHOUT ROWID;
        CREATE TABLE IF NOT EXISTS history_meta(key TEXT PRIMARY KEY, value INTEGER) WITHOUT ROWID;
        """;

    /// <summary>An executable name as the process list shows it: a file name, no path, 1–128 characters.</summary>
    [GeneratedRegex(@"^[^\\/:*?""<>|\x00-\x1f]{1,128}$")]
    private static partial Regex NameRx();

    public static string? CleanName(string? name)
    {
        name = name?.Trim();
        if (string.IsNullOrEmpty(name) || !NameRx().IsMatch(name) || name is "." or "..") return null;
        return name;
    }

    public sealed record Row(long Wid, long Ts, long Dt, int Cnt, double Cpu, long Mem, long IoR, long IoW, long NetRx, long NetTx, double? Gpu);

    /// <summary>One sample's rows: per watched name, the processes with that name summed (GPU: the busiest one).</summary>
    public static List<Row> Aggregate(IReadOnlyDictionary<string, long> watched, IEnumerable<FeatureProc> procs, long ts, long dt, bool perProcNet)
    {
        var acc = new Dictionary<long, Row>();
        foreach (var p in procs)
        {
            if (!watched.TryGetValue(p.Name, out long wid)) continue;
            acc.TryGetValue(wid, out var r);
            r = r is null
                ? new Row(wid, ts, dt, 1, p.Cpu, p.Mem, p.IoR, p.IoW, perProcNet ? p.NetRx : 0, perProcNet ? p.NetTx : 0, p.Gpu)
                : r with
                {
                    Cnt = r.Cnt + 1, Cpu = r.Cpu + p.Cpu, Mem = r.Mem + p.Mem, IoR = r.IoR + p.IoR, IoW = r.IoW + p.IoW,
                    NetRx = r.NetRx + (perProcNet ? p.NetRx : 0), NetTx = r.NetTx + (perProcNet ? p.NetTx : 0),
                    Gpu = p.Gpu is double g ? Math.Max(r.Gpu ?? 0, g) : r.Gpu,
                };
            acc[wid] = r;
        }
        return acc.Values.ToList();
    }

    public static void Insert(SqliteConnection c, SqliteTransaction tx, IEnumerable<Row> rows)
    {
        using var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT OR REPLACE INTO history_watch_data(wid, ts, dt, cnt, cpu, mem, io_r, io_w, net_rx, net_tx, gpu)
            VALUES ($w, $t, $d, $n, $c, $m, $ir, $iw, $nr, $nt, $g)
            """;
        var ps = new[] { "$w", "$t", "$d", "$n", "$c", "$m", "$ir", "$iw", "$nr", "$nt", "$g" }.Select(n => cmd.Parameters.Add(n, SqliteType.Integer)).ToArray();
        ps[4].SqliteType = SqliteType.Real; ps[10].SqliteType = SqliteType.Real;
        foreach (var r in rows)
        {
            ps[0].Value = r.Wid; ps[1].Value = r.Ts; ps[2].Value = r.Dt; ps[3].Value = r.Cnt;
            ps[4].Value = Math.Round(r.Cpu, 3); ps[5].Value = r.Mem; ps[6].Value = r.IoR; ps[7].Value = r.IoW;
            ps[8].Value = r.NetRx; ps[9].Value = r.NetTx; ps[10].Value = r.Gpu is double g ? Math.Round(g, 2) : DBNull.Value;
            cmd.ExecuteNonQuery();
        }
    }

    // ---------------- the 50 MB cap ----------------

    public sealed record CapResult(long Before, long After, long Rows, long Merged, long Deleted, long MergedTo, bool Measured);

    /// <summary>Bytes the watch data takes: dbstat's page sizes when available, otherwise rows × an estimate.</summary>
    public static (long Bytes, long Rows, bool Measured) Size(SqliteConnection c, SqliteTransaction? tx)
    {
        long rows = Scalar(c, tx, "SELECT COUNT(*) FROM history_watch_data");
        try
        {
            long bytes = Scalar(c, tx, "SELECT COALESCE(SUM(pgsize), 0) FROM dbstat WHERE name = 'history_watch_data'");
            return (bytes, rows, true);
        }
        catch (SqliteException) { return (rows * RowBytesEstimate, rows, false); }
    }

    /// <summary>
    /// Keeps the watch data under <paramref name="cap"/> bytes: first merges the oldest full-resolution rows into
    /// 1-minute rows, a day at a time, then drops the oldest rows. Rows before history_meta.merged_to are 1-minute rows.
    /// </summary>
    public static CapResult Enforce(SqliteConnection c, SqliteTransaction tx, long cap)
    {
        var (before, rows, measured) = Size(c, tx);
        long mergedTo = Scalar(c, tx, "SELECT COALESCE((SELECT value FROM history_meta WHERE key = 'merged_to'), 0)");
        if (before <= cap || rows == 0) return new(before, before, rows, 0, 0, mergedTo, measured);

        long merged = 0, deleted = 0, size = before;
        long maxTs = Scalar(c, tx, "SELECT COALESCE(MAX(ts), 0) FROM history_watch_data");
        // Merge: oldest day first; never the last hour, so the recent past keeps its full resolution. The size is
        // measured again after each day (half-empty pages count too), so the loop stops on the real figure.
        long mergeLimit = (maxTs - 3_600_000) / Minute * Minute;
        while (size > cap)
        {
            long from = Math.Max(mergedTo, Scalar(c, tx, "SELECT COALESCE(MIN(ts), 0) FROM history_watch_data WHERE ts >= $f", ("$f", mergedTo)));
            from = from / Minute * Minute;
            if (from >= mergeLimit) break;
            long to = Math.Min(mergeLimit, (from / Day + 1) * Day);
            long n0 = Scalar(c, tx, "SELECT COUNT(*) FROM history_watch_data WHERE ts >= $f AND ts < $t", ("$f", from), ("$t", to));
            Exec(c, tx, """
                DROP TABLE IF EXISTS temp.wm;
                CREATE TEMP TABLE wm AS
                    SELECT wid, ts / 60000 * 60000 AS m, SUM(dt) AS dt, MAX(cnt) AS cnt,
                        SUM(cpu * dt) / SUM(dt) AS cpu, CAST(SUM(mem * dt) / SUM(dt) AS INTEGER) AS mem,
                        SUM(io_r) AS io_r, SUM(io_w) AS io_w, SUM(net_rx) AS net_rx, SUM(net_tx) AS net_tx, MAX(gpu) AS gpu
                    FROM history_watch_data WHERE ts >= $f AND ts < $t GROUP BY wid, m;
                DELETE FROM history_watch_data WHERE ts >= $f AND ts < $t;
                INSERT OR REPLACE INTO history_watch_data(wid, ts, dt, cnt, cpu, mem, io_r, io_w, net_rx, net_tx, gpu)
                    SELECT wid, m, dt, cnt, cpu, mem, io_r, io_w, net_rx, net_tx, gpu FROM wm;
                DROP TABLE temp.wm;
                """, ("$f", from), ("$t", to));
            long n1 = Scalar(c, tx, "SELECT COUNT(*) FROM history_watch_data WHERE ts >= $f AND ts < $t", ("$f", from), ("$t", to));
            merged += n0 - n1;
            mergedTo = to;
            size = Size(c, tx).Bytes;
        }
        Exec(c, tx, "INSERT OR REPLACE INTO history_meta(key, value) VALUES ('merged_to', $v)", ("$v", mergedTo));

        // Still over: drop the oldest rows (all programs alike), down to 95 % of the cap so this does not run every
        // hour. The newest sample is always kept. At most three rounds, each measured again.
        for (int round = 0; round < 3 && size > cap; round++)
        {
            var (_, n0, _) = Size(c, tx);
            if (n0 <= 1) break;
            double perRow = Math.Max(16, (double)size / n0);
            long drop = Math.Clamp((long)Math.Ceiling(n0 - cap * 0.95 / perRow), 1, n0 - 1);
            long cut = Scalar(c, tx, "SELECT ts FROM history_watch_data ORDER BY ts LIMIT 1 OFFSET $n", ("$n", drop - 1));
            if (cut >= maxTs) cut = maxTs - 1;
            Exec(c, tx, "DELETE FROM history_watch_data WHERE ts <= $cut", ("$cut", cut));
            var (s1, n1, _) = Size(c, tx);
            deleted += n0 - n1;
            size = s1;
        }
        var (after, rowsAfter, _) = Size(c, tx);
        return new(before, after, rowsAfter, merged, deleted, mergedTo, measured);
    }

    // ---------------- helpers ----------------

    internal static long Scalar(SqliteConnection c, SqliteTransaction? tx, string sql, params (string, object)[] args)
    {
        using var q = c.CreateCommand();
        q.Transaction = tx;
        q.CommandText = sql;
        foreach (var (n, v) in args) q.Parameters.AddWithValue(n, v);
        return Convert.ToInt64(q.ExecuteScalar() ?? 0L);
    }

    internal static int Exec(SqliteConnection c, SqliteTransaction? tx, string sql, params (string, object)[] args)
    {
        using var q = c.CreateCommand();
        q.Transaction = tx;
        q.CommandText = sql;
        foreach (var (n, v) in args) q.Parameters.AddWithValue(n, v);
        return q.ExecuteNonQuery();
    }
}
