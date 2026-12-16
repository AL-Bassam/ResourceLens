using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;

namespace ResourceLens;

/// <summary>
/// Phase 7 in `--check`: the setting through the bridge (off by default, kept when saved, saved again off), and the
/// Privacy card's MCP row on the page (switch off at first, the note and the command line once it is on, both languages
/// complete). The server itself (handshake, the six tools, the leak check) is covered by `--selftest`.
/// </summary>
internal static class AppCheckMcp
{
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void RunApi(TrayApp app, Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        try
        {
            expect("mcp: off by default", call("init", "{}"), "\"mcpEnabled\":false");
            sb.AppendLine(new AppSettings().McpEnabled ? "check mcp: a new settings object has it on: FAIL" : "check mcp: a new settings object has it off: ok");
            string Save(bool on)
            {
                var s = app.Settings.Clone();
                s.McpEnabled = on;
                return call("saveSettings", "{\"settings\":" + JsonSerializer.Serialize(s, Json) + "}");
            }
            expect("mcp: switching it on is saved", Save(true), "\"mcpEnabled\":true");
            sb.AppendLine(AppSettings.LoadReadOnly().McpEnabled ? "check mcp: the file on disk says on: ok" : "check mcp: the file on disk says on: FAIL");
            expect("mcp: switching it off is saved", Save(false), "\"mcpEnabled\":false");
            sb.AppendLine(!AppSettings.LoadReadOnly().McpEnabled ? "check mcp: the file on disk says off: ok" : "check mcp: the file on disk says off: FAIL");
            // a settings file written by 1.5.0 has no such key: the answer is off
            var old = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("{\"language\":\"en\"}")!;
            sb.AppendLine(!old.McpEnabled ? "check mcp: a settings file from before phase 7 loads with it off: ok" : "check mcp: a settings file from before phase 7: FAIL");
        }
        catch (Exception ex) { sb.AppendLine("check mcp api: FAIL " + ex); }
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
            await Task.Delay(500);
            await Step("mcp: the row is in the Privacy card, the switch is off, no note yet",
                "JSON.stringify({ inCard: !!document.querySelector('#privacyCard #mcpRow'), sw: !!document.querySelector('#privacyCard #mcpRow input[data-k=mcpEnabled]')," +
                " on: !!document.querySelector('#mcpRow input[data-k=mcpEnabled]')?.checked, note: !!document.querySelector('#mcpNote'), title: document.querySelector('#mcpRow .lbl b')?.textContent })",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("inCard").GetBoolean() && j.GetProperty("sw").GetBoolean() && !j.GetProperty("on").GetBoolean()
                    && !j.GetProperty("note").GetBoolean() && j.GetProperty("title").GetString()!.Length > 0 && !j.GetProperty("title").GetString()!.StartsWith("mcp."); });
            await Js("state.draft.mcpEnabled = true; renderSettings()");
            await Task.Delay(700);
            await Step("mcp: switched on, the note lists what it shows and never shows, and the command line is the installed exe",
                "JSON.stringify({ shows: document.querySelectorAll('#mcpNote ul:not(.mcp-never) li').length, never: document.querySelectorAll('#mcpNote ul.mcp-never li').length," +
                " cmd: document.querySelector('#mcpNote .cmdline#mcpCmd')?.textContent, exe: state.init.exePath, copy: !!document.querySelector('#mcpCopy')," +
                " text: document.querySelector('#mcpNote')?.textContent, never1: t('mcp.never1'), never2: t('mcp.never2'), never3: t('mcp.never3') })",
                r =>
                {
                    var j = JsonDocument.Parse(r).RootElement;
                    string cmd = j.GetProperty("cmd").GetString()!, exe = j.GetProperty("exe").GetString()!, text = j.GetProperty("text").GetString()!;
                    return j.GetProperty("shows").GetInt32() == 4 && j.GetProperty("never").GetInt32() == 4 && cmd == $"\"{exe}\" --mcp" && j.GetProperty("copy").GetBoolean()
                        && text.Contains(j.GetProperty("never1").GetString()!) && text.Contains(j.GetProperty("never2").GetString()!) && text.Contains(j.GetProperty("never3").GetString()!)
                        && !text.Contains("mcp.");
                });
            await Step("mcp: the unsaved switch shows the save bar",
                "String(!!document.querySelector('#bSave'))", r => r == "true");
            if (AppCheck.Shots)
            {
                await Js("(() => { const c = document.querySelector('.content'), k = document.querySelector('#mcpRow'); c.scrollTop += k.getBoundingClientRect().top - c.getBoundingClientRect().top - 120; })()");
                await Task.Delay(800);
                await AppCheck.Picture(core, Path.Combine(dir, "check-settings-mcp.png"), sb);
            }
            await Step("mcp: every string exists in Arabic and in English, and they differ",
                "JSON.stringify((() => { const k = (o) => Object.keys(o).filter((x) => x.startsWith('mcp.')).sort(); const a = k(I18N.ar), e = k(I18N.en);" +
                " return { same: JSON.stringify(a) === JSON.stringify(e), n: a.length, empty: a.filter((x) => !I18N.ar[x] || !I18N.en[x]), equal: a.filter((x) => I18N.ar[x] === I18N.en[x]) }; })())",
                r => { var j = JsonDocument.Parse(r).RootElement; return j.GetProperty("same").GetBoolean() && j.GetProperty("n").GetInt32() >= 15 && j.GetProperty("empty").GetArrayLength() == 0 && j.GetProperty("equal").GetArrayLength() == 0; });
            await Js("state.draft = null; renderSettings()");
            await Task.Delay(500);
            await Step("mcp: discarding the draft leaves it off", "String(!!document.querySelector('#mcpRow input[data-k=mcpEnabled]')?.checked) + '/' + String(!!document.querySelector('#mcpNote'))", r => r == "false/false");
        }
        catch (Exception ex) { sb.AppendLine("check ui mcp: FAIL " + ex.Message); }
    }
}
