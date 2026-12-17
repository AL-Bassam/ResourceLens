using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace ResourceLens;

/// <summary>A physical disk as the device tree shows it: its number and its controller's driver (no health data).</summary>
/// <param name="Service">The controller's driver service name (the disk's parent device node), null when unreadable.</param>
/// <param name="Provider">That driver's provider, null when unreadable.</param>
internal sealed record DiskNode(int Number, string? Service, string? Provider, string? StackProblem = null);

/// <summary>What one health read returned, before parsing. <see cref="Error"/> null = the pages below are filled.</summary>
internal sealed class DiskRaw
{
    public DiskProtocol Protocol;
    public string? Service, Provider, Error, Detail;
    /// <summary>The access the device was opened with when the read went through: "none", "read-attributes", "read", "read-write".</summary>
    public string? Access;
    /// <summary>Every access level tried, and how each ended (for the report).</summary>
    public List<string> Attempts = new();
    public byte[]? NvmeAnswer;
    public int NvmeReturned;
    public byte[]? Identify, SmartData, SmartThresholds;
}

/// <summary>
/// Phase 6: the ONLY code that sends a health query to a disk. Everything that touches a device is private here and is
/// reached through <see cref="ReadHealth"/>, which takes nothing but a disk number and decides everything else from the
/// device tree at that moment (never from a value the page or a cache supplies):
///   1. the present disk interfaces (SetupAPI, GUID_DEVINTERFACE_DISK) are listed, each opened with NO access rights
///      and asked its number (IOCTL_STORAGE_GET_DEVICE_NUMBER, answered by the disk class driver) to find the one asked
///      for;
///   2. its parent device node — the controller — is read with the configuration manager: driver service name and
///      provider;
///   3. <see cref="DiskDriverFilter"/> decides. Refused = closed, nothing more is sent;
///   4. only then is that same interface path opened again with the access the query needs, its number checked again
///      on that handle, its bus checked against its driver (IOCTL_STORAGE_QUERY_PROPERTY, StorageDeviceProperty — the
///      query the Performance page already makes for every disk), and the read sent on that handle. The handle is bound
///      to the device node whose controller was checked (the interface path names it), so another disk cannot take its
///      place in between; the senders check the driver rule once more before calling DeviceIoControl.
/// The reads, all fixed-size and read-only:
///   NVMe (stornvme): IOCTL_STORAGE_QUERY_PROPERTY, StorageDeviceProtocolSpecificProperty, NVMe Get Log Page 02h
///     (SMART / Health), 560-byte buffer. Tried with no access first, then FILE_READ_ATTRIBUTES, then GENERIC_READ,
///     moving on only when Windows answers "access denied" (the request was refused before reaching the disk);
///   ATA (storahci, atapi): IOCTL_ATA_PASS_THROUGH with IDENTIFY DEVICE (ECh), then — only if IDENTIFY says SMART is
///     supported and enabled — SMART READ DATA (B0h/D0h) and SMART READ THRESHOLDS (B0h/D1h); 48 + 512-byte buffer,
///     10-second command timeout. The IOCTL's own definition demands read and write access to the handle, so it is
///     opened with GENERIC_READ | GENERIC_WRITE (administrator only); nothing is written to the disk.
/// No other command exists here: no vendor command, no self-test, no write, no firmware, no trim, no SCSI pass-through.
/// No retry: one read per call; a failure is returned as it is. Timeouts for a driver that never answers are the
/// caller's (<see cref="DiskFeature"/> runs this on its own thread and stops waiting).
/// </summary>
internal static unsafe class DiskIo
{
    public const int MaxDisk = 15;

    const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, FileReadAttributes = 0x0080;
    const uint ShareReadWrite = 0x3, OpenExisting = 3;
    const int ErrorAccessDenied = 5;

    const uint IOCTL_STORAGE_GET_DEVICE_NUMBER = 0x002D1080;
    const uint IOCTL_STORAGE_QUERY_PROPERTY = 0x002D1400;
    const uint IOCTL_ATA_PASS_THROUGH = 0x0004D02C;
    const int FILE_DEVICE_DISK = 0x7;

    // ------------------------------------------------------------------ public entry points

    /// <summary>Every present disk with its number and its controller's driver. Sends only IOCTL_STORAGE_GET_DEVICE_NUMBER, on handles opened with no access.</summary>
    public static List<DiskNode> List()
    {
        var list = new List<DiskNode>();
        foreach (var e in Interfaces())
        {
            int n = NumberOf(e.Path, 0);
            if (n is < 0 or > MaxDisk || list.Any(x => x.Number == n)) continue;
            var (service, provider) = ControllerDriver(e.DevInst);
            list.Add(new DiskNode(n, service, provider, DiskStack(e.DevInst)));
        }
        return list.OrderBy(d => d.Number).ToList();
    }

    /// <summary>One health read of disk <paramref name="number"/>, by the protocol its controller's driver allows, or the reason there is none.</summary>
    public static DiskRaw ReadHealth(int number)
    {
        var r = new DiskRaw();
        if (number is < 0 or > MaxDisk) { r.Error = "invalid"; return r; }
        // First pass with no access: which disk, which driver. A refused disk ends here.
        using (var probe = Open(number, 0, "none", r))
        {
            if (probe is null) return r;
            r.Protocol = probe.Protocol;
        }
        if (r.Protocol == DiskProtocol.Nvme)
        {
            foreach (var (access, name) in new[] { (0u, "none"), (FileReadAttributes, "read-attributes"), (GenericRead, "read") })
            {
                using var t = Open(number, access, name, r);
                if (t is null) return r;   // the rule refused (cannot change between passes, but it is checked again), or the open failed
                var answer = new byte[NvmeHealthParser.BufferSize];
                int err = SendNvmeHealthLogPage(t, answer, out int returned);
                r.Attempts.Add($"{name}: {(err == 0 ? $"ok, {returned} bytes" : "error " + err)}");
                if (err == 0) { r.Access = name; r.NvmeAnswer = answer; r.NvmeReturned = returned; return r; }
                if (err != ErrorAccessDenied) { r.Error = "query-failed"; r.Detail = Win32Text(err); return r; }
            }
            r.Error = "needs-admin";
            return r;
        }
        if (r.Protocol == DiskProtocol.Ata)
        {
            using var t = Open(number, GenericRead | GenericWrite, "read-write", r);
            if (t is null) return r;
            var identify = new byte[AtaSmartParser.PageSize];
            int err = SendAta(t, 0xEC, 0x00, identify);                 // IDENTIFY DEVICE
            r.Attempts.Add($"identify: {(err == 0 ? "ok" : "error " + err)}");
            if (err != 0) { r.Error = "query-failed"; r.Detail = err > 0 ? Win32Text(err) : AtaText(err); return r; }
            r.Identify = identify;
            var (supported, enabled) = AtaSmartParser.SmartState(identify);
            if (!supported || !enabled) { r.Error = "smart-off"; r.Detail = supported ? "disabled" : "unsupported"; return r; }
            var data = new byte[AtaSmartParser.PageSize];
            err = SendAta(t, 0xB0, 0xD0, data);                          // SMART READ DATA
            r.Attempts.Add($"smart read data: {(err == 0 ? "ok" : "error " + err)}");
            if (err != 0) { r.Error = "query-failed"; r.Detail = err > 0 ? Win32Text(err) : AtaText(err); return r; }
            var thresholds = new byte[AtaSmartParser.PageSize];
            err = SendAta(t, 0xB0, 0xD1, thresholds);                    // SMART READ THRESHOLDS
            r.Attempts.Add($"smart read thresholds: {(err == 0 ? "ok" : "error " + err)}");
            if (err != 0) { r.Error = "query-failed"; r.Detail = err > 0 ? Win32Text(err) : AtaText(err); return r; }
            r.Access = "read-write";
            r.SmartData = data;
            r.SmartThresholds = thresholds;
            return r;
        }
        r.Error = "vendor-driver";
        return r;
    }

    // ------------------------------------------------------------------ the gate

    /// <summary>A disk that passed the driver rule, opened on its own interface path. Only <see cref="Open"/> makes one.</summary>
    sealed class Target : IDisposable
    {
        public readonly SafeFileHandle Handle;
        public readonly DiskProtocol Protocol;
        public readonly string Service, Provider;
        public Target(SafeFileHandle h, DiskProtocol p, string service, string provider) { Handle = h; Protocol = p; Service = service; Provider = provider; }
        public void Dispose() => Handle.Dispose();
    }

    /// <summary>
    /// Re-resolves disk <paramref name="number"/> from the device tree, applies <see cref="DiskDriverFilter"/>, then opens
    /// it with <paramref name="access"/>. Null = refused or failed, with the reason in <paramref name="r"/>.
    /// </summary>
    static Target? Open(int number, uint access, string accessName, DiskRaw r)
    {
        Iface? match = null;
        foreach (var e in Interfaces())
            if (NumberOf(e.Path, 0) == number)
            {
                if (match is not null) { r.Error = "ambiguous"; return null; }   // two interfaces claim one number: touch neither
                match = e;
            }
        if (match is null) { r.Error = "not-found"; return null; }
        var (service, provider) = ControllerDriver(match.DevInst);
        r.Service = service;
        r.Provider = provider;
        var protocol = DiskDriverFilter.Protocol(service, provider);
        if (protocol == DiskProtocol.None)
        {
            r.Error = service is null || provider is null ? "unknown-driver" : "vendor-driver";
            r.Detail = service;
            return null;
        }
        // The disk's own stack, which the query passes through first (6-م M1): Microsoft's disk driver, known filters only.
        if (DiskStack(match.DevInst) is { } stack) { r.Error = "disk-filter"; r.Detail = stack; return null; }
        var h = CreateFileW(match.Path, access, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        if (h.IsInvalid)
        {
            int err = Marshal.GetLastWin32Error();
            h.Dispose();
            r.Attempts.Add($"{accessName}: open refused ({err})");
            r.Error = err == ErrorAccessDenied ? "needs-admin" : "open-failed";
            r.Detail = Win32Text(err);
            return null;
        }
        // The handle itself: still that number, and a bus that fits the driver.
        int again = NumberOf(h);
        int bus = BusType(h);
        if (again != number) { h.Dispose(); r.Error = "not-found"; return null; }
        if (!DiskDriverFilter.BusFits(protocol, bus)) { h.Dispose(); r.Error = "bus"; r.Detail = bus.ToString(); return null; }
        // The device tree once more, now that the handle is open (6-م L1): same controller driver, same clean disk stack.
        var (service2, provider2) = ControllerDriver(match.DevInst);
        if (service2 != service || provider2 != provider || DiskStack(match.DevInst) is not null)
        { h.Dispose(); r.Error = "driver-changed"; return null; }
        return new Target(h, protocol, service!, provider!);
    }

    // ------------------------------------------------------------------ the two senders (private; only the gate's Target reaches them)

    /// <summary>NVMe Get Log Page 02h through the documented inbox path. Returns 0 or a Win32 error.</summary>
    static int SendNvmeHealthLogPage(Target t, byte[] answer, out int returned)
    {
        returned = 0;
        // The rule once more, where the IOCTL is sent.
        if (t.Protocol != DiskProtocol.Nvme || DiskDriverFilter.Protocol(t.Service, t.Provider) != DiskProtocol.Nvme) return 1 /* ERROR_INVALID_FUNCTION */;
        if (answer.Length != NvmeHealthParser.BufferSize) return 87 /* ERROR_INVALID_PARAMETER */;
        Array.Clear(answer);
        fixed (byte* b = answer)
        {
            *(int*)(b + 0) = 50;           // STORAGE_PROPERTY_QUERY.PropertyId = StorageDeviceProtocolSpecificProperty
            *(int*)(b + 4) = 0;            // QueryType = PropertyStandardQuery
            byte* p = b + 8;               // STORAGE_PROTOCOL_SPECIFIC_DATA
            *(int*)(p + 0) = 3;            // ProtocolType = ProtocolTypeNvme
            *(int*)(p + 4) = 2;            // DataType = NVMeDataTypeLogPage
            *(int*)(p + 8) = 0x02;         // ProtocolDataRequestValue = NVME_LOG_PAGE_HEALTH_INFO
            *(int*)(p + 12) = 0;           // ProtocolDataRequestSubValue: log page offset, low 32 bits
            *(int*)(p + 16) = 40;          // ProtocolDataOffset = sizeof(STORAGE_PROTOCOL_SPECIFIC_DATA)
            *(int*)(p + 20) = NvmeHealthLog.LogSize; // ProtocolDataLength = 512
            // FixedProtocolReturnData, SubValue2 (offset, high), SubValue3 (log specific id), SubValue4: 0
            if (!DeviceIoControl(t.Handle, IOCTL_STORAGE_QUERY_PROPERTY, b, answer.Length, b, answer.Length, out returned, IntPtr.Zero))
                return Marshal.GetLastWin32Error();
        }
        return 0;
    }

    /// <summary>
    /// One read-only ATA command with a 512-byte data-in phase: IDENTIFY DEVICE (ECh) or SMART (B0h) with feature
    /// READ DATA (D0h) / READ THRESHOLDS (D1h). Anything else is refused here. Returns 0, a Win32 error, or a negative
    /// value for an ATA-level failure (the device's error / status registers).
    /// </summary>
    static int SendAta(Target t, byte command, byte feature, byte[] data)
    {
        if (t.Protocol != DiskProtocol.Ata || DiskDriverFilter.Protocol(t.Service, t.Provider) != DiskProtocol.Ata) return 1;
        bool known = (command == 0xEC && feature == 0) || (command == 0xB0 && feature is 0xD0 or 0xD1);
        if (!known || data.Length != AtaSmartParser.PageSize) return 87;
        const int Header = 48;   // sizeof(ATA_PASS_THROUGH_EX) on x64
        const int Size = Header + AtaSmartParser.PageSize;
        if (IntPtr.Size != 8) return 50; /* ERROR_NOT_SUPPORTED: the layout below is the 64-bit one */
        byte* b = (byte*)NativeMemory.AllocZeroed(Size);
        try
        {
            *(ushort*)(b + 0) = Header;    // Length
            *(ushort*)(b + 2) = 0x03;      // AtaFlags = ATA_FLAGS_DRDY_REQUIRED | ATA_FLAGS_DATA_IN
            *(uint*)(b + 8) = (uint)AtaSmartParser.PageSize;  // DataTransferLength
            *(uint*)(b + 12) = 10;         // TimeOutValue (seconds)
            *(ulong*)(b + 24) = Header;    // DataBufferOffset
            byte* tf = b + 40;             // CurrentTaskFile
            tf[0] = feature;               // Features
            tf[1] = 1;                     // Sector count
            tf[2] = 1;                     // LBA low
            tf[3] = command == 0xB0 ? (byte)0x4F : (byte)0;   // LBA mid  (SMART signature)
            tf[4] = command == 0xB0 ? (byte)0xC2 : (byte)0;   // LBA high (SMART signature)
            tf[5] = 0xA0;                  // Device
            tf[6] = command;               // Command
            if (!DeviceIoControl(t.Handle, IOCTL_ATA_PASS_THROUGH, b, Size, b, Size, out int returned, IntPtr.Zero))
                return Marshal.GetLastWin32Error();
            byte status = tf[6], error = tf[0];
            if ((status & 0x01) != 0) return -(0x100 | error);      // ERR bit: the device refused the command
            if (returned < Size) return -0x200 - Math.Max(0, returned);
            new ReadOnlySpan<byte>(b + Header, AtaSmartParser.PageSize).CopyTo(data);
            return 0;
        }
        finally { NativeMemory.Free(b); }
    }

    static string AtaText(int err) => err <= -0x200 ? $"short answer ({-0x200 - err} bytes)" : $"device error 0x{(-err) & 0xFF:X2}";

    // ------------------------------------------------------------------ device tree

    sealed record Iface(string Path, int DevInst);

    static readonly Guid DiskInterface = new("53f56307-b6bf-11d0-94f2-00a0c91efb8b"); // GUID_DEVINTERFACE_DISK

    /// <summary>Present disk interfaces (at most 64): their path and their device node.</summary>
    static List<Iface> Interfaces()
    {
        var list = new List<Iface>();
        Guid g = DiskInterface;
        IntPtr set = SetupDiGetClassDevsW(ref g, IntPtr.Zero, IntPtr.Zero, 0x12 /* DIGCF_PRESENT | DIGCF_DEVICEINTERFACE */);
        if (set == new IntPtr(-1)) return list;
        try
        {
            const int Max = 4096;
            byte* detail = stackalloc byte[Max];
            for (uint i = 0; i < 64; i++)
            {
                var data = new SP_DEVICE_INTERFACE_DATA { cbSize = sizeof(SP_DEVICE_INTERFACE_DATA) };
                if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref g, i, ref data)) break;
                var info = new SP_DEVINFO_DATA { cbSize = sizeof(SP_DEVINFO_DATA) };
                new Span<byte>(detail, Max).Clear();
                *(int*)detail = IntPtr.Size == 8 ? 8 : 6;   // SP_DEVICE_INTERFACE_DETAIL_DATA_W.cbSize
                if (!SetupDiGetDeviceInterfaceDetailW(set, ref data, detail, Max, out _, ref info)) continue;
                string path = new string((char*)(detail + 4), 0, Math.Max(0, (Max - 4) / 2)).Split('\0')[0];
                if (path.Length > 0) list.Add(new Iface(path, info.DevInst));
            }
        }
        finally { SetupDiDestroyDeviceInfoList(set); }
        return list;
    }

    /// <summary>The controller's driver: service name and provider of the disk node's parent. Nulls when they cannot be read.</summary>
    static (string? Service, string? Provider) ControllerDriver(int devInst)
    {
        if (CM_Get_Parent(out int parent, devInst, 0) != 0) return (null, null);
        return (Text(parent, DevpkeyService), Text(parent, DevpkeyDriverProvider));
    }

    /// <summary>
    /// What is wrong with the disk node's own driver stack, or null when it is Microsoft's disk driver with known filters
    /// only (<see cref="DiskDriverFilter.StackProblem"/>). Reads the node's service and provider, its device-level upper
    /// and lower filters, and the disk class's upper and lower filters. Anything unreadable counts as a problem.
    /// </summary>
    static string? DiskStack(int devInst)
    {
        var filters = new List<string>();
        foreach (var key in new[] { DevpkeyUpperFilters, DevpkeyLowerFilters })
        {
            var l = TextList(devInst, key);
            if (l is null) return DiskDriverFilter.StackProblem(Text(devInst, DevpkeyService), Text(devInst, DevpkeyDriverProvider), null);
            filters.AddRange(l);
        }
        try
        {
            using var cls = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e967-e325-11ce-bfc1-08002be10318}");
            if (cls is null) return "unreadable";
            foreach (var name in new[] { "UpperFilters", "LowerFilters" })
            {
                object? v = cls.GetValue(name);
                if (v is null) continue;
                if (v is not string[] arr) return "unreadable";
                filters.AddRange(arr.Where(s => s.Length > 0));
            }
        }
        catch { return "unreadable"; }
        return DiskDriverFilter.StackProblem(Text(devInst, DevpkeyService), Text(devInst, DevpkeyDriverProvider), filters);
    }

    /// <summary>A string-list property (DEVPROP_TYPE_STRING_LIST) of a device node: empty when not set, null when unreadable.</summary>
    static List<string>? TextList(int devInst, DEVPROPKEY key)
    {
        const int Max = 4096;
        byte* buf = stackalloc byte[Max];
        int size = Max;
        int cr = CM_Get_DevNode_PropertyW(devInst, ref key, out uint type, buf, ref size, 0);
        if (cr == 0x25 /* CR_NO_SUCH_VALUE */) return new List<string>();
        if (cr != 0 || type != 0x2012 /* DEVPROP_TYPE_STRING_LIST */ || size > Max || size % 2 != 0) return null;
        return new string((char*)buf, 0, size / 2).Split('\0', StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    static readonly DEVPROPKEY DevpkeyUpperFilters = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 20 };
    static readonly DEVPROPKEY DevpkeyLowerFilters = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 21 };
    static readonly DEVPROPKEY DevpkeyService = new() { fmtid = new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), pid = 6 };
    static readonly DEVPROPKEY DevpkeyDriverProvider = new() { fmtid = new Guid("a8b865dd-2e3d-4094-ad97-e593a70c75d6"), pid = 9 };

    /// <summary>A string property of a device node (fixed 512-byte buffer; longer = unreadable).</summary>
    static string? Text(int devInst, DEVPROPKEY key)
    {
        const int Max = 512;
        byte* buf = stackalloc byte[Max];
        int size = Max;
        if (CM_Get_DevNode_PropertyW(devInst, ref key, out uint type, buf, ref size, 0) != 0) return null;
        if (type != 0x12 /* DEVPROP_TYPE_STRING */ || size < 2 || size > Max) return null;
        string s = new string((char*)buf, 0, size / 2);
        int nul = s.IndexOf('\0');
        return nul >= 0 ? s[..nul] : s;
    }

    /// <summary>The disk number behind an interface path, opened with the given access (-1 when it is not a disk or cannot be asked).</summary>
    static int NumberOf(string path, uint access)
    {
        using var h = CreateFileW(path, access, ShareReadWrite, IntPtr.Zero, OpenExisting, 0, IntPtr.Zero);
        return h.IsInvalid ? -1 : NumberOf(h);
    }

    static int NumberOf(SafeFileHandle h)
    {
        int* n = stackalloc int[3];   // STORAGE_DEVICE_NUMBER: DeviceType, DeviceNumber, PartitionNumber
        if (!DeviceIoControl(h, IOCTL_STORAGE_GET_DEVICE_NUMBER, null, 0, n, 12, out int got, IntPtr.Zero) || got < 12) return -1;
        return n[0] == FILE_DEVICE_DISK ? n[1] : -1;
    }

    /// <summary>STORAGE_DEVICE_DESCRIPTOR.BusType (StorageDeviceProperty, as HardwareInfo.Disks asks every disk); -1 when unknown.</summary>
    static int BusType(SafeFileHandle h)
    {
        const int Max = 1024;
        byte* q = stackalloc byte[12];
        byte* o = stackalloc byte[Max];
        new Span<byte>(q, 12).Clear();
        if (!DeviceIoControl(h, IOCTL_STORAGE_QUERY_PROPERTY, q, 12, o, Max, out int got, IntPtr.Zero) || got < 32) return -1;
        return *(int*)(o + 28);
    }

    static string Win32Text(int err) => $"{err}: {new System.ComponentModel.Win32Exception(err).Message}";

    // ------------------------------------------------------------------ P/Invoke

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVICE_INTERFACE_DATA { public int cbSize; public Guid InterfaceClassGuid; public int Flags; public IntPtr Reserved; }

    [StructLayout(LayoutKind.Sequential)]
    struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public int DevInst; public IntPtr Reserved; }

    [StructLayout(LayoutKind.Sequential)]
    struct DEVPROPKEY { public Guid fmtid; public uint pid; }

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr SetupDiGetClassDevsW(ref Guid classGuid, IntPtr enumerator, IntPtr hwnd, uint flags);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid guid, uint index, ref SP_DEVICE_INTERFACE_DATA data);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool SetupDiGetDeviceInterfaceDetailW(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, byte* detail, int size, out int required, ref SP_DEVINFO_DATA info);

    [DllImport("setupapi.dll", SetLastError = true)]
    static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_Parent(out int parent, int devInst, int flags);

    [DllImport("cfgmgr32.dll")]
    static extern int CM_Get_DevNode_PropertyW(int devInst, ref DEVPROPKEY key, out uint type, byte* buffer, ref int size, int flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sec, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool DeviceIoControl(SafeFileHandle h, uint code, void* inBuf, int inSize, void* outBuf, int outSize, out int returned, IntPtr overlapped);
}
