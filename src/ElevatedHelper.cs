using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>
/// The short-lived elevated helper: <c>ResourceLens.exe --elevated-op &lt;op&gt; [&lt;arg&gt;…]</c>, started with "runas"
/// (one UAC prompt) for ONE action, after which the process exits.
///
/// This side is the security boundary. Any program running as the same user can start this exe with any arguments
/// and a ResourceLens-named UAC prompt, so nothing the caller says is trusted:
///   * the operations are the closed table below — there is no generic "run", "write" or "set" entry;
///   * the whole request is on the command line (what "Show details" in the UAC prompt displays); the helper's code
///     reads no request file, no stdin, no environment variable, no settings. (The .NET runtime that starts the
///     process does read its own DOTNET_* / CORECLR_* variables before this code runs, from the environment Windows
///     builds for the elevated process, which includes HKCU\Environment. A program running as the same user can set
///     those, so it can influence the runtime of a process the user elevates — a residual risk of this exe being a
///     .NET app; see ARCHITECTURE.md 9.3.);
///   * every argument is checked here, first as text and then against the state of the system (the service control
///     manager, the process a service runs in, Windows Security Center, the legacy logon task's definition);
///   * it performs the one action and returns; it opens no pipe, port, window or message loop, never touches the
///     history or the settings, and writes no file in a folder the user owns;
///   * the result is the process exit code and nothing else (see the constants), so there is no channel another
///     process could use to steer it or to read more than "it worked / why it did not";
///   * a watchdog timer ends the process if an action hangs.
/// The order of checks is fixed: text (10 / 11) → elevation (12) → system state and policy (13 / 14 / 16) → action.
/// The same <see cref="Execute"/> runs in three places: here, inside an already-elevated app (no second process),
/// and as a read-only dry run in the unelevated app and in --selftest.
/// </summary>
internal static class ElevatedHelper
{
    public const string Switch = "--elevated-op";

    // ---- exit codes: the helper's only output ----
    public const int Ok = 0;
    /// <summary>The operation is not in the table.</summary>
    public const int UnknownOp = 10;
    /// <summary>Wrong number of arguments, or one that fails its text check.</summary>
    public const int BadArgument = 11;
    /// <summary>Started without administrator rights: nothing was looked at or done.</summary>
    public const int NotElevated = 12;
    /// <summary>The target is one ResourceLens never acts on (see <see cref="ServicePolicy"/>).</summary>
    public const int Protected = 13;
    /// <summary>The target does not exist (any more).</summary>
    public const int Gone = 14;
    /// <summary>The action was sent but its end state was not reached in time.</summary>
    public const int TimedOut = 15;
    /// <summary>Elevated with another account's credentials: this operation would act for that other user.</summary>
    public const int OtherUser = 16;
    public const int Failed = 20;
    /// <summary>Win32 error from the action itself: <c>Win32 | (error &amp; 0xFFFF)</c>.</summary>
    public const int Win32 = 0x10000;

    /// <summary>Hard limit on the helper's lifetime (a restart waits up to 20 s for the stop and 20 s for the start).</summary>
    const int MaxLifetimeMs = 50_000;

    /// <param name="Args">Exact number of arguments.</param>
    /// <param name="Text">Text-only check of the arguments (no system access).</param>
    /// <param name="Run">System-state checks, then (unless dry run) the action. Returns an exit code.</param>
    /// <param name="SameUserOnly">Refused when the elevated account is not the user of the desktop session.</param>
    sealed record Op(int Args, Func<string[], bool> Text, Func<string[], bool, int> Run, bool SameUserOnly = false);

    // The closed allow-list. Later phases add rows (service.starttype, firewall.block/unblock, startup.set, tcp.close,
    // smart.read); a row is always one named action with its own validators, never a pass-through.
    static readonly Dictionary<string, Op> Ops = new(StringComparer.Ordinal)
    {
        ["service.start"] = new(1, a => ServicePolicy.NameLooksValid(a[0]), (a, dry) => ServiceOps.Run(ServiceAction.Start, a[0], dry, out _)),
        ["service.stop"] = new(1, a => ServicePolicy.NameLooksValid(a[0]), (a, dry) => ServiceOps.Run(ServiceAction.Stop, a[0], dry, out _)),
        ["service.restart"] = new(1, a => ServicePolicy.NameLooksValid(a[0]), (a, dry) => ServiceOps.Run(ServiceAction.Restart, a[0], dry, out _)),
        // Removes the elevated logon task ResourceLens 1.4.x created ("start with Windows as administrator", an option
        // that no longer exists). Only that task of the desktop's user, verified first (Autostart.IsLegacyTask); there
        // is no operation that creates a task.
        ["autostart.unregister"] = new(0, _ => true, (_, dry) => Autostart.UnregisterLegacyTask(dry), SameUserOnly: true),
        // ---- phase 5 ----
        // A service's start type: one of four, never boot/system, never "disabled" for a service ResourceLens would not
        // stop, never "more readily started" for one that opens the PC to the network (ServicePolicy.StartTypeRefusal).
        ["service.starttype"] = new(2, a => ServicePolicy.NameLooksValid(a[0]) && ServicePolicy.StartTypeFromText(a[1]) is not null,
            (a, dry) => ServiceOps.SetStartType(a[0], a[1], dry, out _)),
        // Windows Firewall: only the pair of rules named "ResourceLens block: <exe>" (ModNetFirewall's own checks).
        ["firewall.block"] = new(1, a => ModNetFirewall.BlockPathLooksValid(a[0]), (a, dry) => ModNetFirewall.HelperBlock(a[0], dry)),
        ["firewall.unblock"] = new(1, a => ModNetFirewall.ExeNameLooksValid(a[0]), (a, dry) => ModNetFirewall.HelperUnblock(a[0], dry)),
        // All-users startup entries: only their StartupApproved value, for an entry that exists in that source.
        ["startup.set"] = new(3, a => StartupApps.MachineSourceLooksValid(a[0]) && StartupApps.EntryLooksValid(a[1]) && a[2] is "0" or "1",
            (a, dry) => StartupApps.SetMachine(a[0], a[1], a[2] == "1", dry)),
        // One IPv4 TCP connection of a process that belongs to the desktop's user (TcpClose).
        ["tcp.close"] = new(5, TcpClose.TextOk, TcpClose.Run, SameUserOnly: true),
    };

    public static bool IsKnown(string op) => Ops.ContainsKey(op);

    /// <summary>Process entry point for <c>--elevated-op</c> (called first thing in <see cref="Program"/>).</summary>
    public static int RunProcess(string[] args)
    {
        try
        {
            using var watchdog = new System.Threading.Timer(_ => TerminateProcess(GetCurrentProcess(), TimedOut), null, MaxLifetimeMs, Timeout.Infinite);
            return Execute(args.AsSpan(1).ToArray(), dryRun: false, requireElevation: true);
        }
        catch { return Failed; }
    }

    /// <summary>
    /// The one code path. <paramref name="request"/> is the operation followed by its arguments.
    /// <paramref name="dryRun"/> validates everything and does nothing. <paramref name="requireElevation"/> is false
    /// only for dry runs and for the app's own attempt with the rights it already has.
    /// </summary>
    internal static int Execute(string[] request, bool dryRun, bool requireElevation)
    {
        // 1. text only: no system access before the request is known to be well-formed
        if (request.Length == 0 || request[0] is null || !Ops.TryGetValue(request[0], out var op)) return UnknownOp;
        var args = request[1..];
        if (args.Length != op.Args) return BadArgument;
        foreach (var a in args)
            if (a is null || a.Length == 0 || a.Length > 512 || a.Any(c => char.IsControl(c) || c == '"')) return BadArgument;
        if (!op.Text(args)) return BadArgument;

        // 2. elevation
        if (requireElevation && !Native.IsUserAnAdmin()) return NotElevated;

        // 3. system state and policy, 4. the action
        if (op.SameUserOnly && !IsDesktopUser()) return OtherUser;
        return op.Run(args, dryRun);
    }

    // ---- "same user": the account this process runs as is the one logged on to its desktop session ----

    [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool WTSQuerySessionInformationW(IntPtr server, int sessionId, int infoClass, out IntPtr buffer, out int bytes);

    [DllImport("wtsapi32.dll")]
    static extern void WTSFreeMemory(IntPtr memory);

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentProcess();

    [DllImport("kernel32.dll")]
    static extern bool TerminateProcess(IntPtr process, int exitCode);

    static string? SessionInfo(int infoClass)
    {
        if (!WTSQuerySessionInformationW(IntPtr.Zero, -1 /* WTS_CURRENT_SESSION */, infoClass, out IntPtr buf, out _)) return null;
        try { return Marshal.PtrToStringUni(buf); }
        finally { WTSFreeMemory(buf); }
    }

    /// <summary>
    /// False when UAC was answered with another account's password (a standard user elevating "over the shoulder"):
    /// then this process is that other account, while the desktop, the install folder and the data belong to the user.
    /// Fails closed: an answer that cannot be obtained counts as "another user".
    /// </summary>
    internal static bool IsDesktopUser()
    {
        try
        {
            string? user = SessionInfo(5 /* WTSUserName */), domain = SessionInfo(7 /* WTSDomainName */);
            return !string.IsNullOrEmpty(user)
                && string.Equals(user, Environment.UserName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(domain ?? "", Environment.UserDomainName, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }
}
