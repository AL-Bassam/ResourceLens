using System.Runtime.InteropServices;
using System.Text.Json;

namespace ResourceLens;

/// <summary>
/// Suspend and resume, thread by thread: <c>OpenThread(THREAD_SUSPEND_RESUME)</c> and <c>SuspendThread</c> /
/// <c>ResumeThread</c> on every thread of the process (the documented route; <c>NtSuspendProcess</c> is not used). The
/// thread handles stay open while a process is suspended: a handle keeps its thread object alive, so a thread id that
/// is reused by another thread can never be resumed by mistake. Only what this class suspended can be resumed by it.
/// <para>
/// Nothing is left suspended when ResourceLens ends normally (<see cref="ResumeAll"/>, also from the process-exit hook).
/// If ResourceLens is killed instead, the suspended threads stay suspended — Windows keeps the suspend count on the
/// thread, not on the suspender — so every change is also written to <c>proc-suspended.json</c> and the next start
/// resumes them (<see cref="RecoverFromFile"/>), provided the process is still the same one.
/// </para>
/// </summary>
internal static class ProcSuspend
{
    sealed class Entry
    {
        public uint Pid;
        public long Started;
        public string Name = "";
        public long Since;
        public IntPtr Process;
        public readonly Dictionary<uint, IntPtr> Threads = new();
    }

    static readonly Dictionary<(uint, long), Entry> All = new();
    static readonly object Gate = new();
    /// <summary>Tests keep the state file in a folder of their own, so a run never touches the user's data folder.</summary>
    internal static string? StateDirOverride;
    static string StateDir => StateDirOverride ?? AppSettings.DataDir;
    static string StatePath => Path.Combine(StateDir, "proc-suspended.json");

    public sealed record Item(uint Pid, long Started, string Name, long Since, int Threads);

    /// <summary>Suspends every thread of the process. Null = suspended (or already was by this app); else a refusal or failure code.</summary>
    public static string? Suspend(uint pid, long startedMs)
    {
        lock (Gate)
        {
            Reap();
            if (All.ContainsKey((pid, startedMs))) return null;
            if (ProcPolicy.Open(pid, startedMs, 0, ProcAct.Suspend, out var proc) is { } refused) return refused;
            var e = new Entry { Pid = pid, Started = proc!.Started, Name = proc.Name, Since = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Process = proc.Release() };
            string? err = null;
            // A thread can be created while the others are being suspended: look again until a pass finds nothing new.
            // Once every thread is suspended nothing in the process can start another (only a remote thread could).
            for (int pass = 0; pass < 5 && err is null; pass++)
            {
                bool added = false;
                foreach (uint tid in ProcNative.ThreadsOf(pid))
                {
                    if (e.Threads.ContainsKey(tid)) continue;
                    IntPtr th = ProcNative.OpenThread(ProcNative.THREAD_SUSPEND_RESUME, false, tid);
                    if (th == IntPtr.Zero)
                    {
                        int w = Marshal.GetLastWin32Error();
                        if (w == 87) continue; // the thread ended since the snapshot
                        err = w == 5 ? "access-denied" : "failed";
                        break;
                    }
                    if (ProcNative.SuspendThread(th) == uint.MaxValue)
                    {
                        int w = Marshal.GetLastWin32Error();
                        Native.CloseHandle(th);
                        if (w == 5) { err = "access-denied"; break; }
                        continue; // the thread ended between opening and suspending it
                    }
                    e.Threads[tid] = th;
                    added = true;
                }
                if (!added) break;
            }
            if (err is null && e.Threads.Count == 0) err = "not-running";
            if (err is null && ProcNative.WaitForSingleObject(e.Process, 0) == 0) err = "not-running"; // it exited meanwhile
            if (err is not null) { Release(e, resume: true); return err; }
            All[(pid, e.Started)] = e;
            Persist();
            return null;
        }
    }

    /// <summary>Resumes a process this class suspended. "not-suspended" when it did not (or it has since exited).</summary>
    public static string? Resume(uint pid, long startedMs)
    {
        lock (Gate)
        {
            Reap();
            if (!All.Remove((pid, startedMs), out var e)) return "not-suspended";
            Release(e, resume: true);
            Persist();
            return null;
        }
    }

    /// <summary>Everything this app suspended, after dropping processes that exited while suspended.</summary>
    public static List<Item> List()
    {
        lock (Gate)
        {
            Reap();
            return All.Values.Select(e => new Item(e.Pid, e.Started, e.Name, e.Since, e.Threads.Count)).OrderBy(i => i.Since).ToList();
        }
    }

    /// <summary>Forgets (and frees the handles of) processes that exited while suspended; there is nothing left to resume in them.</summary>
    public static int Reap()
    {
        lock (Gate)
        {
            if (All.Count == 0) return 0;
            var gone = All.Values.Where(e => ProcNative.WaitForSingleObject(e.Process, 0) == 0).ToList();
            foreach (var e in gone) { All.Remove((e.Pid, e.Started)); Release(e, resume: false); }
            if (gone.Count > 0) Persist();
            return gone.Count;
        }
    }

    /// <summary>Resumes everything (normal exit). Returns how many processes were resumed.</summary>
    public static int ResumeAll()
    {
        lock (Gate)
        {
            int n = All.Count;
            foreach (var e in All.Values) Release(e, resume: true);
            All.Clear();
            if (n > 0) Persist();
            return n;
        }
    }

    static void Release(Entry e, bool resume)
    {
        foreach (var th in e.Threads.Values)
        {
            if (resume) ProcNative.ResumeThread(th); // -1 when the thread has gone: nothing to do
            Native.CloseHandle(th);
        }
        e.Threads.Clear();
        if (e.Process != IntPtr.Zero) { Native.CloseHandle(e.Process); e.Process = IntPtr.Zero; }
    }

    // ---------------- survive a crash ----------------

    sealed class Saved
    {
        public uint Pid { get; set; }
        public long Started { get; set; }
        public string Name { get; set; } = "";
        public List<uint> Threads { get; set; } = new();
    }

    static void Persist()
    {
        try
        {
            if (All.Count == 0) { if (File.Exists(StatePath)) File.Delete(StatePath); return; }
            Directory.CreateDirectory(StateDir);
            var saved = All.Values.Select(e => new Saved { Pid = e.Pid, Started = e.Started, Name = e.Name, Threads = e.Threads.Keys.ToList() }).ToList();
            string tmp = StatePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(saved));
            File.Move(tmp, StatePath, true);
        }
        catch (Exception ex) { Log.Write("proc: state file", ex); }
    }

    /// <summary>Test hook: drops the in-memory record WITHOUT resuming, as a killed ResourceLens would. The state file stays.</summary>
    internal static void ForgetForTest()
    {
        lock (Gate)
        {
            foreach (var e in All.Values)
            {
                foreach (var th in e.Threads.Values) Native.CloseHandle(th);
                if (e.Process != IntPtr.Zero) Native.CloseHandle(e.Process);
            }
            All.Clear();
        }
    }

    /// <summary>
    /// At start: resumes what an earlier run of this app left suspended (it was killed or crashed). A process is touched
    /// only if it is still the same one (PID and start time) and the thread is still its own. Returns the number of threads resumed.
    /// </summary>
    public static int RecoverFromFile()
    {
        int resumed = 0;
        try
        {
            if (!File.Exists(StatePath)) return 0;
            var saved = JsonSerializer.Deserialize<List<Saved>>(File.ReadAllText(StatePath)) ?? new();
            foreach (var s in saved.Take(500))
            {
                IntPtr h = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION | ProcNative.SYNCHRONIZE, false, s.Pid);
                if (h == IntPtr.Zero) continue;
                try
                {
                    if (ProcNative.WaitForSingleObject(h, 0) == 0 || ProcNative.CreatedMs(h) != s.Started) continue;
                    if (ProcNative.UserSid(h) is not { } sid || !sid.AsSpan().SequenceEqual(ProcPolicy.MySid)) continue;
                    var live = ProcNative.ThreadsOf(s.Pid).ToHashSet();
                    foreach (uint tid in s.Threads.Where(live.Contains))
                    {
                        IntPtr th = ProcNative.OpenThread(ProcNative.THREAD_SUSPEND_RESUME, false, tid);
                        if (th == IntPtr.Zero) continue;
                        if (ProcNative.ResumeThread(th) != uint.MaxValue) resumed++;
                        Native.CloseHandle(th);
                    }
                    Log.Write($"proc: resumed {s.Name} (PID {s.Pid}), left suspended by an earlier run of ResourceLens");
                }
                finally { Native.CloseHandle(h); }
            }
            File.Delete(StatePath);
        }
        catch (Exception ex) { Log.Write("proc: recover", ex); }
        return resumed;
    }
}
