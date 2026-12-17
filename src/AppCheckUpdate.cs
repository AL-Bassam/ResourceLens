using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ResourceLens;

/// <summary>
/// Phase 8 in `--check`: the update notice through the bridge (off by default, nothing requested while it is off or by a
/// "Check now" with it off, kept when saved) and its row in the Privacy card on the page (switch off, button disabled until the
/// switch is saved on, both languages complete). A run on a test data folder never reaches GitHub (UpdateChecker.DefaultSender),
/// except with RESOURCELENS_UPDATE_LIVE=1, which makes ONE real request to look at the live path (the report says what came back).
/// The parser, the version comparison, the redirect and size limits and the schedule are covered by `--selftest`.
/// </summary>
internal static class AppCheckUpdate
{
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void RunApi(TrayApp app, Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        try
        {
            int sent0 = UpdateChecker.Sent;
            expect("update: off by default", call("init", "{}"), "\"updateCheck\":false");
            sb.AppendLine(new AppSettings().UpdateCheck ? "check update: a new settings object has it on: FAIL" : "check update: a new settings object has it off: ok");
            expect("update: state says off", call("updateState", "{}"), "\"status\":\"off\"");
            expect("update: Check now with the switch off asks nothing and says off", call("updateCheckNow", "{}"), "\"status\":\"off\"");
            expect("update: opening a release page with nothing found is refused", call("updateOpen", "{}"), "\"ok\":false");
            sb.AppendLine(UpdateChecker.Sent == sent0 ? "check update: nothing was requested while the switch was off: ok (0 requests)" : $"check update: nothing was requested while the switch was off: FAIL ({UpdateChecker.Sent - sent0} requests)");

            if (!AppSettings.IsTestDataDir) { sb.AppendLine("check update: switching it on skipped (not a test data folder)"); return; }
            string Save(bool on)
            {
                var s = app.Settings.Clone();
                s.UpdateCheck = on;
                s.UpdateLastCheck = 1; s.UpdateNotifiedTag = "v9.9.9"; // owned by the app: a page cannot set these
                return call("saveSettings", "{\"settings\":" + JsonSerializer.Serialize(s, Json) + "}");
            }
            expect("update: switching it on is saved", Save(true), "\"updateCheck\":true");
            sb.AppendLine(AppSettings.LoadReadOnly().UpdateCheck ? "check update: the file on disk says on: ok" : "check update: the file on disk says on: FAIL");
            sb.AppendLine(app.Settings.UpdateLastCheck != 1 && app.Settings.UpdateNotifiedTag != "v9.9.9"
                ? "check update: the last-check time and announced tag cannot be set from the page: ok" : "check update: the last-check time or announced tag was taken from the page: FAIL");
            bool live = Environment.GetEnvironmentVariable("RESOURCELENS_UPDATE_LIVE") == "1";
            int sent1 = UpdateChecker.Sent;
            string answer = call("updateCheckNow", "{}");
            int made = UpdateChecker.Sent - sent1;
            if (live)
                sb.AppendLine($"check update LIVE: one request to api.github.com, {made} sent, answer {answer}" + (made == 1 && answer.Contains("\"status\":") && !answer.Contains("\"status\":\"failed\"") ? ": ok" : ": see the status"));
            else
                sb.AppendLine(made <= 1 && answer.Contains("\"status\":\"failed\"") ? "check update: with the switch on, a test data folder reaches no network (blocked sender, status failed): ok" : $"check update: blocked sender: FAIL {answer}");
            expect("update: switching it off is saved", Save(false), "\"updateCheck\":false");
            sb.AppendLine(!AppSettings.LoadReadOnly().UpdateCheck ? "check update: the file on disk says off: ok" : "check update: the file on disk says off: FAIL");
            int sent2 = UpdateChecker.Sent;
            expect("update: Check now after switching off asks nothing", call("updateCheckNow", "{}"), "\"status\":\"off\"");
            sb.AppendLine(UpdateChecker.Sent == sent2 ? "check update: Check now after switching off made no request: ok" : "check update: Check now after switching off made a request: FAIL");
            var old = JsonSerializer.Deserialize<AppSettings>("{\"language\":\"en\"}")!;
            sb.AppendLine(!old.UpdateCheck ? "check update: a settings file from before phase 8 loads with it off: ok" : "check update: a settings file from before phase 8: FAIL");
        }
        catch (Exception ex) { sb.AppendLine("check update api: FAIL " + ex); }
    }

    public static async Task Run(CoreWebView2 core, StringBuilder sb, string dir)
    {
        async Task<string> Js(string code)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code)).ToString(); }
            catch (Exception ex) { return "error: " + ex.Message; }
        }
        async Task Step(string what, string code, Func<string, bool> pass, int wait = 500)
        {
            string r = await Js(code);
            bool ok;
            try { ok = pass(r); } catch { ok = false; }
            sb.AppendLine(ok ? $"check ui {what}: ok" : $"check ui {what}: FAIL {(r.Length > 200 ? r[..200] : r)}");
            await Task.Delay(wait);
        }
        try
        {
            await core.ExecuteScriptAsync("showPage('settings')");
            await Task.Delay(1800);
            await Js("state.draft = null; renderSettings()");
            await Task.Delay(900);
            await Step("update: the row is in the Privacy card, the switch is off, Check now is disabled, the status says it is off",
                "JSON.stringify({ inCard: !!document.querySelector('#privacyCard #updRow'), sw: !!document.querySelector('#updRow input[data-k=updateCheck]')," +
                " on: !!document.querySelector('#updRow input[data-k=updateCheck]')?.checked, btnDisabled: !!document.querySelector('#updCheck')?.disabled," +
                " open: document.querySelector('#updOpen')?.classList.contains('hidden'), status: document.querySelector('#updStatus')?.textContent, off: t('upd.off')," +
                " title: document.querySelector('#updRow .lbl b')?.textContent, hint: document.querySelector('#updRow .lbl span')?.textContent })",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("inCard").GetBoolean() && j.GetProperty("sw").GetBoolean() && !j.GetProperty("on").GetBoolean()
                    && j.GetProperty("btnDisabled").GetBoolean() && j.GetProperty("open").GetBoolean() && j.GetProperty("status").GetString() == j.GetProperty("off").GetString()
                    && j.GetProperty("title").GetString()!.Length > 0 && !j.GetProperty("title").GetString()!.StartsWith("upd.") && j.GetProperty("hint").GetString()!.Contains("api.github.com"); });
            await Js("state.draft.updateCheck = true; renderSettings()");
            await Task.Delay(900);
            await Step("update: switched on in the draft only, Check now stays disabled until it is saved, and the page says so",
                "JSON.stringify({ btnDisabled: !!document.querySelector('#updCheck')?.disabled, save: !!document.querySelector('#bSave'), need: document.querySelector('#updActions .lbl')?.textContent.includes(t('upd.needSave')) })",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("btnDisabled").GetBoolean() && j.GetProperty("save").GetBoolean() && j.GetProperty("need").GetBoolean(); });
            // the button on a page that believes the switch is saved, while the app's setting is off: it must still ask nothing
            int before = UpdateChecker.Sent;
            await Js("state.settings.updateCheck = true; state.draft.updateCheck = true; renderSettings()");
            await Task.Delay(900);
            await Step("update: with the switch saved on, Check now is enabled",
                "String(!document.querySelector('#updCheck')?.disabled)", r => r == "true");
            await Js("document.querySelector('#updCheck').click()");
            await Task.Delay(1500);
            await Step("update: Check now while the app's switch is off asks nothing and the status stays 'off'",
                "JSON.stringify({ status: document.querySelector('#updStatus')?.textContent, off: t('upd.off') })",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("status").GetString() == j.GetProperty("off").GetString() && UpdateChecker.Sent == before; });
            if (AppCheck.Shots)
            {
                await Js("(() => { const c = document.querySelector('.content'), k = document.querySelector('#updRow'); c.scrollTop += k.getBoundingClientRect().top - c.getBoundingClientRect().top - 120; })()");
                await Task.Delay(800);
                await AppCheck.Picture(core, Path.Combine(dir, "check-settings-update.png"), sb);
            }
            await Step("update: every string exists in Arabic and in English, and they differ",
                "JSON.stringify((() => { const k = (o) => Object.keys(o).filter((x) => x.startsWith('upd.')).sort(); const a = k(I18N.ar), e = k(I18N.en);" +
                " return { same: JSON.stringify(a) === JSON.stringify(e), n: a.length, empty: a.filter((x) => !I18N.ar[x] || !I18N.en[x]), equal: a.filter((x) => I18N.ar[x] === I18N.en[x]) }; })())",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("same").GetBoolean() && j.GetProperty("n").GetInt32() >= 15 && j.GetProperty("empty").GetArrayLength() == 0 && j.GetProperty("equal").GetArrayLength() == 0; });
            await Js("state.settings.updateCheck = false; state.draft = null; renderSettings()");
            await Task.Delay(500);
            await Step("update: discarding the draft leaves it off", "String(!!document.querySelector('#updRow input[data-k=updateCheck]')?.checked)", r => r == "false");
        }
        catch (Exception ex) { sb.AppendLine("check ui update: FAIL " + ex.Message); }
    }
}
