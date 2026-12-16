using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ResourceLens;

/// <summary>
/// Phase 6 in `--check`: the disk.* bridge methods and the Disks page. The health read itself is made once through the
/// bridge and once through the page's button, only for disks the driver rule allows (the same read-only query a user
/// makes); refused disks and bad input are checked to get no read at all. The page's handling of a vendor-driver disk
/// and of a SATA disk without administrator rights is checked with a made-up list (no such disk on most test PCs).
/// </summary>
internal static class AppCheckDisk
{
    static readonly string[] Reasons = ["needs-admin", "open-failed", "query-failed", "smart-off", "bus", "not-found", "ambiguous", "timeout", "busy"];

    public static void RunApi(Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        try
        {
            string list = call("disk.list", "{}");
            expect("disk list", list, "\"disks\":[");
            var disks = JsonDocument.Parse(list).RootElement.GetProperty("disks").EnumerateArray().ToList();
            string? Str(JsonElement d, string n) => d.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
            // the page's "queryable" is the driver rule applied to the driver it shows
            bool consistent = disks.All(d => DiskDriverFilter.Allowed(Str(d, "driver"), Str(d, "provider")) == d.GetProperty("queryable").GetBoolean());
            sb.AppendLine(consistent ? $"check disk list: queryable = driver rule for {disks.Count} disk(s): ok" : "check disk list: queryable = driver rule: FAIL");
            sb.AppendLine("disks: " + string.Join(", ", disks.Select(d => $"{d.GetProperty("number").GetInt32()} {Str(d, "bus") ?? "?"} on {Str(d, "driver") ?? "unknown driver"} queryable={d.GetProperty("queryable").GetBoolean()}")));

            foreach (var bad in new[] { "{}", "{\"disk\":\"0\"}", "{\"disk\":-1}", "{\"disk\":16}", "{\"disk\":0.5}" })
                expect($"disk health refuses {bad}", call("disk.health", bad), "\"error\":\"invalid\"");

            foreach (var d in disks)
            {
                int n = d.GetProperty("number").GetInt32();
                bool queryable = d.GetProperty("queryable").GetBoolean(), needsAdmin = d.GetProperty("needsAdmin").GetBoolean();
                var sw = System.Diagnostics.Stopwatch.StartNew();
                string r = call("disk.health", $"{{\"disk\":{n}}}");
                long ms = sw.ElapsedMilliseconds;
                var j = JsonDocument.Parse(r).RootElement;
                bool ok = j.GetProperty("ok").GetBoolean();
                string? error = Str(j, "error");
                if (!queryable)
                    sb.AppendLine(!ok && error is "vendor-driver" or "unknown-driver" or "not-found"
                        ? $"check disk {n}: refused without a query ({error}): ok" : $"check disk {n}: refused without a query: FAIL {r}");
                else if (ok)
                {
                    string protocol = Str(j, "protocol")!;
                    bool shape = protocol == "nvme"
                        ? j.GetProperty("nvme").TryGetProperty("percentageUsed", out _) && j.GetProperty("nvme").TryGetProperty("powerOnHours", out _)
                        : j.GetProperty("ata").GetProperty("attributes").GetArrayLength() > 0;
                    sb.AppendLine(shape && Str(j, "verdict") is "good" or "warn" or "bad"
                        ? $"check disk {n}: health read ({protocol}, access {Str(j, "access")}, {ms} ms): ok" : $"check disk {n}: health read: FAIL {(r.Length > 200 ? r[..200] : r)}");
                }
                else
                    sb.AppendLine(Reasons.Contains(error) && (!needsAdmin || error == "needs-admin")
                        ? $"check disk {n}: not read, with a reason ({error}): ok" : $"check disk {n}: not read: FAIL {r}");
            }
            // the last answer is kept for the session and shown with the list
            if (disks.Any(d => d.GetProperty("queryable").GetBoolean()))
                expect("disk list carries the last reading", call("disk.list", "{}"), "\"health\":{\"ok\":");
        }
        catch (Exception ex) { sb.AppendLine("check phase 6 disks: FAIL " + ex); }
    }

    public static async Task Run(CoreWebView2 core, StringBuilder sb, string dir)
    {
        async Task<string> Js(string code)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code)).ToString(); }
            catch (Exception ex) { return "error: " + ex.Message; }
        }
        async Task Step(string what, string code, Func<JsonElement, bool> pass, int wait = 400)
        {
            string r = await Js(code);
            bool ok;
            try { ok = pass(JsonDocument.Parse(r).RootElement); } catch { ok = false; }
            sb.AppendLine(ok ? $"check ui disk: {what}: ok" : $"check ui disk: {what}: FAIL {(r.Length > 200 ? r[..200] : r)}");
            await Task.Delay(wait);
        }
        try
        {
            // strings in both languages, the nav entry after Performance, the page in Settings' show/hide list
            await Step("strings in Arabic and English, nav after Performance",
                "JSON.stringify((() => { const ar = Object.keys(I18N.ar).filter((k) => k.startsWith('dk.') || k.endsWith('.disk')), en = Object.keys(I18N.en).filter((k) => k.startsWith('dk.') || k.endsWith('.disk'));" +
                " const nav = [...document.querySelectorAll('.nav-item')].map((b) => b.dataset.page);" +
                " return { ar: ar.length, missingEn: ar.filter((k) => !(k in I18N.en)), missingAr: en.filter((k) => !(k in I18N.ar)), after: nav[nav.indexOf('disk') - 1], items: !!UI_ITEMS.disk }; })())",
                j => j.GetProperty("ar").GetInt32() > 50 && j.GetProperty("missingEn").GetArrayLength() == 0 && j.GetProperty("missingAr").GetArrayLength() == 0
                     && j.GetProperty("after").GetString() == "perf" && j.GetProperty("items").GetBoolean());

            // opening the page reads no health: count the bridge calls while it loads
            await Js("window.__dkCalls = []; window.__dkCall = call; call = (m, p) => { window.__dkCalls.push(m); return window.__dkCall(m, p); }; 0");
            await core.ExecuteScriptAsync("showPage('disk')");
            await Task.Delay(2500);
            await Step("opening the page sends no health read",
                "JSON.stringify({ calls: window.__dkCalls, cards: document.querySelectorAll('#page-disk .dk-card').length, title: document.querySelector('#pageTitle').textContent, sub: document.querySelector('#pageSub').textContent })",
                j => j.GetProperty("calls").EnumerateArray().All(c => c.GetString() != "disk.health") && j.GetProperty("cards").GetInt32() >= 1
                     && j.GetProperty("title").GetString()!.Length > 0 && j.GetProperty("sub").GetString()!.Length > 10);

            // the button reads once and shows the verdict, the tiles and the folded table
            string hasButton = await Js("String(!!document.querySelector('#page-disk [data-dk-read]'))");
            if (hasButton == "true")
            {
                await Js("window.__dkCalls = []; document.querySelector('#page-disk [data-dk-read]').click(); 0");
                await Task.Delay(300);
                await Step("the button is disabled while reading", "JSON.stringify({ off: [...document.querySelectorAll('#page-disk [data-dk-read]')].every((b) => b.disabled) || window.__dkCalls.length > 0 })", j => j.GetProperty("off").GetBoolean(), 0);
                for (int i = 0; i < 40 && await Js("String(!!document.querySelector('#page-disk [data-dk-read]:disabled'))") == "true"; i++) await Task.Delay(500);
                await Step("one read, then the verdict and values",
                    "JSON.stringify({ reads: window.__dkCalls.filter((m) => m === 'disk.health').length, badge: document.querySelectorAll('#page-disk .dk-verdict').length," +
                    " tiles: document.querySelectorAll('#page-disk .dk-card .mini').length, rows: document.querySelectorAll('#page-disk .dk-raw tbody tr').length," +
                    " folded: [...document.querySelectorAll('#page-disk details.dk-raw')].every((d) => !d.open), error: !!document.querySelector('#page-disk .dk-error'), when: !!document.querySelector('#page-disk .dk-when') })",
                    j => j.GetProperty("reads").GetInt32() == 1 && j.GetProperty("when").GetBoolean()
                         && (j.GetProperty("error").GetBoolean() || (j.GetProperty("badge").GetInt32() >= 1 && j.GetProperty("tiles").GetInt32() >= 6 && j.GetProperty("rows").GetInt32() >= 5 && j.GetProperty("folded").GetBoolean())));
                if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-disk.png"), sb);
                await Js("document.querySelector('#page-disk details.dk-raw')?.setAttribute('open', ''); 0");
                await Task.Delay(400);
                if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-disk-raw.png"), sb);
            }
            else sb.AppendLine("check ui disk: no disk on this PC may be read (no button): skipped the read");

            // the CSV exporter
            await Js("window.__csv = ''; void CSV_EXPORTERS.disk().then((r) => { window.__csv = JSON.stringify(r ? { c: r.header.length, r: r.rows.length, w: Math.max(0, ...r.rows.map((x) => x.length)) } : null); }).catch((e) => { window.__csv = 'error ' + e.message; }); 0");
            await Task.Delay(1200);
            await Step("CSV export", "window.__csv", j => j.GetProperty("c").GetInt32() == 4 && j.GetProperty("w").GetInt32() == 4 && j.GetProperty("r").GetInt32() >= 3);

            // a vendor-driver disk and a SATA disk without administrator rights (made-up list): a note, no button
            await Js("call = (m, p) => m === 'disk.list' ? Promise.resolve({ admin: false, disks: [" +
                "{ number: 7, model: 'Made-up RAID disk', bus: 'SATA', size: 1e12, ssd: true, volumes: [], driver: 'iaStorVD', provider: 'Intel', protocol: null, queryable: false, needsAdmin: false, reason: 'vendor-driver', health: null }," +
                "{ number: 8, model: 'Made-up SATA disk', bus: 'SATA', size: 5e11, ssd: false, volumes: [], driver: 'storahci', provider: 'Microsoft', protocol: 'ata', queryable: true, needsAdmin: true, reason: null, health: null }," +
                "{ number: 9, model: 'Made-up failed read', bus: 'NVMe', size: 5e11, ssd: true, volumes: [], driver: 'stornvme', provider: 'Microsoft', protocol: 'nvme', queryable: true, needsAdmin: false, reason: null, health: { ok: false, disk: 9, error: 'timeout', detail: null, at: Date.now() } }] })" +
                " : window.__dkCall(m, p); 0");
            await core.ExecuteScriptAsync("showPage('overview')");
            await Task.Delay(800);
            await core.ExecuteScriptAsync("showPage('disk')");
            await Task.Delay(1500);
            await Step("vendor driver: a note naming it, no button; SATA without admin: a note, no button; a read that timed out: its reason and a retry button",
                "JSON.stringify((() => { const c = (n) => document.querySelector(`#page-disk .dk-card[data-disk=\"${n}\"]`);" +
                " return { v: c(7).querySelector('.note').textContent, vb: !!c(7).querySelector('[data-dk-read]'), s: c(8).querySelector('.note').textContent, sb: !!c(8).querySelector('[data-dk-read]')," +
                " f: c(9).querySelector('.dk-error')?.textContent || '', fb: c(9).querySelector('[data-dk-read]')?.textContent || '' }; })())",
                j => j.GetProperty("v").GetString()!.Contains("iaStorVD") && !j.GetProperty("vb").GetBoolean() && j.GetProperty("s").GetString()!.Contains("SATA")
                     && !j.GetProperty("sb").GetBoolean() && j.GetProperty("f").GetString()!.Contains("timeout") && j.GetProperty("fb").GetString()!.Length > 0);
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-disk-refused.png"), sb);
            // English, then back
            await Js("window.__dkLang = state.settings.language; state.settings.language = 'en'; applyI18n(); showPage('disk'); 0");
            await Task.Delay(1200);
            await Step("English text", "JSON.stringify({ t: document.querySelector('#pageTitle').textContent, n: document.querySelector('#page-disk .dk-card[data-disk=\"7\"] .note').textContent })",
                j => j.GetProperty("t").GetString() == "Disks" && j.GetProperty("n").GetString()!.StartsWith("Not supported"));
            await Js("state.settings.language = window.__dkLang; applyI18n(); call = window.__dkCall; delete window.__dkCall; showPage('disk'); 0");
            await Task.Delay(1500);
        }
        catch (Exception ex) { sb.AppendLine("check ui disk: FAIL " + ex); }
    }
}
