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

    static object? Guard(Process p)
    {
        if (p.Id == Environment.ProcessId) return Fail("self");
        if (p.Id <= 4 || Critical.Contains(p.ProcessName)) return Fail("critical", p.ProcessName);
        return null;
    }

    static string Code(Exception ex) => ex switch
    {
        Win32Exception { NativeErrorCode: 5 } => "access-denied",
        ArgumentException => "not-running",
        InvalidOperationException => "not-running",
        _ => "failed",
    };

    public static object Kill(int pid, bool tree)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            if (Guard(p) is { } bad) return bad;
            p.Kill(tree);
            return new { ok = true, killed = 1 };
        }
        catch (Exception ex) { return Fail(Code(ex), ex.Message); }
    }

    /// <summary>"End task" on an application: every process with that executable name.</summary>
    public static object KillApp(string exe)
    {
        string name = Path.GetFileNameWithoutExtension(exe);
        if (Critical.Contains(name) || name.Equals("svchost", StringComparison.OrdinalIgnoreCase)) return Fail("critical", name);
        int killed = 0, failed = 0; string? err = null;
        foreach (var p in Process.GetProcessesByName(name))
        {
            using (p)
            {
                if (Guard(p) is not null) { failed++; continue; }
                try { p.Kill(true); killed++; }
                catch (Exception ex) { failed++; err ??= Code(ex); }
            }
        }
        return killed > 0 ? new { ok = true, killed, failed } : Fail(err ?? "not-running");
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
        try
        {
            using var p = Process.GetProcessById(pid);
            if (p.Id <= 4 || Critical.Contains(p.ProcessName)) return Fail("critical", p.ProcessName);
            p.PriorityClass = cls;
            return new { ok = true };
        }
        catch (Exception ex) { return Fail(Code(ex), ex.Message); }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetProcessInformation(IntPtr h, int cls, void* info, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetPriorityClass(IntPtr h, uint cls);

    /// <summary>Windows 11 Efficiency mode for another process: EcoQoS + idle priority (exactly what Task Manager does).</summary>
    public static object SetEfficiency(int pid, bool on)
    {
        if (pid <= 4 || pid == Environment.ProcessId) return Fail("critical");
        IntPtr h = OpenProcess(0x0200 /* PROCESS_SET_INFORMATION */, false, pid);
        if (h == IntPtr.Zero) return Fail(Marshal.GetLastWin32Error() == 5 ? "access-denied" : "not-running");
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
                else if (s.Folder is not null && Directory.Exists(s.Folder))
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
                if (path is not null && File.Exists(path))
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
        try
        {
            using var k = s.Hive.CreateSubKey(Approved + s.ApprovedName, true);
            var data = new byte[12];
            data[0] = enabled ? (byte)2 : (byte)3;
            if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(data, 4);
            k.SetValue(name, data, RegistryValueKind.Binary);
            return new { ok = true };
        }
        catch (UnauthorizedAccessException) { return new { ok = false, error = "access-denied" }; }
        catch (System.Security.SecurityException) { return new { ok = false, error = "access-denied" }; }
        catch (Exception ex) { return new { ok = false, error = "failed", detail = ex.Message }; }
    }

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
            list.Add(new
            {
                name = s.Name, display = s.Display, descr, pid = s.Pid == 0 ? (int?)null : s.Pid, account,
                status = s.State switch { 1 => "stopped", 2 => "starting", 3 => "stopping", 4 => "running", 5 => "continuing", 6 => "pausing", 7 => "paused", _ => "unknown" },
                startType = start switch { 0 => "boot", 1 => "system", 2 => delayed ? "auto-delayed" : "auto", 4 => "disabled", _ => "manual" },
                canStart = verdict.CanStart, canStop = verdict.CanStop,
                noStart = verdict.StartRefusal, noStop = verdict.StopRefusal,
            });
        }
        return list;
    }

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
                res = SHLoadIndirectString(raw, sb, sb.Capacity, IntPtr.Zero) == 0 ? sb.ToString() : null;
            }
            return DescrCache[name] = res;
        }
    }

}
