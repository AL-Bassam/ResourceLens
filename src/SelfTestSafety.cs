using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;

namespace ResourceLens;

/// <summary>
/// The parts of `--selftest` / `--selftest-admin` that cover the safety work: validation of what the page and other
/// programs can send, the elevated helper's refusals, the pause states, and the backup before a schema change.
/// The unelevated checks act on nothing: every helper call is either refused by its text checks, stopped by the
/// missing elevation, or a dry run; services named here are only looked at; the database is a synthetic one in a
/// temporary folder.
/// </summary>
internal static partial class SelfTest
{
    /// <summary>A service name that passes the text check and does not exist: safe to "stop" even when elevated.</summary>
    const string NoSuchService = "ResourceLensSelfTestNoSuchService";

    sealed class Checks(StringBuilder sb, string group)
    {
        public bool Ok = true;
        int _passed;

        public void That(string what, bool condition, string? detail = null)
        {
            if (condition) { _passed++; return; }
            Ok = false;
            sb.AppendLine($"  FAIL {group}: {what}{(detail is null ? "" : " — " + detail)}");
        }

        public void Code(string what, int got, params int[] want) => That(what, want.Contains(got), $"got {got}, expected {string.Join(" or ", want)}");

        public bool Done(string? note = null)
        {
            sb.AppendLine($"{group}: {(Ok ? "ok" : "FAIL")} ({_passed} checks passed){(note is null ? "" : "; " + note)}");
            return Ok;
        }
    }

    /// <summary>Starts this exe in helper mode WITHOUT asking for elevation (it inherits this process's rights).</summary>
    static int HelperChild(params string[] request)
    {
        var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add(ElevatedHelper.Switch);
        foreach (var a in request) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi)!;
        if (!p.WaitForExit(70_000)) { try { p.Kill(); } catch { } return int.MinValue; }
        return p.ExitCode;
    }

    /// <summary>As <see cref="HelperChild"/>, but through ShellExecuteEx like <see cref="ElevatedClient"/> (no "runas" verb).</summary>
    static int ShellChild(params string[] request)
    {
        var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
        psi.ArgumentList.Add(ElevatedHelper.Switch);
        foreach (var a in request) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi);
        if (p is null) return int.MinValue + 1;
        if (!p.WaitForExit(70_000)) { try { p.Kill(); } catch { } return int.MinValue; }
        return p.ExitCode;
    }

    static int Dry(params string[] request) => ElevatedHelper.Execute(request, dryRun: true, requireElevation: false);

    static string J(object? o) => System.Text.Json.JsonSerializer.Serialize(o);

    // ---------------- what the page (or a file) can hand in ----------------

    static bool CheckInputs(StringBuilder sb)
    {
        var c = new Checks(sb, "inputs");

        // the window: only the app's own pages
        c.That("own page", MainForm.IsOwnPage($"https://{MainForm.Host}/index.html"));
        c.That("the page's host is under a reserved domain", MainForm.Host.EndsWith(".example", StringComparison.Ordinal));
        c.That("the old host is not the page's any more", !MainForm.IsOwnPage("https://resourcelens.app/index.html"));
        c.That("own page, other case", MainForm.IsOwnPage("https://RESOURCELENS.EXAMPLE/app.js"));
        foreach (var uri in new[] { "http://resourcelens.example/", "https://resourcelens.example.com/", "https://example.com/?resourcelens.example",
                     "https://example.com/#https://resourcelens.example/", "https://user@resourcelens.example/", "https://resourcelens.example:8443/",
                     "https://resourcelens.example.", "about:blank", "about:srcdoc", "data:text/html,x", "file:///C:/x.html", "javascript:alert(1)",
                     "blob:https://resourcelens.example/1", "edge://settings", "ms-settings:", "//resourcelens.example/", "index.html", "",
                     "https://resourcelens.app/", "https://resourcelens.example.app/" })
            c.That("foreign address refused: " + uri, !MainForm.IsOwnPage(uri));
        c.That("null address refused", !MainForm.IsOwnPage(null));
        // The page reaches its own files by relative address only: no embedded UI file names the host (old or new).
        var uiFiles = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceNames().Where(n => n.StartsWith("ui/", StringComparison.Ordinal)).ToList();
        var naming = uiFiles.Where(n =>
        {
            using var s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream(n);
            if (s is null || !(n.EndsWith(".js") || n.EndsWith(".html") || n.EndsWith(".css"))) return false;
            string text = new StreamReader(s).ReadToEnd();
            return text.Contains("resourcelens.app", StringComparison.OrdinalIgnoreCase) || text.Contains(MainForm.Host, StringComparison.OrdinalIgnoreCase);
        }).ToList();
        c.That($"no UI file names the page's host ({uiFiles.Count} embedded files)", uiFiles.Count > 10 && naming.Count == 0, string.Join(", ", naming));

        // file paths handed back by the page
        c.That("local path", IconUtil.IsLocalFile(@"C:\Windows\explorer.exe"));
        foreach (var path in new[] { @"\\server\share\a.exe", @"\\?\C:\Windows\explorer.exe", @"\\.\C:\x", @"C:a.exe", "C:/Windows/explorer.exe",
                     "C:\\a\"b.exe", @"C:\a.exe:stream", @"..\a.exe", "a.exe", "C:\\a\nb.exe", "" })
            c.That("path refused: " + path.Replace("\n", "\\n"), !IconUtil.IsLocalFile(path));
        c.That("null path refused", !IconUtil.IsLocalFile(null));
        c.That("no icon for a share", IconUtil.Png(@"\\127.0.0.1\nope\a.exe") is null);

        // process priority: a closed list, and never the system's own processes
        c.That("priority 'realtime' refused", J(ProcessControl.SetPriority(Environment.ProcessId, "realtime")).Contains("\"error\":\"invalid\""));
        c.That("priority '' refused", J(ProcessControl.SetPriority(Environment.ProcessId, "")).Contains("\"error\":\"invalid\""));
        c.That("priority of System refused", J(ProcessControl.SetPriority(4, "idle")).Contains("\"error\":\"critical\""));

        // service control as the page calls it (none of these can reach a prompt or a service)
        c.That("service action 'pause' refused", J(ServicesInfo.Control("Spooler", "pause")).Contains("\"error\":\"invalid\""));
        c.That("service name with a slash refused", J(ServicesInfo.Control("a/b", "stop")).Contains("\"error\":\"invalid\""));
        c.That("service name with a quote refused", J(ServicesInfo.Control("a\"b", "start")).Contains("\"error\":\"invalid\""));
        long logBefore = AuditLength();
        c.That("missing service reported", J(ServicesInfo.Control(NoSuchService, "stop")).Contains("\"error\":\"not-found\""));
        if (Directory.Exists(AppSettings.DataDir)) c.That("refusal noted in elevated.log", AuditLength() > logBefore);

        // settings: the list of apps whose titles are never recorded
        c.That("exe name from a path", AppSettings.ExeName(@"C:\Apps\KeePass.exe") == "KeePass.exe");
        c.That("exe name without extension", AppSettings.ExeName(" keepass ") == "keepass.exe");
        c.That("exe name: nothing", AppSettings.ExeName("  ") is null && AppSettings.ExeName(null) is null);
        c.That("exe name: invalid characters", AppSettings.ExeName("a<b>.exe") is null && AppSettings.ExeName("a\tb") is null);
        var s = new AppSettings { TitleExcludedApps = new() { "KeePass.exe", "keepass", @"D:\x\Bank.exe", "", "a|b", null! } };
        s.Normalize();
        c.That("exclusion list cleaned", s.TitleExcludedApps.Count == 2 && s.TitleExcludedApps[0] == "KeePass.exe" && s.TitleExcludedApps[1] == "Bank.exe",
            string.Join(",", s.TitleExcludedApps));
        s.TitleExcludedApps = Enumerable.Range(0, 500).Select(i => $"app{i}.exe").ToList();
        s.Normalize();
        c.That("exclusion list bounded", s.TitleExcludedApps.Count == AppSettings.MaxTitleExcludedApps);

        // ACPI: automatic means "off with a battery"
        bool battery = Native.HasBattery();
        c.That("acpi automatic rule", Sensors.AcpiWanted(null) == !battery && Sensors.AcpiWanted(true) && !Sensors.AcpiWanted(false));
        return c.Done($"battery={battery}, acpi thermal zone by default: {(Sensors.AcpiWanted(null) ? "read" : "not read")}");
    }

    static long AuditLength()
    {
        try { var f = new FileInfo(Path.Combine(AppSettings.DataDir, "elevated.log")); return f.Exists ? f.Length : 0; }
        catch { return 0; }
    }

    // ---------------- pause recording ----------------

    static bool CheckPause(StringBuilder sb)
    {
        var c = new Checks(sb, "pause");
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var s = new AppSettings();
        int epoch = RecordingPause.Epoch;
        c.That("recording by default", !RecordingPause.State(s).Paused && !RecordingPause.IsPaused(s, now));

        c.That("15m accepted", RecordingPause.Apply(s, "15m"));
        var st = RecordingPause.State(s);
        c.That("15m state", st is { Paused: true, Mode: "timed" } && Math.Abs((st.Until ?? 0) - now - 900_000) < 5_000, J(st));
        c.That("15m over after 15 minutes", !RecordingPause.IsPaused(s, now + 901_000) && RecordingPause.IsPaused(s, now + 800_000));

        RecordingPause.Apply(s, "1h");
        st = RecordingPause.State(s);
        c.That("1h state", st is { Paused: true, Mode: "timed" } && Math.Abs((st.Until ?? 0) - now - 3_600_000) < 5_000, J(st));
        var saved = AppSettings.FromJson(s.ToJson());
        c.That("timed pause survives save and load", saved.PausedUntil == s.PausedUntil);

        RecordingPause.Apply(s, "manual");
        c.That("manual state", RecordingPause.State(s) is { Paused: true, Mode: "manual", Until: null } && s.PausedUntil == -1);
        c.That("manual pause survives save and load", AppSettings.FromJson(s.ToJson()).PausedUntil == -1);
        c.That("manual pause does not run out", RecordingPause.IsPaused(s, now + 400L * 86_400_000));

        RecordingPause.Apply(s, "restart");
        c.That("until-restart state", RecordingPause.State(s) is { Paused: true, Mode: "restart" } && s.PausedUntil == 0);
        c.That("until-restart is not stored", AppSettings.FromJson(s.ToJson()).PausedUntil == 0);
        c.That("until-restart is handed to a successor", RecordingPause.CarryOverArgument.Trim() == RecordingPause.CarryOverSwitch);

        RecordingPause.Apply(s, "resume");
        c.That("resumed", !RecordingPause.State(s).Paused && RecordingPause.CarryOverArgument == "");
        c.That("unknown mode refused", !RecordingPause.Apply(s, "forever") && !RecordingPause.Apply(s, "") && !RecordingPause.State(s).Paused);
        c.That("every change is counted", RecordingPause.Epoch == epoch + 5);

        // a stored value can never switch recording off for longer than the longest pause offered
        s.PausedUntil = now + 30L * 86_400_000; s.Normalize();
        c.That("far-future value clamped to one hour", s.PausedUntil > now && s.PausedUntil <= DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + RecordingPause.LongestTimedMs);
        s.PausedUntil = now - 1; s.Normalize();
        c.That("past value means recording", s.PausedUntil == 0);
        s.PausedUntil = -7; s.Normalize();
        c.That("damaged value means recording", s.PausedUntil == 0);
        return c.Done();
    }

    // ---------------- the elevated helper, without elevation ----------------

    static bool CheckHelper(StringBuilder sb)
    {
        var c = new Checks(sb, "elevated helper");
        bool admin = Native.IsUserAnAdmin();

        // As a real process, exactly as another program could start it. Unelevated it must do nothing at all;
        // should this test itself run elevated, the only target that gets past the text checks does not exist.
        c.Code("child: no operation", HelperChild(), ElevatedHelper.UnknownOp);
        c.Code("child: unknown operation", HelperChild("shell.run", "cmd.exe"), ElevatedHelper.UnknownOp);
        c.Code("child: operation names are exact", HelperChild("SERVICE.STOP", NoSuchService), ElevatedHelper.UnknownOp);
        c.Code("child: missing argument", HelperChild("service.stop"), ElevatedHelper.BadArgument);
        c.Code("child: extra argument", HelperChild("service.stop", NoSuchService, "x"), ElevatedHelper.BadArgument);
        c.Code("child: empty argument", HelperChild("service.stop", ""), ElevatedHelper.BadArgument);
        c.Code("child: slash in a service name", HelperChild("service.stop", "a/b"), ElevatedHelper.BadArgument);
        c.Code("child: quote in a service name", HelperChild("service.stop", "a\"b"), ElevatedHelper.BadArgument);
        c.Code("child: path as a service name", HelperChild("service.start", @"..\..\x"), ElevatedHelper.BadArgument);
        c.Code("child: wildcard as a service name", HelperChild("service.stop", "*"), ElevatedHelper.BadArgument);
        c.Code("child: argument for an operation that takes none", HelperChild("autostart.unregister", "x"), ElevatedHelper.BadArgument);
        c.Code("child: the logon task cannot be created any more", HelperChild("autostart.register"), ElevatedHelper.UnknownOp);
        c.Code("child: nothing is looked at without elevation", HelperChild("service.stop", NoSuchService), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);
        // Started the way ElevatedClient starts it (ShellExecuteEx with ArgumentList), only without the "runas" verb:
        // the request must arrive whole, including an argument with a space.
        c.Code("shell-started child gets its arguments", ShellChild("service.stop", NoSuchService), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);
        // (split at the space, this would be two arguments and the answer 11)
        c.Code("shell-started child: a space stays inside its argument", ShellChild("service.stop", "a b"), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);

        // The same code path in this process.
        c.Code("text checks come before the elevation check", ElevatedHelper.Execute(["nope"], dryRun: false, requireElevation: true), ElevatedHelper.UnknownOp);
        c.Code("acting needs elevation", ElevatedHelper.Execute(["service.stop", NoSuchService], dryRun: false, requireElevation: true), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);
        c.Code("513-character argument", Dry("service.stop", new string('a', 513)), ElevatedHelper.BadArgument);
        c.Code("257-character service name", Dry("service.stop", new string('a', 257)), ElevatedHelper.BadArgument);
        c.Code("control character", Dry("service.stop", "a\nb"), ElevatedHelper.BadArgument);
        c.Code("empty request", Dry(), ElevatedHelper.UnknownOp);
        c.That("known operations", ElevatedHelper.IsKnown("service.start") && ElevatedHelper.IsKnown("service.stop") && ElevatedHelper.IsKnown("service.restart")
            && ElevatedHelper.IsKnown("autostart.unregister") && !ElevatedHelper.IsKnown("autostart.register") && !ElevatedHelper.IsKnown("service.delete"));

        // An elevated start: what it refuses on its command line (decided before anything else in Main).
        foreach (var (args, refused) in new (string[], string?)[]
                 {
                     (["--check=C:\\x\\report.txt"], "--check"), (["--background", "--check-size=1280x800"], "--check-size"), (["--shots"], "--shots"),
                     (["--startup-trace=C:\\Windows\\x.txt"], "--startup-trace"), (["--selftest"], "--selftest"), (["--bench"], "--bench"),
                     (["--probe-sensors", "--acpi=on"], "--probe-sensors"), (["--acpi=off"], "--acpi"), (["--devserver"], "--devserver"),
                     (["--CHECK=x"], "--check"),
                     (["--selftest-admin", "--test-service=wmiApSrv"], null), (["--background"], null), (["--background", "--wait-previous", RecordingPause.CarryOverSwitch], null),
                     (["--exit"], null), (["--uninstall", "--quiet"], null), (["--restarted"], null), ([], null),
                 })
            c.That($"elevated start: [{string.Join(' ', args)}] -> {refused ?? "accepted"}", ElevatedStart.RefusedSwitch(args) == refused);

        // The elevated report write: a new file exactly where it was meant to be, never through a link.
        string wdir = Path.Combine(Path.GetTempPath(), "rl-selftest-write-" + Guid.NewGuid().ToString("N")[..8]);
        try
        {
            Directory.CreateDirectory(Path.Combine(wdir, "real"));
            string target = Path.Combine(wdir, "report.txt");
            File.WriteAllText(target, "left by someone else");
            c.That("report write: replaces what was there", ElevatedStart.WriteNewFile(target, "new") && File.ReadAllText(target) == "new");
            // a junction (no privilege needed to make one) that would send the write elsewhere
            string junction = Path.Combine(wdir, "via");
            using (var mk = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"))
            {
                ArgumentList = { "/d", "/c", "mklink", "/J", junction, Path.Combine(wdir, "real") }, CreateNoWindow = true, UseShellExecute = false,
                RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = Path.GetTempPath(),
            }))
                mk?.WaitForExit(10_000);
            if (Directory.Exists(junction))
            {
                bool written = ElevatedStart.WriteNewFile(Path.Combine(junction, "report.txt"), "x");
                c.That("report write: refused through a junction, nothing left behind", !written && !File.Exists(Path.Combine(wdir, "real", "report.txt")));
            }
            else sb.AppendLine("  report write through a junction: not tested (the junction could not be made)");
        }
        catch (Exception ex) { c.That("report write: no exception", false, ex.Message); }
        finally
        {
            // a file deleted through its handle disappears a moment later: try again once
            for (int i = 0; i < 2 && Directory.Exists(wdir); i++)
                try { Directory.Delete(wdir, true); } catch { Thread.Sleep(300); }
        }

        // The elevated logon task 1.4.x left: whose it is and what it runs, read from its definition; anything unclear
        // is not ours.
        string me = System.Security.Principal.WindowsIdentity.GetCurrent().User!.Value;
        static string TaskXml(params string[] ids) => "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task><Principals>"
            + string.Concat(ids.Select((id, i) => $"<Principal id=\"P{i}\"><UserId>{id}</UserId><RunLevel>HighestAvailable</RunLevel></Principal>"))
            + "</Principals></Task>";
        static string Legacy(string user, string actions) => "<?xml version=\"1.0\" encoding=\"UTF-16\"?><Task><Principals><Principal id=\"Author\"><UserId>"
            + user + "</UserId><RunLevel>HighestAvailable</RunLevel></Principal></Principals><Actions Context=\"Author\">" + actions + "</Actions></Task>";
        string exec = @"<Exec><Command>C:\Users\u\AppData\Local\Programs\ResourceLens\ResourceLens.exe</Command><Arguments>--background</Arguments></Exec>";
        c.That("old task: this account, running ResourceLens.exe", Autostart.IsLegacyTask(Legacy(me, exec)));
        c.That("old task: a quoted command", Autostart.IsLegacyTask(Legacy(me, "<Exec><Command>\"C:\\x y\\resourcelens.EXE\"</Command></Exec>")));
        c.That("old task: another program is not ours", !Autostart.IsLegacyTask(Legacy(me, @"<Exec><Command>C:\Tools\other.exe</Command></Exec>")));
        c.That("old task: a look-alike name is not ours", !Autostart.IsLegacyTask(Legacy(me, @"<Exec><Command>C:\x\ResourceLens.exe.bat</Command></Exec>"))
            && !Autostart.IsLegacyTask(Legacy(me, @"<Exec><Command>C:\x\NotResourceLens.exe</Command></Exec>")));
        c.That("old task: two actions are not ours", !Autostart.IsLegacyTask(Legacy(me, exec + exec)));
        c.That("old task: a COM action is not ours", !Autostart.IsLegacyTask(Legacy(me, exec + "<ComHandler><ClassId>{00000000-0000-0000-0000-000000000000}</ClassId></ComHandler>")));
        c.That("old task: another account's is not ours", !Autostart.IsLegacyTask(Legacy("S-1-5-18", exec)));
        c.That("old task: no action is not ours", !Autostart.IsLegacyTask(Legacy(me, "")));

        // This PC's task, read-only, and the removal only as far as its dry run (validation, nothing deleted).
        var found = Autostart.FindLegacyTask();
        c.Code("old task: the removal's dry run", Dry("autostart.unregister"), !ElevatedHelper.IsDesktopUser() ? ElevatedHelper.OtherUser : found == Autostart.Legacy.NotOurs ? ElevatedHelper.Protected : ElevatedHelper.Ok);
        sb.AppendLine($"  old elevated logon task on this PC: {found switch { Autostart.Legacy.Ours => "present, this account's 1.4.x task (left as it is)", Autostart.Legacy.NotOurs => "a task of that name that is not this account's 1.4.x task (left as it is)", _ => "none" }}");
        c.That("logon task: this account's SID is ours", Autostart.PrincipalIsCurrentUser(TaskXml(me)));
        c.That("logon task: this account's name is ours", Autostart.PrincipalIsCurrentUser(TaskXml($"{Environment.UserDomainName}\\{Environment.UserName}")));
        c.That("logon task: SYSTEM is not ours", !Autostart.PrincipalIsCurrentUser(TaskXml("S-1-5-18")));
        c.That("logon task: another account is not ours", !Autostart.PrincipalIsCurrentUser(TaskXml("S-1-5-21-1-2-3-1001")));
        c.That("logon task: two principals are not ours", !Autostart.PrincipalIsCurrentUser(TaskXml(me, "S-1-5-18")));
        c.That("logon task: an unknown name is not ours", !Autostart.PrincipalIsCurrentUser(TaskXml("ResourceLensNoSuchAccount\\nobody")));
        c.That("logon task: no principal is not ours", !Autostart.PrincipalIsCurrentUser("<Task><Principals></Principals></Task>") && !Autostart.PrincipalIsCurrentUser(""));

        // Dry runs against this PC's services: validated to the end, never acted on.
        c.Code("missing service", Dry("service.stop", NoSuchService), ElevatedHelper.Gone);
        c.Code("stop RpcSs", Dry("service.stop", "RpcSs"), ElevatedHelper.Protected);
        c.Code("stop rpcss (other case)", Dry("service.stop", "rpcss"), ElevatedHelper.Protected);
        c.Code("restart RpcSs", Dry("service.restart", "RpcSs"), ElevatedHelper.Protected);
        c.Code("stop EventLog", Dry("service.stop", "EventLog"), ElevatedHelper.Protected);
        c.Code("stop the firewall (mpssvc)", Dry("service.stop", "mpssvc"), ElevatedHelper.Protected);
        c.Code("restart the firewall engine (BFE)", Dry("service.restart", "BFE"), ElevatedHelper.Protected);
        c.Code("stop Defender", Dry("service.stop", "WinDefend"), ElevatedHelper.Protected, ElevatedHelper.Gone);
        c.Code("start RemoteRegistry", Dry("service.start", "RemoteRegistry"), ElevatedHelper.Protected, ElevatedHelper.Gone);

        int total = 0, startOk = 0, stopOk = 0, perUser = 0, deferred = 0;
        var odd = new List<string>();
        foreach (var s in ServiceOps.Enumerate() ?? new())
        {
            total++;
            if (!ServicePolicy.NameLooksValid(s.Name)) { odd.Add($"{s.Name}: name not accepted"); continue; }
            int a = Dry("service.start", s.Name), b = Dry("service.stop", s.Name);
            if (a == ElevatedHelper.Ok) startOk++;
            if (b == ElevatedHelper.Ok) { stopOk++; if (ServiceOps.Host(s.Pid).Deferred) deferred++; }
            bool expected = a is ElevatedHelper.Ok or ElevatedHelper.Protected or ElevatedHelper.Gone && b is ElevatedHelper.Ok or ElevatedHelper.Protected or ElevatedHelper.Gone;
            if (!expected) odd.Add($"{s.Name}: start {a}, stop {b}");
            if ((s.Type & 0xC0) != 0)
            {
                perUser++;
                if (a != ElevatedHelper.Protected || b != ElevatedHelper.Protected) odd.Add($"{s.Name}: per-user service not refused ({a}, {b})");
            }
        }
        c.That("the service list can be read", total > 20, $"{total} services");
        c.That("every service gets a verdict", odd.Count == 0, string.Join("; ", odd.Take(6)));

        // The policy itself, on made-up services.
        const uint win32Own = 0x10, running = 4, stopped = 1, acceptStop = 1;
        const string svchost = @"C:\Windows\System32\svchost.exe";
        ServiceVerdict V(string name, uint type = win32Own, uint state = running, uint accepted = acceptStop, int startType = 3, int? prot = 0, ServiceHost? host = null)
            => ServicePolicy.Evaluate(name, type, state, accepted, startType, prot, host ?? new ServiceHost(1234, svchost));
        c.That("ordinary service", V("Ordinary") is { CanStart: true, CanStop: true });
        c.That("shared-process service", V("Ordinary", type: 0x20) is { CanStart: true, CanStop: true });
        c.That("per-user template", V("Ordinary", type: 0x60) is { StartRefusal: "per-user", StopRefusal: "per-user" });
        c.That("per-user instance", V("Ordinary_1a2b3", type: 0xE0) is { StartRefusal: "per-user", StopRefusal: "per-user" });
        c.That("kernel driver", V("Ordinary", type: 0x01) is { StartRefusal: "not-win32", StopRefusal: "not-win32" });
        c.That("file-system driver", V("Ordinary", type: 0x02) is { StartRefusal: "not-win32", StopRefusal: "not-win32" });
        c.That("disabled service", V("Ordinary", state: stopped, startType: 4) is { StartRefusal: "disabled", CanStop: true });
        c.That("remote access service", V("RemoteRegistry", state: stopped) is { StartRefusal: "exposes", CanStop: true });
        c.That("protected process", V("Ordinary", prot: 3) is { CanStart: true, StopRefusal: "protected" });
        c.That("protection unknown", V("Ordinary", prot: null) is { StopRefusal: "protected" });
        c.That("critical service", V("DcomLaunch") is { CanStart: true, StopRefusal: "critical" });
        c.That("security service", V("mpssvc") is { CanStart: true, StopRefusal: "security" });
        c.That("service inside lsass", V("Ordinary", host: new(700, @"C:\Windows\System32\lsass.exe")) is { StopRefusal: "critical" });
        c.That("host unreadable where the action is taken: refused", V("Ordinary", host: new(1234, null)) is { CanStart: true, StopRefusal: "unverified" });
        c.That("host unreadable without rights: left to the helper", V("Ordinary", host: new(1234, null, Deferred: true)) is { CanStop: true });
        c.That("lsass behind an unreadable host is still caught by the helper", V("Ordinary", host: new(700, null)) is { StopRefusal: "unverified" });
        c.That("not running: no host needed", V("Ordinary", state: stopped, host: new(0, null)) is { CanStart: true, CanStop: true });
        c.That("Security Center product", V("AcmeAvService", host: new(900, @"C:\Program Files\Acme AV\avsvc.exe", SecurityProduct: true)) is { CanStart: true, StopRefusal: "security" });
        foreach (var name in new[] { "BDESVC", "TBS", "IKEEXT", "PolicyAgent" })
            c.That($"security service {name}", V(name) is { StopRefusal: "security" });
        foreach (var name in new[] { "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS", "DoSvc", "InstallService", "msiserver", "VSS", "swprv", "wbengine", "SDRSVC", "fhsvc", "W32Time" })
            c.That($"servicing service {name}", V(name) is { CanStart: true, StopRefusal: "servicing" });
        foreach (var name in new[] { "WebClient", "upnphost", "SSDPSRV", "FDResPub", "fdPHost", "RasAuto", "SNMP", "SNMPTrap", "LanmanServer",
                     "TeamViewer", "TeamViewer15", "AnyDesk", "ScreenConnect Client (1a2b3c)", "Mesh Agent", "NinjaRMMAgent", "chromoting" })
            c.That($"exposing service {name}", V(name, state: stopped) is { StartRefusal: "exposes", CanStop: true });
        foreach (var name in new[] { "Spooler", "iphlpsvc", "LanmanServer" })
            c.That($"stopping {name} stays possible (it exposes less)", V(name) is { CanStop: true });

        // Which product folders count: a registered product's own folder, never a shared one.
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        string[] products = { Path.Combine(pf, "Acme AV", "avui.exe"), Path.Combine(win, "System32", "acmehook.exe"), Path.Combine(pf, "loose.exe") };
        c.That("product: the registered exe", SecurityProducts.Matches(Path.Combine(pf, "Acme AV", "avui.exe"), products));
        c.That("product: beside it in its own folder", SecurityProducts.Matches(Path.Combine(pf, "Acme AV", "avsvc.exe"), products));
        c.That("product: not every exe in System32", !SecurityProducts.Matches(Path.Combine(win, "System32", "svchost.exe"), products));
        c.That("product: not every exe in Program Files", !SecurityProducts.Matches(Path.Combine(pf, "other.exe"), products));
        c.That("product: another folder", !SecurityProducts.Matches(Path.Combine(pf, "Acme AVX", "avsvc.exe"), products));
        c.That("product path: known folders only", SecurityProducts.Expand("%ProgramFiles%\\Acme\\a.exe") == Path.Combine(pf, "Acme", "a.exe")
            && SecurityProducts.Expand("windowsdefender://") is null && SecurityProducts.Expand("%USERPROFILE%\\a.exe") is null
            && SecurityProducts.Expand("a.exe") is null && SecurityProducts.Expand(null) is null);
        c.That("service that takes no stop", V("Ordinary", accepted: 0) is { StopRefusal: "not-stoppable" });
        c.That("a restart needs both", V("mpssvc").Refusal(ServiceAction.Restart) == "security" && V("RemoteRegistry").Refusal(ServiceAction.Restart) == "exposes"
            && V("Ordinary").Refusal(ServiceAction.Restart) is null);
        foreach (var name in new[] { "Spooler", "Wlan Svc", "a.b-c_d$e", "CDPUserSvc_1a2b3" })
            c.That("name accepted: " + name, ServicePolicy.NameLooksValid(name));
        foreach (var name in new[] { "", " x", "x ", "a/b", @"a\b", "a\"b", "a*", "a?", "a:b", "a;b", "a|b", "a%b", "a\tb", new string('a', 257) })
            c.That("name refused: " + name.Replace("\t", "\\t"), !ServicePolicy.NameLooksValid(name));
        c.That("null name refused", !ServicePolicy.NameLooksValid(null));

        bool sameUser = ElevatedHelper.IsDesktopUser();
        if (Environment.UserInteractive) c.That("this account is the desktop's user", sameUser);
        return c.Done($"{total} services on this PC: start offered for {startOk}, stop offered for {stopOk} ({deferred} of them decided by the elevated helper, whose host this unelevated process cannot read), {perUser} per-user refused; same desktop user: {sameUser}");
    }

    // ---------------- the elevated helper, elevated (`--selftest-admin`) ----------------

    static bool CheckHelperElevated(StringBuilder sb, string? testService)
    {
        var c = new Checks(sb, "elevated helper (elevated)");
        c.That("this account is the desktop's user", ElevatedHelper.IsDesktopUser());
        c.Code("child: unknown operation", HelperChild("shell.run", "cmd.exe"), ElevatedHelper.UnknownOp);
        c.Code("child: bad service name", HelperChild("service.stop", "a/b"), ElevatedHelper.BadArgument);
        c.Code("child: missing service", HelperChild("service.stop", NoSuchService), ElevatedHelper.Gone);
        // A refusal that only the policy stands behind. The dry run goes first, so the real request is only sent
        // when it is known to be refused.
        foreach (var (op, name) in new[] { ("service.stop", "RpcSs"), ("service.restart", "EventLog"), ("service.stop", "mpssvc") })
        {
            int dry = Dry(op, name);
            c.Code($"dry run: {op} {name}", dry, ElevatedHelper.Protected);
            if (dry == ElevatedHelper.Protected) c.Code($"child: {op} {name}", HelperChild(op, name), ElevatedHelper.Protected);
        }
        c.Code("in-process: missing service", ElevatedClient.Run("service.stop", NoSuchService), ElevatedHelper.Gone);

        // What the helper itself would allow on this PC (dry runs, elevated: every host process readable, or refused).
        int total = 0, startOk = 0, stopOk = 0, unverified = 0;
        foreach (var s in ServiceOps.Enumerate() ?? new())
        {
            if (!ServicePolicy.NameLooksValid(s.Name)) continue;
            total++;
            if (ServiceOps.Run(ServiceAction.Start, s.Name, dryRun: true, out _) == ElevatedHelper.Ok) startOk++;
            int stop = ServiceOps.Run(ServiceAction.Stop, s.Name, dryRun: true, out string? why);
            if (stop == ElevatedHelper.Ok) stopOk++;
            else if (why == "unverified") unverified++;
        }
        sb.AppendLine($"  services, as the elevated helper sees them: {total}; start allowed for {startOk}, stop allowed for {stopOk}, {unverified} refused because the host process could not be identified");

        // The old elevated logon task: nothing creates one any more; its removal is checked as far as the dry run, so a
        // task the user still has is never removed by a test.
        var legacy = Autostart.FindLegacyTask();
        c.Code("child: the logon task cannot be created", HelperChild("autostart.register"), ElevatedHelper.UnknownOp);
        c.Code("dry run: remove the old logon task", Dry("autostart.unregister"), legacy == Autostart.Legacy.NotOurs ? ElevatedHelper.Protected : ElevatedHelper.Ok);
        sb.AppendLine($"  old elevated logon task: {legacy} (left as it is)");

        // A real start / stop, only when a service was named. It is left in the state it was found in.
        if (testService is null)
            sb.AppendLine("  real service control: not exercised (add --test-service=<name>, e.g. --test-service=wmiApSrv)");
        else
        {
            uint? State() => ServiceOps.Enumerate()?.Where(s => string.Equals(s.Name, testService, StringComparison.OrdinalIgnoreCase)).Select(s => (uint?)s.State).FirstOrDefault();
            uint? before = State();
            sb.AppendLine($"  service {testService}: state before = {before?.ToString() ?? "not found"} (1 stopped, 2 start pending, 3 stop pending, 4 running)");
            // Each real request with its time and the state it left, so a slow or stuck service can be told from a fault.
            int HelperChild(string op, string name)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                int code = SelfTest.HelperChild(op, name);
                sb.AppendLine($"    {op}: code {code} in {sw.ElapsedMilliseconds} ms, state now {State()?.ToString() ?? "?"}");
                return code;
            }
            if (before == 4)
            {
                c.Code("restart", HelperChild("service.restart", testService), ElevatedHelper.Ok);
                c.That("running after the restart", State() == 4);
                c.Code("stop", HelperChild("service.stop", testService), ElevatedHelper.Ok);
                c.That("stopped after the stop", State() == 1);
                c.Code("stop again (already stopped)", HelperChild("service.stop", testService), ElevatedHelper.Ok);
                c.Code("start", HelperChild("service.start", testService), ElevatedHelper.Ok);
                c.That("running again", State() == 4);
            }
            else if (before == 1)
            {
                c.Code("start", HelperChild("service.start", testService), ElevatedHelper.Ok);
                c.That("running after the start", State() == 4);
                c.Code("start again (already running)", HelperChild("service.start", testService), ElevatedHelper.Ok);
                c.Code("stop", HelperChild("service.stop", testService), ElevatedHelper.Ok);
                c.That("stopped again", State() == 1);
            }
            else c.That("the named service exists and is either running or stopped", false);
            sb.AppendLine($"  service {testService}: state after = {State()?.ToString() ?? "not found"}");
        }
        return c.Done();
    }

    // ---------------- backup before a schema change ----------------

    static void Sql(SqliteConnection c, string sql)
    {
        using var q = c.CreateCommand();
        q.CommandText = sql;
        q.ExecuteNonQuery();
    }

    static object? Scalar(SqliteConnection c, string sql)
    {
        using var q = c.CreateCommand();
        q.CommandText = sql;
        return q.ExecuteScalar();
    }

    /// <summary>
    /// A synthetic history file in a temporary folder, taken back to older schema versions and upgraded again:
    /// the backup is made only when the schema changes, is a valid stand-alone database of the OLD version, a failed
    /// backup leaves the file untouched, and only the newest copies are kept.
    /// </summary>
    static bool CheckStoreUpgrade(StringBuilder sb)
    {
        var c = new Checks(sb, "schema backup");
        string dir = Path.Combine(Path.GetTempPath(), "rl-selftest-db-" + Guid.NewGuid().ToString("N")[..8]);
        string db = Path.Combine(dir, "history.db");
        string note = "";
        Directory.CreateDirectory(dir);
        try
        {
            using var con = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db, Pooling = false }.ToString());
            con.Open();
            Sql(con, "PRAGMA journal_mode=WAL; PRAGMA synchronous=FULL;");
            int Backups() => Store.Backups(dir).Count;
            long Rows() => Convert.ToInt64(Scalar(con, "SELECT count(*) FROM sys"));
            // An older file, as an older version left it: without the columns added since, with the index dropped since.
            void MakeOld(int version)
            {
                if (version < 5) // battery columns (v5), only where the file has them
                    foreach (var col in Store.BatteryColumns)
                        if (Store.HasColumns(con, new[] { col })) Sql(con, $"ALTER TABLE sys DROP COLUMN {col}");
                if (version == 4) { Sql(con, "DROP INDEX IF EXISTS iproc_iid_ts; PRAGMA user_version=4;"); return; } // 1.4.x after its own upgrade
                if (version < 3)
                    foreach (var col in new[] { "cpu_temp", "cpu_temp_max", "gpu_temp", "gpu_temp_max", "cpu_mhz", "gpu_mhz", "pkg_power", "gpu_power", "gpu_ded", "gpu_shared", "fan_rpm" })
                        Sql(con, $"ALTER TABLE sys DROP COLUMN {col}");
                if (version < 2) Sql(con, "ALTER TABLE sys DROP COLUMN fg_iid; ALTER TABLE sys DROP COLUMN fg_title;");
                Sql(con, "CREATE INDEX IF NOT EXISTS iproc_iid_ts ON iproc(iid, ts); PRAGMA user_version=0;");
            }

            // a new file: created, numbered, nothing to back up
            var r = Store.Upgrade(con, db);
            var st = Store.Inspect(con);
            c.That("new file created at the current version", r is { From: 0, To: Store.SchemaVersion, Backup: null } && st is { Complete: true, Stamped: true, Version: Store.SchemaVersion });
            c.That("no backup for a new file", Backups() == 0);
            Sql(con, "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 20000) INSERT INTO sys(ts, dt, boot, cpu, procs) SELECT i * 5000, 5000, 1, i % 100, 200 FROM n;");
            r = Store.Upgrade(con, db);
            c.That("no backup when nothing changes", r is { Backup: null, Postponed: null } && Backups() == 0);

            // version 1 (cannot be recorded into as it is): no backup -> no change, and a clear stop
            MakeOld(1);
            st = Store.Inspect(con);
            c.That("version 1 recognised", st is { Version: 1, Stamped: false, Complete: false, Recordable: false, NeedsChange: true }, st.ToString());
            string? reason = null;
            try { Store.Upgrade(con, db, () => 0); } catch (StoreUpgradeException ex) { reason = ex.Reason; }
            c.That("full disk: the upgrade is refused", reason == "no-space", reason);
            c.That("full disk: the file is untouched", Store.Inspect(con).Version == 1 && Backups() == 0 && !File.Exists(Path.Combine(dir, "history.backup.tmp")));

            Directory.CreateDirectory(Path.Combine(dir, "history.backup.tmp")); // the copy cannot be written
            reason = null;
            try { Store.Upgrade(con, db); } catch (StoreUpgradeException ex) { reason = ex.Reason; }
            c.That("unwritable target: the upgrade is refused", reason == "write-failed", reason);
            c.That("unwritable target: the file is untouched", Store.Inspect(con).Version == 1 && Backups() == 0 && Rows() == 20000);
            Directory.Delete(Path.Combine(dir, "history.backup.tmp"));

            // the real thing
            var sw = Stopwatch.StartNew();
            r = Store.Upgrade(con, db);
            long ms = sw.ElapsedMilliseconds;
            st = Store.Inspect(con);
            c.That("version 1 upgraded", r is { From: 1, To: Store.SchemaVersion, Postponed: null } && st is { Complete: true, Stamped: true, Version: Store.SchemaVersion } && Rows() == 20000, $"{r} / {st}");
            c.That("backup made", r.Backup is not null && File.Exists(r.Backup) && Backups() == 1);
            if (r.Backup is not null && File.Exists(r.Backup))
            {
                c.That("backup is one file", !File.Exists(r.Backup + "-wal") && !File.Exists(r.Backup + "-shm") && !File.Exists(Path.Combine(dir, "history.backup.tmp")));
                using var b = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = r.Backup, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
                b.Open();
                c.That("backup passes the integrity check", Scalar(b, "PRAGMA quick_check") as string == "ok");
                c.That("backup is the OLD version", Store.Inspect(b) is { Version: 1, Stamped: false });
                c.That("backup has every row", Convert.ToInt64(Scalar(b, "SELECT count(*) FROM sys")) == 20000);
                note = $"{new FileInfo(r.Backup).Length / 1024} KB backup + migration in {ms} ms";
            }

            // version 3 (recordable as it is): a failed backup postpones the change instead of stopping the app
            MakeOld(3);
            c.That("version 3 recognised", Store.Inspect(con) is { Version: 3, Recordable: true, NeedsChange: true });
            r = Store.Upgrade(con, db, () => 0);
            c.That("full disk: postponed, recording goes on", r is { Postponed: "no-space", Backup: null, From: 3, To: 3 } && Store.Inspect(con).Version == 3 && Backups() == 1, r.ToString());
            Thread.Sleep(1100); // backup names carry the time to the second
            r = Store.Upgrade(con, db);
            c.That("version 3 upgraded", r is { From: 3, To: Store.SchemaVersion, Postponed: null } && r.Backup is not null && Store.Inspect(con).Complete && Backups() == 2, r.ToString());

            // version 4 (1.4.x, stamped): recordable without the battery columns; the upgrade adds them after a backup
            Thread.Sleep(1100);
            MakeOld(4);
            c.That("version 4 recognised", Store.Inspect(con) is { Version: 4, Stamped: true, Recordable: true, Complete: false, NeedsChange: true }, Store.Inspect(con).ToString());
            c.That("version 4: no battery columns", !Store.HasColumns(con, Store.BatteryColumns));
            long v4Rows = Rows();
            sw.Restart();
            r = Store.Upgrade(con, db);
            long ms4 = sw.ElapsedMilliseconds;
            c.That("version 4 upgraded to 5", r is { From: 4, To: Store.SchemaVersion, Postponed: null } && r.Backup is not null && Store.Inspect(con) is { Complete: true, Version: Store.SchemaVersion }
                && Store.HasColumns(con, Store.BatteryColumns) && Rows() == v4Rows, r.ToString());
            if (r.Backup is not null && File.Exists(r.Backup))
            {
                using var b = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = r.Backup, Mode = SqliteOpenMode.ReadOnly, Pooling = false }.ToString());
                b.Open();
                c.That("version 4 backup is v4 and whole", Store.Inspect(b) is { Version: 4 } && !Store.HasColumns(b, Store.BatteryColumns)
                    && Convert.ToInt64(Scalar(b, "SELECT count(*) FROM sys")) == v4Rows && Scalar(b, "PRAGMA quick_check") as string == "ok");
                note += $"; v4 -> v5 with backup in {ms4} ms ({v4Rows} rows)";
            }
            SqliteConnection.ClearAllPools();

            // only the newest copies are kept
            for (int i = 0; i < 2; i++)
            {
                Thread.Sleep(1100);
                MakeOld(3);
                Store.Upgrade(con, db);
            }
            var kept = Store.Backups(dir);
            c.That("old backups pruned", kept.Count == Store.KeepBackups && kept.All(k => k.Version == 3), string.Join(", ", kept.Select(k => k.File)));
            c.That("newest first", kept.Count < 2 || string.CompareOrdinal(kept[0].Stamp, kept[1].Stamp) > 0);

            // a migration that fails after the backup was made: the file is exactly as it was (one transaction), the
            // app goes on recording, and a start that fails like this every time does not pile up copies
            Thread.Sleep(1100);
            MakeOld(3);
            Sql(con, "DROP INDEX events_ts; CREATE TABLE events_ts(x);"); // the index the schema wants cannot be created over a table of that name
            r = Store.Upgrade(con, db);
            st = Store.Inspect(con);
            c.That("failed migration: postponed, backup kept", r is { Postponed: "migrate-failed", From: 3, To: 3 } && r.Backup is not null && File.Exists(r.Backup), r.ToString());
            c.That("failed migration: the file is untouched", st is { Version: 3, Stamped: false, Recordable: true } && Rows() == 20000
                && Convert.ToInt64(Scalar(con, "SELECT count(*) FROM sqlite_master WHERE name = 'iproc_iid_ts'")) == 1, st.ToString());
            c.That("failed migration: copies stay bounded", Backups() == Store.KeepBackups);
            Sql(con, "DROP TABLE events_ts;");
            Thread.Sleep(1100);
            r = Store.Upgrade(con, db);
            c.That("upgraded once the obstacle is gone", r is { From: 3, To: Store.SchemaVersion, Postponed: null } && Store.Inspect(con).Complete && Backups() == Store.KeepBackups, r.ToString());
            kept = Store.Backups(dir);

            // deleting a backup by name (the settings page): the name is checked, nothing else can be deleted
            foreach (var name in new[] { "history.db", @"..\history.db", @"..\..\x.db", "history.backup-v3-20260101-000000.db", "history.backup-v3-2026.db", "", @"C:\Windows\win.ini" })
                c.That("delete refused: " + name, !Store.DeleteBackup(dir, name));
            c.That("delete refused: null", !Store.DeleteBackup(dir, null));
            c.That("the history itself is still there", File.Exists(db) && Rows() == 20000);
            if (kept.Count > 0) c.That("delete refused: a valid name with a final line break", !Store.DeleteBackup(dir, kept[0].File + "\n") && File.Exists(Path.Combine(dir, kept[0].File)));
            if (kept.Count > 0) c.That("a backup can be deleted", Store.DeleteBackup(dir, kept[^1].File) && Backups() == kept.Count - 1);

            // names that only look like a backup's: other digits, too many digits. Never listed, never an error.
            string arabicDigits = "history.backup-v\u0663-\u0662\u0660\u0662\u0666\u0661\u0662\u0660\u0669-\u0661\u0664\u0660\u0665\u0660\u0661.db";
            string[] odds = { arabicDigits, "history.backup-v12345-20261209-140501.db", "history.backup-v3-20261209-140501.db.db" };
            foreach (var odd in odds) File.WriteAllText(Path.Combine(dir, odd), "x");
            List<(string File, long Size, int Version, string Stamp)>? listed = null;
            try { listed = Store.Backups(dir); } catch { }
            c.That("look-alike names: the list still works", listed is not null && listed.Count == kept.Count - 1 && listed.All(b => !odds.Contains(b.File)),
                listed is null ? "threw" : $"{listed.Count} listed");
            c.That("look-alike names: never deleted", !Store.DeleteBackup(dir, arabicDigits) && File.Exists(Path.Combine(dir, arabicDigits)));

            // order: by the file's UTC time, not by the local time in the name; and the backup just made is never
            // pruned, even when older copies carry later times (a clock set back, a copy from elsewhere)
            foreach (var b in Store.Backups(dir)) File.Delete(Path.Combine(dir, b.File));
            string early = Path.Combine(dir, "history.backup-v3-20990101-000000.db"), late = Path.Combine(dir, "history.backup-v3-20000101-000000.db");
            File.WriteAllText(early, "a");
            File.WriteAllText(late, "b");
            File.SetLastWriteTimeUtc(early, DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(late, DateTime.UtcNow.AddDays(-1));
            var order = Store.Backups(dir);
            c.That("newest by file time, not by name", order.Count == 2 && order[0].File == Path.GetFileName(late), string.Join(", ", order.Select(b => b.File)));
            File.SetLastWriteTimeUtc(early, DateTime.UtcNow.AddDays(1));
            File.SetLastWriteTimeUtc(late, DateTime.UtcNow.AddDays(2));
            Thread.Sleep(1100);
            MakeOld(3);
            r = Store.Upgrade(con, db);
            var after = Store.Backups(dir);
            c.That("the backup just made is kept", r.Backup is not null && File.Exists(r.Backup) && after.Count == Store.KeepBackups
                && after.Any(b => b.File == Path.GetFileName(r.Backup)) && File.Exists(late) && !File.Exists(early), string.Join(", ", after.Select(b => b.File)));

            // why a backup failed: a damaged history file is its own reason, not "could not write"
            c.That("backup failure: damaged file", Store.BackupFailure(new SqliteException("damaged", 11)) == "corrupt" && Store.BackupFailure(new SqliteException("not a database", 26)) == "corrupt");
            c.That("backup failure: full disk", Store.BackupFailure(new SqliteException("full", 13)) == "no-space");
            c.That("backup failure: anything else", Store.BackupFailure(new SqliteException("io", 10)) == "write-failed" && Store.BackupFailure(new IOException("x")) == "write-failed");
        }
        catch (Exception ex) { c.That("no exception", false, ex.ToString()); }
        finally
        {
            SqliteConnection.ClearAllPools();
            try { Directory.Delete(dir, true); } catch (Exception ex) { sb.AppendLine($"  schema backup: temporary folder not removed ({ex.Message})"); }
        }
        return c.Done(note);
    }
}
