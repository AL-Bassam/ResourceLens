using System.Buffers.Binary;

namespace ResourceLens;

/// <summary>Which protocol a disk's health is read with. Decided by the controller's driver alone (<see cref="DiskDriverFilter"/>).</summary>
internal enum DiskProtocol { None, Nvme, Ata }

/// <summary>
/// The rule of phase 6 (RULES.md 6.9, PRD 4.2 m6.1): a health query goes only to a disk whose controller driver is one
/// of Windows' own — service name exactly <c>stornvme</c>, <c>storahci</c> or <c>atapi</c>, and driver provider
/// <c>Microsoft</c>. Vendor drivers (Intel RST, AMD RAID, Samsung NVMe, USB bridges, Storage Spaces, virtual disks) and
/// anything that cannot be read are refused. Pure (no system access) so that --selftest can feed it made-up values;
/// <see cref="DiskIo"/> calls it at the point of every query.
/// The comparison is whole-string and ASCII-only (A–Z folded to a–z, nothing else): "stornvme2", " stornvme",
/// "ſtornvme" (long s) or "storahcı" (dotless i) — which a culture-aware or Unicode case fold could equate — never match.
/// </summary>
internal static class DiskDriverFilter
{
    public static DiskProtocol Protocol(string? service, string? provider)
    {
        if (!AsciiEquals(provider, "microsoft")) return DiskProtocol.None;
        if (AsciiEquals(service, "stornvme")) return DiskProtocol.Nvme;
        if (AsciiEquals(service, "storahci") || AsciiEquals(service, "atapi")) return DiskProtocol.Ata;
        return DiskProtocol.None;
    }

    public static bool Allowed(string? service, string? provider) => Protocol(service, provider) != DiskProtocol.None;

    /// <summary>
    /// The disk's own driver stack, which a query passes through before the controller's driver (6-م, M1): the disk
    /// node's function driver must be Microsoft's <c>disk</c>, and every filter on it (device and class, upper and
    /// lower) must be one Windows ships for disks. Null = fine; otherwise the reason ("disk-driver:X", "filter:X",
    /// "unreadable"). A null list means the filters could not be read, which is refused like an unknown filter.
    /// </summary>
    public static string? StackProblem(string? diskService, string? diskProvider, IReadOnlyList<string>? filters)
    {
        if (!AsciiEquals(diskService, "disk") || !AsciiEquals(diskProvider, "microsoft"))
            return "disk-driver:" + (diskService ?? "?");
        if (filters is null) return "unreadable";
        foreach (var f in filters)
            if (!AsciiEquals(f, "partmgr") && !AsciiEquals(f, "ehstorclass")) return "filter:" + f;
        return null;
    }

    /// <summary>
    /// The bus Windows reports for the disk must fit its driver (STORAGE_BUS_TYPE: 17 NVMe; 11 SATA, 3 ATA): a disk
    /// that claims one thing and sits behind another is not queried.
    /// </summary>
    public static bool BusFits(DiskProtocol p, int busType) => p switch
    {
        DiskProtocol.Nvme => busType == 17,
        DiskProtocol.Ata => busType is 11 or 3,
        _ => false,
    };

    /// <param name="lower">A lowercase ASCII constant.</param>
    static bool AsciiEquals(string? s, string lower)
    {
        if (s is null || s.Length != lower.Length) return false;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (c is >= 'A' and <= 'Z') c = (char)(c + 32);
            if (c != lower[i]) return false;
        }
        return true;
    }
}

/// <summary>
/// NVMe SMART / Health Information log (Get Log Page, identifier 02h; NVMe base specification, "SMART / Health
/// Information"): fixed 512 bytes, little-endian. Counters are 128-bit; they are given here as doubles (exact up to
/// 2^53, far beyond any real value). A data unit is 1000 × 512 bytes.
/// </summary>
internal sealed record NvmeHealthLog(
    int CriticalWarning, int? TemperatureC, int AvailableSpare, int SpareThreshold, int PercentageUsed,
    double DataUnitsRead, double DataUnitsWritten, double HostReadCommands, double HostWriteCommands, double BusyMinutes,
    double PowerCycles, double PowerOnHours, double UnsafeShutdowns, double MediaErrors, double ErrorLogEntries,
    long WarningTempMinutes, long CriticalTempMinutes, int?[] SensorsC)
{
    public const int LogSize = 512;
    public const double BytesPerDataUnit = 512_000;

    /// <summary>The disk's own verdict: "bad" (a critical-warning bit), "warn" (worn out ≥ 90 %, or media errors), else "good".</summary>
    public string Verdict =>
        CriticalWarning != 0 || AvailableSpare < SpareThreshold ? "bad"
        : PercentageUsed >= 90 || MediaErrors > 0 ? "warn"
        : "good";
}

internal static class NvmeHealthParser
{
    /// <summary>The size of the request and answer buffer: STORAGE_PROPERTY_QUERY header (8) + STORAGE_PROTOCOL_SPECIFIC_DATA (40) + the log (512).</summary>
    public const int BufferSize = 8 + 40 + NvmeHealthLog.LogSize;

    /// <summary>
    /// Finds the log inside the answer to IOCTL_STORAGE_QUERY_PROPERTY (a STORAGE_PROTOCOL_DATA_DESCRIPTOR: Version and
    /// Size = 48, then STORAGE_PROTOCOL_SPECIFIC_DATA whose ProtocolDataOffset counts from its own start). Every field
    /// is checked against the fixed buffer; null = the log, else what is wrong with the answer.
    /// </summary>
    public static string? Unwrap(byte[] answer, int returned, out ReadOnlyMemory<byte> log)
    {
        log = default;
        if (answer.Length != BufferSize) return "buffer size";
        if (returned < 48 || returned > answer.Length) return $"answer of {returned} bytes";
        var a = answer.AsSpan();
        uint version = U32(a, 0), size = U32(a, 4);
        if (version != 48 || size != 48) return $"descriptor version {version}, size {size}";
        uint offset = U32(a, 8 + 16), length = U32(a, 8 + 20);
        if (offset < 40 || length < NvmeHealthLog.LogSize) return $"data offset {offset}, length {length}";
        long start = 8L + offset;
        if (start + NvmeHealthLog.LogSize > answer.Length || start + NvmeHealthLog.LogSize > returned) return $"data at {start} beyond the answer";
        log = answer.AsMemory((int)start, NvmeHealthLog.LogSize);
        return null;
    }

    /// <summary>Reads the 512-byte log. Throws on any other length (the caller passes exactly the slice <see cref="Unwrap"/> found).</summary>
    public static NvmeHealthLog Parse(ReadOnlySpan<byte> log)
    {
        if (log.Length != NvmeHealthLog.LogSize) throw new ArgumentException("an NVMe health log is 512 bytes");
        static double C(ReadOnlySpan<byte> l, int at) => (double)BinaryPrimitives.ReadUInt128LittleEndian(l.Slice(at, 16));
        static int? Celsius(int kelvin) => kelvin == 0 || kelvin - 273 is < -60 or > 200 ? null : kelvin - 273;   // 6-م L9: 0xFFFF K is not 65262 °C
        var sensors = new int?[8];
        for (int i = 0; i < 8; i++) sensors[i] = Celsius(BinaryPrimitives.ReadUInt16LittleEndian(log.Slice(200 + i * 2, 2)));
        return new NvmeHealthLog(
            CriticalWarning: log[0],
            TemperatureC: Celsius(BinaryPrimitives.ReadUInt16LittleEndian(log.Slice(1, 2))),
            AvailableSpare: log[3],
            SpareThreshold: log[4],
            PercentageUsed: log[5],
            DataUnitsRead: C(log, 32),
            DataUnitsWritten: C(log, 48),
            HostReadCommands: C(log, 64),
            HostWriteCommands: C(log, 80),
            BusyMinutes: C(log, 96),
            PowerCycles: C(log, 112),
            PowerOnHours: C(log, 128),
            UnsafeShutdowns: C(log, 144),
            MediaErrors: C(log, 160),
            ErrorLogEntries: C(log, 176),
            WarningTempMinutes: BinaryPrimitives.ReadUInt32LittleEndian(log.Slice(192, 4)),
            CriticalTempMinutes: BinaryPrimitives.ReadUInt32LittleEndian(log.Slice(196, 4)),
            SensorsC: sensors);
    }

    static uint U32(ReadOnlySpan<byte> a, int at) => BinaryPrimitives.ReadUInt32LittleEndian(a.Slice(at, 4));
}

/// <summary>One SMART attribute of an ATA disk: the normalised value, the worst seen, the threshold and the 48-bit raw value.</summary>
internal sealed record AtaAttribute(int Id, int Flags, int Current, int Worst, int Threshold, long Raw)
{
    /// <summary>Pre-failure (flag bit 0): reaching its threshold predicts failure; otherwise an old-age attribute.</summary>
    public bool PreFail => (Flags & 1) != 0;
    /// <summary>ATA: the normalised value at or below a non-zero threshold.</summary>
    public bool Failing => Threshold != 0 && Current <= Threshold;
}

internal sealed record AtaSmart(string? Model, string? Serial, string? Firmware, bool ChecksumOk, List<AtaAttribute> Attributes)
{
    public int? TemperatureC =>
        Attributes.FirstOrDefault(a => a.Id == 194) is { } t && (t.Raw & 0xFF) is > 0 and < 120 ? (int)(t.Raw & 0xFF)
        : Attributes.FirstOrDefault(a => a.Id == 190) is { } u && (u.Raw & 0xFF) is > 0 and < 120 ? (int)(u.Raw & 0xFF) : null;

    /// <summary>"bad": a pre-failure attribute at its threshold; "warn": an old-age one, or reallocated / pending / uncorrectable sectors; else "good".</summary>
    public string Verdict =>
        Attributes.Any(a => a.Failing && a.PreFail) ? "bad"
        : Attributes.Any(a => a.Failing) || Attributes.Any(a => a.Id is 5 or 197 or 198 && a.Raw > 0) ? "warn"
        : "good";
}

/// <summary>ATA IDENTIFY DEVICE and SMART READ DATA / READ THRESHOLDS pages (512 bytes each; ATA8-ACS and the SMART attribute table layout).</summary>
internal static class AtaSmartParser
{
    public const int PageSize = 512;

    /// <summary>IDENTIFY DEVICE: SMART feature set supported (word 82 bit 0) and enabled (word 85 bit 0). Words of all 0 / all 1 mean "not reported".</summary>
    public static (bool Supported, bool Enabled) SmartState(ReadOnlySpan<byte> identify)
    {
        if (identify.Length != PageSize) return (false, false);
        ushort w82 = W(identify, 82), w85 = W(identify, 85);
        bool valid = w82 is not 0 and not 0xFFFF;
        return (valid && (w82 & 1) != 0, valid && (w85 & 1) != 0);
    }

    /// <summary>An ATA string: words in order, the two bytes of each word swapped, trailing spaces removed; printable ASCII only.</summary>
    public static string? IdentifyString(ReadOnlySpan<byte> identify, int firstWord, int words)
    {
        if (identify.Length != PageSize || firstWord + words > 256) return null;
        var chars = new char[words * 2];
        for (int i = 0; i < words; i++)
        {
            chars[i * 2] = (char)identify[(firstWord + i) * 2 + 1];
            chars[i * 2 + 1] = (char)identify[(firstWord + i) * 2];
        }
        string s = new string(chars.Select(c => c is >= ' ' and <= '~' ? c : ' ').ToArray()).Trim();
        return s.Length == 0 ? null : s;
    }

    /// <summary>The 30 attribute slots of SMART READ DATA (12 bytes each from byte 2), joined with READ THRESHOLDS by id. Empty slots (id 0) are skipped.</summary>
    public static AtaSmart Parse(ReadOnlySpan<byte> identify, ReadOnlySpan<byte> data, ReadOnlySpan<byte> thresholds)
    {
        if (data.Length != PageSize || thresholds.Length != PageSize) throw new ArgumentException("SMART pages are 512 bytes");
        var limits = new Dictionary<int, int>();
        for (int i = 0; i < 30; i++)
        {
            int at = 2 + i * 12;
            if (thresholds[at] != 0) limits.TryAdd(thresholds[at], thresholds[at + 1]);
        }
        var list = new List<AtaAttribute>();
        var seen = new HashSet<int>();
        for (int i = 0; i < 30; i++)
        {
            int at = 2 + i * 12, id = data[at];
            if (id == 0 || !seen.Add(id)) continue;
            long raw = 0;
            for (int b = 5; b >= 0; b--) raw = (raw << 8) | data[at + 5 + b];
            list.Add(new AtaAttribute(id, BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(at + 1, 2)), data[at + 3], data[at + 4], limits.GetValueOrDefault(id), raw));
        }
        return new AtaSmart(IdentifyString(identify, 27, 20), IdentifyString(identify, 10, 10), IdentifyString(identify, 23, 4),
            Checksum(data) && Checksum(thresholds), list);
    }

    /// <summary>The last byte makes the sum of all 512 bytes 0 (mod 256).</summary>
    public static bool Checksum(ReadOnlySpan<byte> page)
    {
        int sum = 0;
        foreach (byte b in page) sum += b;
        return (sum & 0xFF) == 0;
    }

    static ushort W(ReadOnlySpan<byte> p, int word) => BinaryPrimitives.ReadUInt16LittleEndian(p.Slice(word * 2, 2));
}
