using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ResourceLens;

/// <summary>
/// Phase 4 in `--check`: the new bridge methods (shortcut status and test, settings limits, the widget's remembered
/// position), the desktop widget and the live tray icon running for a few seconds, and the page side (the CSV
/// exporters of every page, the Settings card and the shortcut field). The shortcut combinations used here are ones
/// nobody uses (Ctrl+Alt+Shift+F22 / F23); they are released again straight away.
/// </summary>
internal static class AppCheckBg
{
    [DllImport("user32.dll", SetLastError = true)] static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UnregisterHotKey(IntPtr hwnd, int id);

    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>The bridge part. Runs on the check's worker thread, like the other API checks.</summary>
    public static void RunApi(TrayApp app, Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb, string dir)
    {
        // the JSON writer spells "+" as +: the answers are compared in their plain form
        string Plain(string s) => s.Replace("\\u002B", "+");
        string Save(Action<AppSettings> edit)
        {
            var s = app.Settings.Clone();
            edit(s);
            return Plain(call("saveSettings", "{\"settings\":" + JsonSerializer.Serialize(s, Json) + "}"));
        }
        try
        {
            var (gdi0, user0) = BgNative.HandleCounts();
            expect("shortcut: none by default", call("hotkeyStatus", "{}"), "\"state\":\"none\"");
            expect("shortcut: an empty text is 'none'", call("hotkeyCheck", "{\"spec\":\"\"}"), "\"state\":\"none\"");
            expect("shortcut: no modifier refused", call("hotkeyCheck", "{\"spec\":\"Shift+A\"}"), "\"state\":\"invalid\"");
            expect("shortcut: junk refused", call("hotkeyCheck", "{\"spec\":\"Ctrl+Alt+\\u0001\"}"), "\"state\":\"invalid\"");
            expect("shortcut: a missing text is 'none'", call("hotkeyCheck", "{}"), "\"state\":\"none\"");
            expect("shortcut: a free combination is accepted", call("hotkeyCheck", "{\"spec\":\"Ctrl+Alt+Shift+F23\"}"), "\"state\":\"ok\"");
            expect("shortcut: the check leaves nothing registered", call("hotkeyStatus", "{}"), "\"state\":\"none\"");
            // the overlay's own combination: "overlay" while this copy holds it, "conflict" when another copy (an installed one) does, "ok" when nobody does
            string ov = call("hotkeyCheck", "{\"spec\":\"Ctrl+Shift+O\"}");
            sb.AppendLine(ov.Contains("\"state\":\"overlay\"") || ov.Contains("\"state\":\"conflict\"") || ov.Contains("\"state\":\"ok\"")
                ? $"check shortcut: the overlay's own combination is answered: ok ({ov})" : "check shortcut: the overlay's own combination: FAIL " + ov);

            // a combination another program owns: the thread-level registration below stands in for it
            const int Id = 0x5E57;
            if (RegisterHotKey(IntPtr.Zero, Id, 0x1 | 0x2 | 0x4 | 0x4000, 0x85 /* F22 */))
            {
                try
                {
                    expect("shortcut: a taken combination is reported", call("hotkeyCheck", "{\"spec\":\"Ctrl+Alt+Shift+F22\"}"), "\"state\":\"conflict\"");
                    expect("shortcut: saving a taken combination reports it", Save(s => s.ShowHotkey = "Ctrl+Alt+Shift+F22"), "\"hotkey\":{\"spec\":\"Ctrl+Alt+Shift+F22\",\"state\":\"conflict\"}");
                }
                finally { UnregisterHotKey(IntPtr.Zero, Id); }
            }
            else sb.AppendLine("check shortcut: a taken combination is reported: SKIPPED (could not register the stand-in)");
            expect("shortcut: saving a free combination registers it", Save(s => s.ShowHotkey = "alt+ctrl+shift+f23"), "\"hotkey\":{\"spec\":\"Ctrl+Alt+Shift+F23\",\"state\":\"ok\"}");
            expect("shortcut: the saved one is kept in canonical form", Plain(call("hotkeyStatus", "{}")), "\"spec\":\"Ctrl+Alt+Shift+F23\"");
            expect("shortcut: saving junk clears it", Save(s => s.ShowHotkey = "Ctrl+Alt+Esc"), "\"hotkey\":{\"spec\":\"\",\"state\":\"none\"}");
            expect("shortcut: clearing releases it", Save(s => s.ShowHotkey = ""), "\"state\":\"none\"");
            if (RegisterHotKey(IntPtr.Zero, Id, 0x1 | 0x2 | 0x4 | 0x4000, 0x86 /* F23 */)) { UnregisterHotKey(IntPtr.Zero, Id); sb.AppendLine("check shortcut: released for real (F23 can be registered again): ok"); }
            else sb.AppendLine("check shortcut: released for real: FAIL F23 still taken");

            // settings limits through the bridge
            expect("widget: opacity clamped", Save(s => s.WidgetOpacity = 5000), "\"widgetOpacity\":100");
            expect("widget: unknown items dropped", Save(s => s.WidgetItems = new() { "cpu", "bogus" }), "\"widgetItems\":[\"cpu\"]");

            // the widget, running: shown, drawn, positioned, remembered, switched off again
            Save(s => { s.WidgetEnabled = true; s.WidgetOpacity = 85; s.WidgetItems = new() { "cpu", "gpu", "ram", "net", "time" }; });
            Thread.Sleep(2500);
            string info = JsonSerializer.Serialize(app.BackgroundInfo(), Json);
            sb.AppendLine("widget: " + info);
            expect("widget: shown", info, "\"widget\":{");
            expect("tray: the live icon is on", info, "\"liveIcon\":true");
            if (AppCheck.Shots)
            {
                sb.AppendLine(app.WidgetShot(Path.Combine(dir, "check-widget.png")) ? "widget picture: ok" : "widget picture: FAIL");
                sb.AppendLine(app.CardPreview(Path.Combine(dir, "check-tray-card.png")) ? "tray card picture: ok" : "tray card picture: FAIL no sample yet");
            }
            app.SaveWidgetPosition("CHECK-MONITOR", 12, 34);
            // an older copy of the settings (the page's) must not wipe what the app remembered
            Save(s => { s.WidgetPositions = new(); s.WidgetMonitor = ""; });
            var back = AppSettings.Load();
            sb.AppendLine(back.WidgetPositions.TryGetValue("CHECK-MONITOR", out var pos) && pos is { X: 12, Y: 34 } && back.WidgetMonitor == "CHECK-MONITOR"
                ? "check widget: position kept through a stale settings save: ok" : "check widget: position kept through a stale settings save: FAIL");
            Save(s => s.WidgetEnabled = false);
            Thread.Sleep(800);
            expect("widget: switched off", JsonSerializer.Serialize(app.BackgroundInfo(), Json), "\"widget\":null");

            // the page's CSV button must refuse what is not a table before any dialog (these never reach the save dialog)
            var (gdi1, user1) = BgNative.HandleCounts();
            sb.AppendLine($"handles during the bridge part of phase 4: GDI {gdi0}->{gdi1}, USER {user0}->{user1}");
        }
        catch (Exception ex) { sb.AppendLine("check phase 4 api: FAIL " + ex); }
    }

    /// <summary>The page part.</summary>
    public static async Task Run(CoreWebView2 core, StringBuilder sb, string dir)
    {
        async Task<string> Js(string code)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code)).ToString(); }
            catch (Exception ex) { return "error: " + ex.Message; }
        }
        async Task Step(string what, string code, Func<string, bool> pass, int wait = 600)
        {
            string r = await Js(code);
            bool ok;
            try { ok = pass(r); } catch { ok = false; }
            sb.AppendLine(ok ? $"check ui {what}: ok" : $"check ui {what}: FAIL {(r.Length > 200 ? r[..200] : r)}");
            await Task.Delay(wait);
        }
        try
        {
            // every page's exporter: a table with a heading and (where there is data) rows
            foreach (var page in new[] { "overview", "perf", "moments", "live", "processes", "insights", "startup", "services", "network", "rules", "counters", "settings" })
            {
                await core.ExecuteScriptAsync($"showPage('{page}')");
                await Task.Delay(2500);
                await Js("window.__csv = ''; void CSV_EXPORTERS[state.page]().then((r) => { window.__csv = JSON.stringify(r ? { n: r.name, c: r.header.length, r: r.rows.length, w: Math.max(0, ...r.rows.map((x) => x.length)) } : null); }).catch((e) => { window.__csv = 'error ' + e.message; })");
                await Task.Delay(1200);
                string r = await Js("window.__csv");
                string button = await Js("String(!document.querySelector('#btnCsv').classList.contains('hidden'))");
                bool mustHaveRows = page is "overview" or "perf" or "settings" or "live";
                bool ok = r != "" && !r.StartsWith("error") && button == "true";
                if (ok && r != "null")
                {
                    var j = JsonDocument.Parse(r).RootElement;
                    ok = j.GetProperty("c").GetInt32() >= 1 && j.GetProperty("w").GetInt32() <= j.GetProperty("c").GetInt32() && (!mustHaveRows || j.GetProperty("r").GetInt32() > 0);
                }
                else if (ok) ok = !mustHaveRows;
                sb.AppendLine(ok ? $"check ui csv {page}: ok {r}" : $"check ui csv {page}: FAIL {r} button={button}");
            }

            // the process column holds the name and its sub-line, not the row's controls ("Details", caret, count badge)
            await core.ExecuteScriptAsync("showPage('processes')");
            await Task.Delay(2500);
            await Js("window.__csv = ''; void CSV_EXPORTERS.processes().then((r) => { window.__csv = JSON.stringify({ first: (r?.rows || []).map((x) => x[0]), details: t('live.details') }); })");
            await Task.Delay(1200);
            await Step("csv processes: name column without the row's buttons", "window.__csv", r =>
            {
                var j = JsonDocument.Parse(r).RootElement;
                string details = j.GetProperty("details").GetString()!;
                var first = j.GetProperty("first").EnumerateArray().Select(x => x.GetString() ?? "").ToList();
                return first.Count > 0 && first.All(s => s.Length > 0 && !s.Contains(details) && !s.StartsWith("›") && !s.StartsWith("—"));
            });

            // refused before any dialog: not a table
            await Js("window.__bad = ''; void Promise.all([" +
                "call('exportPageCsv', { name: '../x', header: ['a'], rows: [] })," +
                "call('exportPageCsv', { name: 'x', header: [], rows: [] })," +
                "call('exportPageCsv', { name: 'x', header: ['a'], rows: [[{ k: 1 }]] })," +
                "call('exportPageCsv', { name: 'x', header: ['a'], rows: [[1, 2]] })," +
                "call('exportPageCsv', {})" +
                "]).then((r) => { window.__bad = JSON.stringify(r); })");
            await Task.Delay(1500);
            await Step("a request that is not a table is refused without a dialog", "window.__bad",
                r => JsonSerializer.Deserialize<JsonElement[]>(r)!.All(x => x.GetProperty("ok").GetBoolean() == false && x.GetProperty("error").GetString() == "invalid"));

            // the Settings card and the shortcut field
            await core.ExecuteScriptAsync("showPage('settings')");
            await Task.Delay(1800);
            // every switch sits on its own row (the multi-column page used to paint some a row or two below their label)
            await Step("settings: every switch inside its row", "JSON.stringify((() => { const out = []; let n = 0;" +
                " for (const row of document.querySelectorAll('#settings .set-row')) { const s = row.querySelector(':scope > .switch'); if (!s) continue; n++;" +
                " const a = row.getBoundingClientRect(), b = s.getBoundingClientRect(), mid = (b.top + b.bottom) / 2;" +
                " if (!(mid > a.top && mid < a.bottom)) out.push(row.querySelector('b')?.textContent); }" +
                " return { n, off: out, cols: document.querySelectorAll('#settings > .set-col').length, wide: document.querySelector('#settings').clientWidth }; })())",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("n").GetInt32() >= 10 && j.GetProperty("off").GetArrayLength() == 0
                    && j.GetProperty("cols").GetInt32() >= (j.GetProperty("wide").GetInt32() >= 854 ? 2 : 1); });
            await Step("settings card is there", "JSON.stringify({ card: !!document.querySelector('#bgCard'), field: !!document.querySelector('#bgHotkey'), items: document.querySelectorAll('#bgCard input[data-wgi]').length })",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("card").GetBoolean() && j.GetProperty("field").GetBoolean() && j.GetProperty("items").GetInt32() == 12; });
            await Step("no shortcut is set at first", "document.querySelector('#bgHkNote').textContent", r => r.Length > 0 && !r.Contains("undefined"));
            // press Ctrl+Alt+Shift+F23 in the field: the draft takes it and the app says it is free (the app registers it for an instant)
            await Js("window.__f = document.querySelector('#bgHotkey'); __f.dispatchEvent(new KeyboardEvent('keydown', { code: 'F23', key: 'F23', ctrlKey: true, altKey: true, shiftKey: true, bubbles: true, cancelable: true }))");
            await Task.Delay(1500);
            await Step("pressing a combination fills the field and the draft", "JSON.stringify({ draft: state.draft?.showHotkey, field: document.querySelector('#bgHotkey').value, note: document.querySelector('#bgHkNote').className })",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("draft").GetString() == "Ctrl+Alt+Shift+F23" && j.GetProperty("field").GetString() == "Ctrl+Alt+Shift+F23" && !j.GetProperty("note").GetString()!.Contains("warn"); });
            await Js("document.querySelector('#bgHotkey').dispatchEvent(new KeyboardEvent('keydown', { code: 'KeyA', key: 'a', bubbles: true, cancelable: true }))");
            await Task.Delay(500);
            await Step("a key without Ctrl, Alt or Win is refused in the field", "JSON.stringify({ draft: state.draft?.showHotkey, note: document.querySelector('#bgHkNote').className })",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("draft").GetString() == "Ctrl+Alt+Shift+F23" && j.GetProperty("note").GetString()!.Contains("warn"); });
            await Js("state.draft = null; renderSettings()");
            await Task.Delay(500);
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-settings-bg.png"), sb);
        }
        catch (Exception ex) { sb.AppendLine("check ui phase 4: FAIL " + ex.Message); }
    }
}
