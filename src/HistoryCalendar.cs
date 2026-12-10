using Microsoft.Data.Sqlite;

namespace ResourceLens;

/// <summary>
/// Calendar heatmap data (Phase 3): one chosen metric per local day and per local hour over the last N days, plus the
/// days' events. history.db is grouped into 15-minute UTC buckets in SQL (every time zone offset is a multiple of 15
/// minutes), and the buckets are placed on local days and hours here, so daylight-saving days come out right.
/// </summary>
internal static class HistoryCalendar
{
    public const int MaxDays = 60, DefaultDays = 30;
    const long Bucket = 900_000;

    /// <summary>Metric -> (time-weighted mean, peak) SQL over sys. Rates are bytes per second.</summary>
    static readonly Dictionary<string, (string Avg, string Peak)> Exprs = new()
    {
        ["cpu"] = ("cpu", "cpu_max"),
        ["mem"] = ("mem_used * 100.0 / NULLIF(mem_total, 0)", "mem_max * 100.0 / NULLIF(mem_total, 0)"),
        ["gpu"] = ("gpu", "gpu_max"),
        ["temp"] = ("cpu_temp", "cpu_temp_max"),
        ["disk"] = ("(disk_r + disk_w) * 1000.0 / NULLIF(dt, 0)", "(disk_r + disk_w) * 1000.0 / NULLIF(dt, 0)"),
        ["net"] = ("(net_rx + net_tx) * 1000.0 / NULLIF(dt, 0)", "(net_rx + net_tx) * 1000.0 / NULLIF(dt, 0)"),
    };

    public static IReadOnlyCollection<string> Metrics => Exprs.Keys;

    sealed class Acc
    {
        public double Sum, W, Peak = double.NaN;
        public void Add(double avg, double w, double peak)
        {
            if (double.IsFinite(avg) && w > 0) { Sum += avg * w; W += w; }
            if (double.IsFinite(peak) && !(peak <= Peak)) Peak = peak;
        }
        public double? Avg => W > 0 ? Math.Round(Sum / W, 2) : null;
        public double? Max => double.IsFinite(Peak) ? Math.Round(Peak, 2) : null;
    }

    public static object Build(SqliteConnection history, SqliteConnection? features, string metric, int days, long nowMs, TimeZoneInfo tz)
    {
        var (avgExpr, peakExpr) = Exprs[metric];
        var nowLocal = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(nowMs), tz);
        var firstDay = nowLocal.Date.AddDays(-(days - 1));
        long from = new DateTimeOffset(firstDay, tz.GetUtcOffset(firstDay)).ToUnixTimeMilliseconds();
        long to = nowMs + 1;

        var dayAcc = new Dictionary<DateTime, Acc>();
        var hourAcc = new Dictionary<(DateTime, int), Acc>();
        var sw = System.Diagnostics.Stopwatch.StartNew();
        using (var q = history.CreateCommand())
        {
            // Means are time-weighted (dt) like the rest of the history; a row whose value is missing adds no weight.
            q.CommandText = $"""
                SELECT ts / {Bucket} AS b,
                    SUM(({avgExpr}) * dt), SUM(CASE WHEN ({avgExpr}) IS NULL THEN 0 ELSE dt END),
                    MAX({peakExpr})
                FROM sys WHERE ts >= $f AND ts < $t GROUP BY b
                """;
            q.Parameters.AddWithValue("$f", from);
            q.Parameters.AddWithValue("$t", to);
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var local = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(0) * Bucket), tz);
                double w = r.IsDBNull(2) ? 0 : r.GetDouble(2);
                double avg = r.IsDBNull(1) || w <= 0 ? double.NaN : r.GetDouble(1) / w;
                double peak = r.IsDBNull(3) ? double.NaN : r.GetDouble(3);
                var day = local.Date;
                (dayAcc.TryGetValue(day, out var d) ? d : dayAcc[day] = new Acc()).Add(avg, w, peak);
                (hourAcc.TryGetValue((day, local.Hour), out var h) ? h : hourAcc[(day, local.Hour)] = new Acc()).Add(avg, w, peak);
            }
        }
        long queryMs = sw.ElapsedMilliseconds;

        // Events per local day: alerts (history.db), network and process-rule events (features.db, when those modules
        // have created their tables).
        var events = new Dictionary<DateTime, Dictionary<string, int>>();
        void Count(SqliteConnection c, string table, string label)
        {
            using var q = c.CreateCommand();
            q.CommandText = $"SELECT ts FROM {table} WHERE ts >= $f AND ts < $t";
            q.Parameters.AddWithValue("$f", from);
            q.Parameters.AddWithValue("$t", to);
            using var r = q.ExecuteReader();
            while (r.Read())
            {
                var day = TimeZoneInfo.ConvertTime(DateTimeOffset.FromUnixTimeMilliseconds(r.GetInt64(0)), tz).Date;
                if (!events.TryGetValue(day, out var m)) events[day] = m = new();
                m[label] = m.GetValueOrDefault(label) + 1;
            }
        }
        Count(history, "events", "alerts");
        if (features is not null)
            foreach (var (table, label) in new[] { ("network_events", "network"), ("rules_events", "rules") })
                if (HistoryWatch.Scalar(features, null, "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $n", ("$n", table)) > 0)
                    Count(features, table, label);

        var list = new List<object>(days);
        for (int i = 0; i < days; i++)
        {
            var day = firstDay.AddDays(i);
            var next = day.AddDays(1);
            long dFrom = new DateTimeOffset(day, tz.GetUtcOffset(day)).ToUnixTimeMilliseconds();
            long dTo = new DateTimeOffset(next, tz.GetUtcOffset(next)).ToUnixTimeMilliseconds();
            dayAcc.TryGetValue(day, out var a);
            var hours = new double?[24];
            for (int h = 0; h < 24; h++) hours[h] = hourAcc.TryGetValue((day, h), out var ha) ? ha.Avg : null;
            list.Add(new
            {
                day = day.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                from = dFrom, to = dTo,
                avg = a?.Avg, peak = a?.Max,
                covered = a is null ? 0 : (long)(a.W / 1000), // seconds with a value
                hours,
                events = events.GetValueOrDefault(day),
            });
        }
        return new { ok = true, metric, days = list, from, to, queryMs };
    }
}
