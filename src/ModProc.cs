using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ResourceLens;

internal static class ModProcInit
{
    [ModuleInitializer]
    internal static void Init() => Features.Register(() => new ProcFeature());
}

/// <summary>
/// Process management without administrator rights (Phase 2): owners of processes, bulk actions, suspend / resume,
/// window control, who holds a file (Restart Manager) and restarting Explorer. Every process the page names is a pair
/// (PID, start time) and is checked against the live process, on the handle the action then uses; see
/// <see cref="ProcPolicy"/> for what is refused. Nothing here writes to a history or the network.
/// </summary>
internal sealed class ProcFeature : IFeature
{
    public string Id => "proc";

    volatile FeatureSample? _last;

    public void Start(FeatureHost host)
    {
        // A previous run that was killed may have left processes suspended: let them go before anything else.
        ProcSuspend.RecoverFromFile();
        AppDomain.CurrentDomain.ProcessExit += (_, _) => { try { ProcSuspend.ResumeAll(); } catch { } };
    }

    public void OnSample(FeatureSample s)
    {
        _last = s;
        ProcSuspend.Reap(); // a suspended process that exited is forgotten here; one lock and one wait per suspended process
    }

    public void OnMaintain(long cutMs) { }

    public void Dispose()
    {
        int n = ProcSuspend.ResumeAll();
        if (n > 0) Log.Write($"proc: resumed {n} suspended process(es) at exit");
    }

    // ---------------- argument parsing: nothing from the page is trusted ----------------

    static string? S(JsonElement p, string n) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static bool B(JsonElement p, string n) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.True;

    /// <summary>A process named by its PID and start time. The PID must be a plain integer above the system ids.</summary>
    internal static bool TryProc(JsonElement p, out uint pid, out long started)
    {
        pid = 0; started = 0;
        return p.ValueKind == JsonValueKind.Object
            && p.TryGetProperty("pid", out var a) && a.ValueKind == JsonValueKind.Number && a.TryGetUInt32(out pid) && pid > 4
            && p.TryGetProperty("started", out var b) && b.ValueKind == JsonValueKind.Number && b.TryGetInt64(out started) && started > 0;
    }

    static object Fail(string code, string? detail = null) => new { ok = false, error = code, detail };

    static readonly object Unknown = new();

    public bool TryQuery(string method, JsonElement p, out object? result)
    {
        result = null;
        if (!method.StartsWith("proc.", StringComparison.Ordinal)) return false;
        result = method switch
        {
            "proc.users" => Users(),
            "proc.suspended" => Suspended(),
            "proc.suspend" => TryProc(p, out var a, out var b) ? Done(ProcSuspend.Suspend(a, b), "suspend", a) : Fail("invalid", "process"),
            "proc.resume" => TryProc(p, out var c, out var d) ? Done(ProcSuspend.Resume(c, d), "resume", c) : Fail("invalid", "process"),
            "proc.bulk" => Bulk(p),
            "proc.windows" => Windows(p),
            "proc.window" => Window(p),
            "proc.lockers" => Lockers(S(p, "path")),
            "proc.restartExplorer" => RestartExplorer(B(p, "confirm")),
            "proc.policy" => new { neverSuspend = ProcPolicy.NotSuspended, windowActions = ProcWindows.Actions },
            _ => Unknown,
        };
        if (!ReferenceEquals(result, Unknown)) return true;
        result = null;
        return false;
    }

    static object Done(string? error, string what, uint pid)
    {
        if (error is null) { Log.Write($"proc: {what} PID {pid}"); return new { ok = true }; }
        return Fail(error);
    }

    // ---------------- who owns what ----------------

    /// <summary>Owner of every process of the latest sample (name, and whether it is the current user's). Display only.</summary>
    object Users()
    {
        var s = _last;
        if (s is null) return new { users = Array.Empty<object>(), neverSuspend = ProcPolicy.NotSuspended };
        var users = new List<object>(s.Procs.Count);
        foreach (var pr in s.Procs)
        {
            long started = ProcNative.FileTimeToUnixMs(pr.Created); // the sample carries the raw FILETIME; the page and every call use Unix ms
            var (name, mine) = ProcUsers.Of(pr.Pid, started);
            users.Add(new { pid = pr.Pid, started, user = name, mine });
        }
        return new { users, me = $"{Environment.UserDomainName}\\{Environment.UserName}", neverSuspend = ProcPolicy.NotSuspended };
    }

    static object Suspended() => new
    {
        items = ProcSuspend.List().Select(i => new { pid = i.Pid, started = i.Started, name = i.Name, since = i.Since, threads = i.Threads }).ToList(),
    };

    // ---------------- bulk actions ----------------

    public static readonly string[] BulkActions = { "end", "priority", "suspend", "resume" };
    const int MaxBulk = 200;

    object Bulk(JsonElement p)
    {
        string? action = S(p, "action");
        if (action is null || Array.IndexOf(BulkActions, action) < 0) return Fail("invalid", "action");
        uint prio = 0;
        if (action == "priority")
        {
            if (ProcNative.PriorityClass(S(p, "level")) is not { } level) return Fail("invalid", "level");
            prio = level;
        }
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return Fail("invalid", "items");
        int count = items.GetArrayLength();
        if (count == 0 || count > MaxBulk) return Fail("invalid", "items");

        var results = new List<object>(count);
        var seen = new HashSet<(uint, long)>();
        int done = 0, failed = 0;
        foreach (var it in items.EnumerateArray())
        {
            if (!TryProc(it, out uint pid, out long started)) { results.Add(new { pid = 0, ok = false, error = "invalid" }); failed++; continue; }
            if (!seen.Add((pid, started))) continue; // the same process twice is acted on once
            string? err = action switch
            {
                "end" => End(pid, started),
                "priority" => SetPriority(pid, started, prio),
                "suspend" => ProcSuspend.Suspend(pid, started),
                _ => ProcSuspend.Resume(pid, started),
            };
            if (err is null) done++; else failed++;
            results.Add(new { pid, ok = err is null, error = err });
        }
        Log.Write($"proc: bulk {action}: {done} done, {failed} not done");
        return new { ok = failed == 0, done, failed, results };
    }

    /// <summary>"End task" for one process: a hard end, like Task Manager's, on the verified handle.</summary>
    static string? End(uint pid, long started)
    {
        if (ProcPolicy.Open(pid, started, ProcNative.PROCESS_TERMINATE, ProcAct.End, out var proc) is { } refused) return refused;
        using (proc)
        {
            if (!ProcNative.TerminateProcess(proc!.H, 1)) return Marshal.GetLastWin32Error() == 5 ? "access-denied" : "failed";
            Log.Write($"proc: ended {proc.Name} (PID {pid})");
            return null;
        }
    }

    static string? SetPriority(uint pid, long started, uint cls)
    {
        if (ProcPolicy.Open(pid, started, ProcNative.PROCESS_SET_INFORMATION, ProcAct.Adjust, out var proc) is { } refused) return refused;
        using (proc)
            return ProcNative.SetPriorityClass(proc!.H, cls) ? null : Marshal.GetLastWin32Error() == 5 ? "access-denied" : "failed";
    }

    // ---------------- windows ----------------

    object Windows(JsonElement p)
    {
        if (!TryProc(p, out uint pid, out long started)) return Fail("invalid", "process");
        if (ProcPolicy.Open(pid, started, 0, ProcAct.Window, out var proc) is { } refused) return Fail(refused);
        proc!.Dispose();
        return new { ok = true, windows = ProcWindows.ListFor(pid).Select(w => new { hwnd = w.Hwnd, title = w.Title, cls = w.Class, minimized = w.Minimized, maximized = w.Maximized, topmost = w.Topmost, cloaked = w.Cloaked }).ToList() };
    }

    object Window(JsonElement p)
    {
        if (!TryProc(p, out uint pid, out long started)) return Fail("invalid", "process");
        if (p.ValueKind != JsonValueKind.Object || !p.TryGetProperty("hwnd", out var h) || h.ValueKind != JsonValueKind.Number || !h.TryGetInt64(out long hwnd)) return Fail("invalid", "hwnd");
        string? action = S(p, "action");
        if (action is null) return Fail("invalid", "action");
        string? err = ProcWindows.Act(pid, started, hwnd, action, out bool foreground);
        if (err is not null) return Fail(err);
        return new { ok = true, foreground };
    }

    // ---------------- who holds a file (Restart Manager) ----------------

    /// <summary>
    /// The programs that currently hold a FILE open, as Restart Manager reports them (it lists applications and services;
    /// it does not list handles, and it is not used to close anything here). Directories and non-local paths are refused.
    /// </summary>
    object Lockers(string? path)
    {
        if (!IconUtil.IsLocalFile(path)) return Fail("invalid", "path");
        if (Directory.Exists(path)) return Fail("directory");
        if (!File.Exists(path)) return Fail("no-file");

        uint session = 0;
        var key = new StringBuilder(33);
        int rc = ProcNative.RmStartSession(out session, 0, key);
        if (rc != 0) return Fail("failed", "RmStartSession " + rc);
        try
        {
            rc = ProcNative.RmRegisterResources(session, 1, new[] { path }, 0, null, 0, null);
            if (rc != 0) return Fail(rc == 5 ? "access-denied" : "failed", "RmRegisterResources " + rc);

            ProcNative.RM_PROCESS_INFO[]? info = null;
            uint count = 0;
            for (int attempt = 0; attempt < 4; attempt++)
            {
                rc = ProcNative.RmGetList(session, out uint needed, ref count, info, out _);
                if (rc == 0) break;
                if (rc != ProcNative.ERROR_MORE_DATA) return Fail("failed", "RmGetList " + rc);
                count = needed + 2; // the list can grow between the two calls
                info = new ProcNative.RM_PROCESS_INFO[count];
            }
            if (rc != 0) return Fail("failed", "RmGetList " + rc);

            var list = new List<object>();
            for (int i = 0; i < count && info is not null && i < info.Length; i++)
            {
                var r = info[i];
                uint pid = r.Process.dwProcessId;
                long started = ProcNative.FileTimeToUnixMs(r.Process.StartTime);
                // 1 = a window application, 3 = a service, others (console, explorer, critical) are shown without an end offer
                string? why = pid > 4 && !ProcPolicy.IsSelf(pid)
                    ? ProcPolicy.Open(pid, started, ProcNative.PROCESS_TERMINATE, ProcAct.End, out var pr) is { } refused ? refused : DisposeAndNull(pr)
                    : pid > 4 ? "self" : "critical";
                list.Add(new { pid, started, name = r.strAppName, type = r.ApplicationType, service = r.strServiceShortName, canEnd = why is null, refused = why });
            }
            return new { ok = true, path, lockers = list };
        }
        finally { ProcNative.RmEndSession(session); }
    }

    static string? DisposeAndNull(OpenProc? p) { p?.Dispose(); return null; }

    // ---------------- restart Explorer ----------------

    static readonly object ExplorerGate = new();

    sealed record Shell(uint Pid, long Started);

    /// <summary>The explorer.exe processes of this user in this session (file windows and the taskbar share one in the default setup).</summary>
    static List<Shell> Explorers()
    {
        var list = new List<Shell>();
        ProcNative.ProcessIdToSessionId((uint)Environment.ProcessId, out uint mySession);
        foreach (var pr in Process.GetProcessesByName("explorer"))
        {
            using (pr)
            {
                IntPtr h = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pr.Id);
                if (h == IntPtr.Zero) continue;
                try
                {
                    if (!ProcNative.ProcessIdToSessionId((uint)pr.Id, out uint sess) || sess != mySession) continue;
                    if (ProcNative.UserSid(h) is not { } sid || !sid.AsSpan().SequenceEqual(ProcPolicy.MySid)) continue;
                    long created = ProcNative.CreatedMs(h);
                    if (created > 0) list.Add(new Shell((uint)pr.Id, created));
                }
                finally { Native.CloseHandle(h); }
            }
        }
        return list;
    }

    static bool WaitForNewShell(HashSet<(uint, long)> before, int ms)
    {
        var end = Environment.TickCount64 + ms;
        while (Environment.TickCount64 < end)
        {
            if (Explorers().Any(e => !before.Contains((e.Pid, e.Started)))) return true;
            Thread.Sleep(300);
        }
        return false;
    }

    /// <summary>
    /// Restarts this user's Explorer (taskbar, desktop and file windows). Step 1 is the Restart Manager: the same
    /// <c>RmShutdown</c> / <c>RmRestart</c> pair installers use, which asks the shell to end and starts it again. If a new
    /// Explorer has not appeared after a few seconds, step 2 ends the old one through a verified handle (Windows starts the shell
    /// again by itself), and step 3 starts <c>explorer.exe</c> if still nothing is there. The result says which steps ran and whether
    /// a new Explorer is running at the end.
    /// </summary>
    object RestartExplorer(bool confirmed)
    {
        if (!confirmed) return Fail("not-confirmed");
        if (!Monitor.TryEnter(ExplorerGate)) return Fail("busy");
        try
        {
            var before = Explorers();
            if (before.Count == 0) return Fail("not-running");
            var old = before.Select(e => (e.Pid, e.Started)).ToHashSet();
            var steps = new List<string>();
            Log.Write($"proc: restarting Explorer ({before.Count} process(es))");

            // 1. Restart Manager (graceful: apps are asked, nothing is forced)
            if (TryRestartManager(before, out string rmNote)) steps.Add("restart-manager");
            else steps.Add("restart-manager:" + rmNote);
            bool back = WaitForNewShell(old, 8000);

            // 2. the old shell is still there or nothing came back: end it on a verified handle
            if (!back)
            {
                foreach (var e in Explorers().Where(x => old.Contains((x.Pid, x.Started))))
                    if (ProcPolicy.Open(e.Pid, e.Started, ProcNative.PROCESS_TERMINATE, ProcAct.End, out var pr) is null)
                        using (pr) ProcNative.TerminateProcess(pr!.H, 1);
                steps.Add("terminate");
                back = WaitForNewShell(old, 8000);
            }

            // 3. still no shell: start it
            if (!back && Explorers().Count == 0)
            {
                try
                {
                    string exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
                    using var started = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false });
                    steps.Add("launch");
                }
                catch (Exception ex) { Log.Write("proc: launch explorer", ex); }
                back = WaitForNewShell(old, 8000);
            }

            Log.Write($"proc: Explorer restart {(back ? "verified" : "NOT verified")}: {string.Join(", ", steps)}");
            return new { ok = back, steps, error = back ? null : "not-back" };
        }
        finally { Monitor.Exit(ExplorerGate); }
    }

    static bool TryRestartManager(List<Shell> shells, out string note)
    {
        note = "";
        uint session = 0;
        int rc = ProcNative.RmStartSession(out session, 0, new StringBuilder(33));
        if (rc != 0) { note = "start " + rc; return false; }
        try
        {
            var procs = shells.Select(s => new ProcNative.RM_UNIQUE_PROCESS { dwProcessId = s.Pid, StartTime = (s.Started * 10_000) + 116444736000000000L }).ToArray();
            rc = ProcNative.RmRegisterResources(session, 0, null, (uint)procs.Length, procs, 0, null);
            if (rc != 0) { note = "register " + rc; return false; }
            rc = ProcNative.RmShutdown(session, 0, IntPtr.Zero); // flags 0: ask, never force
            if (rc != 0) { note = "shutdown " + rc; return false; }
            rc = ProcNative.RmRestart(session, 0, IntPtr.Zero);
            if (rc != 0) { note = "restart " + rc; return false; }
            return true;
        }
        finally { ProcNative.RmEndSession(session); }
    }
}
