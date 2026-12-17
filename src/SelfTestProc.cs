using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace ResourceLens;

/// <summary>Programs the tests start themselves (PowerShell), so nothing of the user's is ever acted on.</summary>
internal static class ProcTestChild
{
    const string WindowScript =
        "$f=[IO.File]::Open($env:RL_LOCK,'Open','ReadWrite','None');" +
        "Add-Type -AssemblyName System.Windows.Forms;" +
        "$w=New-Object System.Windows.Forms.Form;$w.Text='RLTEST window';$w.ShowInTaskbar=$false;" +
        "$w.StartPosition='Manual';$w.Location=New-Object System.Drawing.Point(-4000,-4000);" +
        "[System.Windows.Forms.Application]::Run($w)";

    /// <summary>A process that does nothing for ten minutes.</summary>
    public static Process Sleeper() => Start("Start-Sleep -Seconds 600", null);

    /// <summary>A sleeper that has started a second sleeper (a small tree of the test's own programs).</summary>
    public static Process SleeperWithChild() => Start(
        "Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList '-NoProfile','-NonInteractive','-Command','Start-Sleep -Seconds 600' -WindowStyle Hidden;" +
        "Start-Sleep -Seconds 600", null);

    /// <summary>True when the process is gone within <paramref name="ms"/> (or cannot be opened at all).</summary>
    public static bool Ended(uint pid, uint ms)
    {
        IntPtr h = Native.OpenProcess(ProcNative.SYNCHRONIZE, false, pid);
        if (h == IntPtr.Zero) return true;
        try { return ProcNative.WaitForSingleObject(h, ms) == 0; }
        finally { Native.CloseHandle(h); }
    }

    /// <summary>A process with one top-level window (off screen, no taskbar button) that holds <paramref name="lockFile"/> open exclusively.</summary>
    public static Process WindowAndLock(string lockFile) => Start(WindowScript, lockFile);

    static Process Start(string script, string? lockFile)
    {
        string ps = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"System32\WindowsPowerShell\v1.0\powershell.exe");
        var psi = new ProcessStartInfo(ps) { UseShellExecute = false, CreateNoWindow = true };
        psi.ArgumentList.Add("-NoProfile");
        psi.ArgumentList.Add("-NonInteractive");
        psi.ArgumentList.Add("-Command");
        psi.ArgumentList.Add(script);
        if (lockFile is not null) psi.Environment["RL_LOCK"] = lockFile;
        return Process.Start(psi)!;
    }

    public static (uint Pid, long Started) Id(Process p) => ((uint)p.Id, ProcNative.CreatedMs(p.Handle));

    public static void Kill(Process? p)
    {
        if (p is null) return;
        try { if (!p.HasExited) { p.Kill(true); p.WaitForExit(5000); } } catch { }
        p.Dispose();
    }

    /// <summary>
    /// The smallest suspend count among the process's threads, read by suspending each thread once more and undoing it:
    /// 0 means at least one thread is running, 1 or more means every thread is held.
    /// </summary>
    public static int MinSuspendCount(uint pid)
    {
        int min = int.MaxValue, seen = 0;
        foreach (uint tid in ProcNative.ThreadsOf(pid))
        {
            IntPtr th = ProcNative.OpenThread(ProcNative.THREAD_SUSPEND_RESUME, false, tid);
            if (th == IntPtr.Zero) continue;
            uint prev = ProcNative.SuspendThread(th);
            if (prev != uint.MaxValue) { ProcNative.ResumeThread(th); min = Math.Min(min, (int)prev); seen++; }
            Native.CloseHandle(th);
        }
        return seen == 0 ? -1 : min;
    }
}

internal static partial class SelfTest
{
    static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement;

    static string Ask(ProcFeature f, string method, string json)
    {
        f.TryQuery(method, Json(json), out var r);
        return JsonSerializer.Serialize(r);
    }

    /// <summary>
    /// Process management (Phase 2): what the page can hand in, the refusal rules, and suspend / resume on programs this
    /// test starts itself (never on anything of the user's). Everything it suspends is resumed before it returns.
    /// </summary>
    static bool CheckProc(StringBuilder sb)
    {
        var c = new Checks(sb, "process management");
        var dir = Path.Combine(Path.GetTempPath(), "rl-proc-selftest-" + Environment.ProcessId);
        Directory.CreateDirectory(dir);
        ProcSuspend.StateDirOverride = dir;
        var children = new List<Process>();
        var f = new ProcFeature();
        try
        {
            // ---- the page names a process by PID and start time: both must be plain numbers
            bool Parses(string json) => ProcFeature.TryProc(Json(json), out _, out _);
            c.That("a PID and a start time are accepted", Parses("{\"pid\":1234,\"started\":1700000000000}"));
            c.That("start time is required", !Parses("{\"pid\":1234}"));
            c.That("PID as text is refused", !Parses("{\"pid\":\"1234\",\"started\":1700000000000}"));
            c.That("start time as text is refused", !Parses("{\"pid\":1234,\"started\":\"1\"}"));
            c.That("negative PID is refused", !Parses("{\"pid\":-5,\"started\":1}"));
            c.That("PID 4 and below are refused", !Parses("{\"pid\":4,\"started\":1}") && !Parses("{\"pid\":0,\"started\":1}"));
            c.That("fractional PID is refused", !Parses("{\"pid\":12.5,\"started\":1}"));
            c.That("PID beyond 32 bits is refused", !Parses("{\"pid\":4294967296,\"started\":1}"));
            c.That("start time 0 or negative is refused", !Parses("{\"pid\":99,\"started\":0}") && !Parses("{\"pid\":99,\"started\":-1}"));
            c.That("a non-object is refused", !Parses("[1,2]") && !Parses("\"x\"") && !Parses("null"));

            // ---- the refusal list (names only: ownership and the critical flag are checked on the real process below)
            foreach (var n in new[] { "explorer", "dwm", "csrss", "winlogon", "wininit", "lsass", "services", "smss", "sihost", "svchost", "fontdrvhost", "ctfmon" })
                c.That($"{n} is never suspended", ProcPolicy.IsShellName(n));
            c.That("shell names are matched in any case", ProcPolicy.IsShellName("EXPLORER") && ProcPolicy.IsShellName("Dwm"));
            c.That("an ordinary program is not on the list", !ProcPolicy.IsShellName("notepad") && !ProcPolicy.IsShellName("chrome"));
            c.That("critical names are shared with End task", ProcessControl.IsCriticalName("csrss") && ProcessControl.IsCriticalName("LSASS") && !ProcessControl.IsCriticalName("notepad"));

            // ---- the policy on real processes
            var sleeper = ProcTestChild.Sleeper(); children.Add(sleeper);
            var (spid, sstart) = ProcTestChild.Id(sleeper);
            c.That("a started program has a start time", sstart > 0);
            c.That("an own child is accepted", ProcPolicy.Open(spid, sstart, ProcNative.PROCESS_TERMINATE, ProcAct.End, out var ok1) is null && ok1 is { Pid: var p1 } && p1 == spid);
            ok1?.Dispose();
            c.That("a start time that does not match is 'changed'", ProcPolicy.Open(spid, sstart + 1, 0, ProcAct.Suspend, out _) == "changed");
            c.That("ResourceLens itself is refused", ProcPolicy.Open((uint)Environment.ProcessId, ProcNative.SelfCreatedMs, 0, ProcAct.Suspend, out _) == "self");
            c.That("own PID with another start time is 'changed', not acted on", ProcPolicy.Open((uint)Environment.ProcessId, ProcNative.SelfCreatedMs + 5, 0, ProcAct.End, out _) == "changed");
            c.That("system PIDs are refused", ProcPolicy.Open(4, 1, 0, ProcAct.End, out _) == "critical" && ProcPolicy.Open(0, 1, 0, ProcAct.End, out _) == "critical");
            c.That("a PID that is not running is 'not-running'", ProcPolicy.Open(0x7FFFFF00, 1, 0, ProcAct.End, out _) == "not-running");
            IntPtr h = sleeper.Handle;
            c.That("an ordinary name is allowed", ProcPolicy.Refuse(h, spid, sstart, "notepad", ProcAct.Suspend) is null);
            c.That("explorer is refused for suspend", ProcPolicy.Refuse(h, spid, sstart, "explorer", ProcAct.Suspend) == "shell");
            c.That("explorer is allowed for end task (as in Task Manager)", ProcPolicy.Refuse(h, spid, sstart, "explorer", ProcAct.End) is null);
            c.That("dwm is refused for every action", ProcPolicy.Refuse(h, spid, sstart, "dwm", ProcAct.End) == "critical" && ProcPolicy.Refuse(h, spid, sstart, "dwm", ProcAct.Suspend) == "critical");
            c.That("ResourceLens.exe by name is refused", ProcPolicy.Refuse(h, spid, sstart, "ResourceLens", ProcAct.Adjust) == "self");
            c.That("a WebView2 process of this app is refused", ProcPolicy.Refuse(h, spid, sstart, "msedgewebview2", ProcAct.Suspend) == "self");
            // a process the current user does not own: pick one the token cannot say is ours
            var foreign = Process.GetProcesses().Where(p => p.ProcessName is "winlogon" or "csrss" or "services" or "lsass" or "wininit").ToList();
            c.That("another user's / system processes are refused", foreign.Count == 0 || foreign.All(p =>
            {
                IntPtr q = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)p.Id);
                long created = q == IntPtr.Zero ? 0 : ProcNative.CreatedMs(q);
                if (q != IntPtr.Zero) Native.CloseHandle(q);
                if (created == 0) return true; // not even readable: nothing could be done to it either
                var why = ProcPolicy.Open((uint)p.Id, created, 0, ProcAct.Suspend, out var x);
                x?.Dispose();
                return why is "critical" or "not-yours" or "access-denied" or "session0";
            }));
            foreach (var p in foreign) p.Dispose();

            // ---- the owner rule shared with "End task" in the main table and the rules (they name a process by PID only)
            c.That("an own program passes the owner rule", ProcPolicy.OwnerRefusal(h, spid) is null);
            int readable0 = 0;
            bool refused0 = true;
            foreach (var p in Process.GetProcesses())
                using (p)
                {
                    if (p.Id <= 4 || p.SessionId != 0) continue;
                    IntPtr q0 = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)p.Id);
                    if (q0 == IntPtr.Zero) continue;
                    try { readable0++; refused0 &= ProcPolicy.OwnerRefusal(q0, (uint)p.Id) is not null; }
                    finally { Native.CloseHandle(q0); }
                }
            c.That($"every session-0 process is refused by the owner rule ({readable0} readable here)", refused0);
            var ruled = ProcTestChild.Sleeper(); children.Add(ruled);
            c.That("a rule still closes the user's own program", RulesOs.Kill((uint)ruled.Id, 0) == RulesOs.Result.Ok && ProcTestChild.Ended((uint)ruled.Id, 5000));
            c.That("End task refuses ResourceLens itself", System.Text.Json.JsonSerializer.Serialize(ProcessControl.Kill(Environment.ProcessId, true)).Contains("\"error\":\"self\""));
            // a tree that holds ResourceLens is refused: shown on the tree of this process's parent, without acting on it
            IntPtr me = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)Environment.ProcessId);
            uint parentPid = me == IntPtr.Zero ? 0 : ProcNative.ParentOf(me);
            if (me != IntPtr.Zero) Native.CloseHandle(me);
            IntPtr pq = parentPid > 4 ? Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, parentPid) : IntPtr.Zero;
            long parentCreated = pq == IntPtr.Zero ? 0 : ProcNative.CreatedMs(pq);
            if (pq != IntPtr.Zero) Native.CloseHandle(pq);
            if (parentCreated > 0 && parentCreated <= ProcNative.SelfCreatedMs)
                c.That("ResourceLens is found in its parent's tree", ProcessControl.Descendants(ProcessControl.Links(), parentPid, parentCreated).Exists(k => ProcPolicy.IsSelf(k.Pid)));
            // "End process tree": the program and its child, each on its own checked handle
            var tree = ProcTestChild.SleeperWithChild(); children.Add(tree);
            var (tpid, tstart) = ProcTestChild.Id(tree);
            uint grandchild = 0;
            for (int i = 0; i < 150 && grandchild == 0; i++)
            {
                foreach (var k in ProcessControl.Descendants(ProcessControl.Links(), tpid, tstart))
                {
                    try { using var kp = Process.GetProcessById((int)k.Pid); if (kp.ProcessName.Equals("powershell", StringComparison.OrdinalIgnoreCase)) grandchild = k.Pid; }
                    catch { }
                }
                if (grandchild == 0) Thread.Sleep(100);
            }
            c.That("a started program's own child is in its tree", grandchild != 0);
            string ended = System.Text.Json.JsonSerializer.Serialize(ProcessControl.Kill((int)tpid, true));
            c.That("End process tree ends the program and its child", ended.Contains("\"ok\":true") && ProcTestChild.Ended(tpid, 5000) && (grandchild == 0 || ProcTestChild.Ended(grandchild, 5000)), ended);

            // ---- owners (display)
            var self = ProcUsers.Of((uint)Environment.ProcessId, ProcNative.SelfCreatedMs);
            c.That("own process is 'mine' with a name", self.Mine && self.Name is { Length: > 2 });
            c.That("a stale start time yields no owner", ProcUsers.Of((uint)Environment.ProcessId, ProcNative.SelfCreatedMs + 3) is (null, false));
            c.That("System is not mine", ProcUsers.Of(4, 1) is { Mine: false });
            c.That("a well-known account is named", ProcUsers.NameOfSid(SidBytes("S-1-5-18")).Contains("SYSTEM", StringComparison.OrdinalIgnoreCase));
            c.That("another ordinary account is shown by its short SID, without a lookup", ProcUsers.NameOfSid(SidBytes("S-1-5-21-1-2-3-1001")) == "S-1-5-21-…-1001");

            // ---- suspend / resume, per thread
            c.That("suspend a started program", ProcSuspend.Suspend(spid, sstart) is null);
            c.That("it is listed", ProcSuspend.List().Any(i => i.Pid == spid && i.Started == sstart && i.Threads > 0));
            c.That("every thread is held", ProcTestChild.MinSuspendCount(spid) >= 1, "count " + ProcTestChild.MinSuspendCount(spid));
            c.That("suspending twice is harmless and counts once", ProcSuspend.Suspend(spid, sstart) is null && ProcTestChild.MinSuspendCount(spid) == 1 && ProcSuspend.List().Count(i => i.Pid == spid) == 1);
            c.That("the state file is written", File.Exists(Path.Combine(dir, "proc-suspended.json")));
            c.That("resume", ProcSuspend.Resume(spid, sstart) is null);
            c.That("no thread is held afterwards", ProcTestChild.MinSuspendCount(spid) == 0, "count " + ProcTestChild.MinSuspendCount(spid));
            c.That("the state file goes away", !File.Exists(Path.Combine(dir, "proc-suspended.json")));
            c.That("resuming what was not suspended is refused", ProcSuspend.Resume(spid, sstart) == "not-suspended");
            c.That("resume is refused for a program this app did not suspend", ProcSuspend.Resume((uint)Environment.ProcessId, 1) == "not-suspended");
            c.That("suspend with a wrong start time acts on nothing", ProcSuspend.Suspend(spid, sstart + 7) == "changed" && ProcTestChild.MinSuspendCount(spid) == 0);
            c.That("suspending ResourceLens is refused", ProcSuspend.Suspend((uint)Environment.ProcessId, ProcNative.SelfCreatedMs) == "self");

            // a program that exits while suspended is forgotten
            var gone = ProcTestChild.Sleeper(); children.Add(gone);
            var (gpid, gstart) = ProcTestChild.Id(gone);
            c.That("suspend a second program", ProcSuspend.Suspend(gpid, gstart) is null);
            gone.Kill(); gone.WaitForExit(5000);
            c.That("it left the list after it exited", ProcSuspend.Reap() == 1 && !ProcSuspend.List().Any(i => i.Pid == gpid));
            c.That("resume of an exited program is refused", ProcSuspend.Resume(gpid, gstart) == "not-suspended");

            // ResourceLens is killed while something is suspended: the next start resumes it
            var orphan = ProcTestChild.Sleeper(); children.Add(orphan);
            var (opid, ostart) = ProcTestChild.Id(orphan);
            c.That("suspend a third program", ProcSuspend.Suspend(opid, ostart) is null);
            ProcSuspend.ForgetForTest(); // the handles go away as in a killed process; the threads stay suspended
            c.That("it stays suspended when the app is gone", ProcTestChild.MinSuspendCount(opid) >= 1);
            c.That("the next start resumes it", ProcSuspend.RecoverFromFile() >= 1 && ProcTestChild.MinSuspendCount(opid) == 0);
            c.That("and removes the state file", !File.Exists(Path.Combine(dir, "proc-suspended.json")));

            // ... but never a different program that has the same PID
            c.That("suspend it again", ProcSuspend.Suspend(opid, ostart) is null);
            ProcSuspend.ForgetForTest();
            string file = Path.Combine(dir, "proc-suspended.json");
            File.WriteAllText(file, File.ReadAllText(file).Replace($"\"Started\":{ostart}", $"\"Started\":{ostart + 1}"));
            c.That("a state entry with another start time is not resumed", ProcSuspend.RecoverFromFile() == 0 && ProcTestChild.MinSuspendCount(opid) >= 1);
            ProcTestChild.Kill(orphan);

            // everything is resumed when the app ends normally
            var a = ProcTestChild.Sleeper(); children.Add(a);
            var b = ProcTestChild.Sleeper(); children.Add(b);
            var ia = ProcTestChild.Id(a); var ib = ProcTestChild.Id(b);
            ProcSuspend.Suspend(ia.Pid, ia.Started); ProcSuspend.Suspend(ib.Pid, ib.Started);
            c.That("two are suspended", ProcSuspend.List().Count == 2);
            c.That("resume-all resumes them both", ProcSuspend.ResumeAll() == 2 && ProcTestChild.MinSuspendCount(ia.Pid) == 0 && ProcTestChild.MinSuspendCount(ib.Pid) == 0 && ProcSuspend.List().Count == 0);

            // ---- bulk: every argument is checked before anything is done
            c.That("bulk: unknown action", Ask(f, "proc.bulk", "{\"action\":\"explode\",\"items\":[]}").Contains("\"invalid\""));
            c.That("bulk: priority needs a known level", Ask(f, "proc.bulk", $"{{\"action\":\"priority\",\"level\":\"realtime\",\"items\":[{{\"pid\":{spid},\"started\":{sstart}}}]}}").Contains("\"invalid\""));
            c.That("bulk: no items", Ask(f, "proc.bulk", "{\"action\":\"end\",\"items\":[]}").Contains("\"invalid\""));
            c.That("bulk: too many items", Ask(f, "proc.bulk", "{\"action\":\"end\",\"items\":[" + string.Join(",", Enumerable.Range(0, 201).Select(i => "{\"pid\":" + (1000 + i) + ",\"started\":1}")) + "]}").Contains("\"invalid\""));
            c.That("bulk: items must be a list", Ask(f, "proc.bulk", "{\"action\":\"end\",\"items\":{\"pid\":1}}").Contains("\"invalid\""));
            string mixed = Ask(f, "proc.bulk", $"{{\"action\":\"priority\",\"level\":\"below\",\"items\":[{{\"pid\":{spid},\"started\":{sstart}}},{{\"pid\":\"x\",\"started\":1}},{{\"pid\":{Environment.ProcessId},\"started\":{ProcNative.SelfCreatedMs}}},{{\"pid\":{spid},\"started\":{sstart}}}]}}");
            c.That("bulk: a bad item and ResourceLens itself fail, the real one is done once", mixed.Contains("\"done\":1") && mixed.Contains("\"failed\":2") && mixed.Contains("\"self\""), mixed);
            sleeper.Refresh();
            c.That("bulk: the priority really changed", sleeper.PriorityClass == ProcessPriorityClass.BelowNormal, sleeper.PriorityClass.ToString());
            c.That("bulk: suspend and resume through the same call",
                Ask(f, "proc.bulk", $"{{\"action\":\"suspend\",\"items\":[{{\"pid\":{spid},\"started\":{sstart}}}]}}").Contains("\"done\":1")
                && ProcTestChild.MinSuspendCount(spid) >= 1
                && Ask(f, "proc.bulk", $"{{\"action\":\"resume\",\"items\":[{{\"pid\":{spid},\"started\":{sstart}}}]}}").Contains("\"done\":1")
                && ProcTestChild.MinSuspendCount(spid) == 0);
            c.That("bulk: end refuses a wrong start time and leaves the program alone",
                Ask(f, "proc.bulk", $"{{\"action\":\"end\",\"items\":[{{\"pid\":{spid},\"started\":{sstart + 1}}}]}}").Contains("\"changed\"") && !sleeper.HasExited);
            c.That("bulk: end really ends our own program",
                Ask(f, "proc.bulk", $"{{\"action\":\"end\",\"items\":[{{\"pid\":{spid},\"started\":{sstart}}}]}}").Contains("\"done\":1") && sleeper.WaitForExit(5000));

            // ---- windows: arguments, and what is never touched
            c.That("window: unknown action", Ask(f, "proc.window", $"{{\"pid\":{Environment.ProcessId},\"started\":{ProcNative.SelfCreatedMs},\"hwnd\":65538,\"action\":\"explode\"}}").Contains("\"invalid\""));
            c.That("window: handle must be a number", Ask(f, "proc.window", $"{{\"pid\":{Environment.ProcessId},\"started\":{ProcNative.SelfCreatedMs},\"hwnd\":\"1\",\"action\":\"close\"}}").Contains("\"invalid\""));
            c.That("window: ResourceLens's own windows are refused", Ask(f, "proc.window", $"{{\"pid\":{Environment.ProcessId},\"started\":{ProcNative.SelfCreatedMs},\"hwnd\":65538,\"action\":\"close\"}}").Contains("\"self\""));
            c.That("window: listing ResourceLens's own is refused", Ask(f, "proc.windows", $"{{\"pid\":{Environment.ProcessId},\"started\":{ProcNative.SelfCreatedMs}}}").Contains("\"self\""));
            var shellWnd = ProcNative.GetShellWindow();
            c.That("the desktop window is described as a shell window", shellWnd == IntPtr.Zero || WindowPicker.Describe(shellWnd) is { Error: "shell" });
            c.That("shell classes are not windows of a program", ProcWindows.IsShellClass("Shell_TrayWnd") && ProcWindows.IsShellClass("Progman") && !ProcWindows.IsShellClass("Notepad"));
            c.That("every window action has a name", new[] { "show", "minimize", "maximize", "restore", "close", "topmost", "untopmost" }.All(x => ProcWindows.Actions.Contains(x)));

            // ---- locked files: a FILE only, on a local drive
            c.That("lockers: a relative path is refused", Ask(f, "proc.lockers", "{\"path\":\"a.txt\"}").Contains("\"invalid\""));
            c.That("lockers: a share is refused", Ask(f, "proc.lockers", "{\"path\":\"\\\\\\\\server\\\\share\\\\a.txt\"}").Contains("\"invalid\""));
            c.That("lockers: a device path is refused", Ask(f, "proc.lockers", "{\"path\":\"\\\\\\\\?\\\\C:\\\\Windows\\\\notepad.exe\"}").Contains("\"invalid\""));
            c.That("lockers: no path is refused", Ask(f, "proc.lockers", "{}").Contains("\"invalid\""));
            c.That("lockers: a folder is refused", Ask(f, "proc.lockers", "{\"path\":" + JsonSerializer.Serialize(dir) + "}").Contains("\"directory\""));
            c.That("lockers: a missing file is reported", Ask(f, "proc.lockers", "{\"path\":" + JsonSerializer.Serialize(Path.Combine(dir, "missing.txt")) + "}").Contains("\"no-file\""));
            string held = Path.Combine(dir, "held.txt");
            File.WriteAllText(held, "x");
            using (var fs = new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                string r = Ask(f, "proc.lockers", "{\"path\":" + JsonSerializer.Serialize(held) + "}");
                c.That("lockers: this app holding a file is listed, and may not be ended", r.Contains($"\"pid\":{Environment.ProcessId}") && r.Contains("\"canEnd\":false") && r.Contains("\"refused\":\"self\""), r);
                c.That("lockers: the start time and the name come through intact", r.Contains($"\"started\":{ProcNative.SelfCreatedMs}") && r.Contains("\"name\":\"ResourceLens"), r);
            }
            string free = Ask(f, "proc.lockers", "{\"path\":" + JsonSerializer.Serialize(held) + "}");
            c.That("lockers: a file nobody holds has no holder", free.Contains("\"lockers\":[]"), free);

            // ---- Explorer: only the confirmation is exercised here
            c.That("Explorer restart needs the confirmation", Ask(f, "proc.restartExplorer", "{}").Contains("\"not-confirmed\"") && Ask(f, "proc.restartExplorer", "{\"confirm\":\"yes\"}").Contains("\"not-confirmed\""));

            // ---- the module answers only its own names
            c.That("unknown proc method is not answered", !f.TryQuery("proc.nothing", Json("{}"), out _) && !f.TryQuery("rules.list", Json("{}"), out _));
        }
        catch (Exception ex) { c.That("no exception", false, ex.ToString()); }
        finally
        {
            ProcSuspend.ResumeAll();
            foreach (var p in children) ProcTestChild.Kill(p);
            ProcSuspend.StateDirOverride = null;
            try { Directory.Delete(dir, true); } catch { }
        }
        return c.Done();
    }

    static byte[] SidBytes(string sddl)
    {
        var sid = new System.Security.Principal.SecurityIdentifier(sddl);
        var b = new byte[sid.BinaryLength];
        sid.GetBinaryForm(b, 0);
        return b;
    }
}
