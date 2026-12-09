using System.Runtime.InteropServices;

namespace ResourceLens;

internal enum ServiceAction { Start, Stop, Restart }

/// <summary>What ResourceLens may do to one service, and why not when it may not (the UI explains each reason).</summary>
internal readonly record struct ServiceVerdict(string? StartRefusal, string? StopRefusal)
{
    public bool CanStart => StartRefusal is null;
    public bool CanStop => StopRefusal is null;
    public string? Refusal(ServiceAction a) => a switch
    {
        ServiceAction.Start => StartRefusal,
        ServiceAction.Stop => StopRefusal,
        _ => StopRefusal ?? StartRefusal, // a restart is a stop and a start: it needs both
    };
}

/// <summary>
/// Which Windows services ResourceLens may start, stop or restart. One pure function decides, from facts the caller
/// reads either from the service handle (the elevated helper: authoritative) or from the service list (the dashboard:
/// to hide the buttons). The rules, most specific first:
///   never anything — per-user services (they belong to one logged-on user, and their templates to all of them) and
///                    anything that is not an ordinary Win32 service (drivers);
///   never stopped  — services Windows itself runs as protected processes (anti-malware and system services);
///                    a fixed list of services whose stop takes the session, the logon or the machine down;
///                    a fixed list of security services (firewall, Defender, credential and audit services), because
///                    switching protection off must not be one click behind a ResourceLens prompt;
///                    services hosted in a critical system process (lsass, services, wininit…);
///                    services that do not accept a stop request at all;
///   never started  — disabled services (starting one would first need its start type changed, which this phase does
///                    not do) and a short list of services that open the PC to remote access.
/// Everything else may be controlled. A stop never cascades: a service with running dependents is reported, not forced.
/// </summary>
internal static class ServicePolicy
{
    // Stopping these breaks the running session or the next logon, or leaves Windows unable to service itself.
    static readonly HashSet<string> Critical = new(StringComparer.OrdinalIgnoreCase)
    {
        "RpcSs", "RpcEptMapper", "DcomLaunch", "LSM", "Power", "PlugPlay", "BrokerInfrastructure", "SystemEventsBroker",
        "CoreMessagingRegistrar", "ProfSvc", "UserManager", "gpsvc", "Schedule", "EventSystem", "StateRepository",
        "TimeBrokerSvc", "Appinfo", "nsi", "TrustedInstaller", "DeviceInstall", "Winmgmt",
    };

    // Stopping these lowers the PC's protection or blinds its audit trail.
    static readonly HashSet<string> Security = new(StringComparer.OrdinalIgnoreCase)
    {
        "SamSs", "KeyIso", "VaultSvc", "Netlogon", "EFS", "NgcSvc", "NgcCtnrSvc", "CryptSvc", "BFE", "mpssvc",
        "WinDefend", "WdNisSvc", "Sense", "MDCoreSvc", "SecurityHealthService", "wscsvc", "SgrmBroker", "webthreatdefsvc",
        "AppIDSvc", "EventLog", "Sysmon", "Sysmon64",
    };

    // Starting these makes the PC reachable from the network (remote shell, desktop, registry, sharing, web).
    static readonly HashSet<string> Exposure = new(StringComparer.OrdinalIgnoreCase)
    {
        "RemoteRegistry", "WinRM", "sshd", "TlntSvr", "RemoteAccess", "SharedAccess", "TermService", "UmRdpService",
        "SessionEnv", "W3SVC", "FTPSVC",
    };

    // A service living inside one of these cannot be stopped without taking the process' other duties with it.
    static readonly HashSet<string> CriticalHosts = new(StringComparer.OrdinalIgnoreCase)
    {
        "lsass.exe", "services.exe", "wininit.exe", "winlogon.exe", "csrss.exe", "smss.exe",
    };

    public const int MaxNameLength = 256;

    /// <summary>
    /// Text-only check of a service name before it is compared with anything: 1–256 characters, letters and digits
    /// plus a few punctuation marks real service names use. No quotes, slashes, wildcards or control characters.
    /// </summary>
    public static bool NameLooksValid(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > MaxNameLength) return false;
        if (name[0] == ' ' || name[^1] == ' ') return false;
        foreach (char c in name)
            if (!(char.IsLetterOrDigit(c) || " _-.$@(){}+,#&'".Contains(c))) return false;
        return true;
    }

    /// <param name="type">SERVICE_STATUS.dwServiceType</param>
    /// <param name="controlsAccepted">SERVICE_STATUS.dwControlsAccepted (only meaningful while running)</param>
    /// <param name="state">SERVICE_STATUS.dwCurrentState</param>
    /// <param name="startType">0 boot, 1 system, 2 auto, 3 manual, 4 disabled</param>
    /// <param name="launchProtected">SERVICE_LAUNCH_PROTECTED_*: 0 = not a protected process; null = could not be read</param>
    /// <param name="hostExe">file name of the process hosting the service, when known</param>
    public static ServiceVerdict Evaluate(string name, uint type, uint state, uint controlsAccepted, int startType, int? launchProtected, string? hostExe)
    {
        if ((type & 0xC0) != 0) return new("per-user", "per-user");           // SERVICE_USER_SERVICE | SERVICE_USERSERVICE_INSTANCE
        if ((type & 0x30) == 0 || (type & 0x0F) != 0) return new("not-win32", "not-win32"); // drivers / file-system drivers

        string? start = null, stop = null;
        if (startType == 4) start = "disabled";
        else if (Exposure.Contains(name)) start = "exposes";

        if (launchProtected != 0) stop = "protected";
        else if (Critical.Contains(name)) stop = "critical";
        else if (Security.Contains(name)) stop = "security";
        else if (hostExe is not null && CriticalHosts.Contains(hostExe)) stop = "critical";
        else if (state == 4 /* RUNNING */ && (controlsAccepted & 1 /* SERVICE_ACCEPT_STOP */) == 0) stop = "not-stoppable";
        return new(start, stop);
    }
}

/// <summary>
/// Service start / stop / restart, as run by the elevated helper (and by the app itself when the service's own
/// permissions already allow the user). The name is never passed through: it is looked up in the service control
/// manager's own list, the handle is opened with the name from that list, and every policy fact is then read from
/// that handle, so what was checked is what is acted on.
/// </summary>
internal static unsafe class ServiceOps
{
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenSCManagerW(string? machine, string? db, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern IntPtr OpenServiceW(IntPtr scm, string name, uint access);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool EnumServicesStatusExW(IntPtr scm, int level, uint type, uint state, IntPtr buf, int size, out int needed, out int count, ref int resume, string? group);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool QueryServiceStatusEx(IntPtr svc, int level, byte* buf, int size, out int needed);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool QueryServiceConfigW(IntPtr svc, byte* buf, int size, out int needed);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool QueryServiceConfig2W(IntPtr svc, int level, byte* buf, int size, out int needed);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool StartServiceW(IntPtr svc, int argc, IntPtr argv);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool ControlService(IntPtr svc, int control, byte* status);

    [DllImport("advapi32.dll")]
    static extern bool CloseServiceHandle(IntPtr h);

    const uint SC_MANAGER_CONNECT = 0x1, SC_MANAGER_ENUMERATE_SERVICE = 0x4;
    const uint SERVICE_QUERY_CONFIG = 0x1, SERVICE_QUERY_STATUS = 0x4, SERVICE_START = 0x10, SERVICE_STOP = 0x20;
    const int ERROR_ACCESS_DENIED = 5, ERROR_INVALID_LEVEL = 124, ERROR_SERVICE_ALREADY_RUNNING = 1056,
        ERROR_SERVICE_DOES_NOT_EXIST = 1060, ERROR_SERVICE_NOT_ACTIVE = 1062;
    const int WaitMs = 20_000;

    /// <summary>One entry of the service control manager's list (Win32 services, any state).</summary>
    internal readonly record struct Listed(string Name, string Display, uint Type, uint State, uint ControlsAccepted, int Pid);

    /// <summary>Every Win32 service the service control manager knows, or null when it cannot be asked.</summary>
    internal static List<Listed>? Enumerate()
    {
        IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT | SC_MANAGER_ENUMERATE_SERVICE);
        if (scm == IntPtr.Zero) return null;
        try { return Enumerate(scm); }
        finally { CloseServiceHandle(scm); }
    }

    static List<Listed>? Enumerate(IntPtr scm)
    {
        var list = new List<Listed>();
        int resume = 0;
        EnumServicesStatusExW(scm, 0, 0x30, 3, IntPtr.Zero, 0, out int needed, out _, ref resume, null);
        if (needed <= 0) return null;
        int size = needed + 16384; // services registered between the two calls
        IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            resume = 0;
            if (!EnumServicesStatusExW(scm, 0, 0x30, 3, buf, size, out _, out int count, ref resume, null)) return null;
            int stride = IntPtr.Size * 2 + 40; // ENUM_SERVICE_STATUS_PROCESSW: two pointers + SERVICE_STATUS_PROCESS (36), padded
            for (int i = 0; i < count; i++)
            {
                IntPtr e = buf + i * stride;
                string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e)) ?? "";
                string disp = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, IntPtr.Size)) ?? name;
                int o = IntPtr.Size * 2;
                list.Add(new Listed(name, disp, (uint)Marshal.ReadInt32(e, o), (uint)Marshal.ReadInt32(e, o + 4),
                    (uint)Marshal.ReadInt32(e, o + 8), Marshal.ReadInt32(e, o + 28)));
            }
        }
        finally { Marshal.FreeHGlobal(buf); }
        return list;
    }

    /// <summary>
    /// Validates the request against the system and, unless <paramref name="dryRun"/>, carries it out. Returns an
    /// <see cref="ElevatedHelper"/> exit code. <paramref name="refusal"/> names the policy reason behind a 13.
    /// </summary>
    public static int Run(ServiceAction action, string requested, bool dryRun, out string? refusal)
    {
        refusal = null;
        if (!ServicePolicy.NameLooksValid(requested)) return ElevatedHelper.BadArgument;

        IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT | SC_MANAGER_ENUMERATE_SERVICE);
        if (scm == IntPtr.Zero) return Win32(Marshal.GetLastWin32Error());
        try
        {
            // The service control manager's own spelling of the name, or nothing.
            var all = Enumerate(scm);
            if (all is null) return ElevatedHelper.Failed;
            string? name = null;
            foreach (var s in all)
                if (string.Equals(s.Name, requested, StringComparison.OrdinalIgnoreCase)) { name = s.Name; break; }
            if (name is null) return ElevatedHelper.Gone;

            uint access = SERVICE_QUERY_CONFIG | SERVICE_QUERY_STATUS;
            if (!dryRun)
            {
                if (action != ServiceAction.Stop) access |= SERVICE_START;
                if (action != ServiceAction.Start) access |= SERVICE_STOP;
            }
            IntPtr svc = OpenServiceW(scm, name, access);
            if (svc == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == ERROR_SERVICE_DOES_NOT_EXIST) return ElevatedHelper.Gone;
                // A service that cannot even be inspected is not one to act on blindly.
                if (dryRun && err == ERROR_ACCESS_DENIED) { refusal = "protected"; return ElevatedHelper.Protected; }
                return Win32(err);
            }
            try
            {
                // Everything the policy needs, from the handle that will be acted on.
                if (!Status(svc, out uint type, out uint state, out uint accepted, out int pid)) return Win32(Marshal.GetLastWin32Error());
                if (!StartType(svc, out int startType)) return Win32(Marshal.GetLastWin32Error());
                int? prot = LaunchProtected(svc);
                string? host = pid > 0 && Native.GetProcessPath((uint)pid) is { } path ? Path.GetFileName(path) : null;
                var verdict = ServicePolicy.Evaluate(name, type, state, accepted, startType, prot, host);
                refusal = verdict.Refusal(action);
                if (refusal is not null) return ElevatedHelper.Protected;
                if (dryRun) return ElevatedHelper.Ok;

                if (action != ServiceAction.Start)
                {
                    byte* st = stackalloc byte[28];
                    if (state != 1 /* STOPPED */ && !ControlService(svc, 1 /* SERVICE_CONTROL_STOP */, st))
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err != ERROR_SERVICE_NOT_ACTIVE) return Win32(err);
                    }
                    if (!WaitFor(svc, s => s == 1)) return ElevatedHelper.TimedOut;
                }
                if (action != ServiceAction.Stop)
                {
                    if (!StartServiceW(svc, 0, IntPtr.Zero))
                    {
                        int err = Marshal.GetLastWin32Error();
                        if (err != ERROR_SERVICE_ALREADY_RUNNING) return Win32(err);
                    }
                    if (!WaitFor(svc, s => s != 2 /* START_PENDING */)) return ElevatedHelper.TimedOut;
                }
                return ElevatedHelper.Ok;
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    static int Win32(int err) => err == 0 ? ElevatedHelper.Failed : ElevatedHelper.Win32 | (err & 0xFFFF);

    static bool Status(IntPtr svc, out uint type, out uint state, out uint accepted, out int pid)
    {
        byte* b = stackalloc byte[36]; // SERVICE_STATUS_PROCESS
        type = state = accepted = 0; pid = 0;
        if (!QueryServiceStatusEx(svc, 0 /* SC_STATUS_PROCESS_INFO */, b, 36, out _)) return false;
        type = *(uint*)b; state = *(uint*)(b + 4); accepted = *(uint*)(b + 8); pid = *(int*)(b + 28);
        return true;
    }

    static bool StartType(IntPtr svc, out int startType)
    {
        const int size = 8192; // the documented maximum for QUERY_SERVICE_CONFIG
        byte* b = (byte*)NativeMemory.Alloc(size);
        try
        {
            startType = 0;
            if (!QueryServiceConfigW(svc, b, size, out _)) return false;
            startType = *(int*)(b + 4); // dwStartType
            return true;
        }
        finally { NativeMemory.Free(b); }
    }

    /// <summary>0 = an ordinary process; null = unknown (treated as protected by the policy).</summary>
    static int? LaunchProtected(IntPtr svc)
    {
        int value = 0;
        if (QueryServiceConfig2W(svc, 12 /* SERVICE_CONFIG_LAUNCH_PROTECTED */, (byte*)&value, 4, out _)) return value;
        return Marshal.GetLastWin32Error() == ERROR_INVALID_LEVEL ? 0 : null; // the level does not exist before Windows 8.1
    }

    static bool WaitFor(IntPtr svc, Func<uint, bool> reached)
    {
        long until = Environment.TickCount64 + WaitMs;
        while (true)
        {
            if (!Status(svc, out _, out uint state, out _, out _)) return false;
            if (reached(state)) return true;
            if (Environment.TickCount64 >= until) return false;
            Thread.Sleep(200);
        }
    }
}
