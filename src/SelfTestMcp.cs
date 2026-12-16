using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace ResourceLens;

/// <summary>
/// The part of `--selftest` that covers the MCP server (phase 7): this exe is started as `--mcp` on a COPY of the data
/// folder (history.db only, in %TEMP%; never the settings, rules, network or counters files), and spoken to over
/// redirected pipes like a client would. Covers the handshake, the six tools, the refusals, the switched-off case,
/// that nothing is written or created in the folder, and the leak check: no window title, command line, `strings`
/// text, IP address or file path in any output (canary rows planted in the copy, and every such string of the copy).
/// </summary>
internal static partial class SelfTest
{
    /// <summary>One `--mcp` child with redirected pipes.</summary>
    sealed class McpChild : IDisposable
    {
        readonly Process _p;
        readonly Task<string> _err;
        readonly List<string> _lines = new();
        int _id;

        public McpChild(string dataDir)
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!, McpServer.Switch)
            {
                UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            psi.Environment["RESOURCELENS_DATADIR"] = dataDir;
            _p = Process.Start(psi)!;
            _err = _p.StandardError.ReadToEndAsync();
        }

        public IReadOnlyList<string> Lines => _lines;
        public string Stderr => _err.IsCompleted ? _err.Result : "";

        public void Send(string line) { _p.StandardInput.Write(line + "\n"); _p.StandardInput.Flush(); }

        /// <summary>One line from stdout, or null on a timeout / end of output.</summary>
        public string? ReadLine(int timeoutMs = 60_000)
        {
            var t = _p.StandardOutput.ReadLineAsync();
            if (!t.Wait(timeoutMs)) return null;
            if (t.Result is { } l) _lines.Add(l);
            return t.Result;
        }

        /// <summary>A request; the answer to it (notifications and other lines are not expected here).</summary>
        public JsonElement Request(string method, object? args = null)
        {
            int id = ++_id;
            Send(JsonSerializer.Serialize(new { jsonrpc = "2.0", id, method, @params = args }));
            string? line = ReadLine();
            if (line is null) return default;
            return JsonDocument.Parse(line).RootElement.Clone();
        }

        public JsonElement CallTool(string name, object args) => Request("tools/call", new { name, arguments = args });

        /// <summary>Closes stdin (the client is done); the server must exit by itself.</summary>
        public int? Finish(int waitMs = 10_000)
        {
            try { _p.StandardInput.Close(); } catch { }
            if (!_p.WaitForExit(waitMs)) { try { _p.Kill(true); } catch { } return null; }
            return _p.ExitCode;
        }

        public void Dispose() { try { if (!_p.HasExited) _p.Kill(true); } catch { } _p.Dispose(); }
    }

    static string McpHash(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Convert.ToHexString(SHA256.HashData(fs));
    }

    static string McpNames(string dir) => string.Join("|", new DirectoryInfo(dir).GetFileSystemInfos().Select(f => f.Name).OrderBy(n => n, StringComparer.OrdinalIgnoreCase));

    static SqliteConnection McpOpenCopy(string dir)
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = Path.Combine(dir, "history.db"), Pooling = false }.ToString());
        c.Open();
        return c;
    }

    static void McpSql(SqliteConnection c, string sql, params (string, object?)[] p)
    {
        using var q = c.CreateCommand();
        q.CommandText = sql;
        foreach (var (k, v) in p) q.Parameters.AddWithValue(k, v ?? DBNull.Value);
        q.ExecuteNonQuery();
    }

    static long McpScalar(SqliteConnection c, string sql)
    {
        using var q = c.CreateCommand();
        q.CommandText = sql;
        return q.ExecuteScalar() is { } v and not DBNull ? Convert.ToInt64(v) : 0;
    }

    const string CanaryTitle = "CANARY-TITLE-7f3a9c window about secret.docx";
    const string CanaryCmd = "canary-app.exe --token=CANARY-CMD-7f3a9c --url=http://10.20.30.40:8080/x";
    const string CanaryDetail = "CANARY-DETAIL-7f3a9c ::1 2001:db8::8a2e:370:7334";
    const string CanaryPath = @"C:\Users\CANARYUSER-7f3a9c\secret-project\canary-app.exe";

    static bool CheckMcp(StringBuilder sb)
    {
        var c = new Checks(sb, "mcp");
        string dir = Path.Combine(Path.GetTempPath(), "rl-selftest-mcp-" + Guid.NewGuid().ToString("N")[..8]);
        string? src = File.Exists(Path.Combine(AppSettings.DataDir, "history.db")) ? AppSettings.DataDir : null;
        try
        {
            Directory.CreateDirectory(dir);
            if (src is null) { sb.AppendLine("mcp: SKIPPED the leak check and tool calls: no history.db in the data folder to copy"); }
            else
            {
                // ---- the copy: the history file (with its WAL files, if any) only; settings written fresh with MCP on
                foreach (string f in new[] { "history.db", "history.db-wal", "history.db-shm" })
                    if (File.Exists(Path.Combine(src, f))) File.Copy(Path.Combine(src, f), Path.Combine(dir, f));
                var on = AppSettings.LoadReadOnly();
                on.McpEnabled = true;
                File.WriteAllText(Path.Combine(dir, "settings.json"), on.ToJson().ToString());

                // ---- canary rows: what a title, a command line and a path look like in the file (and must never come out)
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                using (var db = McpOpenCopy(dir))
                {
                    long boot = McpScalar(db, "SELECT COALESCE(MAX(boot), 1) FROM sys");
                    McpSql(db, "INSERT OR IGNORE INTO names(name, path, descr) VALUES('canary-app.exe', $p, 'Canary application')", ("$p", CanaryPath));
                    long nid = McpScalar(db, "SELECT id FROM names WHERE name='canary-app.exe'");
                    McpSql(db, "INSERT INTO strings(text) VALUES($t) ON CONFLICT(text) DO UPDATE SET text=excluded.text", ("$t", CanaryTitle));
                    long sid = McpScalar(db, $"SELECT id FROM strings WHERE text='{CanaryTitle}'");
                    McpSql(db, "INSERT INTO inst(nid, pid, created, role, detail, cmd, title, first_ts, last_ts) VALUES($n, 4242, $c, 'script', $d, $m, $t, $s, $s)",
                        ("$n", nid), ("$c", now), ("$d", CanaryDetail), ("$m", CanaryCmd), ("$t", CanaryTitle), ("$s", now - 120_000));
                    long iid = McpScalar(db, "SELECT id FROM inst WHERE pid=4242 AND cmd LIKE '%CANARY-CMD-7f3a9c%'");
                    McpSql(db, "INSERT OR REPLACE INTO proc(ts, nid, pdt, cnt, cpu, cpu_max, gpu, mem, mem_max, ws, commit_b, io_r, io_w, net_rx, net_tx) " +
                        "VALUES($ts, $n, 5000, 1, 12.5, 40, 1, 524288000, 524288000, 500000000, 600000000, 1000, 2000, 3000, 4000)", ("$ts", now - 120_000), ("$n", nid));
                    McpSql(db, "INSERT OR REPLACE INTO sys(ts, dt, boot, cpu, cpu_max, gpu, gpu_max, mem_used, mem_max, mem_total, commit_used, commit_limit, disk_r, disk_w, net_rx, net_tx, procs, fg_iid, fg_title) " +
                        "VALUES($ts, 5000, $b, 33.3, 33.3, 1, 1, 8000000000, 8000000000, 16000000000, 9000000000, 20000000000, 100, 200, 300, 400, 100, $i, $s)",
                        ("$ts", now - 100_000), ("$b", boot), ("$i", iid), ("$s", sid));
                    string ev = JsonSerializer.Serialize(new[] { new { nid, app = "canary-app.exe", role = "script", detail = CanaryDetail, pid = 4242, mem = 524288000L, cpu = 42.5 } });
                    McpSql(db, "INSERT INTO events(ts, kind, value, detail) VALUES($ts, 'cpu', 97.5, $d)", ("$ts", now - 90_000), ("$d", ev));
                }
                SqliteConnection.ClearAllPools(); // closed for good: no -wal / -shm left, the file is whole

                // ---- the strings to look for: what the file holds that must never come out
                var secrets = new HashSet<string>(StringComparer.Ordinal);
                int nStrings = 0, nCmd = 0, nTitle = 0, nDetail = 0;
                using (var db = McpOpenCopy(dir))
                {
                    void Collect(string sql, Action<int> count)
                    {
                        using var q = db.CreateCommand();
                        q.CommandText = sql;
                        using var r = q.ExecuteReader();
                        int n = 0;
                        while (r.Read())
                            if (!r.IsDBNull(0) && r.GetString(0).Trim() is { Length: >= 8 } s && secrets.Add(s)) n++;
                        count(n);
                    }
                    Collect("SELECT DISTINCT text FROM strings", n => nStrings = n);
                    Collect("SELECT DISTINCT cmd FROM inst", n => nCmd = n);
                    Collect("SELECT DISTINCT title FROM inst", n => nTitle = n);
                    // inst.detail is made from the command line; a service's is its display name, which the services tool lists on purpose
                    Collect("SELECT DISTINCT detail FROM inst WHERE role <> 'service'", n => nDetail = n);
                }

                // ---- scenario 1: the file closed (as when ResourceLens is not running)
                string namesBefore = McpNames(dir), hashBefore = McpHash(Path.Combine(dir, "history.db"));
                var outputs = new List<(string tool, string text)>();
                RunMcpSession(c, dir, outputs, now, closed: true);
                c.That("closed file: nothing created or removed in the data folder", McpNames(dir) == namesBefore, McpNames(dir));
                c.That("closed file: history.db byte-for-byte unchanged", McpHash(Path.Combine(dir, "history.db")) == hashBefore);

                // ---- scenario 2: the file in use by a writer with a live WAL (as when ResourceLens is running)
                using (var keeper = McpOpenCopy(dir))
                {
                    McpSql(keeper, "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0");
                    long boot = McpScalar(keeper, "SELECT COALESCE(MAX(boot), 1) FROM sys");
                    // newer than any sample already in the copy (a data folder the app just recorded into has rows up to now)
                    long liveTs = Math.Max(now - 50_000, McpScalar(keeper, "SELECT COALESCE(MAX(ts), 0) FROM sys") + 5000);
                    McpSql(keeper, "INSERT OR REPLACE INTO sys(ts, dt, boot, cpu, cpu_max, mem_used, mem_max, mem_total, procs) VALUES($ts, 5000, $b, 77.7, 77.7, 8000000000, 8000000000, 16000000000, 90)",
                        ("$ts", liveTs), ("$b", boot));
                    string namesLive = McpNames(dir), hashLive = McpHash(Path.Combine(dir, "history.db"));
                    using (var child = new McpChild(dir))
                    {
                        child.Request("initialize", new { protocolVersion = McpServer.LatestProtocol });
                        var ov = child.CallTool("overview", new { lastHours = 1 });
                        string text = ov.GetProperty("result").GetProperty("content")[0].GetProperty("text").GetString()!;
                        outputs.Add(("overview (live)", text));
                        using var d = JsonDocument.Parse(text);
                        c.That("live file: a row the writer just committed is read", d.RootElement.GetProperty("latest").GetProperty("cpuPct").GetDouble() == 77.7, text.Length > 300 ? text[..300] : text);
                        c.That("live file: server exits when stdin closes", child.Finish() == 0);
                    }
                    c.That("live file: no file created or removed", McpNames(dir) == namesLive, McpNames(dir));
                    c.That("live file: history.db byte-for-byte unchanged", McpHash(Path.Combine(dir, "history.db")) == hashLive);
                }
                SqliteConnection.ClearAllPools();

                // ---- the leak check
                var ipv4 = new Regex(@"(?<![\d.])(?:(?:25[0-5]|2[0-4]\d|1?\d?\d)\.){3}(?:25[0-5]|2[0-4]\d|1?\d?\d)(?![\d.])", RegexOptions.CultureInvariant);
                var ipv6 = new Regex(@"(?i)(?<![0-9a-f:])(?:(?:[0-9a-f]{1,4}:){7}[0-9a-f]{1,4}|(?:[0-9a-f]{1,4}:){1,7}:(?:[0-9a-f]{1,4})?|:(?::[0-9a-f]{1,4}){1,7})(?![0-9a-f:])", RegexOptions.CultureInvariant);
                var keys = new Regex("\"(cmd|command|commandLine|cmdline|title|detail|path|paths|exePath|dataDir|address|addr|remoteAddress|localAddress|host|hostname|ip|url)\"\\s*:", RegexOptions.CultureInvariant);
                var drive = new Regex(@"[A-Za-z]:[\\/]", RegexOptions.CultureInvariant);
                long bytes = outputs.Sum(o => (long)o.text.Length);
                string all = string.Join("\n", outputs.Select(o => o.text));
                // A window title is often the application's own name ("Media Player", "ResourceLens"): such a string is
                // in the output legitimately, as a name or description. The text fields that are meant to carry names are
                // blanked first, so what is left (structure, numbers, enums, times) must hold none of the strings; and a
                // long string (a real title or command line, not a one-word name) must not be in the output anywhere.
                var nameFields = new Regex("\"(name|description|displayName|publisher|executable|app)\":\"(?:[^\"\\\\]|\\\\.)*\"", RegexOptions.CultureInvariant);
                string scrubbed = nameFields.Replace(all, "\"$1\":\"\"");
                var leaked = new List<string>();
                int coincide = 0;
                foreach (string s in secrets)
                {
                    string esc = JsonSerializer.Serialize(s).Trim('"'); // the same text as JSON writes it (backslashes, quotes)
                    bool inAll = all.Contains(s, StringComparison.Ordinal) || all.Contains(esc, StringComparison.Ordinal);
                    bool inScrubbed = scrubbed.Contains(s, StringComparison.Ordinal) || scrubbed.Contains(esc, StringComparison.Ordinal);
                    if (inScrubbed || (inAll && s.Length >= 30)) leaked.Add(s.Length > 40 ? s[..40] + "…" : s);
                    else if (inAll) coincide++;
                }
                c.That("leak: no window title, command line or `strings` text in any output", leaked.Count == 0, $"{leaked.Count}: {string.Join(" | ", leaked.Take(5))}");
                foreach (string canary in new[] { "CANARY-TITLE", "CANARY-CMD", "CANARY-DETAIL", "CANARYUSER", "secret.docx", "secret-project", "--token" })
                    c.That($"leak: canary '{canary}' absent", !all.Contains(canary, StringComparison.OrdinalIgnoreCase));
                c.That("leak: no IPv4 address in any output", !ipv4.IsMatch(all), ipv4.Match(all).Value);
                c.That("leak: no IPv6 address in any output", !ipv6.IsMatch(all), ipv6.Match(all).Value);
                c.That("leak: no field named like a command line, title, path or address", !keys.IsMatch(all), keys.Match(all).Value);
                c.That("leak: no drive path in any output", !drive.IsMatch(all), drive.Match(all).Value);
                c.That("leak: not the data folder, the exe folder or this user's name",
                    !all.Contains(dir, StringComparison.OrdinalIgnoreCase) && !all.Contains(@"\Users\", StringComparison.OrdinalIgnoreCase)
                    && (Environment.UserName.Length < 4 || !all.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase)));
                // the planted rows do reach the output as what they are allowed to be (so a clean result is not an empty one)
                c.That("positive control: the canary application's name is in processes and events", all.Contains("canary-app.exe"));
                sb.AppendLine($"mcp leak check: {outputs.Count} outputs, {bytes} chars, against {secrets.Count} strings " +
                    $"({nStrings} `strings` texts, {nCmd} command lines, {nTitle} titles, {nDetail} details, 4 canary groups); " +
                    $"IPv4/IPv6 patterns: {(ipv4.IsMatch(all) || ipv6.IsMatch(all) ? "FOUND" : "none")}; leaked: {leaked.Count}; " +
                    $"short strings equal to an application or service name (allowed fields): {coincide}");
            }

            // ---- off by default: a data folder with no settings, and one with the switch off
            foreach (bool withFile in new[] { false, true })
            {
                string off = Path.Combine(dir, withFile ? "off-file" : "off-none");
                Directory.CreateDirectory(off);
                if (withFile) File.WriteAllText(Path.Combine(off, "settings.json"), new AppSettings().ToJson().ToString());
                string before = McpNames(off);
                using var child = new McpChild(off);
                var reply = child.Request("initialize", new { protocolVersion = McpServer.LatestProtocol });
                c.That($"disabled ({(withFile ? "switch off" : "no settings file")}): the first request is answered with an error",
                    reply.ValueKind == JsonValueKind.Object && reply.TryGetProperty("error", out var err) && err.GetProperty("code").GetInt32() == -32000 && !reply.TryGetProperty("result", out _));
                c.That($"disabled ({(withFile ? "switch off" : "no settings file")}): exits with {McpServer.ExitDisabled}", child.Finish() == McpServer.ExitDisabled);
                c.That($"disabled ({(withFile ? "switch off" : "no settings file")}): one JSON line on stdout and a clear line on stderr", child.Lines.Count == 1 && child.Stderr.Contains("turned off"), child.Stderr);
                c.That($"disabled ({(withFile ? "switch off" : "no settings file")}): nothing created in the folder", McpNames(off) == before);
            }
        }
        catch (Exception ex) { c.That("no exception", false, ex.ToString()); }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, true); } catch { /* left in %TEMP% */ }
        }
        return c.Done();
    }

    /// <summary>
    /// One enabled session over the copy: handshake, tool list, every tool with defaults and with the widest ranges and
    /// limits, and the refusals. The text of every tool answer is added to <paramref name="outputs"/> for the leak check.
    /// </summary>
    static void RunMcpSession(Checks c, string dir, List<(string, string)> outputs, long now, bool closed)
    {
        using var child = new McpChild(dir);
        var init = child.Request("initialize", new { protocolVersion = McpServer.LatestProtocol, capabilities = new { }, clientInfo = new { name = "selftest", version = "0" } });
        c.That("initialize: protocol version and server info", init.TryGetProperty("result", out var ir)
            && ir.GetProperty("protocolVersion").GetString() == McpServer.LatestProtocol && ir.GetProperty("serverInfo").GetProperty("name").GetString() == "resourcelens"
            && ir.GetProperty("capabilities").TryGetProperty("tools", out _));
        child.Send("{\"jsonrpc\":\"2.0\",\"method\":\"notifications/initialized\"}");
        c.That("ping", child.Request("ping").TryGetProperty("result", out _));
        c.That("initialize: an older protocol the server speaks is echoed",
            child.Request("initialize", new { protocolVersion = "2024-11-05" }).GetProperty("result").GetProperty("protocolVersion").GetString() == "2024-11-05");
        c.That("initialize: an unknown protocol gets the server's own",
            child.Request("initialize", new { protocolVersion = "1999-01-01" }).GetProperty("result").GetProperty("protocolVersion").GetString() == McpServer.LatestProtocol);

        var list = child.Request("tools/list");
        var tools = list.GetProperty("result").GetProperty("tools").EnumerateArray().ToList();
        var names = tools.Select(t => t.GetProperty("name").GetString()!).ToList();
        c.That("tools/list: exactly the six tools", names.Count == 6 && names.OrderBy(n => n).SequenceEqual(new[] { "events", "history", "overview", "processes", "services", "startup" }), string.Join(",", names));
        c.That("tools/list: every tool has an object schema that refuses extra arguments and says it only reads",
            tools.All(t => t.GetProperty("inputSchema").GetProperty("type").GetString() == "object"
                && t.GetProperty("inputSchema").GetProperty("additionalProperties").ValueKind == JsonValueKind.False
                && t.GetProperty("annotations").GetProperty("readOnlyHint").GetBoolean() && !t.GetProperty("annotations").GetProperty("destructiveHint").GetBoolean()));
        c.That("tools/list: every numeric argument is bounded",
            tools.All(t => t.GetProperty("inputSchema").GetProperty("properties").EnumerateObject()
                .Where(p => p.Value.GetProperty("type").GetString() == "integer").All(p => p.Value.TryGetProperty("minimum", out _) && p.Value.TryGetProperty("maximum", out _))));

        string Run(string label, string tool, object args, bool expectOk = true)
        {
            var r = child.CallTool(tool, args);
            if (r.ValueKind != JsonValueKind.Object || !r.TryGetProperty("result", out var res)) { c.That($"{label}: a result", false, r.ToString()); return ""; }
            bool isErr = res.GetProperty("isError").GetBoolean();
            string text = res.GetProperty("content")[0].GetProperty("text").GetString() ?? "";
            c.That($"{label}: {(expectOk ? "answers" : "refuses")}", isErr != expectOk, text.Length > 200 ? text[..200] : text);
            if (expectOk)
            {
                try { using var _ = JsonDocument.Parse(text); } catch (JsonException) { c.That($"{label}: the answer is JSON", false); }
                outputs.Add((label, text));
            }
            return text;
        }

        long week = 7L * 24 * 3600 * 1000;
        string wide = $"{{\"lastHours\":744}}";
        foreach (string tool in new[] { "overview", "processes", "history", "events", "services", "startup" })
        {
            Run($"{tool}: defaults", tool, new { });
            if (tool is not ("services" or "startup")) Run($"{tool}: the widest range", tool, new { lastHours = 744 });
        }
        Run("overview: an explicit range", "overview", new { from = DateTimeOffset.FromUnixTimeMilliseconds(now - week).ToString("o"), to = DateTimeOffset.FromUnixTimeMilliseconds(now + 60_000).ToString("o") });
        string proc = Run("processes: the canary application is listed", "processes", new { lastHours = 1, limit = 50 });
        c.That("processes: the planted application, by name only", proc.Contains("canary-app.exe") && proc.Contains("\"avgMemoryMB\":500"), proc.Length > 200 ? proc[..200] : proc);
        foreach (string sort in new[] { "memory", "cpu", "gpu", "disk", "network" }) Run($"processes: sorted by {sort}, 50 rows, 31 days", "processes", new { lastHours = 744, limit = 50, sortBy = sort });
        Run("history: every metric, 200 points, 31 days", "history", new { lastHours = 744, points = 200, metrics = new[] { "cpu", "memory", "disk", "network", "gpu", "temperature", "clock", "power", "fan", "battery" } });
        string ev = Run("events: the planted alert", "events", new { lastHours = 1, limit = 100 });
        c.That("events: the alert shows the application, memory and CPU only", ev.Contains("canary-app.exe") && ev.Contains("\"kindOfProcess\":\"script\"") && ev.Contains("\"cpuPct\":42.5"), ev.Length > 300 ? ev[..300] : ev);
        Run("events: 100 rows, 31 days", "events", new { lastHours = 744, limit = 100 });
        string svc = Run("services: all, 500 rows", "services", new { limit = 500 });
        Run("services: running", "services", new { state = "running", query = "a" });
        Run("startup: enabled only", "startup", new { enabled = "enabled" });
        c.That("services and startup are listings: no field that acts", !svc.Contains("canStart") && !svc.Contains("canStop"));

        // refusals: wrong tool, wrong arguments, ranges beyond the limits
        var unknown = child.CallTool("shutdown", new { });
        c.That("an unknown tool is a protocol error (-32602)", unknown.TryGetProperty("error", out var ue) && ue.GetProperty("code").GetInt32() == -32602);
        Run("history: lastHours 745", "history", new { lastHours = 745 }, expectOk: false);
        Run("history: lastHours 0", "history", new { lastHours = 0 }, expectOk: false);
        Run("history: 201 points", "history", new { points = 201 }, expectOk: false);
        Run("history: an unknown metric", "history", new { metrics = new[] { "titles" } }, expectOk: false);
        Run("processes: 51 rows", "processes", new { limit = 51 }, expectOk: false);
        Run("processes: an unknown sort", "processes", new { sortBy = "path" }, expectOk: false);
        Run("events: 101 rows", "events", new { limit = 101 }, expectOk: false);
        Run("services: 501 rows", "services", new { limit = 501 }, expectOk: false);
        Run("overview: an unknown argument", "overview", new { includeTitles = true }, expectOk: false);
        Run("overview: a range longer than 31 days", "overview", new { from = "2020-01-01T00:00:00Z" }, expectOk: false);
        Run("overview: from after to", "overview", new { from = "2026-12-02T00:00:00Z", to = "2026-12-01T00:00:00Z" }, expectOk: false);
        Run("overview: a date that is not a date", "overview", new { from = "yesterday-ish" }, expectOk: false);
        c.That("an unknown method is -32601", child.Request("resources/list").GetProperty("error").GetProperty("code").GetInt32() == -32601);
        child.Send("{ this is not json");
        string? bad = child.ReadLine();
        c.That("malformed JSON is -32700 with a null id", bad is not null && bad.Contains("-32700") && bad.Contains("\"id\":null"), bad);
        c.That("the server is still answering after the errors", child.Request("ping").TryGetProperty("result", out _));
        c.That("stdin closed: the server exits with 0 by itself", child.Finish() == 0);
        c.That("stdout held protocol JSON only", child.Lines.All(l => { try { using var d = JsonDocument.Parse(l); return d.RootElement.GetProperty("jsonrpc").GetString() == "2.0"; } catch { return false; } }));
    }
}
