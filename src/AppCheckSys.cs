using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace ResourceLens;

/// <summary>
/// Phase 5 in `--check`: the sys.* bridge methods and the changed ones (startupSet, network.block / unblock, the
/// reverse-DNS switch), and the Startup / Services / Network pages. Nothing here raises a Windows prompt: every call
/// that would need administrator rights is one the app refuses before asking (protected, missing, malformed), and
/// the elevated paths themselves are covered by `--selftest-admin`.
/// Startup delete / restore runs end to end on two made-up entries this check creates itself — a value named
/// ResourceLensTest-&lt;guid&gt; under HKCU Run and a shortcut of the same name in the user's Startup folder, both
/// pointing to a program that does not exist — and removes them (and their StartupApproved values) afterwards.
/// </summary>
internal static class AppCheckSys
{
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    public static void RunApi(TrayApp app, Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        try { Services(call, expect, sb); } catch (Exception ex) { sb.AppendLine("check phase 5 services: FAIL " + ex); }
        try { Tasks(call, expect, sb); } catch (Exception ex) { sb.AppendLine("check phase 5 tasks: FAIL " + ex); }
        try { Network(app, call, expect, sb); } catch (Exception ex) { sb.AppendLine("check phase 5 network: FAIL " + ex); }
        try { Startup(call, expect, sb); } catch (Exception ex) { sb.AppendLine("check phase 5 startup: FAIL " + ex); }
    }

    static void Services(Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        string list = call("services", "{}");
        expect("services carry the start types offered", list, "\"startTypes\":[");
        expect("services carry their account", list, "\"account\":");
        var rows = JsonDocument.Parse(list).RootElement.EnumerateArray().ToList();
        int changeable = rows.Count(r => r.GetProperty("startTypes").GetArrayLength() > 1);
        var rpc = rows.FirstOrDefault(r => r.GetProperty("name").GetString() == "RpcSs");
        sb.AppendLine($"services: {rows.Count}, start type changeable for {changeable}");
        sb.AppendLine(rpc.ValueKind == JsonValueKind.Object && rpc.GetProperty("startTypes").GetArrayLength() <= 1 && rpc.GetProperty("noStartType").GetString() == "critical"
            ? "check services: RpcSs start type is fixed: ok" : "check services: RpcSs start type is fixed: FAIL");
        // refused before any prompt
        expect("start type: RpcSs cannot be disabled", call("sys.serviceStartType", "{\"name\":\"RpcSs\",\"type\":\"disabled\"}"), "\"detail\":\"critical\"");
        expect("start type: RpcSs cannot be made manual", call("sys.serviceStartType", "{\"name\":\"RpcSs\",\"type\":\"manual\"}"), "\"error\":\"protected\"");
        expect("start type: Windows Update fixed", call("sys.serviceStartType", "{\"name\":\"wuauserv\",\"type\":\"disabled\"}"), "\"error\":\"protected\"");
        expect("start type: missing service", call("sys.serviceStartType", "{\"name\":\"ResourceLensSelfTestNoSuchService\",\"type\":\"manual\"}"), "\"error\":\"not-found\"");
        expect("start type: boot is not offered", call("sys.serviceStartType", "{\"name\":\"RpcSs\",\"type\":\"boot\"}"), "\"error\":\"invalid\"");
        expect("start type: bad name", call("sys.serviceStartType", "{\"name\":\"a/b\",\"type\":\"manual\"}"), "\"error\":\"invalid\"");
        expect("start type: nothing sent", call("sys.serviceStartType", "{}"), "\"error\":\"invalid\"");
        expect("dependents of RpcSs", call("sys.serviceDependents", "{\"name\":\"RpcSs\"}"), "\"ok\":true,\"dependents\":[\"");
        expect("dependents: bad name", call("sys.serviceDependents", "{\"name\":\"a\\\"b\"}"), "\"error\":\"invalid\"");
    }

    static void Tasks(Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string r = call("sys.tasks", "{}");
        expect("scheduled tasks are read (late-bound COM in this build)", r, "\"ok\":true");
        var tasks = JsonDocument.Parse(r).RootElement.GetProperty("tasks").EnumerateArray().ToList();
        int withCmd = tasks.Count(x => x.TryGetProperty("command", out var c) && c.ValueKind == JsonValueKind.String);
        int withTrig = tasks.Count(x => x.GetProperty("triggers").GetArrayLength() > 0);
        int windows = tasks.Count(x => x.GetProperty("folder").GetString()!.StartsWith(@"\Microsoft", StringComparison.OrdinalIgnoreCase));
        // sizes and counts only: task names and commands are the user's data
        sb.AppendLine($"scheduled tasks: {tasks.Count} in {sw.ElapsedMilliseconds} ms; with an action read {withCmd}, with triggers read {withTrig}, from \\Microsoft {windows}");
        sb.AppendLine(windows == 0 ? "check tasks: Windows' own folder is left out: ok" : "check tasks: Windows' own folder is left out: FAIL");
        sb.AppendLine(tasks.Count == 0 || withCmd > 0 ? "check tasks: definitions are read: ok" : "check tasks: definitions are read: FAIL none has an action");
    }

    static void Network(TrayApp app, Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        string Save(Action<AppSettings> edit)
        {
            var s = app.Settings.Clone();
            edit(s);
            return call("saveSettings", "{\"settings\":" + JsonSerializer.Serialize(s, Json) + "}");
        }
        // firewall: refused before any prompt
        expect("block: a Windows process is refused", call("network.block", "{\"name\":\"svchost.exe\"}"), "\"error\":\"critical\"");
        expect("block: an unknown program has no path", call("network.block", "{\"name\":\"ResourceLensNoSuchProgram.exe\"}"), "\"error\":\"no-path\"");
        expect("block: nothing named", call("network.block", "{}"), "\"error\":\"no-path\"");
        expect("unblock: a malformed name", call("network.unblock", "{\"name\":\"a\\\\b.exe\"}"), "\"ok\":false");
        expect("blocked list still answers", call("network.blocked", "{}"), "[");

        // close connection: offered for this check's own loopback connection, refused for anyone else's
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            using var client = new TcpClient(AddressFamily.InterNetwork);
            client.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            using var server = listener.AcceptTcpClient();
            int port = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
            var conn = JsonDocument.Parse(call("network.connections", "{\"loopback\":true}")).RootElement;
            var mine = conn.GetProperty("rows").EnumerateArray().FirstOrDefault(r => r.GetProperty("pid").GetInt64() == Environment.ProcessId
                && r.GetProperty("localPort").GetInt32() == port && r.GetProperty("proto").GetString() == "TCP");
            sb.AppendLine(mine.ValueKind == JsonValueKind.Object && mine.GetProperty("canClose").GetBoolean()
                ? "check network: own connection can be closed: ok" : "check network: own connection can be closed: FAIL");
            listener.Stop();
            var rows = conn.GetProperty("rows").EnumerateArray().ToList();
            sb.AppendLine(rows.All(r => !r.GetProperty("canClose").GetBoolean() || r.GetProperty("proto").GetString() == "TCP")
                ? "check network: close offered for IPv4 TCP only: ok" : "check network: close offered for IPv4 TCP only: FAIL");
            sb.AppendLine($"connections: {rows.Count}, close offered for {rows.Count(r => r.GetProperty("canClose").GetBoolean())}");
        }
        var foreign = TcpClose.Established().FirstOrDefault(a => uint.TryParse(a[4], out uint p) && p > 4 && !TcpClose.OwnedByThisUser(p) && TcpClose.TextOk(a));
        if (foreign is null) sb.AppendLine("check close: a service's connection is refused: SKIPPED (none right now)");
        else expect("close: a service's connection is refused", call("sys.tcpClose",
            $"{{\"localIp\":\"{foreign[0]}\",\"localPort\":{foreign[1]},\"remoteIp\":\"{foreign[2]}\",\"remotePort\":{foreign[3]},\"pid\":{foreign[4]}}}"), "\"error\":\"");
        expect("close: malformed address", call("sys.tcpClose", "{\"localIp\":\"1.2.3\",\"localPort\":1,\"remoteIp\":\"1.2.3.4\",\"remotePort\":2,\"pid\":1000}"), "\"error\":\"invalid\"");
        expect("close: IPv6", call("sys.tcpClose", "{\"localIp\":\"::1\",\"localPort\":1,\"remoteIp\":\"::1\",\"remotePort\":2,\"pid\":1000}"), "\"error\":\"invalid\"");
        expect("close: the System process", call("sys.tcpClose", "{\"localIp\":\"127.0.0.1\",\"localPort\":1,\"remoteIp\":\"127.0.0.1\",\"remotePort\":2,\"pid\":4}"), "\"error\":\"invalid\"");
        expect("close: nothing sent", call("sys.tcpClose", "{}"), "\"error\":\"invalid\"");

        // reverse DNS: on by default; off = no host names at all
        sb.AppendLine(app.Settings.ReverseDns ? "check reverse DNS: on by default: ok" : "check reverse DNS: on by default: FAIL");
        expect("reverse DNS: reported on", call("network.connections", "{}"), "\"reverseDns\":true");
        expect("reverse DNS: switched off", Save(s => s.ReverseDns = false), "\"reverseDns\":false");
        string off = call("network.connections", "{}");
        expect("reverse DNS: reported off", off, "\"reverseDns\":false");
        sb.AppendLine(!off.Contains("\"host\":\"") ? "check reverse DNS: off shows no host names: ok" : "check reverse DNS: off shows no host names: FAIL");
        expect("reverse DNS: switched back on", Save(s => s.ReverseDns = true), "\"reverseDns\":true");
    }

    static void Startup(Func<string, string, string> call, Action<string, string, string> expect, StringBuilder sb)
    {
        // refusals first
        expect("startup: the app's own entry is not deleted", call("sys.startupDelete", "{\"id\":\"hkcu|ResourceLens\"}"), "\"error\":\"own\"");
        expect("startup: all-users entries are not deleted", call("sys.startupDelete", "{\"id\":\"hklm|anything\"}"), "\"error\":\"invalid\"");
        expect("startup: a path as a file name", call("sys.startupDelete", "{\"id\":\"folder|..\\\\x.lnk\"}"), "\"error\":\"invalid\"");
        expect("startup: desktop.ini is not an entry", call("sys.startupDelete", "{\"id\":\"folder|desktop.ini\"}"), "\"error\":\"invalid\"");
        expect("startup: missing entry", call("sys.startupDelete", $"{{\"id\":\"hkcu|ResourceLensTest-{Guid.NewGuid():N}\"}}"), "\"error\":\"not-found\"");
        expect("startup: nothing sent", call("sys.startupDelete", "{}"), "\"error\":\"invalid\"");
        expect("startup: unknown restore key", call("sys.startupRestore", "{\"key\":\"0123456789abcdef0123456789abcdef\"}"), "\"error\":\"not-found\"");
        expect("startup: all-users switch on a missing entry (no prompt)", call("startupSet", $"{{\"id\":\"hklm|ResourceLensTest-{Guid.NewGuid():N}\",\"enabled\":false}}"), "\"error\":\"not-found\"");
        expect("startup: all-users switch with a path (no prompt)", call("startupSet", "{\"id\":\"folderall|..\\\\x.lnk\",\"enabled\":false}"), "\"error\":\"invalid\"");
        expect("startup: unknown source", call("startupSet", "{\"id\":\"bogus|x\",\"enabled\":false}"), "\"ok\":false");

        string tag = "ResourceLensTest-" + Guid.NewGuid().ToString("N")[..12];
        string fake = $@"C:\{tag}\none.exe";
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.Startup), lnkName = tag + ".lnk", lnk = Path.Combine(folder, lnkName);
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        string store = Path.Combine(AppSettings.DataDir, "startup-deleted.json");
        string? storeBefore = File.Exists(store) ? File.ReadAllText(store) : null;
        object? RunValue() { using var k = Registry.CurrentUser.OpenSubKey(Run); return k?.GetValue(tag, null, RegistryValueOptions.DoNotExpandEnvironmentNames); }
        byte? ApprovedByte(string sub, string name) { using var k = Registry.CurrentUser.OpenSubKey(Approved + sub); return k?.GetValue(name) is byte[] { Length: > 0 } b ? b[0] : null; }
        string? KeyOf(string name)
        {
            var list = JsonDocument.Parse(call("sys.startupDeleted", "{}")).RootElement;
            foreach (var e in list.EnumerateArray())
                if (e.GetProperty("file").GetString() == name) return e.GetProperty("key").GetString();
            return null;
        }
        try
        {
            // the made-up entries: an expandable Run value (the kind is kept), switched off; a shortcut
            using (var k = Registry.CurrentUser.CreateSubKey(Run, true)) k.SetValue(tag, $"\"%SystemDrive%\\{tag}\\none.exe\" --x", RegistryValueKind.ExpandString);
            Directory.CreateDirectory(folder);
            SelfTest.MakeShortcut(lnk, fake);
            byte[] lnkBytes = File.ReadAllBytes(lnk);
            expect("startup: the made-up Run value is listed", call("startupList", "{}"), $"\"id\":\"hkcu|{tag}\"");
            expect("startup: the made-up shortcut is listed", call("startupList", "{}"), $"\"id\":\"folder|{lnkName}\"");
            expect("startup: switch the Run value off", call("startupSet", $"{{\"id\":\"hkcu|{tag}\",\"enabled\":false}}"), "\"ok\":true");
            sb.AppendLine(ApprovedByte("Run", tag) == 3 ? "check startup: switched off: ok" : "check startup: switched off: FAIL");

            // delete both
            expect("startup: delete the Run value", call("sys.startupDelete", $"{{\"id\":\"hkcu|{tag}\"}}"), "\"ok\":true");
            expect("startup: delete the shortcut", call("sys.startupDelete", $"{{\"id\":\"folder|{lnkName}\"}}"), "\"ok\":true");
            sb.AppendLine(RunValue() is null && ApprovedByte("Run", tag) is null ? "check startup: Run value and its switch gone: ok" : "check startup: Run value and its switch gone: FAIL");
            sb.AppendLine(!File.Exists(lnk) ? "check startup: shortcut gone: ok" : "check startup: shortcut gone: FAIL");
            string listed = call("startupList", "{}");
            sb.AppendLine(!listed.Contains(tag) ? "check startup: no longer listed: ok" : "check startup: no longer listed: FAIL");
            string? runKey = KeyOf(tag), lnkKey = KeyOf(lnkName);
            sb.AppendLine(runKey is not null && lnkKey is not null ? "check startup: both kept for restoring: ok" : "check startup: both kept for restoring: FAIL");

            // restore refuses to replace an entry that is there now
            using (var k = Registry.CurrentUser.CreateSubKey(Run, true)) k.SetValue(tag, "other");
            expect("startup: restore does not replace", call("sys.startupRestore", $"{{\"key\":\"{runKey}\"}}"), "\"error\":\"exists\"");
            sb.AppendLine(RunValue() as string == "other" ? "check startup: the existing value is untouched: ok" : "check startup: the existing value is untouched: FAIL");
            using (var k = Registry.CurrentUser.OpenSubKey(Run, true)) k?.DeleteValue(tag, false);

            // restore both: same place, same kind and text, same switch state, same bytes
            expect("startup: restore the Run value", call("sys.startupRestore", $"{{\"key\":\"{runKey}\"}}"), "\"ok\":true");
            expect("startup: restore the shortcut", call("sys.startupRestore", $"{{\"key\":\"{lnkKey}\"}}"), "\"ok\":true");
            RegistryValueKind kind;
            using (var k = Registry.CurrentUser.OpenSubKey(Run)) kind = k?.GetValueKind(tag) ?? RegistryValueKind.None;
            sb.AppendLine(RunValue() as string == $"\"%SystemDrive%\\{tag}\\none.exe\" --x" && kind == RegistryValueKind.ExpandString
                ? "check startup: Run value restored as it was: ok" : $"check startup: Run value restored as it was: FAIL {kind}");
            sb.AppendLine(ApprovedByte("Run", tag) == 3 ? "check startup: still switched off after restore: ok" : "check startup: still switched off after restore: FAIL");
            sb.AppendLine(File.Exists(lnk) && File.ReadAllBytes(lnk).SequenceEqual(lnkBytes) ? "check startup: shortcut restored byte for byte: ok" : "check startup: shortcut restored byte for byte: FAIL");
            sb.AppendLine(KeyOf(tag) is null && KeyOf(lnkName) is null ? "check startup: restored items leave the list: ok" : "check startup: restored items leave the list: FAIL");

            // a store edited by someone else: entries that would write elsewhere are ignored, never restored
            File.WriteAllText(store, JsonSerializer.Serialize(new { version = 1, entries = new object[] {
                new { key = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", source = "folder", name = @"..\..\evil.lnk", data = Convert.ToBase64String(new byte[] { 1 }), deletedAt = 1L },
                new { key = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", source = "hklm", name = tag + "-x", kind = "String", value = "x", deletedAt = 1L },
                new { key = "cccccccccccccccccccccccccccccccc", source = "hkcu", name = "ResourceLens", kind = "String", value = "x", deletedAt = 1L },
                new { key = "dddddddddddddddddddddddddddddddd", source = "folder", name = "C:x.lnk", data = Convert.ToBase64String(new byte[] { 1 }), deletedAt = 1L },
            } }, Json));
            expect("startup: tampered entries are not listed", call("sys.startupDeleted", "{}"), "[]");
            foreach (var key in new[] { "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb", "cccccccccccccccccccccccccccccccc", "dddddddddddddddddddddddddddddddd" })
                expect("startup: tampered entry " + key[0] + " is not restored", call("sys.startupRestore", $"{{\"key\":\"{key}\"}}"), "\"error\":\"not-found\"");
        }
        finally
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(Run, true); k?.DeleteValue(tag, false); } catch (Exception ex) { sb.AppendLine("startup cleanup: " + ex.Message); }
            foreach (var (sub, name) in new[] { ("Run", tag), ("StartupFolder", lnkName) })
                try { using var k = Registry.CurrentUser.OpenSubKey(Approved + sub, true); k?.DeleteValue(name, false); } catch (Exception ex) { sb.AppendLine("startup cleanup: " + ex.Message); }
            try { File.Delete(lnk); } catch (Exception ex) { sb.AppendLine("startup cleanup: " + ex.Message); }
            try { if (storeBefore is null) File.Delete(store); else File.WriteAllText(store, storeBefore); } catch (Exception ex) { sb.AppendLine("startup cleanup: " + ex.Message); }
            sb.AppendLine(RunValue() is null && !File.Exists(lnk) && ApprovedByte("Run", tag) is null && ApprovedByte("StartupFolder", lnkName) is null
                ? "check startup: made-up entries removed: ok" : "check startup: made-up entries removed: FAIL");
        }
    }

    /// <summary>The page part.</summary>
    public static async Task Run(CoreWebView2 core, StringBuilder sb, string dir)
    {
        async Task<string> Js(string code)
        {
            try { return JsonSerializer.Deserialize<JsonElement>(await core.ExecuteScriptAsync(code)).ToString(); }
            catch (Exception ex) { return "error: " + ex.Message; }
        }
        async Task Step(string what, string code, Func<string, bool> pass, int wait = 400)
        {
            string r = await Js(code);
            bool ok;
            try { ok = pass(r); } catch { ok = false; }
            sb.AppendLine(ok ? $"check ui {what}: ok" : $"check ui {what}: FAIL {(r.Length > 200 ? r[..200] : r)}");
            await Task.Delay(wait);
        }
        bool Obj(string r, Func<JsonElement, bool> f) => f(JsonDocument.Parse(r).RootElement);
        try
        {
            // Startup: three tabs, each filling the table (or its empty note)
            await core.ExecuteScriptAsync("showPage('startup')");
            await Task.Delay(2000);
            await Step("startup: three tabs and the apps table", "JSON.stringify({ tabs: document.querySelectorAll('#suTabs button').length, rows: document.querySelectorAll('#suTable tbody tr').length, del: document.querySelectorAll('#suTable [data-del]').length, off: document.querySelectorAll('#suTable button[disabled]').length })",
                r => Obj(r, j => j.GetProperty("tabs").GetInt32() == 3 && j.GetProperty("rows").GetInt32() >= 0));
            await Js("document.querySelector('#suTabs [data-v=\"tasks\"]').click()");
            await Task.Delay(4000);
            await Step("startup: scheduled tasks tab", "JSON.stringify({ table: !!document.querySelector('#suTable table'), empty: !!document.querySelector('#suTable .empty'), note: document.querySelector('#suNote').textContent.length, csv: typeof CSV_EXPORTERS.startup })",
                r => Obj(r, j => (j.GetProperty("table").GetBoolean() || j.GetProperty("empty").GetBoolean()) && j.GetProperty("note").GetInt32() > 20));
            await Js("window.__csv = ''; void CSV_EXPORTERS.startup().then((r) => { window.__csv = JSON.stringify(r ? { c: r.header.length, r: r.rows.length } : null); }).catch((e) => { window.__csv = 'error ' + e.message; })");
            await Task.Delay(1200);
            await Step("startup: the tasks tab exports", "window.__csv", r => r == "null" || Obj(r, j => j.GetProperty("c").GetInt32() >= 5));
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-startup-tasks.png"), sb);
            await Js("document.querySelector('#suTabs [data-v=\"deleted\"]').click()");
            await Task.Delay(1500);
            await Step("startup: deleted tab", "JSON.stringify({ any: !!document.querySelector('#suTable table, #suTable .empty') })", r => Obj(r, j => j.GetProperty("any").GetBoolean()));
            await Js("document.querySelector('#suTabs [data-v=\"apps\"]').click()");
            await Task.Delay(1500);

            // Services: filters and the start-type control
            await core.ExecuteScriptAsync("showPage('services')");
            await Task.Delay(3000);
            await Step("services: start type and account filters", "JSON.stringify({ types: document.querySelectorAll('#svType option').length, accounts: document.querySelectorAll('#svAccount option').length, rows: document.querySelectorAll('#svTable tbody tr').length, change: document.querySelectorAll('#svTable [data-st]').length })",
                r => Obj(r, j => j.GetProperty("types").GetInt32() == 6 && j.GetProperty("accounts").GetInt32() == 5 && j.GetProperty("rows").GetInt32() > 20 && j.GetProperty("change").GetInt32() > 0));
            await Js("const s = document.querySelector('#svType'); s.value = 'disabled'; s.dispatchEvent(new Event('change'))");
            await Task.Delay(800);
            await Step("services: filtered by start type", "JSON.stringify({ rows: document.querySelectorAll('#svTable tbody tr').length, all: [...document.querySelectorAll('#svTable tbody tr')].every((tr) => tr.textContent.includes(t('sv.t.disabled'))) })",
                r => Obj(r, j => j.GetProperty("all").GetBoolean()));
            await Js("const s = document.querySelector('#svType'); s.value = ''; s.dispatchEvent(new Event('change')); const a = document.querySelector('#svAccount'); a.value = 'system'; a.dispatchEvent(new Event('change'))");
            await Task.Delay(800);
            await Step("services: filtered by account", "JSON.stringify({ rows: document.querySelectorAll('#svTable tbody tr').length })", r => Obj(r, j => j.GetProperty("rows").GetInt32() > 0));
            // the start-type menu opens with the offered types (nothing is chosen)
            await Js("document.querySelector('#svTable [data-st]')?.click()");
            await Task.Delay(500);
            await Step("services: start type menu", "JSON.stringify({ open: !document.querySelector('#ctx').classList.contains('hidden'), items: document.querySelectorAll('#ctx button[data-k]').length })",
                r => Obj(r, j => j.GetProperty("open").GetBoolean() && j.GetProperty("items").GetInt32() >= 2));
            await Js("document.querySelector('#ctx').classList.add('hidden'); const a = document.querySelector('#svAccount'); a.value = ''; a.dispatchEvent(new Event('change'))");
            await Task.Delay(500);
            // the CSV holds the start type as text, without the button
            await Js("window.__csv = ''; void CSV_EXPORTERS.services().then((r) => { const i = r.header.indexOf(t('col.startType')); window.__csv = JSON.stringify({ i, bad: r.rows.filter((x) => String(x[i]).includes(t('sv.change'))).length, n: r.rows.length }); }).catch((e) => { window.__csv = 'error ' + e.message; })");
            await Task.Delay(1200);
            await Step("services: CSV start type without the button", "window.__csv", r => Obj(r, j => j.GetProperty("i").GetInt32() >= 0 && j.GetProperty("bad").GetInt32() == 0 && j.GetProperty("n").GetInt32() > 0));
            if (AppCheck.Shots) await AppCheck.Picture(core, Path.Combine(dir, "check-services.png"), sb);

            // Network: the reverse-DNS switch and the close item
            await core.ExecuteScriptAsync("showPage('network')");
            await Task.Delay(4000);
            await Step("network: reverse DNS switch, on", "JSON.stringify({ el: !!document.querySelector('#netRdns'), on: document.querySelector('#netRdns')?.checked })",
                r => Obj(r, j => j.GetProperty("el").GetBoolean() && j.GetProperty("on").GetBoolean()));
            await Js("const tr = [...document.querySelectorAll('#netConn tbody tr')].find((x) => x.children[1]?.textContent === 'TCP'); window.__tcpRow = !!tr; tr && tr.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, clientX: 200, clientY: 200 }))");
            await Task.Delay(500);
            await Step("network: the row menu offers closing", "JSON.stringify({ rows: window.__tcpRow ? 1 : 0, close: [...document.querySelectorAll('#ctx button')].some((b) => b.textContent === t('net.close')) })",
                r => Obj(r, j => j.GetProperty("rows").GetInt32() == 0 || j.GetProperty("close").GetBoolean()));
            await Js("document.querySelector('#ctx').classList.add('hidden')");
        }
        catch (Exception ex) { sb.AppendLine("check ui phase 5: FAIL " + ex.Message); }
    }
}
