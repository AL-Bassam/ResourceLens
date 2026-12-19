using System.Diagnostics;
using System.Text;

namespace ResourceLens;

/// <summary>`ResourceLens.exe --selftest` writes a diagnostic report comparing the native readers with .NET APIs.</summary>
internal static partial class SelfTest
{
    /// <summary>`--bench`: average cost of each sampling component (ms and allocated KB per call).</summary>
    public static int Bench()
    {
        var sb = new StringBuilder();
        void Measure(string name, Action a, int n = 40)
        {
            a(); // warm up
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            var cpu0 = Process.GetCurrentProcess().TotalProcessorTime;
            var sw = Stopwatch.StartNew();
            for (int i = 0; i < n; i++) a();
            sw.Stop();
            var cpu = Process.GetCurrentProcess().TotalProcessorTime - cpu0;
            long alloc = GC.GetAllocatedBytesForCurrentThread() - alloc0;
            sb.AppendLine($"{name,-28} wall {sw.Elapsed.TotalMilliseconds / n,7:0.00} ms   cpu {cpu.TotalMilliseconds / n,7:0.00} ms   alloc {alloc / 1024.0 / n,8:0.0} KB");
        }
        try
        {
            using var scanner = new ProcessScanner();
            Measure("process scan", () => scanner.Scan());
            unsafe
            {
                var buf = System.Runtime.InteropServices.Marshal.AllocHGlobal(4 << 20);
                Measure("  raw NtQuery only", () => Native.NtQuerySystemInformation(Native.SystemProcessInformation, (void*)buf, 4 << 20, out _));
                System.Runtime.InteropServices.Marshal.FreeHGlobal(buf);
            }
            Measure("GlobalMemoryStatusEx only", () => { var ms = new Native.MEMORYSTATUSEX { dwLength = 64 }; Native.GlobalMemoryStatusEx(ref ms); });
            Measure("GetPerformanceInfo only", () => Native.GetPerformanceInfo(out _, (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.PERFORMANCE_INFORMATION>()));
            Measure("system times+memory", () =>
            {
                Native.GetSystemTimes(out _, out _, out _);
                var ms = new Native.MEMORYSTATUSEX { dwLength = 64 };
                Native.GlobalMemoryStatusEx(ref ms);
                Native.GetPerformanceInfo(out _, (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.PERFORMANCE_INFORMATION>());
            });
            using (var disk = new PdhCounters(true, false)) { Thread.Sleep(200); Measure("pdh disk", () => disk.Collect()); }
            using (var gpu = new PdhCounters(false, true)) { Thread.Sleep(200); Measure("pdh gpu engines", () => gpu.Collect(), 20); }
            // Phase 3: the 1-second buffer's tick (default Track* settings: disk, GPU and network counters) and the battery
            using (var recent = new RecentSampler(() => new AppSettings(), start: false)) { recent.SetRunning(true); recent.Tick(); Thread.Sleep(200); Measure("1-second history tick", recent.Tick, 20); }
            Measure("battery read", () => Battery.Read());
            Measure("NetworkInterface (managed)", () =>
            {
                long rx = 0;
                foreach (var ni in System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces())
                    if (ni.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up) rx += ni.GetIPStatistics().BytesReceived;
            }, 20);
        }
        catch (Exception ex) { sb.AppendLine("EXCEPTION " + ex); }
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "resourcelens-bench.txt"), sb.ToString());
        return 0;
    }

    /// <summary>
    /// `--probe-sensors`: which temperature/clock/fan sources answer on this PC, with raw values.
    /// The ACPI thermal zone follows the automatic rule (off with a battery); `--acpi=on` / `--acpi=off` forces it.
    /// </summary>
    public static int ProbeSensors(string[] args)
    {
        var sb = new StringBuilder();
        try
        {
            bool? forced = args.Contains("--acpi=on") ? true : args.Contains("--acpi=off") ? false : null;
            bool acpi = Sensors.AcpiWanted(forced);
            sb.AppendLine($"battery: {Native.HasBattery()}; acpi thermal zone: {(acpi ? "read" : "not read")} ({(forced is null ? "automatic" : "forced")})");
            var sw = Stopwatch.StartNew();
            using var s = new Sensors(acpi);
            sb.AppendLine($"init {sw.ElapsedMilliseconds} ms, admin={Native.IsUserAnAdmin()}, sources: {s.Sources}");
            var opts = new System.Text.Json.JsonSerializerOptions { WriteIndented = true, IncludeFields = true };
            for (int i = 0; i < 3; i++)
            {
                Thread.Sleep(1000);
                sw.Restart();
                var r = s.Read();
                sb.AppendLine($"read {i}: {sw.Elapsed.TotalMilliseconds:0.0} ms");
                sb.AppendLine(System.Text.Json.JsonSerializer.Serialize(r, opts));
            }
            sb.AppendLine(System.Text.Json.JsonSerializer.Serialize(s.Describe(), opts));
        }
        catch (Exception ex) { sb.AppendLine("EXCEPTION " + ex); }
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "resourcelens-sensors.txt"), sb.ToString());
        return 0;
    }

    /// <summary>The only file `--selftest-admin` writes.</summary>
    static string AdminReport => Path.Combine(Path.GetTempPath(), "resourcelens-selftest-admin.txt");

    /// <summary>
    /// `--selftest-admin` (run elevated): per-process network via ETW, then the elevated helper as a real elevated
    /// process (refusals, the logon task, and — only with `--test-service=&lt;name&gt;` — a real service start / stop).
    /// Leaves everything as it found it.
    /// </summary>
    public static int RunAdmin(string[] args)
    {
        var sb = new StringBuilder();
        bool ok = true;
        try
        {
            sb.AppendLine($"admin: {Native.IsUserAnAdmin()}");
            if (!Native.IsUserAnAdmin())
            {
                sb.AppendLine("not elevated: run this from an administrator terminal");
                sb.AppendLine("RESULT FAIL");
                ElevatedStart.WriteNewFile(AdminReport, sb.ToString());
                return 1;
            }
            using (var etw = NetworkEtw.TryStart())
            {
                sb.AppendLine($"etw running: {etw.IsRunning} {etw.Error}");
                ok &= etw.IsRunning;
                if (etw.IsRunning)
                {
                    long total = 0;
                    var byPid = new Dictionary<uint, (long rx, long tx)>();
                    for (int i = 0; i < 10; i++)
                    {
                        Thread.Sleep(1000);
                        foreach (var (pid, v) in etw.TakeDeltas())
                        {
                            var cur = byPid.GetValueOrDefault(pid);
                            byPid[pid] = (cur.rx + v.rx, cur.tx + v.tx);
                            total += v.rx + v.tx;
                        }
                    }
                    sb.AppendLine($"etw: {byPid.Count} processes with traffic, {total / 1024.0:0} KB in 10 s");
                    foreach (var (pid, v) in byPid.OrderByDescending(x => x.Value.rx + x.Value.tx).Take(6))
                    {
                        string name = "?";
                        try { using var p = Process.GetProcessById((int)pid); name = p.ProcessName; } catch { }
                        sb.AppendLine($"   pid {pid,6} {name,-24} down {v.rx / 1024.0,9:0.0} KB  up {v.tx / 1024.0,9:0.0} KB");
                    }
                    ok &= total > 0;
                }
            }
            ok &= CheckHelperElevated(sb, args.FirstOrDefault(a => a.StartsWith("--test-service="))?["--test-service=".Length..]);
            ok &= CheckSysElevated(sb, args);
            ok &= CheckSecurity9Elevated(sb);
        }
        catch (Exception ex) { sb.AppendLine("EXCEPTION " + ex); ok = false; }
        sb.AppendLine(ok ? "RESULT OK" : "RESULT FAIL");
        // Elevated, into the user's own %TEMP%: never through a link someone left there (see ElevatedStart).
        if (!ElevatedStart.WriteNewFile(AdminReport, sb.ToString())) return 2;
        return ok ? 0 : 1;
    }

    public static int Run()
    {
        var sb = new StringBuilder();
        bool ok = true;
        try
        {
            using var scanner = new ProcessScanner();
            var sw = Stopwatch.StartNew();
            var list = scanner.Scan();
            sb.AppendLine($"scan: {list.Count} processes in {sw.Elapsed.TotalMilliseconds:0.0} ms");

            using var me = Process.GetCurrentProcess();
            var mine = list.FirstOrDefault(e => e.Pid == (uint)me.Id);
            sb.AppendLine($"self name: {mine.Name} (expected {me.ProcessName}.exe)");
            sb.AppendLine($"self ws: {mine.WorkingSet} vs {me.WorkingSet64}");
            sb.AppendLine($"self private bytes: {mine.Commit} vs {me.PrivateMemorySize64}");
            sb.AppendLine($"self cpu100ns: {mine.CpuTime100ns} vs {me.TotalProcessorTime.Ticks}");
            sb.AppendLine($"self threads: {mine.Threads} vs {me.Threads.Count}; handles {mine.Handles} vs {me.HandleCount}");
            sb.AppendLine($"self privateWS: {mine.PrivateWorkingSet}");
            ok &= string.Equals(mine.Name, me.ProcessName + ".exe", StringComparison.OrdinalIgnoreCase);
            ok &= Math.Abs(mine.Commit - me.PrivateMemorySize64) < 64 << 20;
            ok &= mine.PrivateWorkingSet > 0 && mine.PrivateWorkingSet <= mine.WorkingSet;

            foreach (var e in list.OrderByDescending(e => e.PrivateWorkingSet).Take(8))
            {
                string? path = Native.GetProcessPath(e.Pid);
                string? descr = path is null ? null : FileVersionInfo.GetVersionInfo(path).FileDescription;
                sb.AppendLine($"  {e.Name,-32} pid {e.Pid,6}  mem {e.PrivateWorkingSet / 1048576.0,8:0.0} MB  io r/w {e.ReadBytes / 1048576.0:0}/{e.WriteBytes / 1048576.0:0} MB  path={path ?? "err " + System.Runtime.InteropServices.Marshal.GetLastWin32Error()} descr={descr}");
            }

            using var pdh = new PdhCounters(true, true);
            Thread.Sleep(1000);
            var r = pdh.Collect();
            sb.AppendLine($"pdh disk read {r.DiskReadBps:0} B/s write {r.DiskWriteBps:0} B/s, gpu {r.GpuTotal:0.0}% ({r.GpuByPid?.Count} pids)");

            sb.AppendLine($"admin: {Native.IsUserAnAdmin()}");
            using var etw = NetworkEtw.TryStart();
            sb.AppendLine($"etw running: {etw.IsRunning} {etw.Error}");
            if (etw.IsRunning)
            {
                Thread.Sleep(3000);
                var d = etw.TakeDeltas();
                sb.AppendLine($"etw pids with traffic: {d.Count}, bytes {d.Values.Sum(v => v.rx + v.tx)}");
            }

            // Phase 1: validation of everything that crosses a trust boundary, and the schema backup. Nothing here
            // acts on the system: no service is started or stopped, no prompt is raised, no task is touched.
            ok &= CheckInputs(sb);
            ok &= CheckPause(sb);
            ok &= CheckHelper(sb);
            ok &= CheckStoreUpgrade(sb);
            // Phase 2: process management, on programs this test starts itself
            ok &= CheckProc(sb);
            // Phase 3: history and analysis (ring buffer, battery rollup, watch cap, thresholds, calendar)
            ok &= CheckHistory(sb);
            // Phase 4: background and UI (shortcut text, settings limits, CSV writer, tray icon pictures and handles)
            ok &= CheckBackground(sb);
            // Phase 7: the read-only MCP server, run as a child on a copy of the history file
            ok &= CheckMcp(sb);
            // Phase 5: the new helper operations (refusals, elevation, dry runs) and the rules behind them
            ok &= CheckSys(sb);
            // Phase 6: disk health — the driver rule, the parsers on made-up pages, and the read-only query on allowed disks
            ok &= CheckDisk(sb);
            // Phase 8: the optional update notice (answers, addresses, requests, schedule) and the ARM64 rule for AMD ADL
            ok &= CheckUpdate(sb);
            // Security review 9: the owner rule on every process change (M1), security programs in the firewall (M2),
            // startup delete / restore (M3), and local paths only (L1)
            ok &= CheckOwnerChanges(sb);
            ok &= CheckFirewallSecurity(sb);
            ok &= CheckStartupRestore(sb);
            ok &= CheckLocalPaths(sb);
        }
        catch (Exception ex) { sb.AppendLine("EXCEPTION " + ex); ok = false; }
        sb.AppendLine(ok ? "RESULT OK" : "RESULT FAIL");
        File.WriteAllText(Path.Combine(Path.GetTempPath(), "resourcelens-selftest.txt"), sb.ToString());
        return ok ? 0 : 1;
    }
}
