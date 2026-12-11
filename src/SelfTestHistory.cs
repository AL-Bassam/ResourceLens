using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;

namespace ResourceLens;

/// <summary>
/// Phase 3 in `--selftest`: the 1-second ring's bounds and cost, the battery decision and its rollup, the long-term
/// watch's names, aggregation and 50 MB cap logic (on a small cap), the shared thresholds, and the calendar's local
/// day/hour placement. Everything runs on made-up values and temporary databases.
/// </summary>
internal static partial class SelfTest
{
    static bool CheckHistory(StringBuilder sb)
    {
        var c = new Checks(sb, "history (phase 3)");
        var notes = new List<string>();
        string dir = Path.Combine(Path.GetTempPath(), "rl-selftest-hist-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(dir);
        try
        {
            // ---- the 1-second ring: fixed size, oldest dropped, nothing allocated per sample
            long a0 = GC.GetAllocatedBytesForCurrentThread();
            var ring = new RecentRing(RecentSampler.Seconds);
            long ringAlloc = GC.GetAllocatedBytesForCurrentThread() - a0;
            var row = new double[RecentRing.Metrics.Length];
            a0 = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < 1000; i++) { Array.Fill(row, i); row[9] = double.NaN; ring.Add(1_000 + i, row); }
            long addAlloc = GC.GetAllocatedBytesForCurrentThread() - a0;
            var all = ring.Read(0);
            var ts = (long[])all["t"];
            c.That("ring holds exactly 600", ring.Count == 600 && ts.Length == 600, $"{ring.Count}/{ts.Length}");
            c.That("ring drops the oldest", ts[0] == 1_400 && ts[^1] == 1_999, $"{ts[0]}..{ts[^1]}");
            c.That("ring keeps values with their times", ((double?[])all["cpu"])[0] == 400 && ((double?[])all["netTx"])[599] == 999);
            c.That("missing values come out empty", ((double?[])all["gpuTemp"]).Length == 0);
            c.That("since returns only newer samples", ((long[])ring.Read(1_995)["t"]).Length == 4);
            c.That("adding allocates nothing", addAlloc == 0, $"{addAlloc} bytes");
            c.That("payload is the arrays only", ring.PayloadBytes == 600 * 8 + RecentRing.Metrics.Length * 600 * 8, ring.PayloadBytes.ToString());
            notes.Add($"ring: {ring.PayloadBytes / 1024.0:0.0} KB payload, {ringAlloc / 1024.0:0.0} KB allocated once");
            using (var rs = new RecentSampler(() => new AppSettings(), start: false))
            {
                rs.SetRunning(true);
                rs.Tick(); Thread.Sleep(250); rs.Tick(); Thread.Sleep(250); rs.Tick();
                c.That("sampler fills the ring", rs.Ring.Count >= 3, rs.Ring.Count.ToString());
                var p = rs.Ring.Read(0);
                c.That("sampler reads CPU and memory", ((double?[])p["cpu"]).Length > 0 && ((double?[])p["mem"]).Length > 0);
                notes.Add($"1-second tick {rs.TickTicks * 1000.0 / Stopwatch.Frequency / Math.Max(1, rs.Ticks):0.00} ms");
                long started = rs.RunningSince;
                c.That("the buffer knows when it started", started > 0 && started <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), started.ToString());
                rs.SetRunning(false);
                c.That("turning it off empties the ring", rs.Ring.Count == 0 && !rs.Running && rs.RunningSince == 0);
                Thread.Sleep(20);
                rs.SetRunning(true);
                c.That("started again, empty, from a later moment", rs.Ring.Count == 0 && rs.RunningSince > started);
                rs.SetRunning(false);
            }
            // ---- s24: the buffer runs while the window is shown, or always when the user chose so, and never when turned off
            c.That("s24: window shown -> runs", HistoryConfig.ShouldRun(true, false, true));
            c.That("s24: window closed -> stops", !HistoryConfig.ShouldRun(true, false, false));
            c.That("s24: window closed, 'always' on -> runs", HistoryConfig.ShouldRun(true, true, false));
            c.That("s24: turned off -> never runs", !HistoryConfig.ShouldRun(false, true, true) && !HistoryConfig.ShouldRun(false, false, true));
            c.That("s24: 'always' is off by default", !new HistoryConfig().Always && new HistoryConfig().Recent);

            // ---- battery: the decision from made-up readings
            c.That("battery charging", Battery.From(1, 8, 55, true, true, true, 50_000, 27_500, 15_000) == new BatteryReading(55, 2, 15_000));
            c.That("battery discharging", Battery.From(0, 0, 40, true, false, false, 50_000, 20_000, -8_000) == new BatteryReading(40, 0, -8_000));
            c.That("battery full on the charger", Battery.From(1, 0, 100, true, true, false, 50_000, 50_000, 0) == new BatteryReading(100, 1, 0));
            c.That("battery unknown rate", Battery.From(0, 0, 40, true, false, false, 50_000, 20_000, unchecked((int)0x80000000)).RateMw is null);
            c.That("battery percent from capacities", Battery.From(0, 0, 255, true, false, false, 50_000, 20_000, -1).Percent == 40);
            c.That("battery relative capacities have no rate", Battery.From(0, 0, 40, true, false, false, 100, 40, -5).RateMw is null);
            c.That("battery unknown power source", Battery.From(255, 0, 40, false, false, false, 0, 0, 0) is { State: null, Percent: 40, RateMw: null });
            notes.Add($"this PC: {(Battery.Read() is { } b ? $"battery {b.Percent}% state {b.State}" : "no battery")}");

            // ---- battery columns through the rollup (a v5 file), and a file without them (postponed upgrade)
            string db = Path.Combine(dir, "history.db");
            using (var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Pooling = false }.ToString()))
            {
                con.Open();
                Store.Upgrade(con, db);
                c.That("new file has the battery columns", Store.HasColumns(con, Store.BatteryColumns));
                // 2 minutes at 5 s: the first on battery (80 -> 75 %, -10 W), the second charging (75 -> 77 %, +20 W)
                Sql(con, """
                    WITH RECURSIVE n(i) AS (SELECT 0 UNION ALL SELECT i + 1 FROM n WHERE i < 23)
                    INSERT INTO sys(ts, dt, boot, cpu, procs, batt_pct, batt_state, batt_rate)
                    SELECT 600000 + i * 5000, 5000, 1, 10, 100,
                        CASE WHEN i < 12 THEN 80 - i * 5.0 / 12 ELSE 75 + (i - 12) * 2.0 / 12 END,
                        CASE WHEN i < 12 THEN 0 ELSE 2 END,
                        CASE WHEN i < 12 THEN -10000 ELSE 20000 END
                    FROM n;
                    """);
                Store.Rollup(con, 10_000_000, 60_000, true);
                var rows = new List<(long Ts, double Pct, long State, long Rate)>();
                using (var q = con.CreateCommand())
                {
                    q.CommandText = "SELECT ts, batt_pct, batt_state, batt_rate FROM sys ORDER BY ts";
                    using var r = q.ExecuteReader();
                    while (r.Read()) rows.Add((r.GetInt64(0), r.GetDouble(1), r.GetInt64(2), r.GetInt64(3)));
                }
                c.That("rollup: one row per minute", rows.Count == 2, rows.Count.ToString());
                if (rows.Count == 2)
                {
                    c.That("rollup: charge is the time-weighted mean", Math.Abs(rows[0].Pct - 77.7083) < 0.01 && Math.Abs(rows[1].Pct - 75.9167) < 0.01, $"{rows[0].Pct} / {rows[1].Pct}");
                    c.That("rollup: state keeps 'on battery' / 'charging'", rows[0].State == 0 && rows[1].State == 2);
                    c.That("rollup: power is the mean", rows[0].Rate == -10_000 && rows[1].Rate == 20_000);
                }
                // a minute that was partly on battery reads "on battery"
                Sql(con, "INSERT INTO sys(ts, dt, boot, cpu, procs, batt_pct, batt_state, batt_rate) VALUES (720000, 5000, 1, 1, 1, 50, 1, 0), (725000, 5000, 1, 1, 1, 49, 0, -5000);");
                Store.Rollup(con, 10_000_000, 60_000, true);
                c.That("rollup: a mixed minute reads 'on battery'", Convert.ToInt64(Scalar(con, "SELECT batt_state FROM sys WHERE ts = 720000")) == 0);
                // without the columns (an older file whose upgrade was postponed) the rollup still runs
                foreach (var col in Store.BatteryColumns) Sql(con, $"ALTER TABLE sys DROP COLUMN {col}");
                Sql(con, "INSERT INTO sys(ts, dt, boot, cpu, procs) VALUES (780000, 5000, 1, 30, 1), (785000, 5000, 1, 50, 1);");
                Store.Rollup(con, 10_000_000, 60_000, false);
                c.That("rollup without battery columns", Convert.ToDouble(Scalar(con, "SELECT cpu FROM sys WHERE ts = 780000")) == 40);
            }

            // ---- shared thresholds (defaults: CPU 95, memory 90, temperature 90)
            var s = new AppSettings();
            c.That("threshold defaults", s.AlertCpuPercent == 95 && s.AlertMemoryPercent == 90 && s.AlertTempC == 90);
            c.That("CPU 79/80/95", Thresholds.Level("cpu", 79.9, s) == 0 && Thresholds.Level("cpu", 80, s) == 1 && Thresholds.Level("cpu", 95, s) == 2);
            c.That("memory 79/80/90", Thresholds.Level("mem", 79.9, s) == 0 && Thresholds.Level("mem", 80, s) == 1 && Thresholds.Level("mem", 90, s) == 2);
            c.That("temperature 74/75/90", Thresholds.Level("temp", 74.9, s) == 0 && Thresholds.Level("temp", 75, s) == 1 && Thresholds.Level("temp", 90, s) == 2);
            c.That("GPU follows CPU", Thresholds.Level("gpu", 80, s) == 1 && Thresholds.Level("gpu", 96, s) == 2);
            c.That("no value, no threshold", Thresholds.Level("cpu", null, s) == -1 && Thresholds.Level("disk", 99, s) == -1 && Thresholds.Level("cpu", double.NaN, s) == -1);
            s.AlertTempC = 80;
            c.That("red follows the alert setting", Thresholds.Level("temp", 80, s) == 2 && Thresholds.Level("temp", 65, s) == 1);

            // ---- long-term watch: names and aggregation
            foreach (var good in new[] { "chrome.exe", "My App (x86).exe", "برنامج.exe", "a" })
                c.That("watch name accepted: " + good, HistoryWatch.CleanName(good) == good);
            foreach (var bad in new[] { "", "   ", ".", "..", @"..\x.exe", "a/b", "C:x", "a*b", "a?b", "a|b", "a\"b", "a<b", "a\u0001b", new string('a', 129) })
                c.That("watch name refused: " + bad, HistoryWatch.CleanName(bad) is null);
            c.That("watch name trimmed", HistoryWatch.CleanName("  x.exe ") == "x.exe");
            var watched = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase) { ["chrome.exe"] = 1, ["code.exe"] = 2 };
            var agg = HistoryWatch.Aggregate(watched, new[]
            {
                new FeatureProc(10, 0, "Chrome.exe", 2.5, 100, 8, 0, 10, 20, 1000, 2000, 5),
                new FeatureProc(11, 0, "chrome.exe", 1.5, 300, 8, 0, 1, 2, 10, 20, null),
                new FeatureProc(12, 0, "chrome.exe", 1.0, 100, 8, 0, 0, 0, 0, 0, 12),
                new FeatureProc(20, 0, "other.exe", 50, 5000, 8, 0, 0, 0, 0, 0, 90),
            }, 5_000, 5_000, perProcNet: true);
            var ch = agg.SingleOrDefault(x => x.Wid == 1);
            c.That("aggregate: only watched names, case-insensitive", agg.Count == 1 && ch is not null);
            c.That("aggregate: sums and the busiest GPU", ch is { Cnt: 3, Cpu: 5.0, Mem: 500, IoR: 1010, IoW: 2020, NetRx: 11, NetTx: 22, Gpu: 12 }, ch?.ToString());
            c.That("aggregate: no per-process network, no network", HistoryWatch.Aggregate(watched, new[] { new FeatureProc(10, 0, "chrome.exe", 1, 1, 8, 0, 10, 20) }, 0, 5000, false)[0] is { NetRx: 0, NetTx: 0, Gpu: null });

            // ---- the cap: merge the oldest to 1 minute, then drop the oldest
            string fdb = Path.Combine(dir, "features.db");
            using (var f = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = fdb, Pooling = false }.ToString()))
            {
                f.Open();
                Sql(f, "PRAGMA auto_vacuum=INCREMENTAL; PRAGMA journal_mode=WAL;");
                Sql(f, HistoryWatch.Schema);
                const long day = HistoryWatch.Day, t0 = 1_700_000_000_000 / day * day;
                const int days = 4, perDay = 17_280; // 5-second samples
                Sql(f, $"""
                    WITH RECURSIVE n(i) AS (SELECT 0 UNION ALL SELECT i + 1 FROM n WHERE i < {days * perDay - 1})
                    INSERT INTO history_watch_data(wid, ts, dt, cnt, cpu, mem, io_r, io_w, net_rx, net_tx, gpu)
                    SELECT 1, {t0} + i * 5000, 5000, 1 + i % 3, (i % 20) * 1.0, 1000000 + i % 7, 4096, 1024, 100, 50, i % 11 FROM n;
                    """);
                Sql(f, "INSERT INTO history_watch(id, name, since, active) VALUES (1, 'x.exe', 0, 1)");
                long rows0 = Convert.ToInt64(Scalar(f, "SELECT count(*) FROM history_watch_data"));
                double io0 = Convert.ToDouble(Scalar(f, "SELECT SUM(io_r) FROM history_watch_data"));
                double cpu0 = Convert.ToDouble(Scalar(f, "SELECT SUM(cpu * dt) / SUM(dt) FROM history_watch_data"));
                var (size0, _, measured) = HistoryWatch.Size(f, null);
                c.That("watch size measured", size0 > 0);
                // the file holds little else, so its pages tell what a row really takes on disk
                Sql(f, "PRAGMA wal_checkpoint(TRUNCATE);");
                double real = Convert.ToDouble(Scalar(f, "PRAGMA page_count")) * Convert.ToDouble(Scalar(f, "PRAGMA page_size")) / rows0;
                c.That("the per-row estimate is not below what a row takes", measured || real <= HistoryWatch.RowBytesEstimate * 1.1, $"{real:0.0} bytes");
                notes.Add($"watch rows: {size0 / (double)rows0:0.0} bytes each at 5 s ({(measured ? "dbstat" : "estimate")}; file pages {real:0.0} bytes/row)");

                // under the cap: nothing happens
                HistoryWatch.CapResult cap;
                using (var tx = f.BeginTransaction()) { cap = HistoryWatch.Enforce(f, tx, size0 + 1); tx.Commit(); }
                c.That("under the cap: untouched", cap is { Merged: 0, Deleted: 0 } && Convert.ToInt64(Scalar(f, "SELECT count(*) FROM history_watch_data")) == rows0);

                // a cap that merging alone can meet
                long cap1 = size0 / 3;
                var sw = Stopwatch.StartNew();
                using (var tx = f.BeginTransaction()) { cap = HistoryWatch.Enforce(f, tx, cap1); tx.Commit(); }
                long mergeMs = sw.ElapsedMilliseconds;
                long rows1 = Convert.ToInt64(Scalar(f, "SELECT count(*) FROM history_watch_data"));
                c.That("merge: fewer rows, none dropped", cap.Merged > 0 && cap.Deleted == 0 && rows1 < rows0, cap.ToString());
                c.That("merge: under the cap", cap.After <= cap1, cap.ToString());
                c.That("merge: totals kept", Convert.ToDouble(Scalar(f, "SELECT SUM(io_r) FROM history_watch_data")) == io0);
                c.That("merge: time-weighted mean kept", Math.Abs(Convert.ToDouble(Scalar(f, "SELECT SUM(cpu * dt) / SUM(dt) FROM history_watch_data")) - cpu0) < 1e-6);
                c.That("merge: merged rows are whole minutes", Convert.ToInt64(Scalar(f, $"SELECT count(*) FROM history_watch_data WHERE ts < {cap.MergedTo} AND ts % 60000 != 0")) == 0);
                c.That("merge: the oldest first, the newest left alone", cap.MergedTo > t0 && Convert.ToInt64(Scalar(f, $"SELECT count(*) FROM history_watch_data WHERE ts >= {t0 + (days - 1) * day}")) == perDay);
                c.That("merge: progress is remembered", Convert.ToInt64(Scalar(f, "SELECT value FROM history_meta WHERE key = 'merged_to'")) == cap.MergedTo);
                notes.Add($"cap {cap1 / 1024} KB: {cap.Before / 1024} -> {cap.After / 1024} KB by merging {cap.Merged} rows in {mergeMs} ms");

                // a cap merging cannot meet: the oldest rows go
                long min0 = Convert.ToInt64(Scalar(f, "SELECT MIN(ts) FROM history_watch_data")), max0 = Convert.ToInt64(Scalar(f, "SELECT MAX(ts) FROM history_watch_data"));
                long cap2 = 64 * 1024;
                using (var tx = f.BeginTransaction()) { cap = HistoryWatch.Enforce(f, tx, cap2); tx.Commit(); }
                long min1 = Convert.ToInt64(Scalar(f, "SELECT MIN(ts) FROM history_watch_data")), max1 = Convert.ToInt64(Scalar(f, "SELECT MAX(ts) FROM history_watch_data"));
                c.That("drop: the oldest rows go, the newest stay", cap.Deleted > 0 && min1 > min0 && max1 == max0, cap.ToString());
                c.That("drop: about the cap", cap.After <= cap2 * 1.25, cap.ToString());
                notes.Add($"cap {cap2 / 1024} KB: dropped {cap.Deleted} rows -> {cap.After / 1024} KB");
            }

            // ---- calendar: buckets land on the right local day and hour (a +5:30 zone: the 15-minute buckets matter)
            using (var h = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(dir, "cal.db"), Pooling = false }.ToString()))
            {
                h.Open();
                Store.Upgrade(h, Path.Combine(dir, "cal.db"));
                var tz = TimeZoneInfo.CreateCustomTimeZone("rl-test+0530", TimeSpan.FromMinutes(330), "test", "test");
                var localStart = new DateTime(2026, 3, 1);
                long start = new DateTimeOffset(localStart, TimeSpan.FromMinutes(330)).ToUnixTimeMilliseconds();
                // three local days, every 5 minutes, cpu = the local hour; one alert on the second day
                Sql(h, $"""
                    WITH RECURSIVE n(i) AS (SELECT 0 UNION ALL SELECT i + 1 FROM n WHERE i < {3 * 288 - 1})
                    INSERT INTO sys(ts, dt, boot, cpu, cpu_max, procs) SELECT {start} + i * 300000, 300000, 1, (i / 12) % 24, (i / 12) % 24 + 1, 1 FROM n;
                    INSERT INTO events(ts, kind, value) VALUES ({start + 86_400_000 + 3_600_000}, 'cpu', 99);
                    """);
                long now = start + 3 * 86_400_000L - 1;
                var sw = Stopwatch.StartNew();
                var res = System.Text.Json.JsonSerializer.SerializeToElement(HistoryCalendar.Build(h, null, "cpu", 3, now, tz));
                long calMs = sw.ElapsedMilliseconds;
                var dayList = res.GetProperty("days").EnumerateArray().ToList();
                c.That("calendar: three days", dayList.Count == 3);
                bool hoursRight = dayList.All(d => Enumerable.Range(0, 24).All(i => d.GetProperty("hours")[i].GetDouble() == i));
                c.That("calendar: each hour on its local hour", hoursRight);
                c.That("calendar: day mean and peak", dayList.All(d => d.GetProperty("avg").GetDouble() == 11.5 && d.GetProperty("peak").GetDouble() == 24));
                c.That("calendar: the day starts at local midnight", dayList[0].GetProperty("from").GetInt64() == start && dayList[1].GetProperty("from").GetInt64() == start + 86_400_000);
                c.That("calendar: the event is on its day", dayList[1].GetProperty("events").GetProperty("alerts").GetInt32() == 1
                    && dayList[0].GetProperty("events").ValueKind == System.Text.Json.JsonValueKind.Null);
                notes.Add($"calendar of 864 rows in {calMs} ms");
            }
        }
        catch (Exception ex) { c.That("no exception", false, ex.ToString()); }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, true); } catch (Exception ex) { sb.AppendLine($"  history: temporary folder not removed ({ex.Message})"); }
        }
        return c.Done(string.Join("; ", notes));
    }
}
