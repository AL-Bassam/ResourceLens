using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace ResourceLens;

/// <summary>
/// Phase 5 in `--selftest` / `--selftest-admin`: the new helper operations (service.starttype, firewall.block,
/// firewall.unblock, startup.set, tcp.close) and the rules behind them.
/// Unelevated (`--selftest`) nothing is changed: every helper call is refused by its text checks, stopped by the
/// missing elevation, or a dry run. Elevated (`--selftest-admin`) the operations are exercised for real on targets the
/// test makes itself or names explicitly, and everything is put back as it was (see <see cref="CheckSysElevated"/>).
/// </summary>
internal static partial class SelfTest
{
    const string NoSuchExe = @"C:\ResourceLensSelfTest\no-such-program.exe";

    static bool CheckSys(StringBuilder sb)
    {
        var c = new Checks(sb, "phase 5 helper operations");
        bool admin = Native.IsUserAnAdmin();
        string tag = "ResourceLensSelfTest-" + Guid.NewGuid().ToString("N")[..12];

        // ---- the allow-list: exactly these operations are new; nothing that deletes or kills is there
        c.That("new operations are known", new[] { "service.starttype", "firewall.block", "firewall.unblock", "startup.set", "tcp.close" }.All(ElevatedHelper.IsKnown));
        c.That("no delete / kill / shell operation", !new[] { "service.delete", "service.config", "startup.delete", "tcp.kill", "process.kill", "firewall.add", "firewall.delete", "task.delete" }.Any(ElevatedHelper.IsKnown));

        // ---- refused by the text checks, in a real child process (exit code 11)
        foreach (var (what, req) in new (string, string[])[]
        {
            ("start type: missing type", ["service.starttype", NoSuchService]),
            ("start type: boot is not offered", ["service.starttype", NoSuchService, "boot"]),
            ("start type: system is not offered", ["service.starttype", NoSuchService, "system"]),
            ("start type: names are exact", ["service.starttype", NoSuchService, "Disabled"]),
            ("start type: number instead of a name", ["service.starttype", NoSuchService, "4"]),
            ("start type: slash in the name", ["service.starttype", "a/b", "manual"]),
            ("start type: extra argument", ["service.starttype", NoSuchService, "manual", "x"]),
            ("block: a bare name", ["firewall.block", "notepad.exe"]),
            ("block: relative path", [@"firewall.block", @"..\x\a.exe"]),
            ("block: network path", ["firewall.block", @"\\server\share\a.exe"]),
            ("block: not an .exe", ["firewall.block", @"C:\x\a.dll"]),
            ("block: environment variable", ["firewall.block", @"C:\x\%windir%.exe"]),
            ("block: trailing space", ["firewall.block", @"C:\x\a.exe "]),
            ("block: wildcard", ["firewall.block", @"C:\x\*.exe"]),
            ("unblock: a path", ["firewall.unblock", @"C:\x\a.exe"]),
            ("unblock: not an .exe", ["firewall.unblock", "a.txt"]),
            ("unblock: wildcard", ["firewall.unblock", "*.exe"]),
            ("startup: per-user source refused (it needs no helper)", ["startup.set", "hkcu", tag, "1"]),
            ("startup: unknown source", ["startup.set", "hklm64", tag, "1"]),
            ("startup: state other than 0 / 1", ["startup.set", "hklm", tag, "2"]),
            ("startup: empty entry", ["startup.set", "hklm", "", "1"]),
            ("startup: missing state", ["startup.set", "hklm", tag]),
            ("tcp: four arguments", ["tcp.close", "127.0.0.1", "1", "127.0.0.1", "2"]),
            ("tcp: IPv6", ["tcp.close", "::1", "1", "::1", "2", "1000"]),
            ("tcp: short address", ["tcp.close", "127.1", "1", "127.0.0.1", "2", "1000"]),
            ("tcp: leading zero in an address", ["tcp.close", "127.0.0.01", "1", "127.0.0.1", "2", "1000"]),
            ("tcp: port 0", ["tcp.close", "127.0.0.1", "0", "127.0.0.1", "2", "1000"]),
            ("tcp: port 65536", ["tcp.close", "127.0.0.1", "65536", "127.0.0.1", "2", "1000"]),
            ("tcp: leading zero in a port", ["tcp.close", "127.0.0.1", "080", "127.0.0.1", "2", "1000"]),
            ("tcp: hex pid", ["tcp.close", "127.0.0.1", "1", "127.0.0.1", "2", "0x10"]),
            ("tcp: negative pid", ["tcp.close", "127.0.0.1", "1", "127.0.0.1", "2", "-5"]),
            ("tcp: the System process", ["tcp.close", "127.0.0.1", "1", "127.0.0.1", "2", "4"]),
            ("tcp: a listener (no remote end)", ["tcp.close", "0.0.0.0", "135", "0.0.0.0", "0", "1000"]),
        })
            c.Code("child: " + what, HelperChild(req), ElevatedHelper.BadArgument);

        // ---- valid text: unelevated the helper stops at the elevation check (12). Targets that do not exist, so an
        // elevated run of this test changes nothing either.
        c.Code("child: start type needs elevation", HelperChild("service.starttype", NoSuchService, "manual"), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);
        c.Code("child: block needs elevation", HelperChild("firewall.block", NoSuchExe), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);
        c.Code("child: startup.set needs elevation", HelperChild("startup.set", "hklm", tag, "0"), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);
        c.Code("child: tcp.close needs elevation", HelperChild("tcp.close", "127.0.0.1", "1", "127.0.0.1", "2", "999999"), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);
        if (!admin) c.Code("child: unblock needs elevation", HelperChild("firewall.unblock", "ResourceLensSelfTestNone.exe"), ElevatedHelper.NotElevated);
        // started the way ElevatedClient starts it: five arguments arrive whole
        c.Code("shell-started child: tcp.close gets its five arguments", ShellChild("tcp.close", "127.0.0.1", "1", "127.0.0.1", "2", "999999"), admin ? ElevatedHelper.Gone : ElevatedHelper.NotElevated);

        // ---- dry runs: the state checks the helper makes before acting
        c.Code("dry: RpcSs cannot be disabled", Dry("service.starttype", "RpcSs", "disabled"), ElevatedHelper.Protected);
        c.Code("dry: RpcSs cannot be set to manual", Dry("service.starttype", "RpcSs", "manual"), ElevatedHelper.Protected);
        c.Code("dry: the firewall service's start type is fixed", Dry("service.starttype", "mpssvc", "manual"), ElevatedHelper.Protected);
        c.Code("dry: Windows Update's start type is fixed", Dry("service.starttype", "wuauserv", "disabled"), ElevatedHelper.Protected);
        c.Code("dry: missing service", Dry("service.starttype", NoSuchService, "manual"), ElevatedHelper.Gone);
        ServiceOps.SetStartType("RpcSs", "disabled", dryRun: true, out string? why);
        c.That("dry: the reason is given", why == "critical", why);
        var deps = ServiceOps.Dependents("RpcSs");
        c.That("dependents of RpcSs are found without rights on its handle", deps is { Count: > 0 }, deps is null ? "null" : "none");
        c.That("dependents of a missing service: unknown", ServiceOps.Dependents(NoSuchService) is null);
        string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        c.Code("dry: blocking svchost is refused", Dry("firewall.block", Path.Combine(sys32, "svchost.exe")), ElevatedHelper.Protected);
        c.Code("dry: blocking lsass is refused", Dry("firewall.block", Path.Combine(sys32, "lsass.exe")), ElevatedHelper.Protected);
        c.Code("dry: blocking a missing program", Dry("firewall.block", NoSuchExe), ElevatedHelper.Gone);
        c.Code("dry: blocking an ordinary program passes", Dry("firewall.block", Path.Combine(sys32, "notepad.exe")), ElevatedHelper.Ok);
        c.Code("dry: unblocking passes", Dry("firewall.unblock", "notepad.exe"), ElevatedHelper.Ok);
        c.Code("dry: startup.set on a missing entry", Dry("startup.set", "hklm", tag, "0"), ElevatedHelper.Gone);
        c.Code("dry: startup.set on a missing 32-bit entry", Dry("startup.set", "hklm32", tag, "0"), ElevatedHelper.Gone);
        c.Code("dry: startup.set on a missing file", Dry("startup.set", "folderall", tag + ".lnk", "0"), ElevatedHelper.Gone);
        c.Code("dry: startup.set with a folder in the file name", Dry("startup.set", "folderall", @"..\x.lnk", "1"), ElevatedHelper.BadArgument);
        c.Code("dry: startup.set with a drive in the file name", Dry("startup.set", "folderall", @"C:x.lnk", "1"), ElevatedHelper.BadArgument);
        using (var k = Registry.LocalMachine.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
            if (k?.GetValueNames().FirstOrDefault(n => n.Length > 0 && StartupApps.EntryLooksValid(n)) is { } existing)
                c.Code("dry: startup.set on an existing all-users entry passes", Dry("startup.set", "hklm", existing, "1"), ElevatedHelper.Ok);

        // ---- tcp.close: a connection of this test's own (loopback) passes the dry run; anyone else's does not
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            using var client = new TcpClient(AddressFamily.InterNetwork);
            client.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            using var server = listener.AcceptTcpClient();
            var le = (IPEndPoint)client.Client.LocalEndPoint!;
            var re = (IPEndPoint)client.Client.RemoteEndPoint!;
            string pid = Environment.ProcessId.ToString();
            string[] own = ["tcp.close", le.Address.ToString(), le.Port.ToString(), re.Address.ToString(), re.Port.ToString(), pid];
            c.Code("dry: this test's own connection may be closed", Dry(own), ElevatedHelper.Ok);
            c.Code("dry: the same connection under another pid", Dry([.. own[..5], "999999"]), ElevatedHelper.Gone);
            c.Code("dry: the reverse direction is another connection", Dry("tcp.close", re.Address.ToString(), re.Port.ToString(), le.Address.ToString(), le.Port.ToString(), "999999"), ElevatedHelper.Gone);
            c.That("this process counts as the user's own", TcpClose.OwnedByThisUser((uint)Environment.ProcessId));
            c.That("the System process does not", !TcpClose.OwnedByThisUser(4));
            listener.Stop();
        }
        // an established connection of a process that is not this user's (a service): refused, whatever its name
        var foreign = TcpClose.Established().FirstOrDefault(a => uint.TryParse(a[4], out uint p) && p > 4 && !TcpClose.OwnedByThisUser(p) && TcpClose.TextOk(a));
        if (foreign is null) sb.AppendLine("  tcp.close on a service's connection: SKIPPED (no such connection right now)");
        else c.Code("dry: a service's connection is refused", Dry(["tcp.close", .. foreign]), ElevatedHelper.Protected, ElevatedHelper.Gone);

        // ---- the start-type rule itself, on made-up facts (no system access)
        var plain = new ServiceHost(1234, @"C:\Program Files\Some\svc.exe");
        string? R(string name, int current, int target, uint type = 0x10, uint state = 1, int? prot = 0, ServiceHost? host = null) =>
            ServicePolicy.StartTypeRefusal(name, type, state, 1, current, prot, host ?? plain, target);
        c.That("ordinary service: every type allowed", new[] { 2, 3, 4 }.All(t => R("SomeVendorSvc", 3, t) is null));
        c.That("per-user service refused", R("SomeVendorSvc", 3, 4, type: 0x50) == "per-user");
        c.That("driver refused", R("SomeDriver", 3, 4, type: 0x1) == "not-win32");
        c.That("boot / system start refused", R("SomeVendorSvc", 0, 3) == "kernel-start" && R("SomeVendorSvc", 1, 3) == "kernel-start");
        c.That("critical service fixed", R("RpcSs", 2, 3) == "critical" && R("RpcSs", 2, 4) == "critical");
        c.That("security service fixed", R("WinDefend", 2, 3) is "security" or "protected" && R("mpssvc", 2, 4) == "security");
        c.That("security product fixed", R("SomeAvSvc", 2, 4, host: plain with { SecurityProduct = true }) == "security");
        c.That("protected process fixed", R("SomeVendorSvc", 2, 4, prot: 1) == "protected");
        c.That("unknown protection state fixed", R("SomeVendorSvc", 2, 4, prot: null) == "protected");
        c.That("servicing service fixed", R("wuauserv", 3, 4) == "servicing");
        c.That("running, unverified host fixed", R("SomeVendorSvc", 3, 4, state: 4, host: new ServiceHost(1234, null)) == "unverified");
        c.That("remote access: not made automatic", R("RemoteRegistry", 4, 2) == "exposes" && R("RemoteRegistry", 3, 2) == "exposes" && R("TeamViewer", 3, 2) == "exposes");
        c.That("remote access: not enabled", R("RemoteRegistry", 4, 3) == "exposes");
        c.That("remote access: may be made manual or disabled", R("RemoteRegistry", 2, 3) is null && R("RemoteRegistry", 2, 4) is null && R("TermService", 3, 4) is null);
        c.That("start type texts", ServicePolicy.StartTypeFromText("auto") == (2, false) && ServicePolicy.StartTypeFromText("auto-delayed") == (2, true)
            && ServicePolicy.StartTypeFromText("manual") == (3, false) && ServicePolicy.StartTypeFromText("disabled") == (4, false)
            && ServicePolicy.StartTypeFromText("boot") is null && ServicePolicy.StartTypeFromText("Auto") is null && ServicePolicy.StartTypeFromText("") is null);

        // ---- text checks, directly
        c.That("exe names", ModNetFirewall.ExeNameLooksValid("app.exe") && ModNetFirewall.ExeNameLooksValid("My App.EXE")
            && !ModNetFirewall.ExeNameLooksValid("app") && !ModNetFirewall.ExeNameLooksValid("a\\b.exe") && !ModNetFirewall.ExeNameLooksValid("\"a.exe")
            && !ModNetFirewall.ExeNameLooksValid(" a.exe") && !ModNetFirewall.ExeNameLooksValid("%x%.exe") && !ModNetFirewall.ExeNameLooksValid(".exe"));
        c.That("block paths", ModNetFirewall.BlockPathLooksValid(@"C:\Program Files\A\a.exe") && !ModNetFirewall.BlockPathLooksValid(@"C:a.exe")
            && !ModNetFirewall.BlockPathLooksValid(@"\\?\C:\a.exe") && !ModNetFirewall.BlockPathLooksValid("a.exe") && !ModNetFirewall.BlockPathLooksValid(null));
        c.That("tcp texts", TcpClose.TextOk(["10.0.0.2", "50000", "93.184.216.34", "443", "5"]) && !TcpClose.TextOk(["10.0.0.2", "50000", "93.184.216.34", "443", "4"])
            && !TcpClose.TextOk(["10.0.0.2", "50000", "256.0.0.1", "443", "1000"]) && !TcpClose.TextOk(["10.0.0.2", " 1", "1.1.1.1", "443", "1000"])
            && !TcpClose.TextOk(["10.0.0.2", "+1", "1.1.1.1", "443", "1000"]) && !TcpClose.TextOk(["10.0.0.2", "1", "1.1.1.1", "443", "99999999999"]));
        c.That("startup sources", StartupApps.MachineSourceLooksValid("hklm") && StartupApps.MachineSourceLooksValid("hklm32") && StartupApps.MachineSourceLooksValid("folderall")
            && !StartupApps.MachineSourceLooksValid("hkcu") && !StartupApps.MachineSourceLooksValid("folder") && !StartupApps.MachineSourceLooksValid("HKLM"));

        // ---- the scheduled-task reader in this (self-test) build: Task Scheduler answers through late-bound COM
        var tasks = System.Text.Json.JsonSerializer.Serialize(ModSysTasks.List());
        c.That("scheduled tasks are read", tasks.Contains("\"ok\":true"), tasks.Length > 200 ? tasks[..200] : tasks);
        return c.Done();
    }

    /// <summary>A shortcut to a program that does not exist: the safest thing a Startup folder can hold (WScript.Shell).</summary>
    internal static void MakeShortcut(string lnk, string target)
    {
        var t = Type.GetTypeFromProgID("WScript.Shell") ?? throw new InvalidOperationException("WScript.Shell");
        object shell = Activator.CreateInstance(t)!;
        try
        {
            object sc = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, [lnk])!;
            try
            {
                sc.GetType().InvokeMember("TargetPath", BindingFlags.SetProperty, null, sc, [target]);
                sc.GetType().InvokeMember("Save", BindingFlags.InvokeMethod, null, sc, null);
            }
            finally { Marshal.FinalReleaseComObject(sc); }
        }
        finally { Marshal.FinalReleaseComObject(shell); }
    }

    /// <summary>
    /// `--selftest-admin`: each new operation for real, through the helper as a child process (elevated, like the one
    /// the app starts), each on a target the test made itself or that the user named, and put back afterwards:
    ///   service.starttype — only with --test-service=&lt;name&gt;; the service's start type (and delayed flag) is
    ///                       restored exactly, in a finally block;
    ///   firewall.block / unblock — a Windows tool nobody uses for networking day to day (finger / tracert /
    ///                       pathping, the first that is not blocked already); unblocked in a finally block;
    ///   startup.set — a made-up value under HKLM Run and a made-up shortcut in the all-users Startup folder (both point
    ///                 to a program that does not exist); both deleted afterwards with their StartupApproved values;
    ///   tcp.close — a loopback connection this test opens itself; plus a refusal for a service's connection.
    /// </summary>
    static bool CheckSysElevated(StringBuilder sb, string[] args)
    {
        var c = new Checks(sb, "phase 5 helper operations (elevated)");
        string tag = "ResourceLensTest-" + Guid.NewGuid().ToString("N")[..12];
        int Child(params string[] req)
        {
            var sw = Stopwatch.StartNew();
            int code = HelperChild(req);
            sb.AppendLine($"    {string.Join(' ', req)}: code {code} in {sw.ElapsedMilliseconds} ms");
            return code;
        }

        // ---- service start type
        string? testService = args.FirstOrDefault(a => a.StartsWith("--test-service="))?["--test-service=".Length..];
        if (testService is null) sb.AppendLine("  start type: not exercised (add --test-service=<name>, e.g. --test-service=wmiApSrv)");
        else
        {
            (int Start, bool Delayed)? Read()
            {
                using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{testService}");
                return k?.GetValue("Start") is int s ? (s, k.GetValue("DelayedAutostart") is int d && d == 1) : null;
            }
            string Text((int Start, bool Delayed) v) => v.Start switch { 2 => v.Delayed ? "auto-delayed" : "auto", 3 => "manual", 4 => "disabled", _ => "kernel" };
            var before = Read();
            sb.AppendLine($"  service {testService}: start type before = {(before is { } b0 ? Text(b0) : "not found")}");
            if (before is null || Text(before.Value) == "kernel") c.That("the named service exists and has an ordinary start type", false);
            else
            {
                try
                {
                    foreach (var target in new[] { "manual", "auto-delayed", "auto", "disabled", "manual" })
                    {
                        int dry = Dry("service.starttype", testService, target);
                        if (dry != ElevatedHelper.Ok) { sb.AppendLine($"    {target}: refused by the policy ({dry}), skipped"); continue; }
                        c.Code($"start type -> {target}", Child("service.starttype", testService, target), ElevatedHelper.Ok);
                        c.That($"start type is {target}", Read() is { } v && Text(v) == target, Read() is { } v2 ? Text(v2) : "?");
                    }
                }
                finally
                {
                    c.Code("start type restored", Child("service.starttype", testService, Text(before.Value)), ElevatedHelper.Ok);
                    c.That("start type as before (with the delayed flag)", Read() == before, Read() is { } v ? Text(v) : "?");
                }
            }
            c.Code("dry: RpcSs stays fixed", Dry("service.starttype", "RpcSs", "manual"), ElevatedHelper.Protected);
            c.Code("child: RpcSs stays fixed", Child("service.starttype", "RpcSs", "disabled"), ElevatedHelper.Protected);
        }

        // ---- firewall
        string sys32 = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var blocked = ModNetFirewall.List(fresh: true).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string? tool = new[] { "finger.exe", "tracert.exe", "pathping.exe" }.FirstOrDefault(n => File.Exists(Path.Combine(sys32, n)) && !blocked.Contains(n));
        if (tool is null) sb.AppendLine("  firewall: SKIPPED (finger, tracert and pathping are missing or already blocked)");
        else
        {
            try
            {
                c.Code($"block {tool}", Child("firewall.block", Path.Combine(sys32, tool)), ElevatedHelper.Ok);
                c.That($"{tool} is listed as blocked", ModNetFirewall.List(fresh: true).Contains(tool, StringComparer.OrdinalIgnoreCase));
            }
            finally
            {
                c.Code($"unblock {tool}", Child("firewall.unblock", tool), ElevatedHelper.Ok);
                c.That($"{tool} no longer blocked", !ModNetFirewall.List(fresh: true).Contains(tool, StringComparer.OrdinalIgnoreCase));
            }
        }
        c.Code("child: blocking svchost is refused", Child("firewall.block", Path.Combine(sys32, "svchost.exe")), ElevatedHelper.Protected);

        // ---- all-users startup entries: only their StartupApproved value is written
        const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";
        string fake = $@"C:\{tag}\none.exe";
        string common = Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), lnkName = tag + ".lnk", lnk = Path.Combine(common, lnkName);
        byte? ApprovedByte(string sub, string name)
        {
            using var k = Registry.LocalMachine.OpenSubKey(Approved + sub);
            return k?.GetValue(name) is byte[] { Length: > 0 } b ? b[0] : null;
        }
        try
        {
            using (var k = Registry.LocalMachine.CreateSubKey(Run, true)) k.SetValue(tag, $"\"{fake}\"");
            c.Code("startup.set hklm off", Child("startup.set", "hklm", tag, "0"), ElevatedHelper.Ok);
            c.That("hklm entry is off", ApprovedByte("Run", tag) == 3);
            c.Code("startup.set hklm on", Child("startup.set", "hklm", tag, "1"), ElevatedHelper.Ok);
            c.That("hklm entry is on", ApprovedByte("Run", tag) == 2);
            using (var k = Registry.LocalMachine.OpenSubKey(Run)) c.That("the Run value itself is unchanged", k?.GetValue(tag) as string == $"\"{fake}\"");
            Directory.CreateDirectory(common);
            MakeShortcut(lnk, fake);
            c.Code("startup.set folderall off", Child("startup.set", "folderall", lnkName, "0"), ElevatedHelper.Ok);
            c.That("all-users shortcut is off", ApprovedByte("StartupFolder", lnkName) == 3);
            c.That("the shortcut itself is still there", File.Exists(lnk));
            c.Code("startup.set on a missing entry", Child("startup.set", "hklm", tag + "-none", "0"), ElevatedHelper.Gone);
        }
        finally
        {
            try { using var k = Registry.LocalMachine.OpenSubKey(Run, true); k?.DeleteValue(tag, false); } catch (Exception ex) { sb.AppendLine("  cleanup Run value: " + ex.Message); }
            foreach (var (sub, name) in new[] { ("Run", tag), ("StartupFolder", lnkName) })
                try { using var k = Registry.LocalMachine.OpenSubKey(Approved + sub, true); k?.DeleteValue(name, false); } catch (Exception ex) { sb.AppendLine("  cleanup approved value: " + ex.Message); }
            try { File.Delete(lnk); } catch (Exception ex) { sb.AppendLine("  cleanup shortcut: " + ex.Message); }
            using (var k = Registry.LocalMachine.OpenSubKey(Run)) c.That("test Run value removed", k?.GetValue(tag) is null);
            c.That("test shortcut removed", !File.Exists(lnk));
        }

        // ---- tcp.close on this test's own loopback connection
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            using var client = new TcpClient(AddressFamily.InterNetwork);
            client.Connect(IPAddress.Loopback, ((IPEndPoint)listener.LocalEndpoint).Port);
            using var server = listener.AcceptTcpClient();
            var le = (IPEndPoint)client.Client.LocalEndPoint!;
            var re = (IPEndPoint)client.Client.RemoteEndPoint!;
            c.Code("close this test's own connection", Child("tcp.close", le.Address.ToString(), le.Port.ToString(), re.Address.ToString(), re.Port.ToString(), Environment.ProcessId.ToString()), ElevatedHelper.Ok);
            bool reset;
            try
            {
                client.Client.ReceiveTimeout = 3000;
                client.GetStream().Write(new byte[] { 1 }, 0, 1);
                reset = client.GetStream().Read(new byte[1], 0, 1) <= 0;
            }
            catch (IOException) { reset = true; }
            catch (SocketException) { reset = true; }
            c.That("the connection is gone", reset);
            listener.Stop();
        }
        var foreign = TcpClose.Established().FirstOrDefault(a => uint.TryParse(a[4], out uint p) && p > 4 && !TcpClose.OwnedByThisUser(p) && TcpClose.TextOk(a));
        if (foreign is null) sb.AppendLine("  tcp.close on a service's connection: SKIPPED (no such connection right now)");
        else c.Code("child: a service's connection is refused", Child(["tcp.close", .. foreign]), ElevatedHelper.Protected, ElevatedHelper.Gone);
        return c.Done();
    }
}
