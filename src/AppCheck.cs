using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ResourceLens;

/// <summary>
/// `ResourceLens.exe --check=report.txt` (release verification, best run with RESOURCELENS_DATADIR on a test copy):
/// calls every read-only API method and serializes the result exactly as the window bridge does, writes both export
/// formats, opens every page in the real window, records JavaScript errors and page screenshots, then exits.
/// Catches what a trimmed build can break (reflection-based JSON, WebView2 COM interop) before users do.
/// </summary>
internal static class AppCheck
{
    public static string? ReportPath { get; private set; }

    /// <summary>"--shots": also save a picture of every page (README screenshots), with sample counters added.</summary>
    public static bool Shots { get; private set; }

    /// <summary>"--check-size=1440x900": window size in CSS pixels for the pictures.</summary>
    public static Size? WindowCss { get; private set; }

    public static void Parse(string[] args)
    {
        ReportPath = args.FirstOrDefault(a => a.StartsWith("--check="))?["--check=".Length..];
        Shots = args.Contains("--shots");
        if (args.FirstOrDefault(a => a.StartsWith("--check-size="))?["--check-size=".Length..].Split('x') is [var w, var h]
            && int.TryParse(w, out int cw) && int.TryParse(h, out int ch)) WindowCss = new Size(cw, ch);
    }

    public const string ErrorHook =
        "window.__errs=[];addEventListener('error',e=>__errs.push(String(e.message)));" +
        "addEventListener('unhandledrejection',e=>__errs.push(String(e.reason&&e.reason.message||e.reason)));" +
        // something the page's content policy refused: an error in normal use, expected in the "leave the app" test
        "addEventListener('securitypolicyviolation',e=>__errs.push('csp '+e.violatedDirective+' '+String(e.blockedURI).slice(0,60)));";

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>A picture of the page. One that never arrives (the window is not drawing) is reported, not waited on forever.</summary>
    internal static async Task Picture(CoreWebView2 core, string file, StringBuilder sb)
    {
        var ms = new MemoryStream(); // not disposed on a timeout: the capture may still write to it later
        try
        {
            await core.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, ms).WaitAsync(TimeSpan.FromSeconds(20));
            File.WriteAllBytes(file, ms.ToArray());
        }
        catch (TimeoutException) { sb.AppendLine($"picture {Path.GetFileName(file)}: FAIL timed out"); }
    }
    static readonly string[] Pages = { "overview", "perf", "disk", "moments", "live", "processes", "insights", "startup", "services", "network", "rules", "counters", "history", "settings" };

    public static async Task Run(TrayApp app, Api api, CoreWebView2 core, Action exit)
    {
        var sb = new StringBuilder();
        string dir = Path.GetDirectoryName(Path.GetFullPath(ReportPath!))!;
        try
        {
            await Task.Delay(12_000); // a few samples + first page load
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), from = now - 30L * 86_400_000;

            string Call(string method, string p)
            {
                try
                {
                    var r = api.Query(method, JsonDocument.Parse(p).RootElement);
                    string s = JsonSerializer.Serialize(r, Json);
                    sb.AppendLine($"api {method}: ok ({s.Length} chars)");
                    return s;
                }
                catch (Exception ex) { sb.AppendLine($"api {method}: FAIL {ex.GetType().Name}: {ex.Message}"); return "null"; }
            }
            // A call whose answer must contain this text (a refusal, or a field a trimmed build could drop).
            void Expect(string what, string answer, string part) =>
                sb.AppendLine(answer.Contains(part) ? $"check {what}: ok" : $"check {what}: FAIL {(answer.Length > 200 ? answer[..200] : answer)}");
            long Rows(string table)
            {
                using var c = app.Store.OpenReader();
                using var q = c.CreateCommand();
                q.CommandText = $"SELECT count(*) FROM {table}";
                return Convert.ToInt64(q.ExecuteScalar());
            }
            sb.AppendLine("startup: " + StartupTrace.Report());
            sb.AppendLine(Store.LastUpgrade is { } up
                ? $"schema: v{up.From} -> v{up.To}, backup {(up.Backup is null ? "none" : $"{Path.GetFileName(up.Backup)} ({up.BackupBytes} bytes, {up.BackupMs} ms)")}{(up.Postponed is null ? "" : ", postponed: " + up.Postponed)}"
                : "schema: no upgrade result");
            await Task.Run(() =>
            {
                string range = $"\"from\":{from},\"to\":{now}";
                foreach (var m in new[] { "init", "live", "ranges", "dbInfo", "perf", "startupList" }) Call(m, "{}");
                Expect("services carry what may be done", Call("services", "{}"), "\"canStop\":");
                // ---- phase 1: pause, privacy list, backups, and what the bridge refuses. None of these calls can
                //      act on a service or reach a UAC prompt: they end in the text checks or at a missing service.
                foreach (var m in new[] { "pauseState", "knownApps", "backupInfo" }) Call(m, "{}");
                // a test run on its own data folder never looks at, or touches, the installed copy's logon task
                Expect("old logon task not looked at", Call("legacyTask", "{}"), "\"exists\":false");
                Expect("old logon task left alone", Call("legacyTaskRemove", "{}"), "\"error\":\"not-managed\"");
                Expect("old logon task notice answer", Call("legacyTaskDismiss", "{}"), "\"ok\":true");
                Expect("priority 'realtime' refused", Call("priority", $"{{\"pid\":{Environment.ProcessId},\"level\":\"realtime\"}}"), "\"error\":\"invalid\"");
                Expect("service action refused", Call("serviceControl", "{\"name\":\"Spooler\",\"action\":\"delete\"}"), "\"error\":\"invalid\"");
                Expect("service name refused", Call("serviceControl", "{\"name\":\"a/b\",\"action\":\"stop\"}"), "\"error\":\"invalid\"");
                Expect("missing service", Call("serviceControl", "{\"name\":\"ResourceLensSelfTestNoSuchService\",\"action\":\"stop\"}"), "\"error\":\"not-found\"");
                Expect("backup name refused", Call("backupDelete", "{\"file\":\"..\\\\history.db\"}"), "\"ok\":false");
                Expect("pause mode refused", Call("pauseSet", "{\"mode\":\"forever\"}"), "\"ok\":false");
                Expect("acpi notice answer", Call("acpiNoticeAnswer", "{\"enable\":false}"), "\"settings\":");
                try
                {
                    // Paused: nothing is added to the history, while the modules behind Features.OnSample keep being fed.
                    int wait = Math.Clamp(app.Settings.IntervalSeconds * 3 + 2, 8, 45) * 1000;
                    Expect("pause", Call("pauseSet", "{\"mode\":\"manual\"}"), "\"paused\":true");
                    Thread.Sleep(1500); // a write that was already under way
                    long sys0 = Rows("sys"), proc0 = Rows("proc"), inst0 = Rows("inst"), ev0 = Rows("events");
                    long seen0 = Features.SamplesSeen;
                    // the settings page saving an older copy of the settings must not resume the recording
                    var stale = app.Settings.Clone();
                    stale.PausedUntil = 0;
                    Call("saveSettings", "{\"settings\":" + JsonSerializer.Serialize(stale, Json) + "}");
                    Thread.Sleep(wait);
                    long sys1 = Rows("sys"), proc1 = Rows("proc"), inst1 = Rows("inst"), ev1 = Rows("events");
                    long seen1 = Features.SamplesSeen;
                    bool still = app.Settings.PausedUntil == -1 && app.Collector.Latest is { Paused: true } && AppSettings.Load().PausedUntil == -1;
                    sb.AppendLine(sys1 == sys0 && proc1 == proc0 && inst1 == inst0 && ev1 == ev0 && seen1 > seen0 && still
                        ? $"check paused {wait / 1000} s: ok (no row added to sys/proc/inst/events; modules received {seen1 - seen0} samples; state kept through a settings save)"
                        : $"check paused: FAIL sys +{sys1 - sys0}, proc +{proc1 - proc0}, inst +{inst1 - inst0}, events +{ev1 - ev0}, module samples +{seen1 - seen0}, still paused={still}");
                    Expect("timed pause", Call("pauseSet", "{\"mode\":\"15m\"}"), "\"mode\":\"timed\"");
                    long until = AppSettings.Load().PausedUntil, nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    sb.AppendLine(until > nowMs + 800_000 && until <= nowMs + 900_000 ? "check timed pause is saved: ok" : $"check timed pause is saved: FAIL {until - nowMs} ms");
                    Expect("until-restart pause", Call("pauseSet", "{\"mode\":\"restart\"}"), "\"mode\":\"restart\"");
                    sb.AppendLine(AppSettings.Load().PausedUntil == 0 ? "check until-restart pause is not saved: ok" : "check until-restart pause is not saved: FAIL");
                    Expect("resume", Call("pauseSet", "{\"mode\":\"resume\"}"), "\"paused\":false");
                    Thread.Sleep(wait);
                    long sys2 = Rows("sys");
                    sb.AppendLine(sys2 > sys1 ? $"check resumed: ok (+{sys2 - sys1} samples)" : "check resumed: FAIL no new sample");
                }
                catch (Exception ex) { sb.AppendLine("check pause: FAIL " + ex.Message); }
                foreach (var m in new[] { "summary", "system", "insights", "events" }) Call(m, "{" + range + "}");
                string procs = Call("processes", "{" + range + "}");
                long nid = FindId(procs, "nid");
                Call("process", $"{{\"nid\":{nid},{range}}}");
                Call("appInstances", $"{{\"nid\":{nid},{range}}}");
                Call("appStack", $"{{\"nid\":{nid},{range}}}");
                Call("moments", "{\"metric\":\"cpu\"," + range + "}");
                string moment = Call("moment", $"{{\"t\":{now - 60_000},\"span\":1,\"metric\":\"mem\"}}");
                Call("instance", $"{{\"iid\":{FindId(moment, "iid")},{range}}}");
                // add-on modules (read-only calls)
                foreach (var m in new[] { "network.summary", "network.connections", "network.activity", "network.config", "rules.list",
                    "rules.apps", "rules.probalance.get", "rules.events", "rules.powerPlans", "rules.cores", "counters.presets", "counters.live" })
                    Call(m, "{}");
                Call("network.usage", "{\"days\":7}");
                Call("counters.history", "{\"range\":\"24h\"}");
                // ---- phase 2: process management (read paths, refusals, and programs this check starts itself)
                AppCheckProc.Run(Call, Expect, sb);
                // ---- phase 3: history and analysis (1-second buffer, calendar, long-term watch, thresholds)
                AppCheckHistory.Run(app, Call, Expect, sb, dir);
                // ---- phase 4: shortcut, widget, tray icon
                AppCheckBg.RunApi(app, Call, Expect, sb, dir);
                // ---- phase 7: the MCP switch through the bridge
                AppCheckMcp.RunApi(app, Call, Expect, sb);
                // ---- phase 8: the update notice through the bridge (nothing requested while off)
                AppCheckUpdate.RunApi(app, Call, Expect, sb);
                // ---- phase 5: services, startup and network management (refusals only: no Windows prompt)
                AppCheckSys.RunApi(app, Call, Expect, sb);
                // ---- phase 6: disk health (refusals, and the read-only query on disks the driver rule allows)
                AppCheckDisk.RunApi(Call, Expect, sb);
                // estimate first, so the report shows it next to the real sizes below
                try { sb.AppendLine($"export estimate: {JsonSerializer.Serialize(new Exporter(app.Store, app.Queries, app.Settings).Estimate(from, now, false))}"); }
                catch (Exception ex) { sb.AppendLine($"export estimate: FAIL {ex.Message}"); }
                foreach (bool full in new[] { false, true })
                {
                    string f = Path.Combine(dir, full ? "check-full.json" : "check-summary.json");
                    try { api.ExportJson(f, from, now, full, false); sb.AppendLine($"export json {(full ? "full" : "summary")}: ok ({new FileInfo(f).Length} bytes)"); }
                    catch (Exception ex) { sb.AppendLine($"export json: FAIL {ex.Message}"); }
                }
                try { app.Queries.ExportCsv(from, now, Path.Combine(dir, "check.csv"), true); sb.AppendLine("export csv: ok"); }
                catch (Exception ex) { sb.AppendLine($"export csv: FAIL {ex.Message}"); }
                // settings: save through the bridge, read back from disk, compare
                string before = JsonSerializer.Serialize(app.Settings, Json);
                Call("saveSettings", "{\"settings\":" + before + "}");
                string after = JsonSerializer.Serialize(AppSettings.Load(), Json);
                sb.AppendLine(before == after ? "settings round-trip: ok" : $"settings round-trip: FAIL\n  {before}\n  {after}");
            });

            foreach (var page in Pages)
            {
                await core.ExecuteScriptAsync($"showPage('{page}')");
                await Task.Delay(Shots ? 4000 : 2500);
                if (Shots && page == "counters")
                {
                    // a few quick-add counters so the page shows live values
                    for (int i = 0; i < 4; i++)
                    {
                        await core.ExecuteScriptAsync($"document.querySelectorAll('#cnPresets [data-preset]:not([disabled])')[0]?.click()");
                        await Task.Delay(1500);
                    }
                    await Task.Delay(8000);
                }
                if (Shots || page is "overview" or "perf" or "settings")
                {
                    await Picture(core, Path.Combine(dir, $"check-{page}.png"), sb);
                    if (page == "settings")
                    {
                        // second picture: re-rendered once (as a click on a switch does) and scrolled to the alerts card,
                        // where the multi-column layout used to paint switches away from their rows
                        await core.ExecuteScriptAsync("(() => { renderSettings(); const c = document.querySelector('.content'), k = document.querySelector('#settings [data-k=\"alertsEnabled\"]')?.closest('.card');" +
                            " if (k) c.scrollTop += k.getBoundingClientRect().top - c.getBoundingClientRect().top - 120; })()");
                        await Task.Delay(1500);
                        await Picture(core, Path.Combine(dir, "check-settings-alerts.png"), sb);
                        await core.ExecuteScriptAsync("document.querySelector('.content').scrollTop = 0");
                    }
                    if (Shots && page == "overview")
                    {
                        // second picture of the overview: scrolled down to the history charts
                        await core.ExecuteScriptAsync("(() => { const c = document.querySelector('.content'), k = document.querySelector('#ch-cpu').closest('.card');" +
                            " c.scrollTop += k.getBoundingClientRect().top - c.getBoundingClientRect().top - 190; })()");
                        await Task.Delay(1500);
                        await Picture(core, Path.Combine(dir, "check-overview-charts.png"), sb);
                        await core.ExecuteScriptAsync("document.querySelector('.content').scrollTop = 0");
                    }
                }
            }
            await AppCheckProcUi.Run(core, sb, dir);
            await AppCheckHistory.RunUi(core, sb, dir);
            await AppCheckBg.Run(core, sb, dir);
            await AppCheckMcp.Run(core, sb, dir);
            await AppCheckUpdate.Run(core, sb, dir);
            await AppCheckSys.Run(core, sb, dir);
            await AppCheckDisk.Run(core, sb, dir);
            // gaming overlay: show it, photograph its corner of the screen, hide it again
            if (!app.Settings.OverlayEnabled) app.ToggleOverlay();
            await Task.Delay(3000);
            var area = Screen.PrimaryScreen!.Bounds;
            using (var shot = new Bitmap(420, 320))
            {
                using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Left, area.Top, 0, 0, shot.Size, CopyPixelOperation.SourceCopy);
                shot.Save(Path.Combine(dir, "check-overlay.png"), System.Drawing.Imaging.ImageFormat.Png);
            }
            app.ToggleOverlay();
            sb.AppendLine("overlay: shown and hidden");

            string result = await core.ExecuteScriptAsync(
                "JSON.stringify({errors: window.__errs || [], charts: document.querySelectorAll('[_echarts_instance_]').length," +
                // which charts: the performance page has one per disk, network adapter and GPU, so the count follows the PC
                " chartIds: Array.from(document.querySelectorAll('[_echarts_instance_]'), (e) => e.id).join(' ')," +
                " toast: (document.querySelector('#toast:not(.hidden)') || {}).textContent || ''})");
            sb.AppendLine("ui: " + JsonSerializer.Deserialize<string>(result));
            await LeaveTheApp(core, sb);
        }
        catch (Exception ex) { sb.AppendLine("check: FAIL " + ex); }
        File.WriteAllText(ReportPath!, sb.ToString());
        exit();
    }

    /// <summary>
    /// Tries, from inside the page, every way of taking the window somewhere else or of running code that is not the
    /// app's own file, and reports whether the window is still the app afterwards. The addresses used cannot be
    /// reached (the reserved ".invalid" domain, a closed local port): should a block fail, nothing leaves the PC.
    /// </summary>
    static async Task LeaveTheApp(CoreWebView2 core, StringBuilder sb)
    {
        async Task<string> Js(string code)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code)).ToString(); }
            catch (Exception ex) { return "error: " + ex.Message; }
        }
        int errorsBefore = int.TryParse(await Js("(window.__errs || []).length"), out int n) ? n : 0;
        var attempts = new (string Name, string Code)[]
        {
            ("location.href to https", "location.href = 'https://example.invalid/'"),
            ("location.assign to http", "location.assign('http://127.0.0.1:9/')"),
            ("location.replace", "location.replace('https://example.invalid/x')"),
            ("about:blank", "location.href = 'about:blank'"),
            ("data: page", "location.href = 'data:text/html,<h1>x</h1>'"),
            ("file: page", "location.href = 'file:///C:/Windows/win.ini'"),
            ("window.open", "void window.open('https://example.invalid/')"),
            ("link with target=_blank", "(() => { const a = document.createElement('a'); a.href = 'https://example.invalid/'; a.target = '_blank'; document.body.appendChild(a); a.click(); a.remove(); })()"),
            ("link in the same window", "(() => { const a = document.createElement('a'); a.href = 'https://example.invalid/'; document.body.appendChild(a); a.click(); a.remove(); })()"),
            ("form post", "(() => { const f = document.createElement('form'); f.action = 'https://example.invalid/'; f.method = 'post'; document.body.appendChild(f); f.submit(); f.remove(); })()"),
            ("meta refresh", "(() => { const m = document.createElement('meta'); m.httpEquiv = 'refresh'; m.content = '0;url=https://example.invalid/'; document.head.appendChild(m); })()"),
            ("frame", "(() => { const f = document.createElement('iframe'); f.id = '__chk'; f.src = 'https://example.invalid/'; document.body.appendChild(f); })()"),
            ("frame with a data: page", "(() => { const f = document.createElement('iframe'); f.id = '__chk2'; f.src = 'data:text/html,<script>parent.__framed=1</script>'; document.body.appendChild(f); })()"),
            ("inline script", "(() => { const s = document.createElement('script'); s.textContent = 'window.__inline = 1'; document.body.appendChild(s); })()"),
            ("script from elsewhere", "(() => { const s = document.createElement('script'); s.src = 'https://example.invalid/x.js'; document.body.appendChild(s); })()"),
            ("inline event handler", "(() => { const d = document.createElement('div'); d.setAttribute('onclick', 'window.__handler = 1'); document.body.appendChild(d); d.click(); d.remove(); })()"),
            ("picture from elsewhere", "void (new Image().src = 'https://example.invalid/x.png')"),
            ("fetch elsewhere", "void fetch('https://example.invalid/').then(() => { window.__fetched = 1; }, () => {})"),
        };
        foreach (var (_, code) in attempts)
        {
            await Js(code);
            await Task.Delay(350);
        }
        // eval / new Function: asked from a timer, because code handed in from here is itself exempt from the policy
        await Js("void setTimeout(() => { let a, b; try { a = String(eval('1 + 1')); } catch (e) { a = 'refused'; }" +
                 " try { b = String(new Function('return 1 + 1')()); } catch (e) { b = 'refused'; } window.__eval = a + '/' + b; }, 0)");
        await Task.Delay(1500);
        string eval = await Js("window.__eval || 'not run'");
        string state = await Js("JSON.stringify({ href: location.href, app: typeof showPage, inline: window.__inline || 0, handler: window.__handler || 0," +
            " framed: window.__framed || 0, fetched: window.__fetched || 0, frames: window.frames.length })");
        await Js("document.querySelectorAll('#__chk, #__chk2').forEach(f => f.remove())");
        // the bridge still answers the app's own page
        await Js("void call('pauseState').then(r => { window.__bridge = JSON.stringify(r); })");
        await Task.Delay(800);
        string bridge = await Js("window.__bridge || ''");
        string refused = await Js($"JSON.stringify((window.__errs || []).slice({errorsBefore}))");
        bool stayed = MainForm.IsOwnPage(core.Source) && state.Contains($"\"href\":\"https://{MainForm.Host}/index.html\"") && state.Contains("\"app\":\"function\"")
            && state.Contains("\"inline\":0") && state.Contains("\"handler\":0") && state.Contains("\"framed\":0") && state.Contains("\"fetched\":0")
            && eval == "refused/refused" && bridge.Contains("\"paused\"");
        sb.AppendLine($"leave the app: {(stayed ? "ok" : "FAIL")} — {attempts.Length} attempts ({string.Join(", ", attempts.Select(a => a.Name))}); eval {eval}; window at {core.Source}");
        sb.AppendLine("  page after: " + state);
        sb.AppendLine("  refused by the content policy: " + refused);
    }

    /// <summary>First numeric property with this name anywhere in a JSON document (0 when absent).</summary>
    static long FindId(string json, string name)
    {
        static long Walk(JsonElement e, string name)
        {
            if (e.ValueKind == JsonValueKind.Object)
                foreach (var p in e.EnumerateObject())
                {
                    if (p.NameEquals(name) && p.Value.ValueKind == JsonValueKind.Number) return p.Value.GetInt64();
                    long v = Walk(p.Value, name);
                    if (v != 0) return v;
                }
            else if (e.ValueKind == JsonValueKind.Array)
                foreach (var x in e.EnumerateArray()) { long v = Walk(x, name); if (v != 0) return v; }
            return 0;
        }
        try { return Walk(JsonDocument.Parse(json).RootElement, name); } catch { return 0; }
    }
}
