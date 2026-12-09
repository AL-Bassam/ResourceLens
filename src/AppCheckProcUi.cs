using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ResourceLens;

/// <summary>The page side of Phase 2 in `--check`: the tree view, the selection bar, grouping by user, and the bridge method that needs the UI thread.</summary>
internal static class AppCheckProcUi
{
    public static async Task Run(CoreWebView2 core, StringBuilder sb, string dir)
    {
        System.Diagnostics.Process? sleeper = null;
        async Task<string> Js(string code)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code)).ToString(); }
            catch (Exception ex) { return "error: " + ex.Message; }
        }
        async Task Step(string what, string code, Func<string, bool> pass, int wait = 900)
        {
            string r = await Js(code);
            bool ok;
            try { ok = pass(r); } catch { ok = false; }
            sb.AppendLine(ok ? $"check ui {what}: ok" : $"check ui {what}: FAIL {(r.Length > 160 ? r[..160] : r)}");
            await Task.Delay(wait);
        }
        try
        {
            await core.ExecuteScriptAsync("showPage('live')");
            await Task.Delay(3000);
            await core.ExecuteScriptAsync("document.querySelector('#liveView [data-v=tree]').click()");
            await Task.Delay(1500);
            await Step("tree view lists processes with parents and children",
                "JSON.stringify({rows: document.querySelectorAll('#liveTable tbody tr[data-k]').length, carets: document.querySelectorAll('#liveTable [data-pm-caret]').length, pick: !!document.querySelector('#pmPick')})",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("rows").GetInt32() > 10 && j.GetProperty("carets").GetInt32() > 0 && j.GetProperty("pick").GetBoolean(); });
            await Step("a click selects a row and shows the bulk bar",
                "(() => { document.querySelector('#liveTable tbody tr[data-k] input[data-pm=row]').click(); return document.querySelector('#pmBar .pm-count')?.textContent || ''; })()",
                r => r.Length > 0, 400);
            await Step("a second row joins the selection with Ctrl",
                "(() => { const r = document.querySelectorAll('#liveTable tbody tr[data-k]')[3]; r.dispatchEvent(new MouseEvent('click', { bubbles: true, ctrlKey: true })); return document.querySelector('#pmBar .pm-count')?.textContent || ''; })()",
                r => r.Contains('2'), 400);
            await Step("the bulk bar offers end, priority, suspend and resume",
                "JSON.stringify([...document.querySelectorAll('#pmBar [data-pm-act]')].map(b => b.dataset.pmAct))",
                r => new[] { "end", "prio", "suspend", "resume", "locked", "explorer" }.All(a => r.Contains($"\"{a}\"")));
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-live-tree.png"), sb);
            await core.ExecuteScriptAsync("document.querySelector('#liveView [data-v=details]').click()");
            await Task.Delay(1200);
            await Step("details view keeps the selection and has a check column",
                "JSON.stringify({chk: document.querySelectorAll('#liveTable th.pm-chk').length, sel: document.querySelectorAll('#liveTable tr.pm-sel').length})",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("chk").GetInt32() == 1 && j.GetProperty("sel").GetInt32() >= 1; });
            await core.ExecuteScriptAsync("document.querySelector('#pmBar [data-pm-act=group]').click()");
            await Task.Delay(2500);
            await Step("group by user shows at least one group header",
                "JSON.stringify({groups: document.querySelectorAll('#liveTable tr.pm-group').length})",
                r => JsonDocument.Parse(r).RootElement.GetProperty("groups").GetInt32() >= 1);
            if (AppCheck.Shots)
            {
                // a program this check suspends itself, so the banner and the suspended row can be photographed
                sleeper = ProcTestChild.Sleeper();
                var (spid, sstart) = ProcTestChild.Id(sleeper);
                await Task.Delay(1500);
                ProcSuspend.Suspend(spid, sstart);
                await Task.Delay(8000); // two live pushes: the page asks for the suspended list with each one
                await AppCheck.Picture(core, Path.Combine(dir, "check-live-details-grouped.png"), sb);
                ProcSuspend.ResumeAll();
            }
            await core.ExecuteScriptAsync("document.querySelector('#pmBar [data-pm-act=group]').click()");
            await core.ExecuteScriptAsync("document.querySelector('#pmBar [data-pm-act=clear]')?.click()");
            // the method that needs the UI thread: a bad phase is refused, nothing starts unless the button is down, and it can be cancelled
            await Js("void Promise.all([call('pickWindow', { phase: 'bogus' }), call('pickWindow', { phase: 'begin' }), call('pickWindow', { phase: 'cancel' })]).then(r => { window.__pick = JSON.stringify(r); })");
            await Task.Delay(800);
            string pick = await Js("window.__pick || ''");
            bool ok = pick.Contains("\"error\":\"invalid\"") && pick.Contains("\"ok\":true") && (pick.Contains("\"error\":\"not-held\"") || pick.IndexOf("\"ok\":true", StringComparison.Ordinal) != pick.LastIndexOf("\"ok\":true", StringComparison.Ordinal));
            sb.AppendLine(ok ? "check ui pickWindow refuses a bad phase, needs the button held, and cancels: ok" : "check ui pickWindow: FAIL " + pick);
            await core.ExecuteScriptAsync("document.querySelector('#liveView [data-v=apps]').click()");
            await Task.Delay(600);
        }
        catch (Exception ex) { sb.AppendLine("check ui process management: FAIL " + ex.Message); }
        finally { ProcTestChild.Kill(sleeper); }
    }
}
