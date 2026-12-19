using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ResourceLens;

/// <summary>Task-Manager-style actions: end task / tree, priority, efficiency mode.</summary>
internal static unsafe class ProcessControl
{
    /// <summary>Killing these crashes or locks Windows; Task Manager also refuses or warns.</summary>
    static readonly HashSet<string> Critical = new(StringComparer.OrdinalIgnoreCase)
    {
        "System", "Registry", "Idle", "Secure System", "Memory Compression", "smss", "csrss", "wininit", "winlogon",
        "services", "lsass", "LsaIso", "fontdrvhost", "dwm",
    };

    /// <summary>The same list as <see cref="Guard"/>, by image name without ".exe" (the process-management module shares it).</summary>
    internal static bool IsCriticalName(string name) => Critical.Contains(name);

    static object Fail(string code, string? detail = null) => new { ok = false, error = code, detail };

    static string? GuardCode(Process p) => p.Id == Environment.ProcessId ? "self" : p.Id <= 4 || Critical.Contains(p.ProcessName) ? "critical" : null;

    static object? Guard(Process p) => GuardCode(p) switch { "self" => Fail("self"), "critical" => Fail("critical", p.ProcessName), _ => null };

    static string Code(Exception ex) => ex switch
    {
        Win32Exception { NativeErrorCode: 5 } => "access-denied",
        ArgumentException => "not-running",
        InvalidOperationException => "not-running",
        _ => "failed",
    };

    /// <summary>
    /// "End process" / "End process tree" from the main table. Every process is ended on a handle that first passed
    /// <see cref="ProcPolicy.OwnerRefusal"/> (the user's own, not in session 0, not critical): the root, and in a tree each
    /// descendant on its own (one that fails is left running and counted). A tree that holds ResourceLens is refused.
    /// </summary>
    public static object Kill(int pid, bool tree)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            if (Guard(p) is { } bad) return bad;
            var (killed, failed, err) = EndTree((uint)pid, tree, tree ? Links() : null);
            return killed > 0 ? new { ok = true, killed, failed } : Fail(err ?? "failed", p.ProcessName);
        }
        catch (Exception ex) { return Fail(Code(ex), ex.Message); }
    }

    /// <summary>"End task" on an application: every process with that executable name, each with its tree.</summary>
    public static object KillApp(string exe)
    {
        string name = Path.GetFileNameWithoutExtension(exe);
        if (Critical.Contains(name) || name.Equals("svchost", StringComparison.OrdinalIgnoreCase)) return Fail("critical", name);
        int killed = 0, failed = 0; string? err = null;
        var links = Links();
        foreach (var p in Process.GetProcessesByName(name))
        {
            using (p)
            {
                if (GuardCode(p) is { } bad) { failed++; err ??= bad; continue; }
                var (k, f, e) = EndTree((uint)p.Id, true, links);
                killed += k; failed += f; err ??= e;
            }
        }
        return killed > 0 ? new { ok = true, killed, failed } : Fail(err ?? "not-running");
    }

    /// <summary>Ends <paramref name="root"/> and, with <paramref name="links"/>, its descendants; each one checked on its own handle.</summary>
    static (int Killed, int Failed, string? Error) EndTree(uint root, bool tree, List<(uint Pid, uint Parent, long Created)>? links)
    {
        IntPtr q = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, root);
        if (q == IntPtr.Zero) return (0, 1, Marshal.GetLastWin32Error() == 5 ? "access-denied" : "not-running");
        long created = ProcNative.CreatedMs(q);
        Native.CloseHandle(q);
        if (created == 0) return (0, 1, "failed");
        var kids = tree && links is not null ? Descendants(links, root, created) : new List<(uint Pid, long Created)>();
        if (kids.Exists(k => ProcPolicy.IsSelf(k.Pid))) return (0, 1, "self"); // as .NET's own tree kill refuses too
        string? err = EndOne(root, created);
        if (err is not null) return (0, 1, err);
        int killed = 1, failed = 0;
        foreach (var k in kids)
            if (EndOne(k.Pid, k.Created) is { } e) { failed++; err ??= e; } else killed++;
        return (killed, failed, err);
    }

    /// <summary>Ends one process if it is still the one that started at <paramref name="created"/> and passes the owner rule.</summary>
    static string? EndOne(uint pid, long created)
    {
        if (pid <= 4) return "critical";
        if (ProcPolicy.IsSelf(pid)) return "self";
        IntPtr h = Native.OpenProcess(ProcNative.PROCESS_TERMINATE | ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return Marshal.GetLastWin32Error() == 5 ? "access-denied" : "not-running";
        try
        {
            if (ProcNative.WaitForSingleObject(h, 0) == 0 || ProcNative.CreatedMs(h) != created) return "not-running";
            if (ProcPolicy.OwnerRefusal(h, pid) is { } why) return why;
            return ProcNative.TerminateProcess(h, 1) ? null : Marshal.GetLastWin32Error() == 5 ? "access-denied" : "failed";
        }
        finally { Native.CloseHandle(h); }
    }

    /// <summary>Parent PID and start time of every process that can be queried (one pass, for tree actions).</summary>
    internal static List<(uint Pid, uint Parent, long Created)> Links()
    {
        var links = new List<(uint, uint, long)>();
        foreach (var pr in Process.GetProcesses())
            using (pr)
            {
                IntPtr h = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pr.Id);
                if (h == IntPtr.Zero) continue;
                try { links.Add(((uint)pr.Id, ProcNative.ParentOf(h), ProcNative.CreatedMs(h))); }
                finally { Native.CloseHandle(h); }
            }
        return links;
    }

    /// <summary>The descendants of a process. A child counts only if it started after its parent (a parent PID can be reused).</summary>
    internal static List<(uint Pid, long Created)> Descendants(List<(uint Pid, uint Parent, long Created)> links, uint root, long rootCreated)
    {
        var found = new List<(uint Pid, long Created)>();
        var seen = new HashSet<uint> { root };
        var queue = new Queue<(uint Pid, long Created)>();
        queue.Enqueue((root, rootCreated));
        while (queue.Count > 0 && found.Count < 4096)
        {
            var (pid, created) = queue.Dequeue();
            foreach (var l in links)
                if (l.Parent == pid && l.Created >= created && seen.Add(l.Pid))
                {
                    found.Add((l.Pid, l.Created));
                    queue.Enqueue((l.Pid, l.Created));
                }
        }
        return found;
    }

    /// <summary>
    /// The five levels the menu offers. "Realtime" is deliberately absent (a busy realtime process starves input and
    /// the system itself), and an unknown word is an error rather than a silent "normal".
    /// </summary>
    static ProcessPriorityClass? PriorityOf(string level) => level switch
    {
        "high" => ProcessPriorityClass.High,
        "above" => ProcessPriorityClass.AboveNormal,
        "normal" => ProcessPriorityClass.Normal,
        "below" => ProcessPriorityClass.BelowNormal,
        "idle" => ProcessPriorityClass.Idle,
        _ => null,
    };

    public static object SetPriority(int pid, string level)
    {
        if (PriorityOf(level) is not { } cls) return Fail("invalid", "level");
        IntPtr h = OpenToChange(pid, out var refused);
        if (h == IntPtr.Zero) return refused!;
        try
        {
            uint win = cls switch
            {
                ProcessPriorityClass.High => 0x80u, ProcessPriorityClass.AboveNormal => 0x8000u, ProcessPriorityClass.BelowNormal => 0x4000u,
                ProcessPriorityClass.Idle => 0x40u, _ => 0x20u, /* HIGH, ABOVE_NORMAL, BELOW_NORMAL, IDLE, NORMAL _PRIORITY_CLASS */
            };
            return SetPriorityClass(h, win) ? new { ok = true } : Fail(Marshal.GetLastWin32Error() == 5 ? "access-denied" : "failed");
        }
        finally { Native.CloseHandle(h); }
    }

    /// <summary>
    /// Opens a process the main table names by PID for a change (priority, efficiency mode). Refused, on the handle that
    /// is then used: ResourceLens itself, the critical processes (by name and by the kernel's flag), and every process that
    /// is not the user's own or runs in session 0 (<see cref="ProcPolicy.OwnerRefusal"/>; an elevated ResourceLens would
    /// otherwise be let through by the debug privilege). When Windows refuses the access, the rule is still read on a
    /// query-only handle, so a process ResourceLens would refuse anyway is reported as such rather than as "needs admin".
    /// </summary>
    internal static IntPtr OpenToChange(int pid, out object? refused)
    {
        refused = null;
        if (pid == Environment.ProcessId) { refused = Fail("self"); return IntPtr.Zero; }
        if (pid <= 4) { refused = Fail("critical"); return IntPtr.Zero; }
        IntPtr h = Native.OpenProcess(ProcNative.PROCESS_SET_INFORMATION | ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
        bool full = h != IntPtr.Zero;
        if (!full)
        {
            int err = Marshal.GetLastWin32Error();
            h = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, (uint)pid);
            if (h == IntPtr.Zero) { refused = Fail(err == 5 ? "access-denied" : "not-running"); return IntPtr.Zero; }
        }
        string image = ProcNative.ImageName(h) ?? "";
        string name = image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? image[..^4] : image;
        string? why = Critical.Contains(name) ? "critical" : ProcPolicy.OwnerRefusal(h, (uint)pid) ?? (full ? null : "access-denied");
        if (why is null) return h;
        Native.CloseHandle(h);
        refused = Fail(why, name);
        return IntPtr.Zero;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetProcessInformation(IntPtr h, int cls, void* info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetPriorityClass(IntPtr h, uint cls);

    /// <summary>Windows 11 Efficiency mode for another process: EcoQoS + idle priority (exactly what Task Manager does).</summary>
    public static object SetEfficiency(int pid, bool on)
    {
        IntPtr h = OpenToChange(pid, out var refused);
        if (h == IntPtr.Zero) return refused!;
        try
        {
            uint* st = stackalloc uint[3];
            st[0] = 1; st[1] = on ? 1u : 0u; st[2] = on ? 1u : 0u;
            bool a = SetProcessInformation(h, 4, st, 12);
            bool b = SetPriorityClass(h, on ? 0x40u /* IDLE */ : 0x20u /* NORMAL */);
            return a || b ? new { ok = true } : Fail("failed");
        }
        finally { Native.CloseHandle(h); }
    }
}

/// <summary>Startup apps, like Task Manager's "Startup apps" page, with enable/disable via StartupApproved.</summary>
internal static class StartupApps
{
    const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

    sealed record Source(string Id, RegistryKey Hive, string? RunKey, string? Folder, string ApprovedName);

    static IEnumerable<Source> Sources() => new[]
    {
        new Source("hkcu", Registry.CurrentUser, @"Software\Microsoft\Windows\CurrentVersion\Run", null, "Run"),
        new Source("hklm", Registry.LocalMachine, @"Software\Microsoft\Windows\CurrentVersion\Run", null, "Run"),
        new Source("hklm32", Registry.LocalMachine, @"Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run", null, "Run32"),
        new Source("folder", Registry.CurrentUser, null, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "StartupFolder"),
        new Source("folderall", Registry.LocalMachine, null, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "StartupFolder"),
    };

    public static List<object> List()
    {
        var list = new List<object>();
        foreach (var s in Sources())
        {
            var entries = new List<(string Name, string Command, string? Path)>();
            try
            {
                if (s.RunKey is not null)
                {
                    using var k = s.Hive.OpenSubKey(s.RunKey);
                    foreach (var n in k?.GetValueNames() ?? Array.Empty<string>())
                    {
                        if (string.IsNullOrEmpty(n)) continue;
                        string cmd = k!.GetValue(n)?.ToString() ?? "";
                        entries.Add((n, cmd, ExeFromCommand(cmd)));
                    }
                }
                // a Startup folder redirected to a share is not opened (listing it would connect to the server)
                else if (s.Folder is not null && IconUtil.IsLocalFile(s.Folder) && Directory.Exists(s.Folder))
                {
                    foreach (var f in Directory.GetFiles(s.Folder))
                    {
                        if (Path.GetFileName(f).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                        string target = f.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) ? ResolveShortcut(f) ?? f : f;
                        entries.Add((Path.GetFileName(f), f, target));
                    }
                }
            }
            catch { }

            foreach (var (name, cmd, path) in entries)
            {
                bool enabled = true;
                try
                {
                    using var ak = s.Hive.OpenSubKey(Approved + s.ApprovedName);
                    if (ak?.GetValue(name) is byte[] b && b.Length > 0) enabled = (b[0] & 1) == 0;
                }
                catch { }
                string? publisher = null, descr = null;
                // The program a Run value or a shortcut names is looked at only on a local drive: a UNC or WebDAV path, or a
                // drive mapped to a share, would open a connection (with the user's NTLM credentials) just by listing the
                // page. Such an item is shown without publisher and description (security review 9, L1).
                if (IconUtil.IsLocalFile(path) && File.Exists(path))
                {
                    try
                    {
                        var v = FileVersionInfo.GetVersionInfo(path);
                        publisher = string.IsNullOrWhiteSpace(v.CompanyName) ? null : v.CompanyName.Trim();
                        descr = string.IsNullOrWhiteSpace(v.FileDescription) ? null : v.FileDescription.Trim();
                    }
                    catch { }
                }
                list.Add(new
                {
                    id = $"{s.Id}|{name}", name = Path.GetFileNameWithoutExtension(name), descr, command = ProcessDetails.Redact(cmd), path,
                    publisher, source = s.Id, enabled, needsAdmin = s.Hive == Registry.LocalMachine,
                    // phase 5: the user's own entries can be deleted (and restored); not the app's own autostart entry
                    canDelete = (s.Id == "folder" || s.Id == "hkcu") && !(s.Id == "hkcu" && name == ModSysStartup.OwnRunValue),
                });
            }
        }
        return list;
    }

    public static object SetEnabled(string id, bool enabled)
    {
        int bar = id.IndexOf('|');
        if (bar < 0) return new { ok = false, error = "failed" };
        var s = Sources().FirstOrDefault(x => x.Id == id[..bar]);
        if (s is null) return new { ok = false, error = "failed" };
        string name = id[(bar + 1)..];
        // All-users entries: through the elevated helper's startup.set (one Windows prompt per change), which checks
        // the entry again and writes only its StartupApproved value.
        if (s.Hive == Registry.LocalMachine)
        {
            if (!EntryLooksValid(name)) return new { ok = false, error = "invalid" };
            int code = ElevatedClient.Run("startup.set", s.Id, name, enabled ? "1" : "0");
            string? error = ElevatedClient.Error(code);
            return new { ok = error is null, error, detail = ElevatedClient.Detail(code) };
        }
        try
        {
            WriteApproved(s, name, enabled);
            return new { ok = true };
        }
        catch (UnauthorizedAccessException) { return new { ok = false, error = "access-denied" }; }
        catch (System.Security.SecurityException) { return new { ok = false, error = "access-denied" }; }
        catch (Exception ex) { return new { ok = false, error = "failed", detail = ex.Message }; }
    }

    static void WriteApproved(Source s, string name, bool enabled)
    {
        using var k = s.Hive.CreateSubKey(Approved + s.ApprovedName, true);
        var data = new byte[12];
        data[0] = enabled ? (byte)2 : (byte)3;
        if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
        k.SetValue(name, data, RegistryValueKind.Binary);
    }

    // ---- the elevated helper's startup.set <hklm|hklm32|folderall> <entry> <0|1> (ElevatedHelper.Ops) ----

    /// <summary>The all-users sources: the only ones startup.set accepts.</summary>
    public static bool MachineSourceLooksValid(string? source) => source is "hklm" or "hklm32" or "folderall";

    /// <summary>Text check of an entry name (a Run value name or a file name in the Startup folder).</summary>
    public static bool EntryLooksValid(string? name) =>
        name is { Length: > 0 and <= 260 } && !name.Any(char.IsControl) && !name.Contains('"') && name.Trim().Length > 0;

    /// <summary>
    /// startup.set: the entry must exist in that all-users source right now (a Run value, or a file directly in the
    /// common Startup folder); then only its StartupApproved value is written. Nothing is deleted or created elsewhere.
    /// </summary>
    public static int SetMachine(string source, string entry, bool enabled, bool dryRun)
    {
        if (!MachineSourceLooksValid(source) || !EntryLooksValid(entry)) return ElevatedHelper.BadArgument;
        var s = Sources().First(x => x.Id == source);
        try
        {
            bool exists;
            if (s.RunKey is not null)
            {
                using var k = s.Hive.OpenSubKey(s.RunKey);
                exists = k?.GetValueNames().Contains(entry, StringComparer.OrdinalIgnoreCase) == true;
            }
            else
            {
                // a file name only: no folder part, no "..", and the file lies directly in the common Startup folder
                if (entry.IndexOfAny(new[] { '\\', '/', ':' }) >= 0 || entry is "." or ".." || entry.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return ElevatedHelper.BadArgument;
                exists = s.Folder is not null && IconUtil.IsLocalFile(s.Folder) && File.Exists(Path.Combine(s.Folder, entry));
            }
            if (!exists) return ElevatedHelper.Gone;
            if (dryRun) return ElevatedHelper.Ok;
            WriteApproved(s, entry, enabled);
            return ElevatedHelper.Ok;
        }
        catch (UnauthorizedAccessException) { return ElevatedHelper.Win32 | 5; }
        catch (System.Security.SecurityException) { return ElevatedHelper.Win32 | 5; }
        catch { return ElevatedHelper.Failed; }
    }

    /// <summary>The per-user sources and where they live (for the deleted-entries store, ModSysStartup).</summary>
    internal const string UserRunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string UserApprovedRun = Approved + "Run";
    internal const string UserApprovedFolder = Approved + "StartupFolder";
    // The folder itself for delete / restore: StartupFolder.Resolve (ModSysStartup.cs), which checks where it really is.

    static string? ExeFromCommand(string cmd)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
        if (cmd.StartsWith('"'))
        {
            int e = cmd.IndexOf('"', 1);
            return e > 1 ? cmd[1..e] : null;
        }
        int exe = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
        return exe > 0 ? cmd[..(exe + 4)] : cmd.Split(' ')[0];
    }

    static string? ResolveShortcut(string lnk)
    {
        try
        {
            var t = Type.GetTypeFromProgID("WScript.Shell");
            if (t is null) return null;
            object shell = Activator.CreateInstance(t)!;
            try
            {
                object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { lnk })!;
                try { return sc.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, sc, null) as string; }
                finally { Marshal.FinalReleaseComObject(sc); }
            }
            finally { Marshal.FinalReleaseComObject(shell); }
        }
        catch { return null; }
    }
}

/// <summary>
/// Windows services, like Task Manager's "Services" page. Start / stop / restart go through the elevated helper
/// (<see cref="ElevatedClient"/>): this class only lists, and says per service which actions ResourceLens offers.
/// </summary>
internal static class ServicesInfo
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int SHLoadIndirectString(string src, StringBuilder outBuf, int cch, IntPtr reserved);

    static readonly Dictionary<string, string?> DescrCache = new(StringComparer.OrdinalIgnoreCase);

    public static List<object> List()
    {
        var list = new List<object>();
        var hosts = new Dictionary<int, ServiceHost>(); // services sharing a process are looked up once
        foreach (var s in ServiceOps.Enumerate() ?? new())
        {
            int start = 3; bool delayed = false; string? descr = null, account = null;
            int? prot = 0;
            try
            {
                using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{s.Name}");
                if (k?.GetValue("Start") is int st) start = st;
                delayed = k?.GetValue("DelayedAutostart") is int d && d == 1;
                account = k?.GetValue("ObjectName") as string;
                descr = Describe(s.Name, k?.GetValue("Description") as string);
                prot = k is null ? null : k.GetValue("LaunchProtected") is int lp ? lp : 0;
            }
            catch { prot = null; }
            // For display only (which buttons to show): the action itself is checked again from the service handle. A
            // host this unelevated app cannot read is left to the elevated helper, which refuses if it cannot either.
            if (!hosts.TryGetValue(s.Pid, out var host)) hosts[s.Pid] = host = ServiceOps.Host(s.Pid);
            var verdict = ServicePolicy.NameLooksValid(s.Name)
                ? ServicePolicy.Evaluate(s.Name, s.Type, s.State, s.ControlsAccepted, start, prot, host)
                : new ServiceVerdict("invalid", "invalid");
            // Phase 5: which start types the page offers (the helper decides again from the service handle).
            // startTypes: the types it may be set to (the current one included); noStartType: why there is nothing else.
            var startTypes = new List<string>(4);
            string? noStartType = ServicePolicy.NameLooksValid(s.Name) ? null : "invalid", firstRefusal = null;
            string current = start == 2 && delayed ? "auto-delayed" : start switch { 2 => "auto", 3 => "manual", 4 => "disabled", _ => "" };
            if (noStartType is null)
                foreach (var target in StartTypeNames)
                {
                    string? why = ServicePolicy.StartTypeRefusal(s.Name, s.Type, s.State, s.ControlsAccepted, start, prot, host, ServicePolicy.StartTypeFromText(target)!.Value.Start);
                    if (why is null) startTypes.Add(target);
                    else firstRefusal ??= why;
                }
            if (noStartType is null && !startTypes.Any(x => x != current)) noStartType = firstRefusal;
            list.Add(new
            {
                name = s.Name, display = s.Display, descr, pid = s.Pid == 0 ? (int?)null : s.Pid, account,
                status = s.State switch { 1 => "stopped", 2 => "starting", 3 => "stopping", 4 => "running", 5 => "continuing", 6 => "pausing", 7 => "paused", _ => "unknown" },
                startType = start switch { 0 => "boot", 1 => "system", 2 => delayed ? "auto-delayed" : "auto", 4 => "disabled", _ => "manual" },
                canStart = verdict.CanStart, canStop = verdict.CanStop,
                noStart = verdict.StartRefusal, noStop = verdict.StopRefusal,
                startTypes, noStartType,
            });
        }
        return list;
    }

    static readonly string[] StartTypeNames = { "auto", "auto-delayed", "manual", "disabled" };

    /// <summary>
    /// The dashboard's start / stop / restart. Both words come from the page and are treated as untrusted: the action
    /// must be one of the three, and the name goes through the helper's validation (text, then the service control
    /// manager's own list, then the policy) before anything is asked of Windows.
    /// </summary>
    public static object Control(string name, string action)
    {
        ServiceAction? act = action switch { "start" => ServiceAction.Start, "stop" => ServiceAction.Stop, "restart" => ServiceAction.Restart, _ => null };
        if (act is null) return new { ok = false, error = "invalid", detail = "action" };
        if (!ServicePolicy.NameLooksValid(name)) return new { ok = false, error = "invalid", detail = "name" };
        // Why a protected service is refused (for the message); the helper folds every reason into one exit code.
        if (ServiceOps.Run(act.Value, name, dryRun: true, out string? reason) == ElevatedHelper.Protected)
            return new { ok = false, error = "protected", detail = reason };
        int code = ElevatedClient.Run("service." + action, name);
        string? error = ElevatedClient.Error(code);
        if (error is null) return new { ok = true };
        return new { ok = false, error, detail = ElevatedClient.Detail(code) };
    }

    static string? Describe(string name, string? raw)
    {
        if (string.IsNullOrEmpty(raw)) return null;
        lock (DescrCache)
        {
            if (DescrCache.TryGetValue(name, out var c)) return c;
            string? res = raw;
            if (raw.StartsWith('@'))
            {
                var sb = new StringBuilder(1024);
                // "@\\server\x.dll,-1" is not loaded: SHLoadIndirectString would reach the share (L1)
                res = LocalIndirect(raw) is { } local && SHLoadIndirectString(local, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : null;
            }
            return DescrCache[name] = res;
        }
    }

    /// <summary>
    /// The indirect string to hand to SHLoadIndirectString (which loads the file it names), or null: a file on a local
    /// drive ("@%SystemRoot%\system32\x.dll,-101"), a bare file name that is in System32 (rewritten to that full path, so
    /// the DLL search path — which may hold a share — is never walked), or a package resource with no file ("@{…}").
    /// </summary>
    internal static string? LocalIndirect(string raw)
    {
        if (raw.StartsWith("@{", StringComparison.Ordinal)) return raw;
        string file = raw[1..], rest = "";
        int comma = file.LastIndexOf(',');
        if (comma > 0) { rest = file[comma..]; file = file[..comma]; }
        file = Environment.ExpandEnvironmentVariables(file.Trim().Trim('"'));
        if (file.Length > 0 && file.IndexOfAny(['\\', '/', ':']) < 0)
        {
            string sys = Path.Combine(Environment.SystemDirectory, file);
            return File.Exists(sys) ? "@" + sys + rest : null;
        }
        return IconUtil.IsLocalFile(file) ? raw : null;
    }

}
