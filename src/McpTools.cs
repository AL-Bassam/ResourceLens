using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Data.Sqlite;

namespace ResourceLens;

/// <summary>
/// The history file as the MCP server sees it: opened with `Mode=ReadOnly`, one short connection per call, never
/// migrated, never created, never backed up. A file that is not there is an error, not a reason to make one.
/// </summary>
internal sealed class McpHistory(string dataDir) : IHistoryReader
{
    readonly string _path = Path.Combine(dataDir, "history.db");
    bool? _battery;

    public bool Exists => File.Exists(_path);

    public SqliteConnection OpenReader()
    {
        if (!File.Exists(_path)) throw new FileNotFoundException("history.db not found");
        // A WAL-mode file opened read-only still makes its -wal and -shm files when they are not there (found by test:
        // a 0-byte -wal and a 32 KB -shm were left in the folder). They are there while the app runs. When they are not,
        // the app is closed and the file is whole (closing checkpoints it), so it is opened `immutable`: no locks, no
        // side files. Decided per call, so a copy of the app started meanwhile is seen at the next call.
        bool live = File.Exists(_path + "-wal") && File.Exists(_path + "-shm");
        // Private cache, no pooling: nothing stays open between calls. query_only on top of the read-only open mode.
        var c = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = live ? _path : new Uri(_path).AbsoluteUri + "?immutable=1",
            Mode = SqliteOpenMode.ReadOnly, Cache = SqliteCacheMode.Private, Pooling = false,
        }.ToString());
        c.Open();
        using var q = c.CreateCommand();
        q.CommandText = "PRAGMA query_only=1; PRAGMA cache_size=-4000;";
        q.ExecuteNonQuery();
        return c;
    }

    /// <summary>Schema v5 added the battery columns; an older file that has not been upgraded yet simply lacks them.</summary>
    public bool HasBatteryColumns
    {
        get
        {
            if (_battery is { } known) return known;
            using var c = OpenReader();
            using var q = c.CreateCommand();
            q.CommandText = "SELECT COUNT(*) FROM pragma_table_info('sys') WHERE name IN ('batt_pct','batt_state','batt_rate')";
            return (_battery = Convert.ToInt64(q.ExecuteScalar()) == 3).Value;
        }
    }
}

/// <summary>
/// The six tools of the MCP server: overview, processes, history, events, services, startup. Every one is read-only,
/// takes bounded arguments, and builds its answer from an explicit allow-list of fields: a value not named here is
/// not in the output, whatever the source holds. Never present: window titles, process command lines, network
/// addresses, anything from the `strings` table, full file paths (only file names), the data folder or the exe path.
/// </summary>
internal sealed class McpTools
{
    public static string AppVersion => Application.ProductVersion.Split('+')[0];

    public readonly record struct Outcome(string Text, bool IsError);

    /// <summary>A wrong argument: reported to the model as a tool error so it can correct the call.</summary>
    sealed class ArgError(string message) : Exception(message);

    sealed record Tool(string Name, string Title, string Description, string Schema, Func<Args, object> Run);

    /// <summary>The arguments of one call: unknown names, wrong types and out-of-range values are refused.</summary>
    sealed class Args
    {
        readonly JsonElement _e;
        public Args(JsonElement e, params string[] allowed)
        {
            _e = e;
            if (e.ValueKind != JsonValueKind.Object) return;
            foreach (var p in e.EnumerateObject())
                if (!allowed.Contains(p.Name)) throw new ArgError($"Unknown argument '{Truncate(p.Name, 40)}'. Allowed: {string.Join(", ", allowed)}.");
        }

        bool Has(string name, out JsonElement v)
        {
            v = default;
            return _e.ValueKind == JsonValueKind.Object && _e.TryGetProperty(name, out v) && v.ValueKind != JsonValueKind.Null;
        }

        public int Int(string name, int def, int min, int max)
        {
            if (!Has(name, out var v)) return def;
            if (v.ValueKind != JsonValueKind.Number || !v.TryGetDouble(out double d) || d != Math.Floor(d)) throw new ArgError($"'{name}' must be an integer.");
            if (d < min || d > max) throw new ArgError($"'{name}' must be between {min} and {max}.");
            return (int)d;
        }

        public string? Str(string name, int maxLength = 64)
        {
            if (!Has(name, out var v)) return null;
            if (v.ValueKind != JsonValueKind.String) throw new ArgError($"'{name}' must be a string.");
            string s = v.GetString()!;
            if (s.Length > maxLength) throw new ArgError($"'{name}' is too long (at most {maxLength} characters).");
            return s;
        }

        public string Choice(string name, string def, params string[] values)
        {
            string? s = Str(name);
            if (s is null) return def;
            if (!values.Contains(s)) throw new ArgError($"'{name}' must be one of: {string.Join(", ", values)}.");
            return s;
        }

        public string[] Choices(string name, string[] def, string[] values)
        {
            if (!Has(name, out var v)) return def;
            if (v.ValueKind != JsonValueKind.Array) throw new ArgError($"'{name}' must be an array.");
            var list = new List<string>();
            foreach (var x in v.EnumerateArray())
            {
                if (x.ValueKind != JsonValueKind.String || !values.Contains(x.GetString())) throw new ArgError($"'{name}' items must be among: {string.Join(", ", values)}.");
                if (!list.Contains(x.GetString()!)) list.Add(x.GetString()!);
            }
            return list.Count == 0 ? def : list.ToArray();
        }
    }

    // Longest range any tool accepts: 31 days (the history keeps up to a year; a month is what a question needs).
    const int MaxHours = 744;

    static readonly JsonSerializerOptions Out = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull, // a value that is not there is left out, not written as null
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Source objects are re-read as JSON, so that only named fields can come across (see the Pick helpers).</summary>
    static readonly JsonSerializerOptions Src = new();

    readonly McpHistory _db;
    readonly Queries _queries;
    readonly AppSettings _settings;
    readonly Dictionary<string, Tool> _tools;

    public McpTools(string dataDir, AppSettings settings)
    {
        _db = new McpHistory(dataDir);
        _queries = new Queries(_db);
        _settings = settings;
        const string Time = """
            "from":{"type":"string","description":"Start of the range, ISO 8601 (UTC unless an offset is given), e.g. 2026-12-16T09:00:00Z. Overrides lastHours."},
            "to":{"type":"string","description":"End of the range, ISO 8601. Default: now."}
            """;
        string Hours(int def) => $"\"lastHours\":{{\"type\":\"integer\",\"minimum\":1,\"maximum\":{MaxHours},\"default\":{def},\"description\":\"How many hours back from 'to' (ignored when 'from' is given). Longest range: 31 days.\"}}";
        var list = new Tool[]
        {
            new("overview", "System overview",
                "The latest recorded sample of this PC (CPU, memory, GPU, temperatures, power, battery) and a summary of a time range: averages, peaks and totals. Start here.",
                $"{{\"type\":\"object\",\"properties\":{{{Hours(1)},{Time}}},\"additionalProperties\":false}}", Overview),
            new("processes", "Top applications",
                "The applications that used the most resources in a time range, ranked by memory, CPU, GPU, disk or network. Per application: averages, peaks, disk and network byte totals, how long it was present, and the memory growth trend (MB per hour; a steady rise suggests a leak). Applications are executable names; one application is all its processes together.",
                $"{{\"type\":\"object\",\"properties\":{{{Hours(1)},{Time},\"limit\":{{\"type\":\"integer\",\"minimum\":1,\"maximum\":50,\"default\":15}},\"sortBy\":{{\"type\":\"string\",\"enum\":[\"memory\",\"cpu\",\"gpu\",\"disk\",\"network\"],\"default\":\"memory\"}}}},\"additionalProperties\":false}}", Processes),
            new("history", "System time series",
                "System-wide metrics over a time range as evenly spaced points (averages per point, plus peaks for CPU, memory, GPU and temperatures). A null is a gap: the PC was off or asleep, or that sensor does not exist here.",
                $"{{\"type\":\"object\",\"properties\":{{{Hours(6)},{Time},\"points\":{{\"type\":\"integer\",\"minimum\":10,\"maximum\":200,\"default\":60}},\"metrics\":{{\"type\":\"array\",\"items\":{{\"type\":\"string\",\"enum\":[{string.Join(",", HistoryMetrics.Select(m => $"\"{m}\""))}]}},\"maxItems\":{HistoryMetrics.Length},\"default\":[\"cpu\",\"memory\"]}}}},\"additionalProperties\":false}}", History),
            new("events", "Alert events",
                "Alerts ResourceLens raised in a time range (memory, CPU or temperature above the user's thresholds for a sustained time), newest first, each with the applications using the most at that moment.",
                $"{{\"type\":\"object\",\"properties\":{{{Hours(24)},{Time},\"limit\":{{\"type\":\"integer\",\"minimum\":1,\"maximum\":100,\"default\":50}}}},\"additionalProperties\":false}}", Events),
            new("services", "Windows services",
                "A listing of the Windows services: name, display name, description, running state and start type. Listing only; nothing can be started or stopped through this tool.",
                "{\"type\":\"object\",\"properties\":{\"state\":{\"type\":\"string\",\"enum\":[\"all\",\"running\",\"stopped\"],\"default\":\"all\"},\"query\":{\"type\":\"string\",\"maxLength\":64,\"description\":\"Only services whose name, display name or description contains this text.\"},\"limit\":{\"type\":\"integer\",\"minimum\":1,\"maximum\":500,\"default\":200}},\"additionalProperties\":false}", Services),
            new("startup", "Startup items",
                "The programs set to start with Windows (registry Run entries and Startup folders): name, description, publisher, executable file name, where it is registered and whether it is enabled. Listing only; the command lines and folders are not shown.",
                "{\"type\":\"object\",\"properties\":{\"enabled\":{\"type\":\"string\",\"enum\":[\"all\",\"enabled\",\"disabled\"],\"default\":\"all\"}},\"additionalProperties\":false}", Startup),
        };
        _tools = list.ToDictionary(t => t.Name);
        _order = list.Select(t => t.Name).ToArray();
    }

    readonly string[] _order;

    public bool Has(string name) => _tools.ContainsKey(name);

    /// <summary>tools/list: the schema and the hints that say every tool only reads.</summary>
    public object[] Definitions() => _order.Select(n => _tools[n]).Select(t => (object)new
    {
        name = t.Name,
        title = t.Title,
        description = t.Description,
        inputSchema = JsonDocument.Parse(t.Schema).RootElement.Clone(),
        annotations = new { title = t.Title, readOnlyHint = true, destructiveHint = false, idempotentHint = true, openWorldHint = false },
    }).ToArray();

    public Outcome Call(string name, JsonElement args)
    {
        try
        {
            object result = _tools[name].Run(args.ValueKind == JsonValueKind.Object ? new Args(args, AllowedArgs(name)) : new Args(default));
            string text = JsonSerializer.Serialize(result, Out);
            if (text.Length > 250_000) return new Outcome("The answer is too large. Use a shorter range or a smaller limit.", true);
            return new Outcome(text, false);
        }
        catch (ArgError ex) { return new Outcome(ex.Message, true); }
        catch (FileNotFoundException) { return new Outcome("The ResourceLens history file was not found. Run ResourceLens at least once on this account, with the same data folder.", true); }
        catch (SqliteException ex)
        {
            Log.Write($"mcp {name}", ex);
            return new Outcome("The ResourceLens history could not be read right now (" + ex.SqliteErrorCode + "). Try again in a moment.", true);
        }
        catch (Exception ex)
        {
            Log.Write($"mcp {name}", ex);
            return new Outcome("The tool failed (" + ex.GetType().Name + ").", true);
        }
    }

    /// <summary>Argument names a tool takes (the schema's properties): anything else is refused.</summary>
    string[] AllowedArgs(string name)
    {
        using var d = JsonDocument.Parse(_tools[name].Schema);
        return d.RootElement.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToArray();
    }

    // ---------------- Shared ----------------

    static long NowMs => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    static string Iso(long ms) => DateTimeOffset.FromUnixTimeMilliseconds(ms).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    static string Truncate(string s, int n) => s.Length <= n ? s : s[..n];

    /// <summary>A name or text from the system: control characters out, length capped.</summary>
    static string Clean(string? s, int max = 160)
    {
        if (s is null) return "";
        var chars = s.Where(c => !char.IsControl(c)).ToArray();
        return Truncate(new string(chars).Trim(), max);
    }

    static long ParseTime(string s, string name)
    {
        if (!DateTimeOffset.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var t)
            || t.Year is < 2000 or > 2100)
            throw new ArgError($"'{name}' must be an ISO 8601 date-time, e.g. 2026-12-16T09:00:00Z.");
        return t.ToUnixTimeMilliseconds();
    }

    /// <summary>from/to or lastHours, bounded to <see cref="MaxHours"/>. Milliseconds since 1970 (UTC).</summary>
    static (long from, long to) Range(Args a, int defaultHours)
    {
        int hours = a.Int("lastHours", defaultHours, 1, MaxHours);
        string? f = a.Str("from", 40), t = a.Str("to", 40);
        long to = t is null ? NowMs : ParseTime(t, "to");
        long from = f is null ? to - hours * 3_600_000L : ParseTime(f, "from");
        if (from >= to) throw new ArgError("'from' must be earlier than 'to'.");
        if (to - from > MaxHours * 3_600_000L) throw new ArgError("The range is longer than 31 days. Use a shorter one.");
        return (from, to);
    }

    static object RangeInfo(long from, long to) => new { from = Iso(from), to = Iso(to) };

    static JsonElement Js(object o) => JsonSerializer.SerializeToElement(o, Src);

    static double? Num(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    static string? Txt(JsonElement o, string name) =>
        o.ValueKind == JsonValueKind.Object && o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    static double? R(double? v, int digits = 1) => v is double d && !double.IsNaN(d) && !double.IsInfinity(d) ? Math.Round(d, digits) : null;
    static double? Mb(double? bytes) => bytes is double b ? R(b / 1048576.0, 1) : null;
    static double? Mbps(double? bytesPerSecond) => bytesPerSecond is double b ? R(b / 1048576.0, 3) : null;
    static string? IsoOrNull(double? ms) => ms is double m ? Iso((long)m) : null;

    // ---------------- overview ----------------

    object Overview(Args a)
    {
        var (from, to) = Range(a, 1);
        var sum = Js(_queries.Summary(from, to));
        var boots = Js(_queries.Boots());
        long now = NowMs;
        double? lastSample = Num(boots, "last");

        var recent = new List<object>();
        if (boots.TryGetProperty("boots", out var bl) && bl.ValueKind == JsonValueKind.Array)
            foreach (var b in bl.EnumerateArray().Take(5))
                recent.Add(new { startedAt = IsoOrNull(Num(b, "first")), lastSeen = IsoOrNull(Num(b, "last")) });

        return new
        {
            generatedAt = Iso(now),
            range = RangeInfo(from, to),
            recording = new
            {
                intervalSeconds = _settings.IntervalSeconds,
                retentionDays = _settings.RetentionDays,
                pausedByUser = _settings.PausedUntil != 0,
                firstSample = IsoOrNull(Num(boots, "first")),
                lastSample = IsoOrNull(lastSample),
                lastSampleAgeSeconds = lastSample is double l ? Math.Max(0, (long)((now - l) / 1000)) : (long?)null,
                totalSamples = Num(boots, "samples") is double s ? (long)s : (long?)null,
                recentStarts = recent,
            },
            latest = Latest(),
            summary = new
            {
                samples = Num(sum, "samples") is double n ? (long)n : (long?)null,
                coveredSeconds = Num(sum, "coveredMs") is double c ? (long)(c / 1000) : (long?)null,
                cpuAvgPct = R(Num(sum, "cpuAvg")), cpuMaxPct = R(Num(sum, "cpuMax")),
                memoryAvgMB = Mb(Num(sum, "memAvg")), memoryMaxMB = Mb(Num(sum, "memMax")), memoryTotalMB = Mb(Num(sum, "memTotal")),
                diskReadMB = Mb(Num(sum, "diskR")), diskWrittenMB = Mb(Num(sum, "diskW")),
                networkReceivedMB = Mb(Num(sum, "netRx")), networkSentMB = Mb(Num(sum, "netTx")),
                gpuAvgPct = R(Num(sum, "gpuAvg")), gpuMaxPct = R(Num(sum, "gpuMax")),
                cpuTempAvgC = R(Num(sum, "cpuTempAvg")), cpuTempMaxC = R(Num(sum, "cpuTempMax")),
                gpuTempAvgC = R(Num(sum, "gpuTempAvg")), gpuTempMaxC = R(Num(sum, "gpuTempMax")),
                cpuClockAvgMHz = R(Num(sum, "cpuMhzAvg"), 0), gpuClockAvgMHz = R(Num(sum, "gpuMhzAvg"), 0),
                packagePowerAvgW = R(Num(sum, "pkgPowerAvg")), packagePowerMaxW = R(Num(sum, "pkgPowerMax")),
                firstSample = IsoOrNull(Num(sum, "first")), lastSample = IsoOrNull(Num(sum, "last")),
            },
        };
    }

    /// <summary>The newest row of `sys`, by named columns: the foreground-window columns are never selected.</summary>
    object? Latest()
    {
        using var c = _db.OpenReader();
        using var q = c.CreateCommand();
        string batt = _db.HasBatteryColumns ? "batt_pct, batt_state, batt_rate" : "NULL, NULL, NULL";
        q.CommandText = $"""
            SELECT ts, cpu, gpu, mem_used, mem_total, commit_used, commit_limit, procs, cpu_temp, gpu_temp, cpu_mhz, gpu_mhz,
                   pkg_power, gpu_power, gpu_ded, gpu_shared, fan_rpm, {batt}
            FROM sys ORDER BY ts DESC LIMIT 1
            """;
        using var r = q.ExecuteReader();
        if (!r.Read()) return null;
        double? V(int i) => r.IsDBNull(i) ? null : Convert.ToDouble(r.GetValue(i), CultureInfo.InvariantCulture);
        long ts = r.GetInt64(0);
        string? state = V(18) is double bs ? (bs switch { 0 => "on battery", 1 => "plugged in", 2 => "charging", _ => null }) : null;
        return new
        {
            time = Iso(ts),
            cpuPct = R(V(1)), gpuPct = R(V(2)),
            memoryUsedMB = Mb(V(3)), memoryTotalMB = Mb(V(4)),
            memoryUsedPct = V(3) is double u && V(4) is double tot && tot > 0 ? R(u * 100 / tot) : null,
            commitUsedMB = Mb(V(5)), commitLimitMB = Mb(V(6)),
            processCount = V(7) is double pc ? (long)pc : (long?)null,
            cpuTempC = R(V(8)), gpuTempC = R(V(9)), cpuClockMHz = R(V(10), 0), gpuClockMHz = R(V(11), 0),
            packagePowerW = R(V(12)), gpuPowerW = R(V(13)),
            gpuDedicatedMemUsedMB = Mb(V(14)), gpuSharedMemUsedMB = Mb(V(15)),
            fanRpm = V(16) is double fan ? (long)fan : (long?)null,
            batteryPct = R(V(17)), batteryState = state,
        };
    }

    // ---------------- processes ----------------

    object Processes(Args a)
    {
        var (from, to) = Range(a, 1);
        int limit = a.Int("limit", 15, 1, 50);
        string sortBy = a.Choice("sortBy", "memory", "memory", "cpu", "gpu", "disk", "network");
        var res = Js(_queries.TopProcesses(from, to, 200));
        var items = new List<(double key, object row)>();
        if (res.TryGetProperty("items", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var p in arr.EnumerateArray())
            {
                double key = sortBy switch
                {
                    "cpu" => Num(p, "cpuAvg") ?? 0,
                    "gpu" => Num(p, "gpuAvg") ?? 0,
                    "disk" => (Num(p, "ioR") ?? 0) + (Num(p, "ioW") ?? 0),
                    "network" => (Num(p, "netRx") ?? 0) + (Num(p, "netTx") ?? 0),
                    _ => Num(p, "memAvg") ?? 0,
                };
                items.Add((key, new
                {
                    name = Clean(Txt(p, "name"), 128),
                    description = Txt(p, "descr") is { Length: > 0 } d ? Clean(d, 200) : null,
                    avgMemoryMB = Mb(Num(p, "memAvg")), peakMemoryMB = Mb(Num(p, "memMax")),
                    avgCpuPct = R(Num(p, "cpuAvg"), 2), peakCpuPct = R(Num(p, "cpuMax")),
                    avgGpuPct = R(Num(p, "gpuAvg"), 2),
                    diskReadMB = Mb(Num(p, "ioR")), diskWrittenMB = Mb(Num(p, "ioW")),
                    networkReceivedMB = Mb(Num(p, "netRx")), networkSentMB = Mb(Num(p, "netTx")),
                    presencePct = Num(p, "presence") is double pr ? R(pr * 100) : null,
                    maxInstances = Num(p, "instances") is double ins ? (long)ins : (long?)null,
                    firstSeen = IsoOrNull(Num(p, "first")), lastSeen = IsoOrNull(Num(p, "last")),
                    memoryGrowthMBPerHour = R(Num(p, "memSlopeMBh")), memoryTrendR2 = R(Num(p, "memR2"), 2),
                }));
            }
        return new
        {
            range = RangeInfo(from, to),
            sortedBy = sortBy,
            coveredSeconds = Num(res, "totalMs") is double t ? (long)(t / 1000) : 0L,
            applications = items.OrderByDescending(i => i.key).Take(limit).Select(i => i.row).ToList(),
        };
    }

    // ---------------- history ----------------

    static readonly string[] HistoryMetrics = { "cpu", "memory", "disk", "network", "gpu", "temperature", "clock", "power", "fan", "battery" };

    object History(Args a)
    {
        var (from, to) = Range(a, 6);
        int points = a.Int("points", 60, 10, 200);
        var metrics = a.Choices("metrics", new[] { "cpu", "memory" }, HistoryMetrics);
        var s = Js(_queries.SystemSeries(from, to, points));

        List<double?> Col(string key, Func<double?, double?> conv)
        {
            var list = new List<double?>();
            if (s.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array)
                foreach (var v in arr.EnumerateArray()) list.Add(v.ValueKind == JsonValueKind.Number ? conv(v.GetDouble()) : null);
            return list;
        }
        var series = new Dictionary<string, List<double?>>();
        foreach (var m in metrics)
            switch (m)
            {
                case "cpu": series["cpuAvgPct"] = Col("cpu", v => R(v)); series["cpuMaxPct"] = Col("cpuMax", v => R(v)); break;
                case "memory":
                    series["memoryUsedMB"] = Col("mem", Mb); series["memoryPeakMB"] = Col("memMax", Mb); series["memoryTotalMB"] = Col("memTotal", Mb);
                    series["commitUsedMB"] = Col("commit", Mb); series["commitLimitMB"] = Col("commitLimit", Mb); break;
                case "disk": series["diskReadMBps"] = Col("diskR", Mbps); series["diskWriteMBps"] = Col("diskW", Mbps); break;
                case "network": series["networkReceiveMBps"] = Col("netRx", Mbps); series["networkSendMBps"] = Col("netTx", Mbps); break;
                case "gpu":
                    series["gpuAvgPct"] = Col("gpu", v => R(v)); series["gpuMaxPct"] = Col("gpuMax", v => R(v));
                    series["gpuDedicatedMemMB"] = Col("gpuDed", Mb); series["gpuSharedMemMB"] = Col("gpuShared", Mb); break;
                case "temperature":
                    series["cpuTempAvgC"] = Col("cpuTemp", v => R(v)); series["cpuTempMaxC"] = Col("cpuTempMax", v => R(v));
                    series["gpuTempAvgC"] = Col("gpuTemp", v => R(v)); series["gpuTempMaxC"] = Col("gpuTempMax", v => R(v)); break;
                case "clock": series["cpuClockMHz"] = Col("cpuMhz", v => R(v, 0)); series["gpuClockMHz"] = Col("gpuMhz", v => R(v, 0)); break;
                case "power": series["packagePowerW"] = Col("pkgPower", v => R(v)); series["gpuPowerW"] = Col("gpuPower", v => R(v)); break;
                case "fan": series["fanRpm"] = Col("fan", v => R(v, 0)); break;
                case "battery": series["batteryPct"] = Col("batt", v => R(v)); series["batteryState"] = Col("battState", v => R(v, 0)); series["batteryRateMW"] = Col("battRate", v => R(v, 0)); break;
            }
        var times = new List<string?>();
        if (s.TryGetProperty("t", out var ta) && ta.ValueKind == JsonValueKind.Array)
            foreach (var t in ta.EnumerateArray()) times.Add(t.ValueKind == JsonValueKind.Number ? Iso(t.GetInt64()) : null);
        return new
        {
            range = RangeInfo(from, to),
            bucketSeconds = Num(s, "bucket") is double b ? Math.Round(b / 1000, 1) : (double?)null,
            note = "series are aligned with 'times'; null = a gap or a sensor this PC does not have. batteryState: 0 on battery, 1 plugged in, 2 charging. Rates are MB per second.",
            times,
            series,
        };
    }

    // ---------------- events ----------------

    static readonly HashSet<string> RoleCodes = new()
    {
        "main", "renderer", "gpu", "extension", "crashpad", "utility", "network", "storage", "audio", "video", "media", "service", "system", "app", "com", "script",
    };

    object Events(Args a)
    {
        var (from, to) = Range(a, 24);
        int limit = a.Int("limit", 50, 1, 100);
        var res = Js(_queries.Events(from, to));
        var list = new List<object>();
        if (res.ValueKind == JsonValueKind.Array)
            foreach (var e in res.EnumerateArray().Take(limit))
            {
                string kind = Txt(e, "kind") ?? "";
                var top = new List<object>();
                // Of each application in the alert only its name, kind of process, memory and CPU: `detail` (made from the
                // command line), the PID and the internal id are not read.
                if (e.TryGetProperty("top", out var t) && t.ValueKind == JsonValueKind.Array)
                    foreach (var p in t.EnumerateArray().Take(5))
                        top.Add(new
                        {
                            app = Clean(Txt(p, "app"), 128),
                            kindOfProcess = Txt(p, "role") is { } role && RoleCodes.Contains(role) ? role : null,
                            memoryMB = Mb(Num(p, "mem")),
                            cpuPct = R(Num(p, "cpu")),
                        });
                list.Add(new
                {
                    time = Num(e, "ts") is double ts ? Iso((long)ts) : null,
                    kind = kind switch { "mem" => "memory", "cpu" => "cpu", "temp" => "temperature", _ => "other" },
                    value = R(Num(e, "value")),
                    unit = kind == "temp" ? "°C" : "%",
                    topApplications = top,
                });
            }
        return new { range = RangeInfo(from, to), count = list.Count, note = "At most the newest 200 alerts of the range are considered.", events = list };
    }

    // ---------------- services ----------------

    object Services(Args a)
    {
        string state = a.Choice("state", "all", "all", "running", "stopped");
        string? query = a.Str("query");
        int limit = a.Int("limit", 200, 1, 500);
        var all = Js(ServicesInfo.List());
        var rows = new List<(string display, object row)>();
        if (all.ValueKind == JsonValueKind.Array)
            foreach (var s in all.EnumerateArray())
            {
                string? status = Txt(s, "status");
                if (state == "running" && status != "running") continue;
                if (state == "stopped" && status != "stopped") continue;
                string name = Clean(Txt(s, "name"), 128), display = Clean(Txt(s, "display"), 200), descr = Clean(Txt(s, "descr"), 300);
                if (query is { Length: > 0 } && !(name + "\n" + display + "\n" + descr).Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
                rows.Add((display, new
                {
                    name,
                    displayName = display,
                    description = descr.Length > 0 ? descr : null,
                    status,
                    startType = Txt(s, "startType"),
                }));
            }
        var sorted = rows.OrderBy(r => r.display, StringComparer.OrdinalIgnoreCase).ToList();
        return new { total = sorted.Count, returned = Math.Min(limit, sorted.Count), services = sorted.Take(limit).Select(r => r.row).ToList() };
    }

    // ---------------- startup ----------------

    static string SourceName(string? s) => s switch
    {
        "hkcu" => "this user's Run key",
        "hklm" => "all users' Run key",
        "hklm32" => "all users' Run key (32-bit)",
        "folder" => "this user's Startup folder",
        "folderall" => "all users' Startup folder",
        _ => "other",
    };

    object Startup(Args a)
    {
        string which = a.Choice("enabled", "all", "all", "enabled", "disabled");
        var all = Js(StartupApps.List());
        var rows = new List<object>();
        if (all.ValueKind == JsonValueKind.Array)
            foreach (var s in all.EnumerateArray())
            {
                bool enabled = s.TryGetProperty("enabled", out var en) && en.ValueKind == JsonValueKind.True;
                if (which == "enabled" && !enabled || which == "disabled" && enabled) continue;
                // Only the file name of the program: its folder can hold a user name, and `command` (arguments) is never read.
                string file = Txt(s, "path") is { Length: > 0 } p ? Clean(SafeFileName(p), 128) : "";
                rows.Add(new
                {
                    name = Clean(Txt(s, "name"), 128),
                    description = Txt(s, "descr") is { Length: > 0 } d ? Clean(d, 200) : null,
                    publisher = Txt(s, "publisher") is { Length: > 0 } pub ? Clean(pub, 128) : null,
                    executable = file.Length > 0 ? file : null,
                    registeredIn = SourceName(Txt(s, "source")),
                    enabled,
                });
            }
        return new { count = rows.Count, startupItems = rows };
    }

    static string SafeFileName(string path)
    {
        int i = path.LastIndexOfAny(new[] { '\\', '/' });
        return i >= 0 ? path[(i + 1)..] : path;
    }
}
