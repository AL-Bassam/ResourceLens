using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace ResourceLens;

/// <summary>
/// Security review 9 in `--selftest` / `--selftest-admin`: the fixes for M1 (the owner rule on every change to a process),
/// M2 (security programs cannot be blocked in the firewall), M3 (startup delete / restore: not elevated, file types, the
/// real Startup folder) and L1 (paths from the system or the user's data are opened only on a local drive).
/// Nothing of the user's is changed: process changes are made only on programs the test starts itself (a refused process
/// is asked with no change at all), no firewall rule is written unelevated, startup checks run on folders the test makes
/// under %TEMP% or are refused before any folder is touched.
/// </summary>
internal static partial class SelfTest
{
    // ---------------- M1 ----------------

    sealed class RefusingOs : ProBalance.IOs
    {
        public int Calls;
        public RulesOs.Result Restrain(uint pid, long created, uint target, out uint orig) { Calls++; orig = RulesOs.NormalClass; return RulesOs.Result.Refused; }
        public RulesOs.Result Restore(uint pid, long created, uint target, uint orig) { Calls++; return RulesOs.Result.Skipped; }
    }

    /// <summary>A session-0 process this unelevated test can open for query (to be refused; nothing is changed on it).</summary>
    static uint SessionZeroPid()
    {
        foreach (var p in Process.GetProcesses())
            using (p)
            {
                if (p.Id <= 4 || p.SessionId != 0) continue;
                IntPtr q = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)p.Id);
                if (q == IntPtr.Zero) continue;
                Native.CloseHandle(q);
                return (uint)p.Id;
            }
        return 0;
    }

    static bool CheckOwnerChanges(StringBuilder sb)
    {
        var c = new Checks(sb, "security 9 M1: owner rule on process changes");
        byte[] me = ProcPolicy.MySid, other = SidBytes("S-1-5-21-1-2-3-1001"), system = SidBytes("S-1-5-18");

        // ---- the decision table
        c.That("table: the critical flag refuses first", ProcPolicy.OwnerDecision(true, true, 1, me, me) == "critical");
        c.That("table: session unknown is refused", ProcPolicy.OwnerDecision(false, false, 1, me, me) == "access-denied");
        c.That("table: session 0 is refused, even with the user's own token", ProcPolicy.OwnerDecision(false, true, 0, me, me) == "session0");
        c.That("table: another user's process", ProcPolicy.OwnerDecision(false, true, 1, other, me) == "not-yours");
        c.That("table: SYSTEM in a user session", ProcPolicy.OwnerDecision(false, true, 1, system, me) == "not-yours");
        c.That("table: owner unreadable", ProcPolicy.OwnerDecision(false, true, 1, null, me) == "access-denied");
        c.That("table: own SID unknown", ProcPolicy.OwnerDecision(false, true, 1, me, Array.Empty<byte>()) == "access-denied");
        c.That("table: the user's own process in a user session passes", ProcPolicy.OwnerDecision(false, true, 1, me, me) is null);

        // ---- ProBalance: a refused process is skipped once, listed as refused, never retried while it lives
        var os = new RefusingOs();
        var pb = new ProBalance(os);
        var cfg = new ProBalanceConfig { Enabled = true };
        long ts = 1_000_000;
        List<RuleEvent>? ev = null;
        for (int i = 0; i < 3; i++)
            pb.Sample(new FeatureSample(ts += 5000, 5000, 95, 0, 0, 1, new[] { new FeatureProc(90, 900, "service.exe", 40, 1 << 20, 8, 0, 0, 0) }, false),
                cfg, _ => false, ref ev);
        c.That("ProBalance: refused process asked once in three busy samples", os.Calls == 1, $"calls {os.Calls}");
        c.That("ProBalance: listed as refused, not as needing administrator", pb.RefusedNames.ContainsKey("service.exe") && !pb.DeniedNames.ContainsKey("service.exe"));
        c.That("ProBalance: nothing recorded as restrained", !pb.Active.Any() && ev is null);

        var children = new List<Process>();
        try
        {
            // ---- on a program this test starts: every change path still works
            var sleeper = ProcTestChild.Sleeper(); children.Add(sleeper);
            uint pid = (uint)sleeper.Id;
            IntPtr sh = sleeper.Handle;
            c.That("cache: own program passes", ProcPolicy.OwnerRefusalCached(sh, pid) is null && ProcPolicy.OwnerRefusalCached(sh, pid) is null);
            c.That("rules: priority on an own program", RulesOs.Apply(pid, 0, RulesOs.BelowNormalClass, null, null, null) == RulesOs.Result.Ok
                && sleeper.PriorityClass == ProcessPriorityClass.BelowNormal);
            c.That("rules: affinity, EcoQoS and I/O priority on an own program", RulesOs.Apply(pid, 0, null, 1UL, true, 1) == RulesOs.Result.Ok);
            c.That("rules: back to normal", RulesOs.Apply(pid, 0, RulesOs.NormalClass, null, false, 2) == RulesOs.Result.Ok);
            c.That("ProBalance: restrain an own program", RulesOs.Restrain(pid, 0, RulesOs.IdleClass, out uint orig) == RulesOs.Result.Ok && orig == RulesOs.NormalClass);
            c.That("ProBalance: restore it", RulesOs.Restore(pid, 0, RulesOs.IdleClass, RulesOs.NormalClass) == RulesOs.Result.Ok);
            c.That("main table: priority on an own program", JsonSerializer.Serialize(ProcessControl.SetPriority((int)pid, "below")).Contains("\"ok\":true"));
            c.That("main table: efficiency mode on and off", JsonSerializer.Serialize(ProcessControl.SetEfficiency((int)pid, true)).Contains("\"ok\":true")
                && JsonSerializer.Serialize(ProcessControl.SetEfficiency((int)pid, false)).Contains("\"ok\":true"));
            c.That("main table: ResourceLens itself is refused", JsonSerializer.Serialize(ProcessControl.SetPriority(Environment.ProcessId, "idle")).Contains("\"error\":\"self\""));
            c.That("main table: PID 4 is refused", JsonSerializer.Serialize(ProcessControl.SetEfficiency(4, true)).Contains("\"error\":\"critical\""));
            c.That("rules: ResourceLens itself is refused", RulesOs.Apply((uint)Environment.ProcessId, 0, null, null, null, null) == RulesOs.Result.Refused);

            // ---- a session-0 process: refused by the owner rule (asked with no change at all), not reported as "needs admin"
            uint p0 = SessionZeroPid();
            if (p0 == 0) sb.AppendLine("  M1: no session-0 process readable here; the live refusal checks were skipped");
            else
            {
                IntPtr q = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, p0);
                try
                {
                    string? a = ProcPolicy.OwnerRefusalCached(q, p0), b = ProcPolicy.OwnerRefusalCached(q, p0);
                    c.That("cache: a session-0 process is refused, the same answer twice", a is "session0" or "critical" && a == b, a);
                }
                finally { Native.CloseHandle(q); }
                c.That("rules: a session-0 process is refused", RulesOs.Apply(p0, 0, null, null, null, null) == RulesOs.Result.Refused);
                // target 1 is no priority class: even an allowed restore would change nothing
                c.That("ProBalance: restoring a session-0 process is refused", RulesOs.Restore(p0, 0, 1, RulesOs.NormalClass) == RulesOs.Result.Refused);
                IntPtr none = ProcessControl.OpenToChange((int)p0, out var refused);
                if (none != IntPtr.Zero) Native.CloseHandle(none);
                string r = JsonSerializer.Serialize(refused);
                c.That("main table: priority / efficiency refuse a session-0 process", none == IntPtr.Zero
                    && (r.Contains("\"session0\"") || r.Contains("\"critical\"") || r.Contains("\"not-yours\"")), r);
            }
        }
        finally { foreach (var p in children) ProcTestChild.Kill(p); }
        return c.Done();
    }

    // ---------------- M2 ----------------

    static bool CheckFirewallSecurity(StringBuilder sb)
    {
        var c = new Checks(sb, "security 9 M2: firewall refuses security programs");
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        string data = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        var products = new List<string> { Path.Combine(pf, "Acme AV", "avsvc.exe") };
        bool Product(string p) => SecurityProducts.Matches(p, products);
        string? Refusal(string path, string? resolved = null) => ModNetFirewall.BlockRefusal(path, resolved, Product);

        foreach (var n in new[] { "MsMpEng.exe", "NisSrv.exe", "MpDefenderCoreService.exe", "MsSense.exe", "SenseIR.exe", "SecurityHealthService.exe",
                     "smartscreen.exe", "Sysmon.exe", "Sysmon64.exe" })
            c.That($"{n} is a security program", ModNetFirewall.IsSecurityName(n) && ModNetFirewall.IsProtected(n));
        c.That("names in any case", ModNetFirewall.IsSecurityName("MSMPENG.EXE") && ModNetFirewall.IsSecurityName("sysmon64.EXE") && ModNetFirewall.IsSecurityName("SmartScreen.exe"));
        c.That("whole names only, not a part", !ModNetFirewall.IsSecurityName("MyMsMpEng.exe") && !ModNetFirewall.IsSecurityName("MsMpEng.exe.exe")
            && !ModNetFirewall.IsSecurityName("Sysmon64.exe.bak") && !ModNetFirewall.IsSecurityName("MsMpEng"));
        c.That("Defender in its platform folder", Refusal(Path.Combine(data, @"Microsoft\Windows Defender\Platform\4.18.1\MsMpEng.exe")) == "security");
        c.That("Defender, path in other case", Refusal(@"C:\PROGRAM FILES\WINDOWS DEFENDER\msmpeng.exe") == "security");
        c.That("Sysmon anywhere", Refusal(@"C:\Tools\Sysinternals\Sysmon64.exe") == "security");
        c.That("another spelling that resolves to Defender", Refusal(@"C:\PROGRA~1\WINDOW~1\MSMPEN~1.EXE", @"C:\Program Files\Windows Defender\MsMpEng.exe") == "security");
        c.That("a registered product's exe", Refusal(Path.Combine(pf, "Acme AV", "avsvc.exe")) == "security");
        c.That("a registered product, other case", Refusal(Path.Combine(pf, "ACME AV", "AVSVC.EXE")) == "security");
        c.That("a registered product through '..'", Refusal(Path.Combine(pf, "Acme AV", "..", "Acme AV", "avsvc.exe")) == "security");
        c.That("beside a registered product", Refusal(Path.Combine(pf, "Acme AV", "avui.exe")) == "security");
        c.That("a folder whose name only starts like the product's", Refusal(Path.Combine(pf, "Acme AVX", "avsvc.exe")) is null);
        c.That("an ordinary program is allowed", Refusal(Path.Combine(pf, "Some App", "app.exe")) is null && Refusal(@"C:\Windows\System32\notepad.exe") is null);
        c.That("Windows' own stay refused as critical", Refusal(@"C:\Windows\System32\svchost.exe") == "critical");

        // ---- the helper decides itself (dry runs: the same code path the helper runs, with nothing written)
        c.Code("dry: MsMpEng.exe is refused (13)", Dry("firewall.block", @"C:\ResourceLensSelfTest\MsMpEng.exe"), ElevatedHelper.Protected);
        c.Code("dry: SenseIR.exe is refused (13)", Dry("firewall.block", @"C:\ResourceLensSelfTest\SenseIR.exe"), ElevatedHelper.Protected);
        c.Code("dry: smartscreen in other case is refused (13)", Dry("firewall.block", @"C:\ResourceLensSelfTest\SMARTSCREEN.EXE"), ElevatedHelper.Protected);
        c.Code("dry: Sysmon64.exe is refused (13)", Dry("firewall.block", @"C:\ResourceLensSelfTest\Sysmon64.exe"), ElevatedHelper.Protected);
        c.Code("dry: a non-security program passes the check (missing: 14)", Dry("firewall.block", NoSuchExe), ElevatedHelper.Gone);
        string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        if (File.Exists(notepad)) c.Code("dry: an existing ordinary program passes", Dry("firewall.block", notepad), ElevatedHelper.Ok);
        return c.Done();
    }

    // ---------------- M3 ----------------

    static bool CheckStartupRestore(StringBuilder sb)
    {
        var c = new Checks(sb, "security 9 M3: startup delete / restore");
        foreach (var n in new[] { "a.lnk", "A.LNK", "site.url", "tool.exe", "x.bat", "x.cmd", "x.vbs" })
            c.That($"type allowed: {n}", ModSysStartup.FileTypeOk(n));
        foreach (var n in new[] { "x.dll", "x.sys", "x.cpl", "x.ps1", "x.js", "x.hta", "x.wsf", "x.manifest", "x.config", "a.lnk.dll", "noext", "x.exe.txt" })
            c.That($"type refused: {n}", !ModSysStartup.FileTypeOk(n));
        c.That("elevated: refused", ModSysStartup.ElevationRefusal(true) == "elevated" && ModSysStartup.ElevationRefusal(false) is null);
        // refused before anything is read or written (no folder, no registry, no store)
        string Err(object o) => JsonSerializer.Serialize(o);
        c.That("elevated: delete of a folder item refused", Err(ModSysStartup.Delete("folder|ResourceLensSelfTest.lnk", elevated: true)).Contains("\"elevated\""));
        c.That("elevated: delete of a Run value refused", Err(ModSysStartup.Delete("hkcu|ResourceLensSelfTest", elevated: true)).Contains("\"elevated\""));
        c.That("elevated: restore refused", Err(ModSysStartup.Restore(new string('0', 32), elevated: true)).Contains("\"elevated\""));
        c.That("a library is never deleted from the Startup folder", Err(ModSysStartup.Delete("folder|ResourceLensSelfTest-" + Guid.NewGuid().ToString("N") + ".dll", elevated: false)).Contains("\"file-type\""));

        // ---- the folder rule, on folders this test makes
        string root = Path.Combine(Path.GetTempPath(), "rl-sec9-" + Guid.NewGuid().ToString("N")[..10]);
        try
        {
            string profile = Path.Combine(root, "profile"), appData = Path.Combine(profile, "AppData"), startup = Path.Combine(appData, "Startup");
            Directory.CreateDirectory(startup);
            string? why;
            c.That("the folder inside the profile is accepted", StartupFolder.Check(startup, profile, out why) is { } ok && ok.Equals(startup, StringComparison.OrdinalIgnoreCase), why);
            string outside = Path.Combine(root, "elsewhere", "Startup");
            Directory.CreateDirectory(outside);
            c.That("a folder outside the profile is refused", StartupFolder.Check(outside, profile, out why) is null && why == "redirected");
            c.That("System32 is refused", StartupFolder.Check(Environment.SystemDirectory, profile, out why) is null && why == "redirected");
            c.That("a missing folder is not-found", StartupFolder.Check(Path.Combine(appData, "none"), profile, out why) is null && why == "not-found");
            c.That("a network folder is refused without being opened", StartupFolder.Check(@"\\rl-selftest-none\share\Startup", profile, out why) is null && why == "redirected");
            string link = Path.Combine(appData, "StartupLink"), jroot = Path.Combine(profile, "J");
            bool made = Junction(link, startup) && Junction(jroot, appData);
            if (!made) sb.AppendLine("  M3: junctions could not be made here; the link checks were skipped");
            else
            {
                c.That("a junction as the folder is refused", StartupFolder.Check(link, profile, out why) is null && why == "redirected");
                c.That("a junction above the folder is refused", StartupFolder.Check(Path.Combine(jroot, "Startup"), profile, out why) is null && why == "redirected");
                using (var fs = new FileStream(Path.Combine(jroot, "Startup", "via-link.lnk"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    c.That("a file reached through a link is not 'directly in' the named folder", !StartupFolder.IsDirectlyIn(fs.SafeFileHandle, Path.Combine(jroot, "Startup")));
            }
            using (var fs = new FileStream(Path.Combine(startup, "direct.lnk"), FileMode.CreateNew, FileAccess.Write, FileShare.None))
                c.That("a new file directly in the folder is accepted", StartupFolder.IsDirectlyIn(fs.SafeFileHandle, startup));
        }
        finally { RemoveTestTree(root, sb); }
        c.That("the real Startup folder passes the rule here", StartupFolder.Resolve(out string? real) is not null, real);
        return c.Done();
    }

    /// <summary>Removes the test's folder: its junctions first, as links (never followed), then the rest.</summary>
    static void RemoveTestTree(string root, StringBuilder sb)
    {
        try
        {
            if (!Directory.Exists(root)) return;
            var links = new List<string>();
            var stack = new Stack<string>([root]);
            while (stack.Count > 0)
                foreach (var d in Directory.GetDirectories(stack.Pop()))
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) != 0) links.Add(d); else stack.Push(d);
            foreach (var l in links) Directory.Delete(l, false); // a junction: only the link goes
            Directory.Delete(root, true);
        }
        catch (Exception ex) { sb.AppendLine("  M3: temp folder not removed: " + ex.Message); }
    }

    /// <summary>A directory junction made with cmd's mklink /J (needs no administrator rights).</summary>
    static bool Junction(string link, string target)
    {
        try
        {
            var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            psi.ArgumentList.Add("/d");
            psi.ArgumentList.Add("/c");
            psi.ArgumentList.Add("mklink");
            psi.ArgumentList.Add("/J");
            psi.ArgumentList.Add(link);
            psi.ArgumentList.Add(target);
            using var p = Process.Start(psi)!;
            p.StandardOutput.ReadToEnd();
            p.WaitForExit(10_000);
            return p.ExitCode == 0 && (new DirectoryInfo(link).Attributes & FileAttributes.ReparsePoint) != 0;
        }
        catch { return false; }
    }

    // ---------------- L1 ----------------

    static bool CheckLocalPaths(StringBuilder sb)
    {
        var c = new Checks(sb, "security 9 L1: local paths only");
        c.That("a drive path is local text", IconUtil.IsLocalText(@"C:\Program Files\App\app.exe"));
        foreach (var p in new[] { @"\\server\share\app.exe", @"\\?\UNC\server\share\app.exe", @"\\?\C:\app.exe", @"\\.\pipe\x", @"\\server@SSL\DavWWWRoot\app.exe",
                     @"\\server@8080\share\app.exe", "http://server/app.exe", "app.exe", @"C:app.exe", @"C:/x/app.exe" })
            c.That($"not local: {p}", !IconUtil.IsLocalText(p) && !IconUtil.IsLocalFile(p));
        c.That("drive types: fixed, removable, CD, RAM disk are local", IconUtil.DriveTypeIsLocal(3) && IconUtil.DriveTypeIsLocal(2) && IconUtil.DriveTypeIsLocal(5) && IconUtil.DriveTypeIsLocal(6));
        c.That("drive types: network (mapped), unknown and no-root are not", !IconUtil.DriveTypeIsLocal(4) && !IconUtil.DriveTypeIsLocal(0) && !IconUtil.DriveTypeIsLocal(1));
        string sysDrive = Environment.SystemDirectory[..1];
        c.That("the system drive is local", IconUtil.LocalDrive(sysDrive[0]) && IconUtil.IsLocalFile(Environment.SystemDirectory + @"\notepad.exe"));
        var mapped = DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Network).Select(d => d.Name[0]).ToList();
        foreach (char d in mapped) c.That($"mapped network drive {d}: is not local", !IconUtil.IsLocalFile($@"{d}:\app.exe"));
        if (mapped.Count == 0) sb.AppendLine("  L1: no mapped network drive here; only the GetDriveType decision is checked for it");
        char? unused = "ZYXWVUTSRQPONMLKJIHG".Select(x => (char?)x).FirstOrDefault(x => !DriveInfo.GetDrives().Any(d => char.ToUpperInvariant(d.Name[0]) == x));
        if (unused is { } u) c.That($"a letter that is no drive ({u}:) is not local", !IconUtil.IsLocalFile($@"{u}:\app.exe"));
        c.That("final path of a share is not asked", IconUtil.FinalPath(@"\\rl-selftest-none\share\x.exe") is null);
        c.That("final path of a local file", IconUtil.FinalPath(Environment.SystemDirectory)?.Equals(Environment.SystemDirectory, StringComparison.OrdinalIgnoreCase) == true);
        // indirect strings (service descriptions): never loaded from a share
        c.That("indirect: share refused", ServicesInfo.LocalIndirect(@"@\\server\share\x.dll,-101") is null && ServicesInfo.LocalIndirect(@"@\\?\UNC\server\x.dll,-1") is null);
        c.That("indirect: a local path is kept", ServicesInfo.LocalIndirect(@"@%SystemRoot%\system32\shell32.dll,-8964") == @"@%SystemRoot%\system32\shell32.dll,-8964");
        c.That("indirect: a package resource is kept", ServicesInfo.LocalIndirect("@{Microsoft.Windows?ms-resource://x/y}") == "@{Microsoft.Windows?ms-resource://x/y}");
        c.That("indirect: a bare name is pinned to System32", ServicesInfo.LocalIndirect("@shell32.dll,-8964") == "@" + Path.Combine(Environment.SystemDirectory, "shell32.dll") + ",-8964");
        c.That("indirect: a bare name not in System32 is not searched for", ServicesInfo.LocalIndirect("@rl-selftest-none.dll,-1") is null);
        // the startup list on this machine: read-only; an item with a non-local path carries no file details
        var rows = JsonSerializer.SerializeToElement(StartupApps.List());
        int nonLocal = 0;
        bool clean = true;
        foreach (var r in rows.EnumerateArray())
        {
            string? path = r.TryGetProperty("path", out var pv) && pv.ValueKind == JsonValueKind.String ? pv.GetString() : null;
            if (path is null || IconUtil.IsLocalFile(path)) continue;
            nonLocal++;
            clean &= r.GetProperty("publisher").ValueKind == JsonValueKind.Null && r.GetProperty("descr").ValueKind == JsonValueKind.Null;
        }
        c.That($"startup list: items with a non-local path have no file details ({nonLocal} here)", clean);
        return c.Done();
    }

    // ---------------- elevated (--selftest-admin) ----------------

    /// <summary>
    /// `--selftest-admin`: the same refusals with the administrator token, where Windows alone would allow the action.
    /// Each call is one that would change nothing even if the refusal failed (no-op rule parameters, an impossible restore
    /// target, a firewall path that does not exist), except where noted.
    /// </summary>
    static bool CheckSecurity9Elevated(StringBuilder sb)
    {
        var c = new Checks(sb, "security 9 (elevated)");
        int Child(params string[] req)
        {
            int code = HelperChild(req);
            sb.AppendLine($"    {string.Join(' ', req)}: code {code}");
            return code;
        }
        // M2: in the elevated helper itself (a real child process); the files do not exist, so nothing could be blocked
        c.Code("child: blocking MsMpEng.exe is refused", Child("firewall.block", @"C:\ResourceLensSelfTest\MsMpEng.exe"), ElevatedHelper.Protected);
        c.Code("child: blocking MsSense.exe is refused", Child("firewall.block", @"C:\ResourceLensSelfTest\MsSense.exe"), ElevatedHelper.Protected);
        c.Code("child: blocking Sysmon64.exe is refused", Child("firewall.block", @"C:\ResourceLensSelfTest\Sysmon64.exe"), ElevatedHelper.Protected);
        c.Code("child: a non-security program passes the check (missing: 14)", Child("firewall.block", NoSuchExe), ElevatedHelper.Gone);
        // M1: with the debug privilege on, a session-0 process is still refused
        uint p0 = SessionZeroPid();
        if (p0 == 0) c.That("a session-0 process is readable elevated", false);
        else
        {
            c.That("rules: a session-0 process is refused elevated", RulesOs.Apply(p0, 0, null, null, null, null) == RulesOs.Result.Refused);
            c.That("ProBalance: a session-0 process is refused elevated", RulesOs.Restore(p0, 0, 1, RulesOs.NormalClass) == RulesOs.Result.Refused);
            IntPtr none = ProcessControl.OpenToChange((int)p0, out var refused);
            if (none != IntPtr.Zero) Native.CloseHandle(none);
            c.That("main table: a session-0 process is refused elevated", none == IntPtr.Zero, JsonSerializer.Serialize(refused));
        }
        // M3: the real elevated check (refused before anything is touched)
        c.That("startup delete refused elevated", JsonSerializer.Serialize(ModSysStartup.Delete("folder|ResourceLensSelfTest.lnk")).Contains("\"elevated\""));
        c.That("startup restore refused elevated", JsonSerializer.Serialize(ModSysStartup.Restore(new string('0', 32))).Contains("\"elevated\""));
        return c.Done();
    }
}
