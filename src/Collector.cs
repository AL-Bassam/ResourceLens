using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Drawing;
using System.Drawing.Imaging;
using System.Text.Json;

namespace ResourceLens;

public sealed class LiveInstance
{
    public uint Pid { get; set; }
    public string? Role { get; set; }
    public string? Detail { get; set; }
    public string? Title { get; set; }
    public double Cpu { get; set; }
    public double? Gpu { get; set; }
    public long Mem { get; set; }
    public double IoR { get; set; }
    public double IoW { get; set; }
    public double? NetRx { get; set; }
    public double? NetTx { get; set; }
    public int Threads { get; set; }
    public int Handles { get; set; }
    public int Priority { get; set; }
    public uint ParentPid { get; set; }
    /// <summary>Process start time (Unix ms): with the PID it names one process for good, so a reused PID is never acted on.</summary>
    public long Started { get; set; }
}

public sealed class LiveProcess
{
    public long Nid { get; set; }
    public string Name { get; set; } = "";
    public int Count { get; set; }
    public uint Pid { get; set; }
    public double Cpu { get; set; }
    public double? Gpu { get; set; }
    public long Mem { get; set; }
    public long Ws { get; set; }
    public long Commit { get; set; }
    public double IoR { get; set; }
    public double IoW { get; set; }
    public double? NetRx { get; set; }
    public double? NetTx { get; set; }
    public int Handles { get; set; }
    public int Threads { get; set; }
    public List<LiveInstance>? Instances { get; set; }
}

public sealed class LiveForeground
{
    public long Nid { get; set; }
    public string Name { get; set; } = "";
    public uint Pid { get; set; }
    public string? Role { get; set; }
    public string? Detail { get; set; }
    public string? Title { get; set; }
}

public sealed class LiveSnapshot
{
    public long Ts { get; set; }
    public long Boot { get; set; }
    public double IntervalSec { get; set; }
    public double? Cpu { get; set; }
    public double? Gpu { get; set; }
    public long MemUsed { get; set; }
    public long MemTotal { get; set; }
    public long CommitUsed { get; set; }
    public long CommitLimit { get; set; }
    public double? DiskR { get; set; }
    public double? DiskW { get; set; }
    public double? NetRx { get; set; }
    public double? NetTx { get; set; }
    public int ProcessCount { get; set; }
    public int ThreadCount { get; set; }
    public int HandleCount { get; set; }
    public bool PerProcessNetwork { get; set; }
    public string? NetworkNote { get; set; }
    /// <summary>The user paused recording: this snapshot is shown live but was not written to the history.</summary>
    public bool Paused { get; set; }
    public LiveForeground? Foreground { get; set; }
    /// <summary>ResourceLens' own footprint (so the user can see it stays light).</summary>
    public double SelfCpu { get; set; }
    public long SelfMem { get; set; }
    public SensorReading? Sensors { get; set; }
    /// <summary>Charge, power source and rate; null on a machine without a battery (Phase 3).</summary>
    public BatteryReading? Battery { get; set; }
    public Dictionary<string, double>? GpuEngines { get; set; }
    public List<LiveProcess> Processes { get; set; } = new();
}

/// <summary>
/// Background sampler: takes a snapshot every N seconds, stores it and publishes a live view.
/// Designed to stay out of the way of games/streaming: one kernel call for all processes,
/// language-independent PDH counters, no per-sample allocations beyond small lists.
/// </summary>
public sealed class Collector : IDisposable
{
    readonly Store _store;
    readonly Func<AppSettings> _settings;
    readonly Thread _thread;
    readonly ManualResetEventSlim _wake = new(false);
    volatile bool _stop;
    volatile bool _resetCaches;

    public LiveSnapshot? Latest { get; private set; }
    public event Action<LiveSnapshot>? Updated;
    public event Action<string, string>? Alert; // title, body
    /// <summary>Informational balloons from the add-on modules (no "high usage" framing).</summary>
    public event Action<string, string>? Notice; // title, body
    public long BootTime { get; private set; }
    public string? NetworkStatus { get; private set; }

    /// <summary>True while the dashboard is open: build the full per-process live view.</summary>
    public volatile bool WantDetail;

    public Collector(Store store, Func<AppSettings> settings)
    {
        _store = store;
        _settings = settings;
        _store.Cleared += () => _resetCaches = true;
        _thread = new Thread(Run) { IsBackground = true, Name = "Collector", Priority = ThreadPriority.BelowNormal };
    }

    public void Start()
    {
        // Add-on modules (network guard, process rules, performance counters) hook into every stored sample.
        Features.Start(new FeatureHost(_store, _settings, (title, body) => Notice?.Invoke(title, body)));
        _thread.Start();
    }

    /// <summary>Apply new settings now (interval / metric toggles).</summary>
    public void Poke() => _wake.Set();

    // ---------------- state ----------------

    record struct PrevProc(long Cpu, long Read, long Write);

    sealed class InstState
    {
        public long Iid;            // 0 until first stored
        public long Nid;
        public required string Role;
        public string? Detail;
        public string? Cmd;
        public string? LastTitle;
        public long CreatedMs;
    }

    Dictionary<(uint, long), PrevProc> _prev = new();
    Dictionary<(uint, long), InstState> _inst = new();
    readonly ServiceMap _services = new();
    long _prevIdle, _prevKernel, _prevUser;
    long _lastTick;
    PdhCounters? _pdh;
    (bool disk, bool gpu, bool net) _pdhFor;
    NetworkEtw? _etw;
    bool? _etwWanted;
    DateTime? _tempHighSince;
    bool _tempAlerted;

    /// <summary>Which sensor sources answered (for the UI / diagnostics).</summary>
    public string? SensorSources => SensorHub.Sources;

    // Where the sampling loop is and since when: the tray app's watchdog reads this to catch a stuck recorder.
    volatile string _stage = "start";
    long _stageAt = Environment.TickCount64;

    void Stage(string name)
    {
        _stage = name;
        Volatile.Write(ref _stageAt, Environment.TickCount64);
    }

    /// <summary>How long the loop has been in its current step; waiting between samples is never a stall.</summary>
    public (string Stage, long Ms) Progress => _stage == "wait" ? ("wait", 0) : (_stage, Environment.TickCount64 - Volatile.Read(ref _stageAt));
    readonly int _cpuCount = Environment.ProcessorCount;
    DateTime _nextMaintenance = DateTime.UtcNow.AddMinutes(2);
    DateTime? _memHighSince, _cpuHighSince;
    bool _memAlerted, _cpuAlerted;
    readonly HashSet<string> _unresolved = new(StringComparer.OrdinalIgnoreCase);

    void Run()
    {
        Stage("boot time");
        BootTime = ResolveBootTime();
        StartupTrace.Mark("rec: boot time");
        using var scanner = new ProcessScanner();
        bool primed = false;
        int traced = 0;
        // Recording pause: a sample is stored only when no part of its interval was paused — not the one in which the
        // pause began or ended, and not one the user paused and resumed within.
        int pauseEpoch = RecordingPause.Epoch;
        bool wasPaused = RecordingPause.IsPaused(_settings(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        while (!_stop)
        {
            var s = _settings();
            try
            {
                if (_resetCaches) { _resetCaches = false; _inst.Clear(); }
                Stage("sources");
                EnsureSources(s);
                if (traced == 0) StartupTrace.Mark("rec: sources");
                long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                long dt = now - _lastTick;
                bool gap = !primed || dt <= 0 || dt > Math.Max(3 * s.IntervalSeconds * 1000L, 15_000);
                int epoch = RecordingPause.Epoch;
                bool paused = RecordingPause.IsPaused(s, now);
                bool record = !paused && !wasPaused && epoch == pauseEpoch;
                if (!paused && _pausedNids.Count > 0) _pausedNids.Clear();
                wasPaused = paused;
                pauseEpoch = epoch;
                Sample(s, scanner, now, primed && !gap ? dt : 0, record, paused, epoch);
                if (traced < 2) StartupTrace.Mark(traced++ == 0 ? "rec: primed" : "rec: first stored sample");
                _lastTick = now;
                primed = true;

                if (DateTime.UtcNow >= _nextMaintenance)
                {
                    _nextMaintenance = DateTime.UtcNow.AddHours(1);
                    Stage("maintenance");
                    try
                    {
                        // Paused: no "still running" marks either. Retention and the health check go on as usual.
                        if (!paused) _store.TouchInstances(_inst.Values.Where(i => i.Iid > 0).Select(i => i.Iid).ToList(), now);
                        _store.Maintain(s.RetentionDays, s.FullResolutionDays);
                        Features.OnMaintain(now - s.RetentionDays * 86_400_000L);
                        Stage("health check");
                        _store.CheckHealth();
                    }
                    catch (Exception ex) { Log.Write("maintenance", ex); Store.Note(ex); }
                }
            }
            catch (Exception ex) { Log.Write("sample", ex); Store.Note(ex); }

            // Align to wall-clock multiples of the interval for tidy timestamps.
            long intervalMs = s.IntervalSeconds * 1000L;
            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            long wait = intervalMs - nowMs % intervalMs;
            if (wait < 200) wait += intervalMs;
            Stage("wait");
            _wake.Wait((int)wait);
            _wake.Reset();
        }
        _pdh?.Dispose();
        _etw?.Dispose();
    }

    void EnsureSources(AppSettings s)
    {
        SensorHub.Configure(s.TrackSensors, Sensors.AcpiWanted(s.AcpiThermal));

        var want = (s.TrackDisk, s.TrackGpu, s.TrackNetwork);
        if (_pdh is null || want != _pdhFor)
        {
            _pdh?.Dispose();
            _pdh = new PdhCounters(want.TrackDisk, want.TrackGpu, want.TrackNetwork);
            _pdhFor = want;
        }
        bool etwWanted = s.TrackNetwork && s.TrackProcesses && s.PerProcessNetwork;
        if (_etwWanted != etwWanted)
        {
            _etwWanted = etwWanted;
            _etw?.Dispose();
            _etw = null;
            if (etwWanted)
            {
                _etw = NetworkEtw.TryStart();
                NetworkStatus = _etw.IsRunning ? null : (Native.IsUserAnAdmin() ? _etw.Error : "needs-admin");
                if (!_etw.IsRunning) { _etw.Dispose(); _etw = null; }
            }
            else NetworkStatus = "disabled";
        }
    }

    long ResolveBootTime()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long boot = now - (long)Native.GetTickCount64();
        // With Fast Startup the tick count survives "shutdown"; the Kernel-Boot event marks every real power-on.
        try
        {
            var q = new EventLogQuery("System", PathType.LogName,
                "*[System[Provider[@Name='Microsoft-Windows-Kernel-Boot'] and (EventID=27)]]") { ReverseDirection = true };
            using var reader = new EventLogReader(q);
            using var ev = reader.ReadEvent();
            if (ev?.TimeCreated is DateTime t)
            {
                long evMs = new DateTimeOffset(t).ToUnixTimeMilliseconds();
                if (evMs > boot && evMs <= now) boot = evMs;
            }
        }
        catch { }
        // Reuse the stored id when this is the same boot (avoid jitter splitting one session).
        try
        {
            using var c = _store.OpenReader();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT boot FROM sys ORDER BY ts DESC LIMIT 1";
            if (cmd.ExecuteScalar() is long last && Math.Abs(last - boot) < 120_000) return last;
        }
        catch { }
        return boot / 1000 * 1000;
    }

    /// <summary>One process (PID) in this snapshot.</summary>
    sealed class P
    {
        public uint Pid;
        public long Create;
        public required string Name;
        public double Cpu, Gpu;
        public bool HasGpu;
        public long Mem, Ws, Commit, IoR, IoW, NetRx, NetTx;
        public int Handles, Threads, Priority;
        public uint ParentPid;
        public Agg App = null!;
        public InstState? Inst;
    }

    sealed class Agg
    {
        public string Name = "";
        public uint Pid;
        public long Nid;
        public int Count, Handles, Threads;
        public long Mem, Ws, Commit, IoR, IoW, NetRx, NetTx;
        public double Cpu, Gpu;
        public bool HasGpu;
        public List<P> Members = new(2);
    }

    static long FileTimeToUnixMs(long ft) => ft <= 0 ? 0 : (ft - 116444736000000000L) / 10_000;

    // While recording is paused: application ids for the live view without adding anything to the history. Known
    // applications keep their id; one never recorded before gets a negative stand-in for the length of the pause.
    readonly Dictionary<string, long> _pausedNids = new(StringComparer.OrdinalIgnoreCase);
    long _nextStandInNid = -1;

    // Applications whose window titles are never read (settings), as a set; rebuilt when the settings object changes.
    HashSet<string> _titleExcluded = new(StringComparer.OrdinalIgnoreCase);
    AppSettings? _titleExcludedFor;

    HashSet<string> TitleExcluded(AppSettings s)
    {
        if (!ReferenceEquals(s, _titleExcludedFor))
        {
            _titleExcluded = new HashSet<string>(s.TitleExcludedApps, StringComparer.OrdinalIgnoreCase);
            _titleExcludedFor = s;
        }
        return _titleExcluded;
    }

    /// <param name="dt">Milliseconds since the previous sample; 0 = this one only primes the deltas.</param>
    /// <param name="record">Write this sample to the history (false while paused, and for the samples bordering a pause).</param>
    /// <param name="paused">The user has paused recording right now (shown in the live view).</param>
    /// <param name="epoch">The pause counter when this sample began (<see cref="RecordingPause.Epoch"/>).</param>
    void Sample(AppSettings s, ProcessScanner scanner, long now, long dt, bool record, bool paused, int epoch)
    {
        bool store = dt > 0;       // deltas are valid: build the live view, run the modules and the alerts
        record &= store;           // … and, unless paused, write it
        double dtSec = dt / 1000.0;
        // A sample takes a while, and the pause can be pressed in the middle of it. Looked at again right before each
        // thing a paused recording must not have (new application names, the window title, the stored sample): once
        // the pause is pressed, nothing more of this sample is read for, or written to, the history.
        bool StillRecording() => record = record && RecordingPause.Epoch == epoch
            && !RecordingPause.IsPaused(_settings(), DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

        // ---- system CPU ----
        double? cpu = null;
        if (Native.GetSystemTimes(out long idle, out long kernel, out long user))
        {
            long di = idle - _prevIdle, dk = kernel - _prevKernel, du = user - _prevUser;
            if (store && dk + du > 0) cpu = Math.Clamp((dk + du - di) * 100.0 / (dk + du), 0, 100);
            _prevIdle = idle; _prevKernel = kernel; _prevUser = user;
        }

        // ---- memory (commit = page-file-backed total, from the same call) ----
        var ms = new Native.MEMORYSTATUSEX { dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
        Native.GlobalMemoryStatusEx(ref ms);
        long memTotal = (long)ms.ullTotalPhys, memUsed = (long)(ms.ullTotalPhys - ms.ullAvailPhys);
        long commitLimit = (long)ms.ullTotalPageFile, commitUsed = (long)(ms.ullTotalPageFile - ms.ullAvailPageFile);

        // ---- disk / gpu / network (PDH, one collection) ----
        Stage("pdh");
#if DEBUG
        if (store && Environment.GetEnvironmentVariable("RESOURCELENS_TEST_STALL") == "collector") { Stage("test stall"); Thread.Sleep(Timeout.Infinite); }
#endif
        var pdh = _pdh!.Collect();

        // ---- temperatures / clocks / power (own thread: a stuck driver only costs this sample its sensors) ----
        Stage("sensors");
        var sens = store ? SensorHub.Fresh(1000, Math.Max(2000, s.IntervalSeconds * 2000)) : null;

        // ---- processes ----
        Stage("processes");
        var raw = scanner.Scan();
        var etw = _etw?.TakeDeltas();
        var next = new Dictionary<(uint, long), PrevProc>(raw.Count);
        var byName = new Dictionary<string, Agg>(StringComparer.OrdinalIgnoreCase);
        var procs = new List<P>(raw.Count);
        double cpuDen = dt * 10_000.0 * _cpuCount; // 100ns units
        int threadCount = 0, handleCount = 0;

        foreach (var e in raw)
        {
            var key = (e.Pid, e.CreateTime);
            next[key] = new PrevProc(e.CpuTime100ns, e.ReadBytes, e.WriteBytes);
            threadCount += e.Threads; handleCount += e.Handles;
            var p = new P
            {
                Pid = e.Pid, Create = e.CreateTime, Name = e.Name,
                Mem = e.PrivateWorkingSet, Ws = e.WorkingSet, Commit = e.Commit, Handles = e.Handles, Threads = e.Threads,
                Priority = e.BasePriority, ParentPid = e.ParentPid,
            };
            if (store && _prev.TryGetValue(key, out var pr))
            {
                if (cpuDen > 0) p.Cpu = Math.Max(0, e.CpuTime100ns - pr.Cpu) * 100.0 / cpuDen;
                p.IoR = Math.Max(0, e.ReadBytes - pr.Read);
                p.IoW = Math.Max(0, e.WriteBytes - pr.Write);
            }
            if (etw is not null && etw.Remove(e.Pid, out var n)) { p.NetRx = n.rx; p.NetTx = n.tx; }
            if (pdh.GpuByPid is not null && pdh.GpuByPid.TryGetValue(e.Pid, out var g)) { p.Gpu = g; p.HasGpu = true; }

            if (!byName.TryGetValue(e.Name, out var a)) byName[e.Name] = a = new Agg { Name = e.Name, Pid = e.Pid };
            a.Count++;
            a.Mem += p.Mem; a.Ws += p.Ws; a.Commit += p.Commit; a.Handles += p.Handles; a.Threads += p.Threads;
            a.Cpu += p.Cpu; a.IoR += p.IoR; a.IoW += p.IoW; a.NetRx += p.NetRx; a.NetTx += p.NetTx;
            if (p.HasGpu) { a.Gpu = Math.Max(a.Gpu, p.Gpu); a.HasGpu = true; }
            a.Members.Add(p);
            p.App = a;
            procs.Add(p);
        }
        _prev = next;

        if (!store) return; // first sample after start / resume only primes the deltas

        // ---- application ids + metadata ----
        var aggs = byName.Values.ToList();
        StillRecording();
        foreach (var a in aggs)
        {
            if (record)
            {
                a.Nid = _store.GetNameId(a.Name, out bool isNew);
                if (isNew) _unresolved.Add(a.Name);
            }
            else
            {
                // Not recording: look the application up, never add it.
                if (!_pausedNids.TryGetValue(a.Name, out long nid))
                {
                    nid = _store.FindNameId(a.Name);
                    _pausedNids[a.Name] = nid = nid != 0 ? nid : _nextStandInNid--;
                }
                a.Nid = nid;
            }
        }
        if (record && _unresolved.Count > 0)
        {
            int budget = 25;
            foreach (var a in aggs.Where(a => _unresolved.Contains(a.Name)).OrderByDescending(a => a.Mem).ToList())
            {
                if (budget-- <= 0) break;
                _unresolved.Remove(a.Name);
                Stage($"names: {a.Name}");
                ResolveName(a.Nid, a.Pid);
            }
        }

        // ---- instance descriptions (what each PID is), cached per PID+start time ----
        Stage("instances");
        var liveInst = new Dictionary<(uint, long), InstState>(procs.Count);
        foreach (var p in procs)
        {
            var key = (p.Pid, p.Create);
            if (!_inst.TryGetValue(key, out var st))
            {
                string? cmd = p.Pid > 4 ? Native.GetCommandLine(p.Pid) : null;
                var svc = _services.Get(p.Pid, p.Name.Equals("svchost.exe", StringComparison.OrdinalIgnoreCase));
                var info = ProcessDetails.Describe(p.Name, cmd, svc);
                st = new InstState { Nid = p.App.Nid, Role = info.Role, Detail = info.Detail, Cmd = info.CommandLine, CreatedMs = FileTimeToUnixMs(p.Create) };
            }
            else if (st.Iid == 0) st.Nid = p.App.Nid; // first seen while paused under a stand-in id: take the real one
            p.Inst = st;
            liveInst[key] = st;
        }
        _inst = liveInst; // drops exited processes

        // Chromium/Electron apps: the one process without a --type is the main (browser) process.
        foreach (var a in aggs)
        {
            if (a.Members.Count < 2 || !a.Members.Any(m => m.Inst!.Role is "renderer" or "gpu" or "utility" or "network" or "extension")) continue;
            foreach (var m in a.Members)
                if (m.Inst!.Role == "app" && m.Inst.Iid == 0) m.Inst.Role = "main";
        }

        long EnsureIid(P p)
        {
            var st = p.Inst!;
            if (st.Iid == 0)
                st.Iid = _store.GetInstanceId(st.Nid, p.Pid, st.CreatedMs, new ProcessDetails.Info(st.Role, st.Detail, st.Cmd), now);
            return st.Iid;
        }

        // ---- foreground window: what the user was doing ----
        Stage("foreground");
        LiveForeground? fg = null;
        long? fgIid = null, fgTitle = null;
        var noTitles = TitleExcluded(s);
        try
        {
            IntPtr hwnd = Native.GetForegroundWindow();
            if (hwnd != IntPtr.Zero && Native.GetWindowThreadProcessId(hwnd, out uint fpid) != 0)
            {
                var fp = procs.FirstOrDefault(x => x.Pid == fpid);
                if (fp is not null)
                {
                    // The title is not even read when titles are off, for an application on the exclusion list, or
                    // while recording is paused: what is never read cannot be stored, shown or exported.
                    string? title = StillRecording() && s.RecordWindowTitles && !noTitles.Contains(fp.Name) ? Native.GetWindowTitle(hwnd) : null;
                    if (record) fgIid = EnsureIid(fp);
                    if (!string.IsNullOrWhiteSpace(title) && fgIid is { } iid)
                    {
                        title = title.Length > 250 ? title[..250] : title;
                        fgTitle = _store.GetStringId(title);
                        if (fp.Inst!.LastTitle != title) { fp.Inst.LastTitle = title; _store.SetInstanceTitle(iid, title); }
                    }
                    fg = new LiveForeground { Nid = fp.App.Nid, Name = fp.Name, Pid = fp.Pid, Role = fp.Inst!.Role, Detail = fp.Inst.Detail, Title = title };
                }
            }
        }
        catch (Exception ex) { Log.Write("foreground", ex); }

        // ---- live snapshot ----
        bool perProcNet = etw is not null;
        bool detail = WantDetail;
        var self = procs.FirstOrDefault(x => x.Pid == (uint)Environment.ProcessId);
        var live = new LiveSnapshot
        {
            Ts = now, Boot = BootTime, IntervalSec = dtSec,
            Cpu = s.TrackCpu ? cpu : null,
            Gpu = s.TrackGpu && !double.IsNaN(pdh.GpuTotal) ? pdh.GpuTotal : null,
            MemUsed = memUsed, MemTotal = memTotal, CommitUsed = commitUsed, CommitLimit = commitLimit,
            DiskR = s.TrackDisk && !double.IsNaN(pdh.DiskReadBps) ? pdh.DiskReadBps : null,
            DiskW = s.TrackDisk && !double.IsNaN(pdh.DiskWriteBps) ? pdh.DiskWriteBps : null,
            NetRx = s.TrackNetwork && !double.IsNaN(pdh.NetRxBps) ? pdh.NetRxBps : null,
            NetTx = s.TrackNetwork && !double.IsNaN(pdh.NetTxBps) ? pdh.NetTxBps : null,
            ProcessCount = procs.Count, ThreadCount = threadCount, HandleCount = handleCount,
            PerProcessNetwork = perProcNet,
            NetworkNote = NetworkStatus,
            Paused = paused,
            Foreground = fg,
            SelfCpu = self is null ? 0 : Math.Round(self.Cpu, 3),
            SelfMem = self?.Mem ?? 0,
            Sensors = sens,
            Battery = ResourceLens.Battery.Read(),
            GpuEngines = s.TrackGpu ? pdh.GpuEngines : null,
            Processes = aggs.OrderByDescending(a => a.Mem).Take(detail ? 150 : 8).Select(a => new LiveProcess
            {
                Nid = a.Nid, Name = a.Name, Count = a.Count, Pid = a.Pid,
                Cpu = Math.Round(a.Cpu, 2), Gpu = a.HasGpu ? Math.Round(a.Gpu, 1) : null,
                Mem = a.Mem, Ws = a.Ws, Commit = a.Commit,
                IoR = a.IoR / dtSec, IoW = a.IoW / dtSec,
                NetRx = perProcNet ? a.NetRx / dtSec : null, NetTx = perProcNet ? a.NetTx / dtSec : null,
                Handles = a.Handles, Threads = a.Threads,
                Instances = detail ? a.Members.OrderByDescending(m => m.Mem).Select(m => new LiveInstance
                {
                    Pid = m.Pid, Role = m.Inst!.Role, Detail = m.Inst.Detail, Title = noTitles.Contains(a.Name) ? null : m.Inst.LastTitle,
                    Cpu = Math.Round(m.Cpu, 2), Gpu = m.HasGpu ? Math.Round(m.Gpu, 1) : null, Mem = m.Mem,
                    IoR = m.IoR / dtSec, IoW = m.IoW / dtSec,
                    NetRx = perProcNet ? m.NetRx / dtSec : null, NetTx = perProcNet ? m.NetTx / dtSec : null,
                    Threads = m.Threads, Handles = m.Handles, Priority = m.Priority, ParentPid = m.ParentPid,
                    Started = m.Inst.CreatedMs,
                }).ToList() : null,
            }).ToList(),
        };
        Latest = live;

        if (StillRecording()) Persist(s, live, sens, aggs, procs, now, dt, fgIid, fgTitle, perProcNet, EnsureIid);

        if (Features.Any)
        {
            Stage("features");
            var fprocs = new List<FeatureProc>(procs.Count);
            foreach (var p in procs)
                fprocs.Add(new FeatureProc(p.Pid, p.Create, p.Name, p.Cpu, p.Mem, p.Priority, p.ParentPid, p.NetRx, p.NetTx,
                    p.IoR, p.IoW, p.HasGpu ? p.Gpu : null));
            // Also while paused: process rules and alerts act on the sample; "Recording" tells modules not to write it.
            Features.OnSample(new FeatureSample(now, dt, cpu, memUsed, memTotal, fg?.Pid ?? 0, fprocs, perProcNet, record));
        }

        Stage("alerts");
        CheckAlerts(s, live, procs, now, record);
        try { Updated?.Invoke(live); } catch (Exception ex) { Log.Write("updated", ex); }
    }

    /// <summary>Writes one sample to the history: system totals plus the top applications and processes.</summary>
    void Persist(AppSettings s, LiveSnapshot live, SensorReading? sens, List<Agg> aggs, List<P> procs, long now, long dt,
        long? fgIid, long? fgTitle, bool perProcNet, Func<P, long> EnsureIid)
    {
        double dtSec = dt / 1000.0;
        long memUsed = live.MemUsed, memTotal = live.MemTotal, commitUsed = live.CommitUsed, commitLimit = live.CommitLimit;
        var sys = new SysSample
        {
            Ts = now, Dt = dt, Boot = BootTime, Procs = procs.Count,
            Cpu = live.Cpu is double c0 ? Math.Round(c0, 2) : null,
            Gpu = live.Gpu is double g0 ? Math.Round(g0, 2) : null,
            MemUsed = s.TrackMemory ? memUsed : null, MemTotal = s.TrackMemory ? memTotal : null,
            CommitUsed = s.TrackMemory ? commitUsed : null, CommitLimit = s.TrackMemory ? commitLimit : null,
            DiskR = live.DiskR is double dr ? (long)(dr * dtSec) : null,
            DiskW = live.DiskW is double dw ? (long)(dw * dtSec) : null,
            NetRx = live.NetRx is double nr ? (long)(nr * dtSec) : null,
            NetTx = live.NetTx is double nt ? (long)(nt * dtSec) : null,
            FgIid = fgIid, FgTitle = fgTitle,
            CpuTemp = sens?.CpuTemp, GpuTemp = sens?.GpuTemp,
            CpuMhz = sens?.CpuMhz, GpuMhz = sens?.GpuMhz,
            PkgPower = sens?.PackagePower ?? sens?.CpuPower, GpuPower = sens?.GpuPower,
            GpuDed = sens?.GpuDedicatedUsed is double gd ? (long)gd : null,
            GpuShared = sens?.GpuSharedUsed is double gs ? (long)gs : null,
            FanRpm = sens?.Fan1Rpm,
            BattPct = live.Battery?.Percent, BattState = live.Battery?.State, BattRate = live.Battery?.RateMw,
        };

        var appRows = new List<ProcSample>();
        var instRows = new List<InstSample>();
        if (s.TrackProcesses)
        {
            foreach (var a in Pick(aggs, s.TopProcesses, s, perProcNet, x => x.Mem, x => x.Cpu, x => x.IoR + x.IoW, x => x.NetRx + x.NetTx, x => x.HasGpu ? x.Gpu : 0))
                appRows.Add(new ProcSample
                {
                    Nid = a.Nid, Count = a.Count,
                    Cpu = s.TrackCpu ? Math.Round(a.Cpu, 3) : null,
                    Gpu = s.TrackGpu && a.HasGpu ? Math.Round(a.Gpu, 2) : null,
                    Mem = a.Mem, Ws = a.Ws, Commit = a.Commit,
                    IoR = s.TrackDisk ? a.IoR : null, IoW = s.TrackDisk ? a.IoW : null,
                    NetRx = perProcNet ? a.NetRx : null, NetTx = perProcNet ? a.NetTx : null,
                });
            foreach (var p in Pick(procs, s.TopInstances, s, perProcNet, x => x.Mem, x => x.Cpu, x => x.IoR + x.IoW, x => x.NetRx + x.NetTx, x => x.HasGpu ? x.Gpu : 0))
                instRows.Add(new InstSample
                {
                    Iid = EnsureIid(p),
                    Cpu = s.TrackCpu ? Math.Round(p.Cpu, 3) : null,
                    Gpu = s.TrackGpu && p.HasGpu ? Math.Round(p.Gpu, 2) : null,
                    Mem = p.Mem, Ws = p.Ws, Commit = p.Commit,
                    IoR = s.TrackDisk ? p.IoR : null, IoW = s.TrackDisk ? p.IoW : null,
                    NetRx = perProcNet ? p.NetRx : null, NetTx = perProcNet ? p.NetTx : null,
                });
        }
        Stage("insert");
        _store.Insert(sys, appRows, instRows);
    }

    /// <summary>Union of the top consumers by each tracked metric.</summary>
    static HashSet<T> Pick<T>(List<T> items, int n, AppSettings s, bool net,
        Func<T, double> mem, Func<T, double> cpu, Func<T, double> io, Func<T, double> netF, Func<T, double> gpu)
    {
        var pick = new HashSet<T>();
        void Top(Func<T, double> f, int count, double min)
        {
            foreach (var x in items.Where(x => f(x) >= min).OrderByDescending(f).Take(count)) pick.Add(x);
        }
        if (s.TrackMemory) Top(mem, n, 1);
        if (s.TrackCpu) Top(cpu, n, 0.05);
        if (s.TrackDisk) Top(io, Math.Max(3, n / 2), 1);
        if (s.TrackNetwork && net) Top(netF, Math.Max(3, n / 2), 1);
        if (s.TrackGpu) Top(gpu, Math.Max(3, n / 2), 0.5);
        return pick;
    }

    static readonly JsonSerializerOptions EventJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <param name="record">False while recording is paused: the balloon still shows, the event is not written.</param>
    void CheckAlerts(AppSettings s, LiveSnapshot live, List<P> procs, long now, bool record)
    {
        if (!s.AlertsEnabled) { _memHighSince = _cpuHighSince = null; return; }
        var nowDt = DateTime.UtcNow;
        double memPct = live.MemTotal > 0 ? live.MemUsed * 100.0 / live.MemTotal : 0;

        object Top(IEnumerable<P> ps) => ps.Take(5).Select(p => new
        {
            nid = p.App.Nid, app = p.Name, role = p.Inst?.Role, detail = p.Inst?.Detail, pid = p.Pid,
            mem = p.Mem, cpu = Math.Round(p.Cpu, 1),
        }).ToList();

        if (memPct >= s.AlertMemoryPercent)
        {
            _memHighSince ??= nowDt;
            if (!_memAlerted && (nowDt - _memHighSince.Value).TotalSeconds >= s.AlertSustainSeconds)
            {
                _memAlerted = true;
                var top = procs.OrderByDescending(p => p.Mem).ToList();
                if (record) try { _store.InsertEvent(now,"mem", Math.Round(memPct, 1), JsonSerializer.Serialize(Top(top), EventJson)); } catch (Exception ex) { Log.Write("event", ex); }
                Alert?.Invoke($"RAM {memPct:0}%", string.Join("\n", live.Processes.Take(3).Select(p => $"{p.Name}  {p.Mem / 1048576.0:0} MB")));
            }
        }
        else if (memPct < s.AlertMemoryPercent - 3) { _memHighSince = null; _memAlerted = false; }

        if (live.Cpu is double c && c >= s.AlertCpuPercent)
        {
            _cpuHighSince ??= nowDt;
            if (!_cpuAlerted && (nowDt - _cpuHighSince.Value).TotalSeconds >= s.AlertSustainSeconds)
            {
                _cpuAlerted = true;
                var top = procs.OrderByDescending(p => p.Cpu).ToList();
                if (record) try { _store.InsertEvent(now,"cpu", Math.Round(c, 1), JsonSerializer.Serialize(Top(top), EventJson)); } catch (Exception ex) { Log.Write("event", ex); }
                Alert?.Invoke($"CPU {c:0}%", string.Join("\n", top.Take(3).Select(p => $"{p.Name}  {p.Cpu:0}%")));
            }
        }
        else if (live.Cpu is double c2 && c2 < s.AlertCpuPercent - 10) { _cpuHighSince = null; _cpuAlerted = false; }

        double temp = Math.Max(live.Sensors?.CpuTemp ?? 0, live.Sensors?.GpuTemp ?? 0);
        if (temp >= s.AlertTempC)
        {
            _tempHighSince ??= nowDt;
            if (!_tempAlerted && (nowDt - _tempHighSince.Value).TotalSeconds >= s.AlertSustainSeconds)
            {
                _tempAlerted = true;
                var top = procs.OrderByDescending(p => p.Cpu + p.Gpu).ToList();
                if (record) try { _store.InsertEvent(now,"temp", Math.Round(temp, 1), JsonSerializer.Serialize(Top(top), EventJson)); } catch (Exception ex) { Log.Write("event", ex); }
                Alert?.Invoke($"{temp:0}°C", string.Join("\n", top.Take(3).Select(p => $"{p.Name}  CPU {p.Cpu:0}%  GPU {p.Gpu:0}%")));
            }
        }
        else if (temp > 0 && temp < s.AlertTempC - 5) { _tempHighSince = null; _tempAlerted = false; }
    }

    void ResolveName(long id, uint pid)
    {
        string? path = null, descr = null;
        byte[]? icon = null;
        try
        {
            path = Native.GetProcessPath(pid);
            // a program started from a share (or a mapped network drive): its version and icon are not read (L1)
            if (IconUtil.IsLocalFile(path) && File.Exists(path))
            {
                try
                {
                    var fvi = FileVersionInfo.GetVersionInfo(path);
                    descr = string.IsNullOrWhiteSpace(fvi.FileDescription) ? fvi.ProductName : fvi.FileDescription.Trim();
                }
                catch (Exception ex) { Log.Write($"version {path}", ex); }
                try
                {
                    using var ico = Icon.ExtractAssociatedIcon(path);
                    if (ico is not null)
                    {
                        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
                        using (var g = Graphics.FromImage(bmp))
                        {
                            g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                            using var big = new Icon(ico, 32, 32);
                            g.DrawIcon(big, new Rectangle(0, 0, 32, 32));
                        }
                        using var msPng = new MemoryStream();
                        bmp.Save(msPng, ImageFormat.Png);
                        icon = msPng.ToArray();
                    }
                }
                catch (Exception ex) { Log.Write($"icon {path}", ex); }
            }
        }
        catch (Exception ex) { Log.Write($"resolve {pid}", ex); }
        // Protected processes (no path without admin) are retried next run.
        if (path is not null) _store.SetNameInfo(id, path, descr, icon);
    }

    public void Dispose()
    {
        _stop = true;
        _wake.Set();
        _thread.Join(5000);
        Features.Dispose();
    }
}
