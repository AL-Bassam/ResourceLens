using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ResourceLens;

internal static class ModDiskInit
{
    [ModuleInitializer]
    internal static void Init() => Features.Register(() => new DiskFeature());
}

/// <summary>
/// Phase 6: disk health (NVMe SMART / Health log, ATA SMART). Read only when the user asks (the page's button), one
/// read at a time, never in the recording loop, never retried. The last answer per disk is kept in memory for the
/// session; nothing is written to disk. Every device access is in <see cref="DiskIo"/>, which decides from the device
/// tree, at the moment of the read, whether a disk may be asked at all.
/// </summary>
internal sealed class DiskFeature : IFeature
{
    /// <summary>How long the page waits for one read before giving up on it (the read itself is left to finish).</summary>
    const int WaitMs = 15_000;

    static readonly object Gate = new();
    static bool _busy;
    static readonly Dictionary<int, object> Last = new();

    public string Id => "disk";
    public void Start(FeatureHost host) { }
    public void OnSample(FeatureSample s) { }
    public void OnMaintain(long cutMs) { }
    public void Dispose() { }

    public bool TryQuery(string method, JsonElement p, out object? result)
    {
        result = null;
        if (!method.StartsWith("disk.", StringComparison.Ordinal)) return false;
        switch (method)
        {
            case "disk.list": result = List(); return true;
            case "disk.health": result = Health(Number(p)); return true;
            default: return false;
        }
    }

    static object Fail(int disk, string error, string? detail = null, string? service = null) =>
        new { ok = false, disk, error, detail, service, at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };

    /// <summary>The disk number from the page: a whole number 0–15, or -1.</summary>
    static int Number(JsonElement p) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty("disk", out var v) && v.ValueKind == JsonValueKind.Number
        && v.TryGetInt32(out int n) && n is >= 0 and <= DiskIo.MaxDisk ? n : -1;

    /// <summary>Every disk: what the Performance page already knows (model, bus, size, volumes) plus its controller's driver and whether it may be asked.</summary>
    static object List()
    {
        List<DiskNode> nodes;
        try { nodes = DiskIo.List(); }
        catch (Exception ex) { Log.Write("disk list", ex); nodes = new(); }
        var info = HardwareInfo.Disks();
        bool admin = Native.IsUserAnAdmin();
        var numbers = info.Select(d => d.Number).Concat(nodes.Select(d => d.Number)).Distinct().OrderBy(n => n);
        var disks = numbers.Select(n =>
        {
            var d = info.FirstOrDefault(x => x.Number == n);
            var node = nodes.FirstOrDefault(x => x.Number == n);
            var protocol = node is null || node.StackProblem is not null ? DiskProtocol.None : DiskDriverFilter.Protocol(node.Service, node.Provider);
            string? reason = node is null ? "not-found"
                : protocol != DiskProtocol.None ? null
                : node.StackProblem is not null && DiskDriverFilter.Allowed(node.Service, node.Provider) ? "disk-filter"
                : node.Service is null || node.Provider is null ? "unknown-driver" : "vendor-driver";
            object? health;
            lock (Gate) health = Last.GetValueOrDefault(n);
            return new
            {
                number = n,
                model = d?.Model,
                bus = d?.Bus,
                size = d?.Size ?? 0,
                ssd = d?.Ssd,
                volumes = d?.Volumes ?? new List<string>(),
                driver = node?.Service,
                provider = node?.Provider,
                stack = node?.StackProblem,
                protocol = protocol switch { DiskProtocol.Nvme => "nvme", DiskProtocol.Ata => "ata", _ => null },
                queryable = protocol != DiskProtocol.None,
                // ATA pass-through needs an administrator handle; without one the read is not offered (no helper for it).
                needsAdmin = protocol == DiskProtocol.Ata && !admin,
                reason,
                health,
            };
        }).ToList();
        return new { admin, disks };
    }

    /// <summary>One read of disk <paramref name="n"/> on its own thread; the page waits at most <see cref="WaitMs"/>.</summary>
    static object Health(int n)
    {
        if (n < 0) return Fail(n, "invalid");
        lock (Gate)
        {
            if (_busy) return Fail(n, "busy");
            _busy = true;
        }
        DiskRaw? raw = null;
        Exception? crash = null;
        var thread = new Thread(() =>
        {
            try { raw = DiskIo.ReadHealth(n); }
            catch (Exception ex) { crash = ex; }
            finally { lock (Gate) _busy = false; }   // a read that outlives the wait keeps the next one out until it ends
        }) { IsBackground = true, Name = "disk health" };
        try { thread.Start(); }
        catch { lock (Gate) _busy = false; throw; }   // 6-م L4: the gate is only cleared by the thread, so a thread that never ran must clear it here
        object result;
        if (!thread.Join(WaitMs))
        {
            Log.Write($"disk health: disk {n}: no answer within {WaitMs / 1000} s");
            result = Fail(n, "timeout");
        }
        else if (crash is not null)
        {
            Log.Write($"disk health: disk {n}", crash);
            result = Fail(n, "query-failed", crash.GetType().Name);
        }
        else
        {
            result = Shape(n, raw!);
            Log.Write($"disk health: disk {n} driver={raw!.Service ?? "?"} protocol={raw.Protocol} access={raw.Access ?? "-"} result={raw.Error ?? "ok"} [{string.Join("; ", raw.Attempts)}]");
        }
        lock (Gate) Last[n] = result;
        return result;
    }

    static object Shape(int n, DiskRaw r)
    {
        long at = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (r.Error is not null) return Fail(n, r.Error, r.Detail, r.Service);
        if (r.Protocol == DiskProtocol.Nvme && r.NvmeAnswer is { } answer)
        {
            if (NvmeHealthParser.Unwrap(answer, r.NvmeReturned, out var log) is { } why) return Fail(n, "bad-answer", why, r.Service);
            var h = NvmeHealthParser.Parse(log.Span);
            return new
            {
                ok = true, disk = n, at, protocol = "nvme", driver = r.Service, access = r.Access, verdict = h.Verdict,
                nvme = new
                {
                    criticalWarning = h.CriticalWarning,
                    temperatureC = h.TemperatureC,
                    availableSpare = h.AvailableSpare,
                    spareThreshold = h.SpareThreshold,
                    percentageUsed = h.PercentageUsed,
                    dataUnitsRead = h.DataUnitsRead,
                    dataUnitsWritten = h.DataUnitsWritten,
                    bytesRead = h.DataUnitsRead * NvmeHealthLog.BytesPerDataUnit,
                    bytesWritten = h.DataUnitsWritten * NvmeHealthLog.BytesPerDataUnit,
                    hostReadCommands = h.HostReadCommands,
                    hostWriteCommands = h.HostWriteCommands,
                    busyMinutes = h.BusyMinutes,
                    powerCycles = h.PowerCycles,
                    powerOnHours = h.PowerOnHours,
                    unsafeShutdowns = h.UnsafeShutdowns,
                    mediaErrors = h.MediaErrors,
                    errorLogEntries = h.ErrorLogEntries,
                    warningTempMinutes = h.WarningTempMinutes,
                    criticalTempMinutes = h.CriticalTempMinutes,
                    sensorsC = h.SensorsC,
                },
            };
        }
        if (r.Protocol == DiskProtocol.Ata && r.Identify is { } id && r.SmartData is { } data && r.SmartThresholds is { } th)
        {
            var s = AtaSmartParser.Parse(id, data, th);
            return new
            {
                ok = true, disk = n, at, protocol = "ata", driver = r.Service, access = r.Access, verdict = s.Verdict,
                // The serial number is read with IDENTIFY but not shown or kept (it identifies the device, and the page does not need it).
                ata = new
                {
                    model = s.Model,
                    firmware = s.Firmware,
                    checksumOk = s.ChecksumOk,
                    temperatureC = s.TemperatureC,
                    attributes = s.Attributes.Select(a => new
                    {
                        id = a.Id, flags = a.Flags, current = a.Current, worst = a.Worst, threshold = a.Threshold, raw = a.Raw,
                        prefail = a.PreFail, failing = a.Failing,
                    }),
                },
            };
        }
        return Fail(n, "bad-answer", "empty", r.Service);
    }
}
