using System.ComponentModel;
using System.Diagnostics;

namespace ResourceLens;

/// <summary>
/// The app's side of the elevated helper: checks a request with the helper's own validator (so a refusal never
/// reaches a UAC prompt), tries it with the rights the app already has, and only then starts
/// <c>ResourceLens.exe --elevated-op …</c> with "runas" and reads its exit code. Every request and its outcome is
/// noted in elevated.log in the data folder.
/// </summary>
internal static class ElevatedClient
{
    // Outcomes that never were a helper exit code (the helper was not started, or did not finish).
    public const int UacCancelled = -1, Busy = -2, NoAnswer = -3;

    /// <summary>The helper ends itself after 50 s; a little longer here so its own code is what gets reported.</summary>
    const int WaitMs = 60_000;
    const long LogLimit = 512 * 1024;

    static readonly object _gate = new(), _logGate = new();

    /// <summary>
    /// Runs one allow-listed operation, asking for administrator rights only when it needs them.
    /// Returns a helper exit code or one of the negative outcomes above.
    /// </summary>
    public static int Run(string op, params string[] args)
    {
        string[] request = [op, .. args];
        int code;
        string how;
        // The same checks the helper will make, without acting: an invalid or protected target ends here.
        int pre = ElevatedHelper.Execute(request, dryRun: true, requireElevation: false);
        if (pre != ElevatedHelper.Ok) { code = pre; how = "refused"; }
        else if (Native.IsUserAnAdmin()) { code = Guarded(() => ElevatedHelper.Execute(request, dryRun: false, requireElevation: true)); how = "in-process"; }
        else
        {
            // Some services let the logged-on user control them: no prompt is needed for those.
            code = op.StartsWith("service.", StringComparison.Ordinal)
                ? Guarded(() => ElevatedHelper.Execute(request, dryRun: false, requireElevation: false))
                : ElevatedHelper.Win32 | 5;
            how = "direct";
            if (code == (ElevatedHelper.Win32 | 5)) { code = Launch(request); how = "uac"; }
        }
        Audit(request, code, how);
        return code;
    }

    static int Guarded(Func<int> work)
    {
        try { return work(); }
        catch (Exception ex) { Log.Write("elevated op", ex); return ElevatedHelper.Failed; }
    }

    /// <summary>Starts the helper elevated (one UAC prompt) and waits for its exit code. One prompt at a time.</summary>
    static int Launch(string[] request)
    {
        if (!Monitor.TryEnter(_gate)) return Busy;
        try
        {
            var psi = new ProcessStartInfo(Environment.ProcessPath!) { UseShellExecute = true, Verb = "runas", WindowStyle = ProcessWindowStyle.Hidden };
            psi.ArgumentList.Add(ElevatedHelper.Switch);
            foreach (var a in request) psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return ElevatedHelper.Failed;
            return p.WaitForExit(WaitMs) ? p.ExitCode : NoAnswer;
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == 1223 /* ERROR_CANCELLED */) { return UacCancelled; }
        catch (Exception ex) { Log.Write("elevated launch", ex); return ElevatedHelper.Failed; }
        finally { Monitor.Exit(_gate); }
    }

    /// <summary>The dashboard's error code for an outcome (null = success).</summary>
    public static string? Error(int code) => code switch
    {
        ElevatedHelper.Ok => null,
        UacCancelled => "uac-cancelled",
        Busy => "busy",
        NoAnswer or ElevatedHelper.TimedOut => "timeout",
        ElevatedHelper.UnknownOp or ElevatedHelper.BadArgument => "invalid",
        ElevatedHelper.NotElevated => "access-denied",
        ElevatedHelper.Protected => "protected",
        ElevatedHelper.Gone => "not-found",
        ElevatedHelper.OtherUser => "other-user",
        ElevatedHelper.Win32 | 5 => "access-denied",
        ElevatedHelper.Win32 | 1051 => "dependents",   // ERROR_DEPENDENT_SERVICES_RUNNING
        ElevatedHelper.Win32 | 1058 => "disabled",     // ERROR_SERVICE_DISABLED
        _ => "failed",
    };

    /// <summary>Windows' own text for a Win32 outcome (shown as detail next to "failed").</summary>
    public static string? Detail(int code) =>
        code > ElevatedHelper.Win32 && code <= (ElevatedHelper.Win32 | 0xFFFF) ? new Win32Exception(code & 0xFFFF).Message : null;

    static string Describe(int code) => code switch
    {
        UacCancelled => "uac-cancelled",
        Busy => "busy",
        NoAnswer => "no-answer",
        >= ElevatedHelper.Win32 => "win32:" + (code & 0xFFFF),
        _ => code.ToString(),
    };

    /// <summary>One line per request. Kept apart from errors.log; the previous file is kept once when it grows.</summary>
    static void Audit(string[] request, int code, string how)
    {
        try
        {
            string dir = AppSettings.DataDir;
            if (!Directory.Exists(dir)) return; // e.g. the uninstaller, after the data was removed
            string path = Path.Combine(dir, "elevated.log");
            // A refused request can carry anything the page sent: keep the line short and on one line.
            static string Clean(string? s)
            {
                s ??= "";
                if (s.Length > 120) s = s[..120] + "…";
                return new string(s.Select(c => char.IsControl(c) || c == '"' ? '?' : c).ToArray());
            }
            string args = string.Join(" ", request.Skip(1).Take(8).Select(a => "\"" + Clean(a) + "\""));
            string line = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {Clean(request[0])} {args} -> {Describe(code)} ({how})";
            lock (_logGate)
            {
                if (File.Exists(path) && new FileInfo(path).Length > LogLimit) File.Move(path, Path.Combine(dir, "elevated.old.log"), true);
                File.AppendAllText(path, line + Environment.NewLine);
            }
        }
        catch { /* the note must never fail the action */ }
    }
}
