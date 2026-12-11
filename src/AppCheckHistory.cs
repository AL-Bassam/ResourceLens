using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ResourceLens;

/// <summary>
/// The history part of `--check` (Phase 3): every history.* method through the bridge's entry point, the refusals of bad
/// arguments, the 10-program limit, and that a watched program gets rows while recording and none while paused. The
/// watches it adds are its own (this app's exe and made-up names) and are deleted again.
/// </summary>
internal static class AppCheckHistory
{
    static JsonElement Parse(string s) => JsonDocument.Parse(s).RootElement;

    public static void Run(TrayApp app, Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb, string dir)
    {
        var made = new List<long>();
        try
        {
            // ---- battery: the stored sample carries it, the system CSV has its columns (header only is read)
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            string csv = Path.Combine(dir, "check-system.csv");
            app.Queries.ExportCsv(now - 3_600_000, now, csv, false);
            string header = File.ReadLines(csv).FirstOrDefault() ?? "";
            sb.AppendLine(header.Contains("battery_pct,battery_state,battery_rate_mw") ? "check system CSV has the battery columns: ok" : "check system CSV: FAIL " + header);
            string sysJson = call("system", $"{{\"from\":{now - 600_000},\"to\":{now}}}");
            bool hasBatt = Native.HasBattery();
            bool battValues = Parse(sysJson).GetProperty("batt").EnumerateArray().Any(v => v.ValueKind == JsonValueKind.Number);
            sb.AppendLine(battValues == hasBatt && app.Store.HasBatteryColumns
                ? $"check battery recorded: ok (battery {(hasBatt ? "present, values stored" : "absent, nothing stored")})"
                : $"check battery recorded: FAIL has={hasBatt} values={battValues} columns={app.Store.HasBatteryColumns}");

            // ---- thresholds: one table, red at the alert settings
            var s = app.Settings;
            string th = call("history.thresholds", "{}");
            var tj = Parse(th);
            bool thOk = tj.GetProperty("cpu").GetProperty("bad").GetDouble() == s.AlertCpuPercent
                && tj.GetProperty("mem").GetProperty("bad").GetDouble() == s.AlertMemoryPercent
                && tj.GetProperty("temp").GetProperty("bad").GetDouble() == s.AlertTempC
                && tj.GetProperty("cpu").GetProperty("warn").GetDouble() == s.AlertCpuPercent - Thresholds.CpuMargin
                && tj.GetProperty("mem").GetProperty("warn").GetDouble() == s.AlertMemoryPercent - Thresholds.MemMargin
                && tj.GetProperty("temp").GetProperty("warn").GetDouble() == s.AlertTempC - Thresholds.TempMargin;
            sb.AppendLine(thOk ? $"check history.thresholds red = alert settings, yellow below by {Thresholds.CpuMargin}/{Thresholds.MemMargin}/{Thresholds.TempMargin}: ok" : "check history.thresholds: FAIL " + th);

            // ---- 1-second buffer
            string rec = call("history.recent", "{}");
            var rj = Parse(rec);
            int n = rj.GetProperty("running").GetBoolean() ? rj.GetProperty("points").GetProperty("t").GetArrayLength() : -1;
            sb.AppendLine(n >= 5 && n <= RecentSampler.Seconds && rj.GetProperty("bytes").GetInt64() > 0
                ? $"check history.recent: ok ({n} one-second samples, {rj.GetProperty("bytes").GetInt64()} bytes held)"
                : "check history.recent: FAIL " + (rec.Length > 200 ? rec[..200] : rec));
            long last = n > 0 ? rj.GetProperty("points").GetProperty("t")[n - 1].GetInt64() : 0;
            Thread.Sleep(2500);
            var inc = Parse(call("history.recent", $"{{\"since\":{last}}}")).GetProperty("points").GetProperty("t");
            sb.AppendLine(inc.GetArrayLength() is >= 1 and <= 4 && inc[0].GetInt64() > last
                ? $"check history.recent since: ok ({inc.GetArrayLength()} new)" : $"check history.recent since: FAIL {inc}");
            expect("history.recent refuses a negative since", call("history.recent", "{\"since\":-1}"), "\"error\":\"invalid\"");
            expect("history.recent refuses a text since", call("history.recent", "{\"since\":\"1\"}"), "\"error\":\"invalid\"");
            expect("history.recent refuses a fraction", call("history.recent", "{\"since\":1.5}"), "\"error\":\"invalid\"");
            expect("history.setRecent refuses a non-boolean", call("history.setRecent", "{\"on\":\"yes\"}"), "\"error\":\"invalid\"");
            expect("history.setRecent off", call("history.setRecent", "{\"on\":false}"), "\"running\":false");
            expect("history.recent while off", call("history.recent", "{}"), "\"running\":false");
            expect("history.setRecent on", call("history.setRecent", "{\"on\":true}"), "\"running\":true");
            expect("history.setRecent refuses an empty request", call("history.setRecent", "{}"), "\"error\":\"invalid\"");
            expect("history.setRecent refuses a non-boolean always", call("history.setRecent", "{\"always\":1}"), "\"error\":\"invalid\"");
            expect("history.recent reports the window rule", call("history.recent", "{}"), "\"always\":false");

            // ---- calendar
            foreach (var m in new[] { "cpu", "mem", "gpu", "temp", "disk", "net" })
            {
                string cal = call("history.calendar", $"{{\"metric\":\"{m}\"}}");
                var cj = Parse(cal);
                bool ok = cj.TryGetProperty("ok", out var o) && o.GetBoolean() && cj.GetProperty("days").GetArrayLength() == HistoryCalendar.DefaultDays
                    && cj.GetProperty("days")[HistoryCalendar.DefaultDays - 1].GetProperty("hours").GetArrayLength() == 24;
                int withData = ok ? cj.GetProperty("days").EnumerateArray().Count(d => d.GetProperty("avg").ValueKind == JsonValueKind.Number) : 0;
                sb.AppendLine(ok ? $"check history.calendar {m}: ok ({withData} days with data, query {cj.GetProperty("queryMs").GetInt64()} ms)" : $"check history.calendar {m}: FAIL {(cal.Length > 200 ? cal[..200] : cal)}");
            }
            expect("history.calendar 7 days", call("history.calendar", "{\"days\":7}"), "\"metric\":\"cpu\"");
            expect("history.calendar refuses an unknown metric", call("history.calendar", "{\"metric\":\"sys; DROP TABLE sys\"}"), "\"error\":\"invalid\"");
            expect("history.calendar refuses 0 days", call("history.calendar", "{\"days\":0}"), "\"error\":\"invalid\"");
            expect("history.calendar refuses 61 days", call("history.calendar", "{\"days\":61}"), "\"error\":\"invalid\"");
            expect("history.calendar refuses a text metric type", call("history.calendar", "{\"metric\":5}"), "\"error\":\"invalid\"");

            // ---- long-term watch: refusals
            expect("history.watchAdd refuses a path", call("history.watchAdd", "{\"name\":\"..\\\\history.db\"}"), "\"error\":\"invalid\"");
            expect("history.watchAdd refuses an empty name", call("history.watchAdd", "{\"name\":\"  \"}"), "\"error\":\"invalid\"");
            expect("history.watchAdd refuses a number", call("history.watchAdd", "{\"name\":42}"), "\"error\":\"invalid\"");
            expect("history.watchAdd refuses 129 characters", call("history.watchAdd", "{\"name\":\"" + new string('a', 129) + "\"}"), "\"error\":\"invalid\"");
            expect("history.watchSet refuses a text id", call("history.watchSet", "{\"id\":\"1\",\"active\":true}"), "\"error\":\"invalid\"");
            expect("history.watchSet refuses a missing state", call("history.watchSet", "{\"id\":1}"), "\"error\":\"invalid\"");
            expect("history.watchSet of a missing watch", call("history.watchSet", "{\"id\":987654321,\"active\":true}"), "\"error\":\"not-found\"");
            expect("history.watchDelete refuses id 0", call("history.watchDelete", "{\"id\":0}"), "\"error\":\"invalid\"");
            expect("history.watchSeries refuses 5 points", call("history.watchSeries", "{\"id\":1,\"points\":5}"), "\"error\":\"invalid\"");

            // ---- this app's own exe: rows while recording, none while paused
            string self = Path.GetFileName(Environment.ProcessPath ?? "ResourceLens.exe");
            string before = call("history.watchList", "{}");
            int existing = Parse(before).GetProperty("items").GetArrayLength();
            var list = Parse(call("history.watchAdd", $"{{\"name\":{JsonSerializer.Serialize(self)}}}"));
            long wid = FindWatch(list, self);
            if (wid == 0) { sb.AppendLine("check history.watchAdd: FAIL " + list); return; }
            if (!Parse(before).GetProperty("items").EnumerateArray().Any(i => i.GetProperty("id").GetInt64() == wid)) made.Add(wid);
            sb.AppendLine("check history.watchAdd: ok");
            int wait = Math.Clamp(app.Settings.IntervalSeconds * 3 + 2, 8, 45) * 1000;
            Thread.Sleep(wait);
            long rows0 = Rows(call, wid);
            sb.AppendLine(rows0 > 0 ? $"check watched program recorded: ok ({rows0} rows)" : "check watched program recorded: FAIL no rows");
            expect("pause (watch)", call("pauseSet", "{\"mode\":\"manual\"}"), "\"paused\":true");
            Thread.Sleep(1500);
            long rowsP0 = Rows(call, wid);
            int recP0 = RecentCount(call);
            Thread.Sleep(wait);
            long rowsP1 = Rows(call, wid);
            int recP1 = RecentCount(call);
            expect("resume (watch)", call("pauseSet", "{\"mode\":\"resume\"}"), "\"paused\":false");
            sb.AppendLine(rowsP1 == rowsP0
                ? $"check paused {wait / 1000} s, watch: ok (no watch row added; the 1-second buffer, memory only, kept going: {recP0} -> {recP1})"
                : $"check paused, watch: FAIL +{rowsP1 - rowsP0} rows");
            var ser = Parse(call("history.watchSeries", $"{{\"id\":{wid},\"points\":100}}"));
            sb.AppendLine(ser.TryGetProperty("ok", out var so) && so.GetBoolean() && ser.GetProperty("t").GetArrayLength() > 0
                ? $"check history.watchSeries: ok ({ser.GetProperty("t").GetArrayLength()} points)" : "check history.watchSeries: FAIL " + ser);
            expect("history.watchSet stop", call("history.watchSet", $"{{\"id\":{wid},\"active\":false}}"), "\"active\":false");

            // ---- the limit of 10
            for (int i = existing + 1; i < HistoryWatch.MaxWatches; i++)
            {
                long id = FindWatch(Parse(call("history.watchAdd", $"{{\"name\":\"rl-check-{i}.exe\"}}")), $"rl-check-{i}.exe");
                if (id != 0) made.Add(id);
            }
            expect("history.watchAdd refuses an 11th program", call("history.watchAdd", "{\"name\":\"rl-check-11.exe\"}"), "\"error\":\"full\"");
            var wl = Parse(call("history.watchList", "{}"));
            sb.AppendLine($"watch data: {wl.GetProperty("bytes").GetInt64()} bytes, {wl.GetProperty("rows").GetInt64()} rows, cap {wl.GetProperty("capBytes").GetInt64()} bytes, measured by dbstat: {wl.GetProperty("measured").GetBoolean()}");
        }
        catch (Exception ex) { sb.AppendLine("check history: FAIL " + ex.Message); }
        finally
        {
            foreach (long id in made) call("history.watchDelete", $"{{\"id\":{id}}}");
            int left = 0;
            try { left = Parse(call("history.watchList", "{}")).GetProperty("items").EnumerateArray().Count(i => made.Contains(i.GetProperty("id").GetInt64())); } catch { left = -1; }
            sb.AppendLine(left == 0 ? $"check history watches removed again: ok ({made.Count})" : $"check history watches removed again: FAIL {left} left");
        }
    }

    static long FindWatch(JsonElement list, string name)
    {
        if (!list.TryGetProperty("items", out var items)) return 0;
        foreach (var it in items.EnumerateArray())
            if (string.Equals(it.GetProperty("name").GetString(), name, StringComparison.OrdinalIgnoreCase)) return it.GetProperty("id").GetInt64();
        return 0;
    }

    static long Rows(Func<string, string, string> call, long wid)
    {
        foreach (var it in Parse(call("history.watchList", "{}")).GetProperty("items").EnumerateArray())
            if (it.GetProperty("id").GetInt64() == wid) return it.GetProperty("rows").GetInt64();
        return -1;
    }

    static int RecentCount(Func<string, string, string> call)
    {
        var r = Parse(call("history.recent", "{}"));
        return r.GetProperty("running").GetBoolean() ? r.GetProperty("points").GetProperty("t").GetArrayLength() : -1;
    }

    /// <summary>The page side: the three tabs, a click on a calendar day, and the "live 1 s" button on the overview.</summary>
    public static async Task RunUi(CoreWebView2 core, StringBuilder sb, string dir)
    {
        async Task<string> Js(string code)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code)).ToString(); }
            catch (Exception ex) { return "error: " + ex.Message; }
        }
        void Report(string what, bool ok, string r) => sb.AppendLine(ok ? $"check ui {what}: ok" : $"check ui {what}: FAIL {(r.Length > 160 ? r[..160] : r)}");
        try
        {
            await core.ExecuteScriptAsync("showPage('overview')");
            await Task.Delay(2500);
            string batt = await Js("JSON.stringify({has: !!state.init.hasBattery, strip: document.querySelector('#hsStripBatt')?.textContent || '', chart: !!document.querySelector('#ch-batt-card:not(.hidden) [_echarts_instance_]')})");
            var bj = Parse(batt);
            if (bj.GetProperty("has").GetBoolean())
                Report("battery in the overview's strip and chart", bj.GetProperty("strip").GetString()!.Contains('%') && bj.GetProperty("chart").GetBoolean(), batt);
            else sb.AppendLine("check ui battery: no battery on this PC, nothing shown: " + (batt.Contains("\"strip\":\"\"") ? "ok" : "FAIL " + batt));
            string btn = await Js("(() => { const b = document.querySelector('#spanSeg .hs-span-live'); if (!b) return 'none'; b.click(); return state.page; })()");
            await Task.Delay(3500);
            string live = await Js("JSON.stringify({page: state.page, badge: !!document.querySelector('#page-history .hs-badge'), charts: ['hs-l-cpu','hs-l-mem','hs-l-disk','hs-l-net','hs-l-temp'].filter(id => document.getElementById(id)?.hasAttribute('_echarts_instance_')).length, meta: document.querySelector('#hsLiveMeta')?.textContent || ''})");
            Report("overview's 'live 1 s' button opens the 1-second view", btn == "history" && live.Contains("\"badge\":true") && live.Contains("\"charts\":5"), btn + " " + live);
            // s24: with "always" off the view says it fills from when the window was opened
            string label = await Js("(() => { const p = t('hs.live.sinceOpen', { t: '\\u0001' }).split('\\u0001')[0]; return String(document.querySelector('#hsLiveMeta').textContent.startsWith(p)); })()");
            Report("1-second view labelled 'since the window was opened'", label == "true", label);
            await Csv("live", "history-live", true);
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-history-live.png"), sb);

            await core.ExecuteScriptAsync("document.querySelector('#hsTabs [data-v=calendar]').click()");
            await Task.Delay(3000);
            string cal = await Js("JSON.stringify({cal: !!echarts.getInstanceByDom(document.getElementById('hs-cal')), hours: !!echarts.getInstanceByDom(document.getElementById('hs-hours'))})");
            Report("calendar and hour grid drawn", cal.Contains("\"cal\":true") && cal.Contains("\"hours\":true"), cal);
            await Csv("calendar", "history-calendar-cpu", true);
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-history-calendar.png"), sb);
            // a click on the newest day (as ECharts reports it) opens that day on the overview
            string day = await Js("(() => { const c = echarts.getInstanceByDom(document.getElementById('hs-cal')); const d = c.getOption().calendar[0].range[1]; c.trigger('click', { value: [d, 1] }); return d; })()");
            await Task.Delay(2500);
            string after = await Js("JSON.stringify({page: state.page, kind: state.range.kind, from: new Date(state.range.from).toDateString(), want: new Date(" + JsonSerializer.Serialize(day) + " + 'T00:00').toDateString()})");
            var aj = Parse(after);
            Report("a click on a calendar day opens that day on the overview",
                aj.GetProperty("page").GetString() == "overview" && aj.GetProperty("kind").GetString() == "custom" && aj.GetProperty("from").GetString() == aj.GetProperty("want").GetString(), after);
            await core.ExecuteScriptAsync("setRange('boot')");
            await Task.Delay(1500);

            await core.ExecuteScriptAsync("showPage('history'); document.querySelector('#hsTabs [data-v=watch]').click()");
            await Task.Delay(2500);
            string watch = await Js("JSON.stringify({input: !!document.querySelector('#hsWatchName'), meta: document.querySelector('#hsWatchMeta')?.textContent || ''})");
            Report("watch tab lists the watches and the space used", watch.Contains("\"input\":true") && watch.Contains("MB"), watch);
            await Csv("watch", "history-watch-list", false); // the check's own watches are deleted by now: the list may be empty
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-history-watch.png"), sb);
            await core.ExecuteScriptAsync("document.querySelector('#hsTabs [data-v=live]').click()");

            await WindowRule(core, sb);

            // the Settings row for "always keep the last 10 minutes": present, and off (the default)
            await core.ExecuteScriptAsync("showPage('settings')");
            await Task.Delay(2500);
            string set = await Js("(() => { const i = document.querySelector('#hsAlways'); return i ? String(i.checked) : 'none'; })()");
            Report("Settings has 'always keep the last 10 minutes', off by default", set == "false", set);
            await core.ExecuteScriptAsync("showPage('overview')");
        }
        catch (Exception ex) { sb.AppendLine("check ui history: FAIL " + ex.Message); }

        // The page's CSV exporter for the tab being shown (ui/export.js registry): the right name, a heading, rows that fit it.
        async Task Csv(string tab, string name, bool mustHaveRows)
        {
            await Js("window.__hsCsv = ''; void CSV_EXPORTERS.history().then((r) => { window.__hsCsv = JSON.stringify(r ? { n: r.name, c: r.header.length, r: r.rows.length, w: Math.max(0, ...r.rows.map((x) => x.length)) } : null); }).catch((e) => { window.__hsCsv = 'error ' + e.message; })");
            await Task.Delay(800);
            string r = await Js("window.__hsCsv");
            string button = await Js("String(!document.querySelector('#btnCsv').classList.contains('hidden'))");
            bool ok = button == "true" && r.StartsWith('{');
            if (ok)
            {
                var j = Parse(r);
                ok = j.GetProperty("n").GetString() == name && j.GetProperty("c").GetInt32() >= 2 && j.GetProperty("w").GetInt32() <= j.GetProperty("c").GetInt32()
                    && (!mustHaveRows || j.GetProperty("r").GetInt32() > 0);
            }
            Report($"csv history {tab}", ok, r + " button=" + button);
        }
    }

    /// <summary>s24: the 1-second buffer stops when the window is minimised (unless "always" is on) and starts again,
    /// empty, when it is restored. Minimises this check's own window for a few seconds.</summary>
    static async Task WindowRule(CoreWebView2 core, StringBuilder sb)
    {
        var form = Application.OpenForms.OfType<MainForm>().FirstOrDefault();
        if (form is null) { sb.AppendLine("check window rule: FAIL no main window"); return; }
        // ExecuteScriptAsync does not wait for a promise: the answer is parked in a global and read back
        async Task<JsonElement> Bridge(string method, string args)
        {
            await core.ExecuteScriptAsync($"window.__hsW = ''; void call('{method}', {args}).then((r) => {{ window.__hsW = JSON.stringify(r); }}).catch((e) => {{ window.__hsW = JSON.stringify({{ error: String(e) }}); }})");
            for (int i = 0; i < 40; i++)
            {
                await Task.Delay(100);
                string s = JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync("window.__hsW")).GetString() ?? "";
                if (s.Length > 0) return Parse(s);
            }
            return Parse("{}");
        }
        Task<JsonElement> Recent() => Bridge("history.recent", "{ since: Date.now() }");
        Task<JsonElement> SetAlways(bool on) => Bridge("history.setRecent", on ? "{ always: true }" : "{ always: false }");
        try
        {
            var before = await Recent();
            form.WindowState = FormWindowState.Minimized;
            await Task.Delay(2500);
            bool shownMin = MainWindowPresence.Shown;
            var min = await Recent();
            var alwaysOn = await SetAlways(true);
            await Task.Delay(2500);
            var minAlways = await Recent();
            var alwaysOff = await SetAlways(false);
            form.WindowState = FormWindowState.Normal;
            form.Activate();
            await Task.Delay(2500);
            var back = await Recent();
            bool ok = before.GetProperty("running").GetBoolean() && before.GetProperty("window").GetBoolean()
                && !shownMin && !min.GetProperty("running").GetBoolean()
                && alwaysOn.GetProperty("always").GetBoolean() && minAlways.GetProperty("running").GetBoolean()
                && !alwaysOff.GetProperty("always").GetBoolean() && !alwaysOff.GetProperty("running").GetBoolean()
                && back.GetProperty("running").GetBoolean() && back.GetProperty("startedAt").GetInt64() > before.GetProperty("startedAt").GetInt64();
            sb.AppendLine(ok
                ? "check window rule: ok (1-second buffer stops when the window is minimised, runs minimised with \"always\", starts again empty when restored)"
                : $"check window rule: FAIL before={before} min={min} shown={shownMin} always={alwaysOn} minAlways={minAlways} off={alwaysOff} back={back}");
        }
        catch (Exception ex) { sb.AppendLine("check window rule: FAIL " + ex.Message); }
        finally
        {
            if (form.WindowState == FormWindowState.Minimized) form.WindowState = FormWindowState.Normal;
            try { await core.ExecuteScriptAsync("call('history.setRecent', { always: false })"); } catch { }
        }
    }
}
