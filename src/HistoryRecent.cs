using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>
/// Fixed-size ring of 1-second system samples (Phase 3, "live, 1-second" view). Memory only: nothing in it is ever
/// written to disk. The arrays are allocated once, so the cost is fixed (about 53 KB for 600 slots) and a tick allocates
/// nothing. Missing values are stored as NaN and reported as null.
/// </summary>
internal sealed class RecentRing
{
    /// <summary>The metrics kept per second, in column order.</summary>
    public static readonly string[] Metrics = { "cpu", "mem", "memPct", "gpu", "diskR", "diskW", "netRx", "netTx", "cpuTemp", "gpuTemp" };

    readonly long[] _ts;
    readonly double[][] _cols;
    readonly object _gate = new();
    int _head, _count; // _head = next slot to write

    public RecentRing(int capacity)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _ts = new long[capacity];
        _cols = Metrics.Select(_ => new double[capacity]).ToArray();
    }

    public int Capacity => _ts.Length;
    public int Count { get { lock (_gate) return _count; } }

    /// <summary>Bytes held by the arrays (the measured cost of the buffer, without the object headers).</summary>
    public long PayloadBytes => (long)_ts.Length * sizeof(long) + (long)_cols.Length * _ts.Length * sizeof(double);

    /// <summary>Adds one sample; values must be in <see cref="Metrics"/> order (extra values are ignored, missing ones are NaN).</summary>
    public void Add(long ts, ReadOnlySpan<double> values)
    {
        lock (_gate)
        {
            _ts[_head] = ts;
            for (int i = 0; i < _cols.Length; i++) _cols[i][_head] = i < values.Length ? values[i] : double.NaN;
            _head = (_head + 1) % _ts.Length;
            if (_count < _ts.Length) _count++;
        }
    }

    public void Clear() { lock (_gate) { _head = 0; _count = 0; } }

    /// <summary>
    /// Samples newer than <paramref name="since"/> (0 = all), oldest first, as columns: { t: [...], cpu: [...], ... }.
    /// </summary>
    public Dictionary<string, object> Read(long since)
    {
        lock (_gate)
        {
            int start = (_head - _count + _ts.Length) % _ts.Length;
            var idx = new List<int>(_count);
            for (int k = 0; k < _count; k++)
            {
                int i = (start + k) % _ts.Length;
                if (_ts[i] > since) idx.Add(i);
            }
            var result = new Dictionary<string, object>(Metrics.Length + 1) { ["t"] = idx.Select(i => _ts[i]).ToArray() };
            for (int m = 0; m < Metrics.Length; m++)
            {
                var col = _cols[m];
                bool any = false;
                var arr = new double?[idx.Count];
                for (int k = 0; k < idx.Count; k++)
                {
                    double v = col[idx[k]];
                    if (double.IsFinite(v)) { arr[k] = Math.Round(v, 2); any = true; }
                }
                result[Metrics[m]] = any ? arr : Array.Empty<double?>();
            }
            return result;
        }
    }
}

/// <summary>
/// Whether the main window is on screen (open and not minimised). MainForm reports it on the UI thread; the 1-second
/// buffer runs only while it is true unless the user chose "always keep the last 10 minutes" (decision s24).
/// </summary>
internal static class MainWindowPresence
{
    static volatile bool _shown;
    public static bool Shown => _shown;
    public static event Action<bool>? Changed;

    public static void Set(bool shown)
    {
        if (_shown == shown) return;
        _shown = shown;
        try { Changed?.Invoke(shown); } catch (Exception ex) { Log.Write("window presence", ex); }
    }
}

/// <summary>
/// The 1-second sampler behind <see cref="RecentRing"/>: system totals only (CPU, memory, GPU, disk, network and the
/// temperatures the sensor reader already has), no per-process work. It keeps running while recording is paused —
/// like the live Performance page, it only ever holds the last 10 minutes in memory — and it follows the Track*
/// settings, so a metric the user turned off is not sampled here either.
/// </summary>
internal sealed class RecentSampler : IDisposable
{
    public const int Seconds = 600;

    readonly Func<AppSettings> _settings;
    readonly System.Threading.Timer _timer;
    readonly double[] _row = new double[RecentRing.Metrics.Length];
    PdhCounters? _pdh;
    (bool Disk, bool Gpu, bool Net) _pdhFlags;
    long _idle, _kernel, _user;
    int _busy;
    bool _disposed;

    public RecentRing Ring { get; } = new(Seconds);
    public bool Running { get; private set; }
    /// <summary>When the buffer last started (Unix ms; 0 while stopped): the live view fills from here.</summary>
    public long RunningSince { get; private set; }

    /// <summary>Total ticks and the time they took (the --bench figure and the CPU cost of the buffer).</summary>
    public long Ticks, TickTicks;

    public RecentSampler(Func<AppSettings> settings, bool start = true)
    {
        _settings = settings;
        Native.GetSystemTimes(out _idle, out _kernel, out _user);
        _timer = new System.Threading.Timer(_ => Tick(), null, Timeout.Infinite, Timeout.Infinite);
        if (start) SetRunning(true);
    }

    public void SetRunning(bool on)
    {
        lock (_timer)
        {
            if (_disposed || Running == on) return;
            Running = on;
            RunningSince = on ? DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() : 0;
            if (on) _timer.Change(1000, 1000);
            else
            {
                _timer.Change(Timeout.Infinite, Timeout.Infinite);
                Ring.Clear();
                _pdh?.Dispose(); _pdh = null;
            }
        }
    }

    /// <summary>One sample; public for --selftest and --bench.</summary>
    public void Tick()
    {
        if (Interlocked.Exchange(ref _busy, 1) == 1) return; // a slow tick never piles up
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            var s = _settings();
            var row = _row;
            Array.Fill(row, double.NaN);

            if (Native.GetSystemTimes(out long i, out long k, out long u))
            {
                long di = i - _idle, dk = k - _kernel, du = u - _user;
                if (s.TrackCpu && dk + du > 0) row[0] = Math.Clamp((dk + du - di) * 100.0 / (dk + du), 0, 100);
                _idle = i; _kernel = k; _user = u;
            }
            if (s.TrackMemory)
            {
                var ms = new Native.MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<Native.MEMORYSTATUSEX>() };
                if (Native.GlobalMemoryStatusEx(ref ms) && ms.ullTotalPhys > 0)
                {
                    double used = ms.ullTotalPhys - ms.ullAvailPhys;
                    row[1] = used; row[2] = used * 100.0 / ms.ullTotalPhys;
                }
            }

            var flags = (s.TrackDisk, s.TrackGpu, s.TrackNetwork);
            lock (_timer)
            {
                if (_disposed || !Running) return;
                if (_pdh is null || flags != _pdhFlags)
                {
                    _pdh?.Dispose();
                    _pdh = flags is (false, false, false) ? null : new PdhCounters(flags.Item1, flags.Item2, flags.Item3);
                    _pdhFlags = flags;
                }
                if (_pdh is not null)
                {
                    var p = _pdh.Collect();
                    row[3] = p.GpuTotal; row[4] = p.DiskReadBps; row[5] = p.DiskWriteBps; row[6] = p.NetRxBps; row[7] = p.NetTxBps;
                }
            }

            // Temperatures: what the sensor reader already has (the recorder reads it every interval; the live pages
            // every second). Peek never wakes the reader, so the buffer adds no sensor work of its own.
            if (s.TrackSensors && SensorHub.Peek(Math.Max(3000, s.IntervalSeconds * 2000)) is { } sens)
            {
                row[8] = sens.CpuTemp ?? double.NaN;
                row[9] = sens.GpuTemp ?? double.NaN;
            }
            Ring.Add(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), row);
        }
        catch (Exception ex) { Log.Write("history: 1-second sample", ex); }
        finally
        {
            Interlocked.Add(ref TickTicks, System.Diagnostics.Stopwatch.GetTimestamp() - t0);
            Interlocked.Increment(ref Ticks);
            Volatile.Write(ref _busy, 0);
        }
    }

    public void Dispose()
    {
        lock (_timer)
        {
            if (_disposed) return;
            _disposed = true;
            Running = false;
            _timer.Dispose();
            _pdh?.Dispose(); _pdh = null;
        }
    }
}
