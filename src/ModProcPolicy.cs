using System.Runtime.InteropServices;
using System.Security.Principal;

namespace ResourceLens;

internal enum ProcAct { End, Adjust, Suspend, Window }

/// <summary>An opened process that has been proved to be the one the page named.</summary>
internal sealed class OpenProc : IDisposable
{
    public IntPtr H;
    public uint Pid;
    public long Started;
    /// <summary>Image name without ".exe" ("notepad").</summary>
    public string Name = "";

    public IntPtr Release() { var h = H; H = IntPtr.Zero; return h; }
    public void Dispose() { if (H != IntPtr.Zero) { Native.CloseHandle(H); H = IntPtr.Zero; } }
}

/// <summary>
/// Which processes ResourceLens may act on from the process-management features, and how a process is named safely.
/// A process is named by its PID and its start time together (a PID alone can be reused by another program after the
/// first one exits). Everything is checked against the live process on the handle that is then used for the action.
/// <para>
/// Refused for every action: ResourceLens itself (and any other ResourceLens.exe) and its WebView2 processes; the
/// kernel's critical processes (the <c>IsProcessCritical</c> flag, and the same name list as "End task" has);
/// processes of other users, of the system accounts, or in the system session 0. For suspending, in addition, the
/// shell and session infrastructure listed in <see cref="NotSuspended"/>.
/// </para>
/// </summary>
internal static class ProcPolicy
{
    /// <summary>
    /// Processes that are never suspended, by image name without ".exe": the desktop shell and what draws it (a frozen
    /// one leaves no taskbar, Start menu, or input method), the session's own infrastructure, service hosts (per-user
    /// services run in svchost inside the user's session), and the security components. A name list is a judgement,
    /// not Microsoft's list; the owner and the critical flag are checked as well.
    /// </summary>
    public static readonly string[] NotSuspended =
    {
        "explorer", "dwm", "csrss", "winlogon", "wininit", "smss", "services", "lsass", "LsaIso", "fontdrvhost", "LogonUI", "userinit",
        "sihost", "svchost", "ctfmon", "taskhostw", "RuntimeBroker", "ApplicationFrameHost", "ShellExperienceHost", "StartMenuExperienceHost",
        "SearchHost", "SearchApp", "TextInputHost", "LockApp", "ShellHost", "audiodg", "spoolsv",
        "SecurityHealthSystray", "SecurityHealthService", "MsMpEng", "NisSrv", "MpDefenderCoreService", "MsSense", "SgrmBroker",
    };

    static readonly HashSet<string> NotSuspendedSet = new(NotSuspended, StringComparer.OrdinalIgnoreCase);

    public static bool IsShellName(string name) => NotSuspendedSet.Contains(name);

    /// <summary>The user running ResourceLens (binary SID).</summary>
    public static byte[] MySid { get; } = WindowsIdentity.GetCurrent().User is { } u ? Bytes(u) : Array.Empty<byte>();

    static byte[] Bytes(SecurityIdentifier sid) { var b = new byte[sid.BinaryLength]; sid.GetBinaryForm(b, 0); return b; }

    /// <summary>True for the process this app runs in.</summary>
    public static bool IsSelf(uint pid) => pid == (uint)Environment.ProcessId;

    /// <summary>
    /// Opens <paramref name="pid"/> with <paramref name="access"/> and proves it started at <paramref name="startedMs"/>.
    /// Returns null on success, else a short code the page translates: invalid, not-running, changed (the PID now belongs
    /// to another process), access-denied, or a refusal from <see cref="Refuse"/>.
    /// </summary>
    public static string? Open(uint pid, long startedMs, uint access, ProcAct act, out OpenProc? proc)
    {
        proc = null;
        if (pid <= 4) return "critical";
        IntPtr h = Native.OpenProcess(access | ProcNative.PROCESS_QUERY_LIMITED_INFORMATION | ProcNative.SYNCHRONIZE, false, pid);
        bool full = h != IntPtr.Zero;
        if (!full)
        {
            int err = Marshal.GetLastWin32Error();
            if (err == 87 /* ERROR_INVALID_PARAMETER: no such process */) return "not-running";
            // Not allowed to act on it: say why when the reason is a rule, and "access-denied" when it is Windows.
            h = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == IntPtr.Zero) return err == 5 ? "access-denied" : "failed";
        }
        var p = new OpenProc { H = h, Pid = pid };
        try
        {
            if (ProcNative.WaitForSingleObject(h, 0) == 0) return "not-running"; // exited; the handle outlives it
            long created = ProcNative.CreatedMs(h);
            if (created == 0) return "failed";
            if (created != startedMs) return "changed";
            p.Started = created;
            string image = ProcNative.ImageName(h) ?? "";
            p.Name = image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? image[..^4] : image;
            if (Refuse(h, pid, created, p.Name, act) is { } why) return why;
            if (!full) return "access-denied";
            proc = p;
            p = null!;
            return null;
        }
        finally { p?.Dispose(); }
    }

    /// <summary>The rules above for one opened process (null = allowed).</summary>
    public static string? Refuse(IntPtr h, uint pid, long created, string name, ProcAct act)
    {
        if (pid <= 4) return "critical";
        if (IsSelf(pid) || name.Equals("ResourceLens", StringComparison.OrdinalIgnoreCase)) return "self";
        if (name.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase) && IsDescendantOfSelf(h, created)) return "self";
        if (ProcessControl.IsCriticalName(name)) return "critical";
        if (OwnerRefusal(h, pid) is { } why) return why;
        if (act == ProcAct.Suspend && IsShellName(name)) return "shell";
        return null;
    }

    /// <summary>
    /// The part of <see cref="Refuse"/> that needs no name, on an opened process (at least query-limited access): the
    /// kernel's critical flag, the system session 0, and the owner (the token's user must be the one running ResourceLens).
    /// Also used by the actions that name a process by PID only ("End task", priority and efficiency mode in the main table)
    /// and by every change the rules and ProBalance make (priority, affinity, EcoQoS, I/O priority, closing). Needed even
    /// though Windows checks access: an elevated ResourceLens holds the debug privilege (.NET's process class turns it on in
    /// every elevated process), and with it Windows lets it end or change almost any process.
    /// </summary>
    public static string? OwnerRefusal(IntPtr h, uint pid) =>
        ProcNative.IsProcessCritical(h, out int flag) && flag != 0 ? "critical" : OwnerPart(h, pid);

    /// <summary>Session and token user of an opened process (the part of <see cref="OwnerRefusal"/> that never changes while it lives).</summary>
    static string? OwnerPart(IntPtr h, uint pid)
    {
        // by PID, but safe: the open handle keeps the process object, so its PID cannot be given to another process meanwhile
        bool known = ProcNative.ProcessIdToSessionId(pid, out uint session);
        return OwnerDecision(false, known, session, known && session != 0 ? ProcNative.UserSid(h) : null, MySid);
    }

    /// <summary>
    /// The owner rule as a pure decision (for the self-test's table): the critical flag, then the session (unknown =
    /// refused), then the token user, which must be <paramref name="mine"/> (an unreadable owner is not provably the user's own).
    /// </summary>
    internal static string? OwnerDecision(bool critical, bool sessionKnown, uint session, byte[]? sid, byte[] mine)
    {
        if (critical) return "critical";
        if (!sessionKnown) return "access-denied";
        if (session == 0) return "session0";
        if (sid is null || mine.Length == 0) return "access-denied";
        if (!sid.AsSpan().SequenceEqual(mine)) return "not-yours";
        return null;
    }

    static readonly Dictionary<(uint, long), string?> OwnerCache = new();
    static readonly object OwnerGate = new();

    /// <summary>
    /// <see cref="OwnerRefusal"/> for the automatic paths (rules, ProBalance), which may ask about the same process again
    /// (ProBalance restrains and restores it, a rule is applied again from the page): the session and token-user answer is
    /// kept per process (PID and start time, read from the handle itself), so a process is looked up once in its life. The
    /// critical flag is read every time (a process can set it on itself later; one cheap query on the open handle).
    /// </summary>
    public static string? OwnerRefusalCached(IntPtr h, uint pid)
    {
        if (ProcNative.IsProcessCritical(h, out int flag) && flag != 0) return "critical";
        long created = ProcNative.CreatedMs(h);
        if (created == 0) return OwnerPart(h, pid); // no start time to key on: not remembered
        lock (OwnerGate)
            if (OwnerCache.TryGetValue((pid, created), out var hit)) return hit;
        string? why = OwnerPart(h, pid);
        lock (OwnerGate)
        {
            if (OwnerCache.Count > 4096) OwnerCache.Clear();
            OwnerCache[(pid, created)] = why;
        }
        return why;
    }

    static readonly HashSet<string> Noted = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// One line in errors.log the first time a feature skips a program by the owner rule (per feature and program name in
    /// this run), not one per process or sample: a refused program that keeps restarting does not fill the log.
    /// </summary>
    public static void NoteRefusal(string feature, string name)
    {
        lock (Noted)
        {
            if (Noted.Count >= 256 || !Noted.Add(feature + "|" + name)) return;
        }
        Log.Write($"{feature}: {name} skipped: another user's, a system (session 0) or a critical process (not changed by ResourceLens)");
    }

    /// <summary>Is this process one of ResourceLens's own descendants (WebView2's browser, GPU, renderer… processes)?</summary>
    static bool IsDescendantOfSelf(IntPtr h, long created)
    {
        uint cur = ProcNative.ParentOf(h);
        long curCreated = created;
        for (int depth = 0; depth < 12 && cur > 4; depth++)
        {
            if (IsSelf(cur)) return ProcNative.SelfCreatedMs <= curCreated;
            IntPtr ph = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, cur);
            if (ph == IntPtr.Zero) return false;
            try
            {
                long parentCreated = ProcNative.CreatedMs(ph);
                if (parentCreated == 0 || parentCreated > curCreated) return false; // that PID was reused: the real parent is gone
                curCreated = parentCreated;
                cur = ProcNative.ParentOf(ph);
            }
            finally { Native.CloseHandle(ph); }
        }
        return false;
    }
}

/// <summary>
/// Who owns a process, for the "user" column and the grouping (display only; ownership for acting is
/// <see cref="ProcPolicy.Refuse"/>). Names of well-known and service accounts come from Windows' local account lookup; for
/// another ordinary account (a domain SID) the lookup could ask a domain controller, so only its short SID is shown.
/// </summary>
internal static class ProcUsers
{
    static readonly Dictionary<(uint, long), (string? Name, bool Mine)> Cache = new();
    static readonly Dictionary<string, string> SidNames = new();
    static readonly object Gate = new();

    public static (string? Name, bool Mine) Of(uint pid, long startedMs)
    {
        if (pid <= 4) return pid == 4 ? ("NT AUTHORITY\\SYSTEM", false) : (null, false);
        lock (Gate)
            if (Cache.TryGetValue((pid, startedMs), out var hit)) return hit;
        (string? Name, bool Mine) result = (null, false);
        IntPtr h = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h != IntPtr.Zero)
        {
            try
            {
                // only a process that is still the one the page named (a PID may have been reused since)
                if (ProcNative.CreatedMs(h) == startedMs && ProcNative.UserSid(h) is { } sid)
                    result = (NameOfSid(sid), sid.AsSpan().SequenceEqual(ProcPolicy.MySid));
                else if (ProcNative.CreatedMs(h) != startedMs) return (null, false); // not cached: the answer is for another process
            }
            finally { Native.CloseHandle(h); }
        }
        lock (Gate)
        {
            if (Cache.Count > 4000) Cache.Clear();
            Cache[(pid, startedMs)] = result;
        }
        return result;
    }

    public static string NameOfSid(byte[] sidBytes)
    {
        var sid = new SecurityIdentifier(sidBytes, 0);
        string value = sid.Value;
        if (sidBytes.AsSpan().SequenceEqual(ProcPolicy.MySid)) return $"{Environment.UserDomainName}\\{Environment.UserName}";
        lock (Gate) if (SidNames.TryGetValue(value, out var cached)) return cached;
        string name;
        if (value.StartsWith("S-1-5-21-", StringComparison.Ordinal))
            name = "S-1-5-21-…-" + value[(value.LastIndexOf('-') + 1)..]; // another ordinary account: no lookup (it could reach a domain controller)
        else
        {
            try { name = ((NTAccount)sid.Translate(typeof(NTAccount))).Value; }
            catch { name = value; }
        }
        lock (Gate) SidNames[value] = name;
        return name;
    }
}
