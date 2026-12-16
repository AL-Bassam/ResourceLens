using System.Management;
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

/// <summary>What is known of the process a running service lives in.</summary>
/// <param name="Pid">0 = the service is not running.</param>
/// <param name="Path">Full path of the process image; null = it could not be read.</param>
/// <param name="Deferred">The path could not be read only because this process lacks the rights to (the unelevated app's
/// dry run and service list): the elevated helper reads it again and decides. Never set where the action is taken.</param>
/// <param name="SecurityProduct">The image is (or sits beside) an antivirus, antispyware or firewall product registered
/// in Windows Security Center.</param>
internal readonly record struct ServiceHost(int Pid, string? Path, bool Deferred = false, bool SecurityProduct = false);

/// <summary>
/// Which Windows services ResourceLens may start, stop or restart. One pure function decides, from facts the caller
/// reads either from the service handle (the elevated helper: authoritative) or from the service list (the dashboard:
/// to hide the buttons). The rules, most specific first:
///   never anything — per-user services (they belong to one logged-on user, and their templates to all of them) and
///                    anything that is not an ordinary Win32 service (drivers);
///   never stopped  — services Windows itself runs as protected processes (anti-malware and system services);
///                    a fixed list of services whose stop takes the session, the logon or the machine down;
///                    a fixed list of security services (firewall, Defender, credentials, audit, BitLocker, IPsec),
///                    and any service whose process is an antivirus / firewall product registered in Windows Security
///                    Center, because switching protection off must not be one click behind a ResourceLens prompt;
///                    a fixed list of servicing services (Windows Update, installers, backup and shadow copies, time),
///                    because stopping one mid-work can leave an update or a backup half done;
///                    a running service whose host process cannot be identified (fail closed);
///                    services hosted in a critical system process (lsass, services, wininit…);
///                    services that do not accept a stop request at all;
///   never started  — disabled services (starting one first needs its start type changed: StartTypeRefusal, below),
///                    and services that open the PC to the network or to remote control: Windows' own by
///                    name, and well-known third-party remote-access / RMM agents by name prefix (best effort: a
///                    renamed or unknown agent is not recognised).
/// Everything else may be controlled. A stop never cascades: a service with running dependents is reported, not forced.
/// Stopping a service that makes the PC reachable (Server, Print Spooler, IP Helper) stays possible: it reduces what
/// the PC exposes. Starting one does not.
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
        "BDESVC", "TBS",                // BitLocker, and the TPM it relies on
        "IKEEXT", "PolicyAgent",        // IPsec: IKE / AuthIP keying, IPsec policy
    };

    // Stopping these mid-work can leave an update, an installation or a backup half done, or the clock wrong
    // (certificates, Kerberos and logs depend on it).
    static readonly HashSet<string> Servicing = new(StringComparer.OrdinalIgnoreCase)
    {
        "wuauserv", "UsoSvc", "WaaSMedicSvc", "BITS", "DoSvc", "InstallService", "msiserver",  // updates, installation
        "VSS", "swprv", "wbengine", "SDRSVC", "fhsvc",                                           // shadow copies, backup
        "W32Time",                                                                               // time
    };

    // Starting these makes the PC reachable from the network (remote shell, desktop, registry, sharing, discovery,
    // web, file transfer).
    static readonly HashSet<string> Exposure = new(StringComparer.OrdinalIgnoreCase)
    {
        "RemoteRegistry", "WinRM", "sshd", "TlntSvr", "RemoteAccess", "SharedAccess", "TermService", "UmRdpService",
        "SessionEnv", "W3SVC", "FTPSVC",
        "LanmanServer",                                       // file and printer sharing (SMB server)
        "WebClient",                                          // WebDAV client (lets pages reach WebDAV/UNC paths)
        "upnphost", "SSDPSRV", "FDResPub", "fdPHost",         // UPnP device host, SSDP, function discovery publication
        "RasAuto",                                            // dials remote-access connections on demand
        "SNMP", "SNMPTrap",                                   // SNMP agent and trap listener
        "WMPNetworkSvc", "icssvc",                            // media sharing, mobile hotspot
        "p2psvc", "p2pimsvc", "PNRPsvc", "PNRPAutoReg",       // peer networking
        "simptcp", "LPDSVC", "iprip",                         // simple TCP services, LPD print server, RIP listener
    };

    // Third-party remote-access and remote-management agents, by service-name prefix. Best effort: the names their
    // installers use today; a renamed or unknown agent is not recognised.
    static readonly string[] ExposurePrefixes =
    {
        "TeamViewer", "AnyDesk", "RustDesk", "SplashtopRemoteService", "chromoting", "LogMeIn", "LMIGuardianSvc",
        "uvnc_service", "tvnserver", "vncserver", "WinVNC", "Parsec", "AteraAgent", "LTService", "LTSvcMon",
        "NinjaRMMAgent", "Mesh Agent", "ScreenConnect Client", "BASupportExpressStandaloneService", "Kaseya Agent",
        "GoToAssist", "Zoho Assist", "Syncro",
    };

    static bool Exposes(string name)
    {
        if (Exposure.Contains(name)) return true;
        foreach (var p in ExposurePrefixes)
            if (name.StartsWith(p, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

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
    /// <param name="host">the process the service runs in (see <see cref="ServiceHost"/>)</param>
    public static ServiceVerdict Evaluate(string name, uint type, uint state, uint controlsAccepted, int startType, int? launchProtected, ServiceHost host)
    {
        if ((type & 0xC0) != 0) return new("per-user", "per-user");           // SERVICE_USER_SERVICE | SERVICE_USERSERVICE_INSTANCE
        if ((type & 0x30) == 0 || (type & 0x0F) != 0) return new("not-win32", "not-win32"); // drivers / file-system drivers

        string? start = null, stop = null;
        if (startType == 4) start = "disabled";
        else if (Exposes(name)) start = "exposes";

        if (launchProtected != 0) stop = "protected";
        else if (Critical.Contains(name)) stop = "critical";
        else if (Security.Contains(name) || host.SecurityProduct) stop = "security";
        else if (Servicing.Contains(name)) stop = "servicing";
        else if (host.Pid > 0 && host.Path is null && !host.Deferred) stop = "unverified";
        else if (host.Path is not null && CriticalHosts.Contains(System.IO.Path.GetFileName(host.Path))) stop = "critical";
        else if (state == 4 /* RUNNING */ && (controlsAccepted & 1 /* SERVICE_ACCEPT_STOP */) == 0) stop = "not-stoppable";
        return new(start, stop);
    }

    // ---- start type (phase 5: service.starttype) ----

    /// <summary>The four start types ResourceLens offers, by their text; null for anything else.</summary>
    public static (int Start, bool Delayed)? StartTypeFromText(string? text) => text switch
    {
        "auto" => (2, false),
        "auto-delayed" => (2, true),
        "manual" => (3, false),
        "disabled" => (4, false),
        _ => null,
    };

    /// <summary>disabled 0, manual 1, automatic 2: how readily the service runs.</summary>
    static int Rank(int startType) => startType switch { 4 => 0, 3 => 1, _ => 2 };

    /// <summary>
    /// Why ResourceLens does not change this service's start type to <paramref name="target"/> (null = it may).
    /// Built on <see cref="Evaluate"/>, so the same lists decide:
    ///   never  — per-user services and drivers (as for start / stop), and services that start with the kernel
    ///            (boot / system start: drivers' territory, shown as text only);
    ///   never  — any service ResourceLens would not stop (protected, critical, security, servicing, unverified host,
    ///            critical host process, not stoppable): its start type stays exactly as Windows or its product set
    ///            it. Disabling one is stopping it at every boot, and "manual" or "delayed" can keep it from starting
    ///            when it is needed, so no change at all is offered;
    ///   never made to start more readily — services that open the PC to the network (manual → automatic, or
    ///            disabled → manual / automatic); making them start less readily stays possible.
    /// Nothing else is refused: the four offered types are the only ones the helper accepts.
    /// </summary>
    public static string? StartTypeRefusal(string name, uint type, uint state, uint controlsAccepted, int currentStart, int? launchProtected,
        ServiceHost host, int targetStart)
    {
        var v = Evaluate(name, type, state, controlsAccepted, currentStart, launchProtected, host);
        if (v.StartRefusal is "per-user" or "not-win32") return v.StartRefusal;
        if (currentStart is 0 or 1) return "kernel-start";
        if (v.StopRefusal is not null) return v.StopRefusal;
        if (Exposes(name) && Rank(targetStart) > Rank(currentStart)) return "exposes";
        return null;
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
                // Some services (the firewall, for one) deny the start/stop right even to administrators. Report the
                // policy's own refusal when it has one, so a refused service reads the same whichever check stops it
                // first; otherwise the access error stands. Nothing is acted on either way.
                if (err == ERROR_ACCESS_DENIED && Run(action, name, dryRun: true, out string? why) == ElevatedHelper.Protected)
                { refusal = why; return ElevatedHelper.Protected; }
                return Win32(err);
            }
            try
            {
                // Everything the policy needs, from the handle that will be acted on.
                if (!Status(svc, out uint type, out uint state, out uint accepted, out int pid)) return Win32(Marshal.GetLastWin32Error());
                // A service still starting or stopping takes no control (ERROR_SERVICE_CANNOT_ACCEPT_CTRL): let it settle
                // first, within the same time limit, then judge and act on the state it settled in.
                if (!dryRun && state is 2 or 3 or 5 or 6)
                {
                    if (!WaitFor(svc, s => s is 1 or 4 or 7)) return ElevatedHelper.TimedOut;
                    if (!Status(svc, out type, out state, out accepted, out pid)) return Win32(Marshal.GetLastWin32Error());
                }
                if (!StartType(svc, out int startType)) return Win32(Marshal.GetLastWin32Error());
                int? prot = LaunchProtected(svc);
                var host = Host(pid);
                // Without administrator rights most service processes cannot be opened, not even to read their image.
                // That is no reason to refuse a dry run (the elevated helper reads it and decides); it is a reason not to
                // act from here: the stop is handed to the helper as if the service had refused us.
                if (host.Deferred && !dryRun && action != ServiceAction.Start) return Win32(ERROR_ACCESS_DENIED);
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

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool ChangeServiceConfigW(IntPtr svc, uint type, uint start, uint error, string? binary, string? group, IntPtr tag,
        string? deps, string? account, string? password, string? display);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool ChangeServiceConfig2W(IntPtr svc, int level, void* info);

    [DllImport("advapi32.dll", SetLastError = true)]
    static extern bool EnumDependentServicesW(IntPtr svc, uint state, IntPtr buf, int size, out int needed, out int count);

    const uint SERVICE_CHANGE_CONFIG = 0x2, SERVICE_ENUMERATE_DEPENDENTS = 0x8, SERVICE_NO_CHANGE = 0xFFFFFFFF;
    const int SERVICE_CONFIG_DELAYED_AUTO_START_INFO = 3;

    /// <summary>The service control manager's own spelling of <paramref name="requested"/>, or null.</summary>
    static string? FindName(IntPtr scm, string requested, out bool listed)
    {
        var all = Enumerate(scm);
        listed = all is not null;
        if (all is null) return null;
        foreach (var s in all)
            if (string.Equals(s.Name, requested, StringComparison.OrdinalIgnoreCase)) return s.Name;
        return null;
    }

    static bool Delayed(IntPtr svc)
    {
        int value = 0;
        return QueryServiceConfig2W(svc, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, (byte*)&value, 4, out _) && value != 0;
    }

    /// <summary>
    /// service.starttype: the same lookup as <see cref="Run"/> (the SCM's own list, then one handle for every fact),
    /// then <see cref="ServicePolicy.StartTypeRefusal"/>, then (unless <paramref name="dryRun"/>) the change. The
    /// service's binary, account, dependencies and everything else stay as they are. Never deletes anything.
    /// </summary>
    public static int SetStartType(string requested, string typeText, bool dryRun, out string? refusal)
    {
        refusal = null;
        if (!ServicePolicy.NameLooksValid(requested) || ServicePolicy.StartTypeFromText(typeText) is not { } target) return ElevatedHelper.BadArgument;

        IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT | SC_MANAGER_ENUMERATE_SERVICE);
        if (scm == IntPtr.Zero) return Win32(Marshal.GetLastWin32Error());
        try
        {
            string? name = FindName(scm, requested, out bool listed);
            if (!listed) return ElevatedHelper.Failed;
            if (name is null) return ElevatedHelper.Gone;

            uint access = SERVICE_QUERY_CONFIG | SERVICE_QUERY_STATUS | (dryRun ? 0 : SERVICE_CHANGE_CONFIG);
            IntPtr svc = OpenServiceW(scm, name, access);
            if (svc == IntPtr.Zero)
            {
                int err = Marshal.GetLastWin32Error();
                if (err == ERROR_SERVICE_DOES_NOT_EXIST) return ElevatedHelper.Gone;
                if (dryRun && err == ERROR_ACCESS_DENIED) { refusal = "protected"; return ElevatedHelper.Protected; }
                if (err == ERROR_ACCESS_DENIED && SetStartType(name, typeText, dryRun: true, out string? why) == ElevatedHelper.Protected)
                { refusal = why; return ElevatedHelper.Protected; }
                return Win32(err);
            }
            try
            {
                if (!Status(svc, out uint type, out uint state, out uint accepted, out int pid)) return Win32(Marshal.GetLastWin32Error());
                if (!StartType(svc, out int current)) return Win32(Marshal.GetLastWin32Error());
                bool delayed = current == 2 && Delayed(svc);
                int? prot = LaunchProtected(svc);
                var host = Host(pid);
                // Disabling a running service whose process this unelevated app cannot read: the helper decides.
                if (host.Deferred && !dryRun && target.Start == 4) return Win32(ERROR_ACCESS_DENIED);
                refusal = ServicePolicy.StartTypeRefusal(name, type, state, accepted, current, prot, host, target.Start);
                if (refusal is not null) return ElevatedHelper.Protected;
                if (dryRun) return ElevatedHelper.Ok;
                if (current == target.Start && delayed == target.Delayed) return ElevatedHelper.Ok;

                if (current != target.Start && !ChangeServiceConfigW(svc, SERVICE_NO_CHANGE, (uint)target.Start, SERVICE_NO_CHANGE, null, null, IntPtr.Zero, null, null, null, null))
                    return Win32(Marshal.GetLastWin32Error());
                if (target.Start == 2 && delayed != target.Delayed)
                {
                    int flag = target.Delayed ? 1 : 0;
                    if (!ChangeServiceConfig2W(svc, SERVICE_CONFIG_DELAYED_AUTO_START_INFO, &flag)) return Win32(Marshal.GetLastWin32Error());
                }
                return ElevatedHelper.Ok;
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    /// <summary>The display names of the services that depend on this one (for the "disable" confirmation); null = unknown.</summary>
    public static List<string>? Dependents(string requested)
    {
        if (!ServicePolicy.NameLooksValid(requested)) return null;
        IntPtr scm = OpenSCManagerW(null, null, SC_MANAGER_CONNECT | SC_MANAGER_ENUMERATE_SERVICE);
        if (scm == IntPtr.Zero) return null;
        try
        {
            string? name = FindName(scm, requested, out _);
            if (name is null) return null;
            IntPtr svc = OpenServiceW(scm, name, SERVICE_ENUMERATE_DEPENDENTS);
            if (svc == IntPtr.Zero) return null;
            try
            {
                EnumDependentServicesW(svc, 3 /* SERVICE_STATE_ALL */, IntPtr.Zero, 0, out int needed, out _);
                var list = new List<string>();
                if (needed <= 0) return list;
                IntPtr buf = Marshal.AllocHGlobal(needed);
                try
                {
                    if (!EnumDependentServicesW(svc, 3, buf, needed, out _, out int count)) return null;
                    int stride = (IntPtr.Size * 2 + 28 + IntPtr.Size - 1) & ~(IntPtr.Size - 1); // ENUM_SERVICE_STATUSW: two pointers + SERVICE_STATUS (28), padded
                    for (int i = 0; i < count && list.Count < 50; i++)
                    {
                        IntPtr e = buf + i * stride;
                        string n = Marshal.PtrToStringUni(Marshal.ReadIntPtr(e)) ?? "";
                        list.Add(Marshal.PtrToStringUni(Marshal.ReadIntPtr(e, IntPtr.Size)) ?? n);
                    }
                }
                finally { Marshal.FreeHGlobal(buf); }
                return list;
            }
            finally { CloseServiceHandle(svc); }
        }
        finally { CloseServiceHandle(scm); }
    }

    /// <summary>
    /// The process a service runs in. An image that cannot be read is "deferred" only in a process without
    /// administrator rights (where that is expected); elevated, it stays unknown and the policy refuses the stop.
    /// </summary>
    internal static ServiceHost Host(int pid)
    {
        if (pid <= 0) return new(0, null);
        string? path = Native.GetProcessPath((uint)pid);
        if (path is null) return new(pid, null, Deferred: !Native.IsUserAnAdmin());
        return new(pid, path, SecurityProduct: SecurityProducts.Hosts(path));
    }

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

/// <summary>
/// The executables of the antivirus, antispyware and firewall products registered in Windows Security Center
/// (WMI root\SecurityCenter2, read through System.Management, which the app already uses), for
/// <see cref="ServicePolicy"/>: a service whose process is one of them — or lies in the same product folder — is a
/// security service whatever its name. Only administrators (the products' installers) can register there.
/// Cached for 30 seconds. Windows Server has no Security Center: there, and whenever the query fails, the set is
/// empty and only the named lists apply (noted once in errors.log).
/// </summary>
internal static class SecurityProducts
{
    static readonly object _gate = new();
    static (long At, List<string> Exes)? _cache;
    static bool _failureNoted;

    /// <summary><paramref name="image"/> (a full path) is a registered product's executable, or beside one.</summary>
    public static bool Hosts(string image) => Matches(image, Registered());

    /// <summary>The matching rule, on its own (for the self-test).</summary>
    internal static bool Matches(string image, IReadOnlyList<string> products)
    {
        string full;
        try { full = Path.GetFullPath(image); } catch { return false; }
        string? dir = Path.GetDirectoryName(full);
        foreach (var exe in products)
        {
            if (string.Equals(full, exe, StringComparison.OrdinalIgnoreCase)) return true;
            string? productDir = Path.GetDirectoryName(exe);
            if (dir is not null && productDir is not null && string.Equals(dir, productDir, StringComparison.OrdinalIgnoreCase) && IsProductFolder(productDir))
                return true;
        }
        return false;
    }

    /// <summary>A folder of its own: not a drive root, not Windows' folders, not Program Files itself.</summary>
    static bool IsProductFolder(string dir)
    {
        string d = dir.TrimEnd('\\');
        if (Path.GetPathRoot(d) is { } root && string.Equals(d, root.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
        string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\');
        if (windows.Length > 0 && (string.Equals(d, windows, StringComparison.OrdinalIgnoreCase) || d.StartsWith(windows + "\\", StringComparison.OrdinalIgnoreCase))) return false;
        foreach (var f in new[] { Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.CommonProgramFiles,
                     Environment.SpecialFolder.CommonProgramFilesX86, Environment.SpecialFolder.CommonApplicationData })
            if (Environment.GetFolderPath(f).TrimEnd('\\') is { Length: > 0 } p && string.Equals(d, p, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    static List<string> Registered()
    {
        lock (_gate)
        {
            if (_cache is { } c && Environment.TickCount64 - c.At < 30_000) return c.Exes;
            var list = new List<string>();
            try
            {
                var options = new System.Management.EnumerationOptions { Timeout = TimeSpan.FromSeconds(5) };
                foreach (var cls in new[] { "AntiVirusProduct", "AntiSpywareProduct", "FirewallProduct" })
                {
                    using var searcher = new ManagementObjectSearcher(new ManagementScope(@"root\SecurityCenter2"),
                        new ObjectQuery($"SELECT pathToSignedProductExe, pathToSignedReportingExe FROM {cls}"), options);
                    foreach (ManagementObject o in searcher.Get())
                        using (o)
                            foreach (var prop in new[] { "pathToSignedProductExe", "pathToSignedReportingExe" })
                                if (Expand(o[prop] as string) is { } path) list.Add(path);
                }
            }
            catch (Exception ex)
            {
                if (!_failureNoted) { _failureNoted = true; Log.Write("security center: products could not be read; only the named service lists apply", ex); }
            }
            _cache = (Environment.TickCount64, list);
            return list;
        }
    }

    /// <summary>
    /// A registered path with its %variables% resolved from Windows' known folders (never from this process'
    /// environment, which the user can set). Anything else — a URL such as windowsdefender://, an unknown variable,
    /// a relative path — is not a path and is dropped.
    /// </summary>
    internal static string? Expand(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string s = raw.Trim().Trim('"');
        int guard = 0;
        while (s.IndexOf('%') is int a and >= 0 && guard++ < 4)
        {
            int b = s.IndexOf('%', a + 1);
            if (b < 0) return null;
            string? value = s[(a + 1)..b].ToUpperInvariant() switch
            {
                "PROGRAMFILES" or "PROGRAMW6432" => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "PROGRAMFILES(X86)" => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "COMMONPROGRAMFILES" or "COMMONPROGRAMW6432" => Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles),
                "COMMONPROGRAMFILES(X86)" => Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86),
                "SYSTEMROOT" or "WINDIR" => Environment.GetFolderPath(Environment.SpecialFolder.Windows),
                "PROGRAMDATA" or "ALLUSERSPROFILE" => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
                _ => null,
            };
            if (string.IsNullOrEmpty(value)) return null;
            s = s[..a] + value + s[(b + 1)..];
        }
        if (s.Contains('%') || !Path.IsPathFullyQualified(s) || s.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return null;
        try { return Path.GetFullPath(s); } catch { return null; }
    }
}
