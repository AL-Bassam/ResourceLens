using System.Buffers.Binary;
using System.Reflection;
using System.Text;
using System.Text.Json;

namespace ResourceLens;

/// <summary>
/// Phase 6 in `--selftest`: the driver rule that decides which disks may be asked for their health (made-up driver
/// names and providers), the NVMe health-log and ATA SMART parsers on fixed made-up pages, the shape of the one class
/// that talks to disks, and — on this PC — the read itself, only for disks the rule allows (the same read-only query
/// the page makes). Nothing is written to any disk; no helper operation exists for disks.
/// </summary>
internal static partial class SelfTest
{
    static bool CheckDisk(StringBuilder sb)
    {
        var c = new Checks(sb, "phase 6 disk health");

        // ---- the driver rule (pure): exactly stornvme / storahci / atapi from the provider "Microsoft"
        c.That("stornvme + Microsoft = NVMe", DiskDriverFilter.Protocol("stornvme", "Microsoft") == DiskProtocol.Nvme);
        c.That("storahci + Microsoft = ATA", DiskDriverFilter.Protocol("storahci", "Microsoft") == DiskProtocol.Ata);
        c.That("atapi + Microsoft = ATA", DiskDriverFilter.Protocol("atapi", "Microsoft") == DiskProtocol.Ata);
        c.That("case differences: StorNVMe / MICROSOFT", DiskDriverFilter.Protocol("StorNVMe", "MICROSOFT") == DiskProtocol.Nvme);
        c.That("case differences: STORAHCI / microsoft", DiskDriverFilter.Protocol("STORAHCI", "microsoft") == DiskProtocol.Ata);
        c.That("case differences: AtApI", DiskDriverFilter.Protocol("AtApI", "Microsoft") == DiskProtocol.Ata);
        string[] refused =
        [
            "iaStorAC", "iaStorAVC", "iaStorVD", "iaStorA", "iaStorV", "RstMwService", "rcraid", "rcbottom", "amd_sata", "amd_xata",
            "amdsata", "secnvme", "samsung_nvme", "nvme", "nvmedisk", "UASPStor", "USBSTOR", "spaceport", "vhdmp", "storvsc", "Xvdd",
            "megasas", "LSI_SAS", "storport", "disk", "stornvme2", "storahci_x", "storahcix", "atapi2", "atapi.sys", "stornvme.sys",
            " stornvme", "stornvme ", "stor nvme", "stornvm", "storahc", "atap", "",
            "ſtornvme",   // long s: equal to "stornvme" under a Unicode case fold
            "storahcı",   // dotless i
            "storahcİ",   // dotted capital I
            "stornvme\0", "stornvme\0x", "ｓｔｏｒｎｖｍｅ",
        ];
        foreach (var name in refused)
        {
            c.That($"vendor / unknown driver refused: \"{name}\"", DiskDriverFilter.Protocol(name, "Microsoft") == DiskProtocol.None);
            c.That($"vendor / unknown driver refused (vendor provider): \"{name}\"", DiskDriverFilter.Protocol(name, "Intel") == DiskProtocol.None);
        }
        c.That("null driver refused", DiskDriverFilter.Protocol(null, "Microsoft") == DiskProtocol.None);
        c.That("null driver and provider refused", DiskDriverFilter.Protocol(null, null) == DiskProtocol.None);
        foreach (var good in new[] { "stornvme", "storahci", "atapi" })
            foreach (var provider in new string?[] { null, "", "Intel", "Intel Corporation", "Samsung Electronics Co., Ltd", "AMD", "Advanced Micro Devices, Inc.",
                         "Microsoft ", " Microsoft", "Microsoft Corporation", "Microsoft\0", "Micrоsoft" /* Cyrillic o */, "MICROSOFT2", "Microsof" })
                c.That($"right driver, other provider refused: {good} / \"{provider ?? "null"}\"", DiskDriverFilter.Protocol(good, provider) == DiskProtocol.None);
        // 6-م M1: the disk's own stack
        c.That("stack: Microsoft disk, no filters = fine", DiskDriverFilter.StackProblem("disk", "Microsoft", new string[0]) is null);
        c.That("stack: partmgr + EhStorClass (any case) = fine", DiskDriverFilter.StackProblem("Disk", "MICROSOFT", new[] { "partmgr", "EhStorClass", "PARTMGR" }) is null);
        c.That("stack: unreadable filters refused", DiskDriverFilter.StackProblem("disk", "Microsoft", null) == "unreadable");
        foreach (var bad in new[] { "PrimoCache", "rapidcache", "DcsDf", "partmgr2", "xpartmgr", "", "ehstor" })
            c.That($"stack: filter \"{bad}\" refused", DiskDriverFilter.StackProblem("disk", "Microsoft", new[] { "partmgr", bad }) == "filter:" + bad);
        foreach (var (svc, prov) in new[] { ("disk", "Contoso"), ("disk", null), ("vendordisk", "Microsoft"), (null, "Microsoft"), ("disk2", "Microsoft"), ("", "Microsoft") })
            c.That($"stack: function driver {svc ?? "null"} / {prov ?? "null"} refused", DiskDriverFilter.StackProblem(svc, prov, new string[0])?.StartsWith("disk-driver:") == true);
        c.That("NVMe temperature 0xFFFF K is not shown (6-م L9)", NvmeHealthParser.Parse(NvmeLog(0, 0xFFFF, 100, 10, 1)).TemperatureC is null);
        c.That("Allowed() = Protocol() != None", DiskDriverFilter.Allowed("stornvme", "Microsoft") && !DiskDriverFilter.Allowed("iaStorVD", "Microsoft") && !DiskDriverFilter.Allowed("stornvme", "Intel"));
        c.That("bus: NVMe needs bus 17", DiskDriverFilter.BusFits(DiskProtocol.Nvme, 17) && !DiskDriverFilter.BusFits(DiskProtocol.Nvme, 11) && !DiskDriverFilter.BusFits(DiskProtocol.Nvme, 7) && !DiskDriverFilter.BusFits(DiskProtocol.Nvme, -1));
        c.That("bus: ATA needs SATA (11) or ATA (3)", DiskDriverFilter.BusFits(DiskProtocol.Ata, 11) && DiskDriverFilter.BusFits(DiskProtocol.Ata, 3) && !DiskDriverFilter.BusFits(DiskProtocol.Ata, 17) && !DiskDriverFilter.BusFits(DiskProtocol.Ata, 7) && !DiskDriverFilter.BusFits(DiskProtocol.Ata, 15));
        c.That("bus: nothing fits None", Enumerable.Range(-1, 20).All(b => !DiskDriverFilter.BusFits(DiskProtocol.None, b)));

        // ---- the one class that talks to disks: public entry points take only a disk number; the gate and the senders are private
        var t = typeof(DiskIo);
        var publics = t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly).Select(m => m.Name).OrderBy(x => x).ToArray();
        c.That("DiskIo: only List and ReadHealth are public", publics.SequenceEqual(new[] { "List", "ReadHealth" }), string.Join(", ", publics));
        c.That("DiskIo.ReadHealth takes a disk number only", t.GetMethod("ReadHealth")!.GetParameters() is [{ ParameterType: var pt }] && pt == typeof(int));
        c.That("DiskIo: the opened-disk type is private", t.GetNestedType("Target", BindingFlags.NonPublic) is { IsNestedPrivate: true });
        foreach (var name in new[] { "Open", "SendNvmeHealthLogPage", "SendAta" })
            c.That($"DiskIo.{name} is private", t.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static) is { IsPrivate: true });
        c.That("no helper operation for disks", !new[] { "smart.read", "disk.read", "disk.health", "smart.selftest", "ata.passthrough", "nvme.passthrough" }.Any(ElevatedHelper.IsKnown));

        // ---- NVMe SMART / Health log (02h) on a fixed made-up 512-byte page
        var log = NvmeLog(warning: 0x05, kelvin: 325, spare: 80, threshold: 10, used: 7);
        var h = NvmeHealthParser.Parse(log);
        c.That("nvme: critical warning byte", h.CriticalWarning == 0x05);
        c.That("nvme: composite temperature (325 K = 52 °C)", h.TemperatureC == 52, h.TemperatureC?.ToString());
        c.That("nvme: available spare / threshold / percentage used", h.AvailableSpare == 80 && h.SpareThreshold == 10 && h.PercentageUsed == 7);
        c.That("nvme: 128-bit counters (low part)", h.DataUnitsRead == 1_000_000 && h.DataUnitsWritten == 2_000_000 && h.HostReadCommands == 3 && h.HostWriteCommands == 4
            && h.BusyMinutes == 5 && h.PowerCycles == 6 && h.PowerOnHours == 7 && h.UnsafeShutdowns == 8 && h.MediaErrors == 9);
        c.That("nvme: 128-bit counter (high part)", h.ErrorLogEntries == 18446744073709551616.0, h.ErrorLogEntries.ToString("R"));
        c.That("nvme: temperature-time counters", h.WarningTempMinutes == 0x01020304 && h.CriticalTempMinutes == 2);
        c.That("nvme: sensors (0 K = not reported)", h.SensorsC is [27, null, null, null, null, null, null, 100]);
        c.That("nvme: verdict bad on a critical-warning bit", h.Verdict == "bad");
        c.That("nvme: verdict warn at 90 % used", NvmeHealthParser.Parse(NvmeLog(0, 300, 100, 10, 90, media: 0)).Verdict == "warn");
        c.That("nvme: verdict warn on media errors", NvmeHealthParser.Parse(NvmeLog(0, 300, 100, 10, 1, media: 1)).Verdict == "warn");
        c.That("nvme: verdict bad when spare is below its threshold", NvmeHealthParser.Parse(NvmeLog(0, 300, 5, 10, 1)).Verdict == "bad");
        c.That("nvme: verdict good", NvmeHealthParser.Parse(NvmeLog(0, 300, 100, 10, 3, media: 0)).Verdict == "good");
        c.That("nvme: temperature 0 K = not reported", NvmeHealthParser.Parse(NvmeLog(0, 0, 100, 10, 3)).TemperatureC is null);
        c.That("nvme: data units = 512 000 bytes", NvmeHealthLog.BytesPerDataUnit == 512_000);
        c.That("nvme: a page of another size is refused", Throws(() => NvmeHealthParser.Parse(new byte[511])) && Throws(() => NvmeHealthParser.Parse(new byte[513])));

        // ---- the answer around the log (STORAGE_PROTOCOL_DATA_DESCRIPTOR): every field checked against the fixed buffer
        c.That("nvme: request/answer buffer is 560 bytes", NvmeHealthParser.BufferSize == 560);
        var answer = Answer(log);
        c.That("unwrap: a well-formed answer", NvmeHealthParser.Unwrap(answer, 560, out var found) is null && found.Span.SequenceEqual(log));
        foreach (var (what, buf, returned) in new (string, byte[], int)[]
        {
            ("buffer of 559 bytes", new byte[559], 559),
            ("answer shorter than the descriptor", answer, 47),
            ("answer longer than the buffer", answer, 561),
            ("answer that stops before the log ends", answer, 559),
            ("descriptor version 40", Patch(answer, 0, 40), 560),
            ("descriptor size 0", Patch(answer, 4, 0), 560),
            ("data offset 39", Patch(answer, 8 + 16, 39), 560),
            ("data offset past the buffer", Patch(answer, 8 + 16, 41), 560),
            ("data offset 0xFFFFFFF0", Patch(answer, 8 + 16, 0xFFFFFFF0), 560),
            ("data length 511", Patch(answer, 8 + 20, 511), 560),
            ("all zero", new byte[560], 560),
        })
            c.That($"unwrap refuses: {what}", NvmeHealthParser.Unwrap(buf, returned, out var none) is not null && none.IsEmpty);

        // ---- ATA: IDENTIFY and SMART READ DATA / READ THRESHOLDS pages
        var id = Identify(w82: 0x4001, w85: 0x4001);
        c.That("ata: SMART supported and enabled", AtaSmartParser.SmartState(id) == (true, true));
        c.That("ata: SMART supported, disabled", AtaSmartParser.SmartState(Identify(0x4001, 0x4000)) == (true, false));
        c.That("ata: word 82 of 0 / FFFF = not reported", AtaSmartParser.SmartState(Identify(0, 1)) == (false, false) && AtaSmartParser.SmartState(Identify(0xFFFF, 0xFFFF)) == (false, false));
        c.That("ata: short IDENTIFY page", AtaSmartParser.SmartState(new byte[100]) == (false, false));
        var data = SmartPage([(5, 0x0033, 100, 100, 0), (9, 0x0032, 99, 99, 0x060504030201), (194, 0x0022, 60, 50, 40), (197, 0x0032, 100, 100, 2), (5, 0x0033, 1, 1, 9)]);
        var thr = ThresholdPage([(5, 10), (9, 0), (194, 0), (197, 0)]);
        var s = AtaSmartParser.Parse(id, data, thr);
        c.That("ata: model / firmware / serial strings", s.Model == "TEST MODEL 1" && s.Firmware == "FW01" && s.Serial == "SN12345", $"{s.Model}|{s.Firmware}|{s.Serial}");
        c.That("ata: checksums", s.ChecksumOk);
        c.That("ata: duplicate attribute id skipped", s.Attributes.Count == 4 && s.Attributes.Count(a => a.Id == 5) == 1 && s.Attributes.First(a => a.Id == 5).Current == 100);
        c.That("ata: 48-bit raw value", s.Attributes.First(a => a.Id == 9).Raw == 0x060504030201);
        c.That("ata: thresholds joined by id", s.Attributes.First(a => a.Id == 5).Threshold == 10);
        c.That("ata: temperature from attribute 194", s.TemperatureC == 40);
        c.That("ata: verdict warn on pending sectors", s.Verdict == "warn");
        var failing = AtaSmartParser.Parse(id, SmartPage([(5, 0x0033, 10, 10, 0)]), thr);
        c.That("ata: verdict bad when a pre-failure attribute reaches its threshold", failing.Verdict == "bad" && failing.Attributes[0].Failing && failing.Attributes[0].PreFail);
        c.That("ata: verdict good", AtaSmartParser.Parse(id, SmartPage([(5, 0x0033, 100, 100, 0)]), thr).Verdict == "good");
        var broken = (byte[])data.Clone();
        broken[100] ^= 0x10;
        c.That("ata: a wrong checksum is reported", !AtaSmartParser.Parse(id, broken, thr).ChecksumOk);
        c.That("ata: pages of another size are refused", Throws(() => AtaSmartParser.Parse(id, new byte[511], thr)));

        // ---- the page's input: a whole number 0–15, nothing else reaches DiskIo
        var feature = new DiskFeature();
        foreach (var bad in new[] { "{}", "{\"disk\":\"0\"}", "{\"disk\":-1}", "{\"disk\":16}", "{\"disk\":1.5}", "{\"disk\":null}", "{\"disk\":99999999999}", "[]" })
        {
            using var doc = JsonDocument.Parse(bad);
            feature.TryQuery("disk.health", doc.RootElement, out var r);
            c.That($"disk.health refuses {bad}", Field(r, "error") == "invalid", Field(r, "error"));
        }

        // ---- on this PC: the list, the gate's refusals, and the read for the disks the rule allows
        var nodes = DiskIo.List();
        c.That("disk list: numbers are unique", nodes.Select(n => n.Number).Distinct().Count() == nodes.Count);
        c.That("ReadHealth(-1) / (16) refused", DiskIo.ReadHealth(-1).Error == "invalid" && DiskIo.ReadHealth(16).Error == "invalid");
        if (Enumerable.Range(0, DiskIo.MaxDisk + 1).FirstOrDefault(n => nodes.All(x => x.Number != n), -1) is int missing and >= 0)
            c.That($"ReadHealth({missing}) of an absent disk: not found", DiskIo.ReadHealth(missing) is { Error: "not-found", Attempts.Count: 0 });
        var notes = new List<string>();
        foreach (var node in nodes)
        {
            var protocol = DiskDriverFilter.Protocol(node.Service, node.Provider);
            DiskRaw? raw = null;
            var th = new Thread(() => raw = DiskIo.ReadHealth(node.Number)) { IsBackground = true };
            th.Start();
            if (!th.Join(20_000)) { c.That($"disk {node.Number}: answers within 20 s", false); continue; }
            if (protocol == DiskProtocol.None)
            {
                // Refused before any open with access or any health query: no attempt is recorded.
                c.That($"disk {node.Number} ({node.Service ?? "unknown"}): refused, nothing sent", raw!.Error is "vendor-driver" or "unknown-driver" && raw.Attempts.Count == 0, raw.Error);
                notes.Add($"disk {node.Number}: {node.Service ?? "unknown driver"}, not queried");
                continue;
            }
            c.That($"disk {node.Number}: driver re-read at the query matches the list", raw!.Service == node.Service && raw.Provider == node.Provider);
            if (raw.Error is null && protocol == DiskProtocol.Nvme)
            {
                bool unwrapped = NvmeHealthParser.Unwrap(raw.NvmeAnswer!, raw.NvmeReturned, out var l) is null;
                c.That($"disk {node.Number}: NVMe answer well-formed", unwrapped);
                if (unwrapped)
                {
                    var hh = NvmeHealthParser.Parse(l.Span);
                    c.That($"disk {node.Number}: NVMe values plausible", hh.PercentageUsed <= 255 && hh.AvailableSpare <= 100 && hh.TemperatureC is null or (> -60 and < 150));
                }
                notes.Add($"disk {node.Number}: {node.Service}, read with access {raw.Access}");
            }
            else if (raw.Error is null)
                notes.Add($"disk {node.Number}: {node.Service}, ATA SMART read with access {raw.Access}");
            else
            {
                // Allowed but not readable here (e.g. ATA without administrator rights): a reason, never a crash.
                c.That($"disk {node.Number}: a known reason", raw.Error is "needs-admin" or "open-failed" or "query-failed" or "smart-off" or "bus" or "not-found" or "ambiguous", raw.Error);
                notes.Add($"disk {node.Number}: {node.Service}, not read ({raw.Error})");
            }
        }
        return c.Done(string.Join("; ", notes.DefaultIfEmpty("no disks found")));
    }

    static bool Throws(Action a)
    {
        try { a(); return false; } catch (ArgumentException) { return true; }
    }

    static string? Field(object? result, string name)
    {
        using var doc = JsonDocument.Parse(JsonSerializer.Serialize(result));
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    /// <summary>A made-up NVMe health log (02h): counters 1 000 000, 2 000 000, 3 … 8, media errors, and error-log entries = 2^64.</summary>
    static byte[] NvmeLog(int warning, int kelvin, int spare, int threshold, int used, int media = 9)
    {
        var b = new byte[512];
        b[0] = (byte)warning;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(1), (ushort)kelvin);
        b[3] = (byte)spare;
        b[4] = (byte)threshold;
        b[5] = (byte)used;
        long[] counters = [1_000_000, 2_000_000, 3, 4, 5, 6, 7, 8, media];
        for (int i = 0; i < counters.Length; i++) BinaryPrimitives.WriteInt64LittleEndian(b.AsSpan(32 + i * 16), counters[i]);
        b[176 + 8] = 1;                                     // error-log entries: bit 64 only
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(192), 0x01020304);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(196), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(200), 300);     // sensor 1: 27 °C
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(214), 373);     // sensor 8: 100 °C
        return b;
    }

    /// <summary>The answer Windows gives: STORAGE_PROTOCOL_DATA_DESCRIPTOR (Version, Size = 48) + STORAGE_PROTOCOL_SPECIFIC_DATA + the log at 48.</summary>
    static byte[] Answer(byte[] log)
    {
        var b = new byte[560];
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(0), 48);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(4), 48);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8), 3);        // ProtocolTypeNvme
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(12), 2);       // NVMeDataTypeLogPage
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(16), 2);       // log page 02h
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8 + 16), 40);
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(8 + 20), 512);
        log.CopyTo(b, 48);
        return b;
    }

    static byte[] Patch(byte[] src, int at, uint value)
    {
        var b = (byte[])src.Clone();
        BinaryPrimitives.WriteUInt32LittleEndian(b.AsSpan(at), value);
        return b;
    }

    static byte[] Identify(ushort w82, ushort w85)
    {
        var b = new byte[512];
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(82 * 2), w82);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(85 * 2), w85);
        AtaString(b, 10, 10, "SN12345");
        AtaString(b, 23, 4, "FW01");
        AtaString(b, 27, 20, "TEST MODEL 1");
        return b;
    }

    /// <summary>ATA strings: space-padded, the two bytes of each word swapped.</summary>
    static void AtaString(byte[] b, int firstWord, int words, string text)
    {
        var s = text.PadRight(words * 2);
        for (int i = 0; i < words; i++)
        {
            b[(firstWord + i) * 2] = (byte)s[i * 2 + 1];
            b[(firstWord + i) * 2 + 1] = (byte)s[i * 2];
        }
    }

    static byte[] SmartPage((int Id, int Flags, int Current, int Worst, long Raw)[] attributes)
    {
        var b = new byte[512];
        b[0] = 0x10;
        for (int i = 0; i < attributes.Length; i++)
        {
            int at = 2 + i * 12;
            var a = attributes[i];
            b[at] = (byte)a.Id;
            BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(at + 1), (ushort)a.Flags);
            b[at + 3] = (byte)a.Current;
            b[at + 4] = (byte)a.Worst;
            for (int k = 0; k < 6; k++) b[at + 5 + k] = (byte)(a.Raw >> (8 * k));
        }
        return Sum(b);
    }

    static byte[] ThresholdPage((int Id, int Threshold)[] list)
    {
        var b = new byte[512];
        b[0] = 0x10;
        for (int i = 0; i < list.Length; i++) { b[2 + i * 12] = (byte)list[i].Id; b[2 + i * 12 + 1] = (byte)list[i].Threshold; }
        return Sum(b);
    }

    static byte[] Sum(byte[] b)
    {
        int sum = 0;
        for (int i = 0; i < 511; i++) sum += b[i];
        b[511] = (byte)(-sum & 0xFF);
        return b;
    }
}
