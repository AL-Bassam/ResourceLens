using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;

// Native libraries named in [DllImport] are Windows' own: look for them in System32 only, never next to the exe
// (the install folder is writable by the user, and the helper mode of this exe runs elevated).
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]

namespace ResourceLens;

internal static class Program
{
    /// <summary>Names of this instance's kernel objects. A custom data folder (test runs) gets its own scope.</summary>
    static class Instance
    {
        static readonly string Scope = Environment.GetEnvironmentVariable("RESOURCELENS_DATADIR") is { Length: > 0 } d
            ? "." + Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(System.Text.Encoding.UTF8.GetBytes(d.ToLowerInvariant())))[..8]
            : "";
        public static readonly string Mutex = @"Local\ResourceLens.Instance" + Scope;
        public static readonly string ShowEvent = @"Local\ResourceLens.Show" + Scope;
        public static readonly string ExitEvent = @"Local\ResourceLens.Exit" + Scope;
    }

    [STAThread]
    static int Main(string[] args)
    {
        // The elevated helper (one administrator action, then exit) is decided before anything else: in that mode
        // no setting, data folder, RESOURCELENS_* variable or window of the app is touched. See ElevatedHelper (and,
        // for what the .NET runtime itself reads before this line, ARCHITECTURE.md 9.3).
        if (args.Length > 0 && args[0] == ElevatedHelper.Switch) return ElevatedHelper.RunProcess(args);

        // Elevated (logon task, restart with rights, or anyone's UAC prompt): no switch that writes to a path from the
        // command line or runs a diagnostic, except --selftest-admin. See ElevatedStart.
        if (Native.IsUserAnAdmin() && ElevatedStart.RefusedSwitch(args) is { } refused)
        {
            Log.Write($"start refused: {refused} is not accepted by an elevated process");
            return 2;
        }

        // The read-only MCP server (an AI client starts it and talks over stdio). Decided here, before the single-instance
        // mutex (it runs next to the normal app) and before the container probe below (which writes a file into the data
        // folder; this mode creates nothing there). See McpServer.
        if (args.Length > 0 && args[0] == McpServer.Switch) return McpServer.Run();

        // Inside another app's container our data folder would be redirected (split database): restart outside it.
        // Test runs on their own data folder are left alone.
        if (!AppSettings.IsTestDataDir && Sandbox.IsRedirected(AppSettings.DataDir) && Sandbox.RelaunchOutside(args)) return 0;

        if (args.Contains("--selftest")) return SelfTest.Run();
        if (args.Contains("--selftest-admin")) return SelfTest.RunAdmin(args);
        if (args.Contains("--bench")) return SelfTest.Bench();
        if (args.Contains("--probe-sensors")) return SelfTest.ProbeSensors(args);
        if (args.Contains("--exit")) return RequestExit() ? 0 : 1;
        if (args.Contains("--uninstall")) return Uninstaller.Run(args.Contains("--quiet"));

        bool background = args.Contains("--background");
        AppCheck.Parse(args);
        StartupTrace.Parse(args);
        StartupTrace.Mark("main");
        // "Paused until restart" lives in memory only; an instance that restarts itself hands it to its successor.
        if (args.Contains(RecordingPause.CarryOverSwitch)) RecordingPause.SetUntilRestart(true);

        Mutex? mutex = null;
        bool owner;
        try { mutex = new Mutex(true, Instance.Mutex, out owner); }
        catch (UnauthorizedAccessException) { owner = false; } // held by an elevated instance

        // A restarted instance waits for the old one to close the database and exit.
        if (!owner && args.Contains("--wait-previous") && mutex is not null)
        {
            try { owner = mutex.WaitOne(30_000); } catch (AbandonedMutexException) { owner = true; }
        }

        if (!owner)
        {
            if (!background) SignalShow();
            return 0;
        }

        // Events that later launches use to bring the window up / ask for a clean exit; open to non-elevated launches too.
        var sec = new EventWaitHandleSecurity();
        sec.AddAccessRule(new EventWaitHandleAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            EventWaitHandleRights.Synchronize | EventWaitHandleRights.Modify, AccessControlType.Allow));
        using var showEvent = EventWaitHandleAcl.Create(false, EventResetMode.AutoReset, Instance.ShowEvent, out _, sec);
        using var exitEvent = EventWaitHandleAcl.Create(false, EventResetMode.ManualReset, Instance.ExitEvent, out _, sec);

        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        Application.ThreadException += (_, e) => Log.Write("ui", e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("fatal: " + e.ExceptionObject);

        bool dev = args.Contains("--devserver");
        int exit = 0;
        try
        {
            using (var app = new TrayApp(showEvent, exitEvent, openWindow: !background && !dev, devMode: dev))
                Application.Run(app);
        }
        catch (StoreUpgradeException ex)
        {
            // The history file needs a change this version cannot work without, and it could not be backed up first:
            // nothing was changed. Say so instead of recording into a file we may not touch.
            Log.Write("database: " + ex.Message);
            TrayApp.ShowUpgradeBlocked(ex);
            exit = 3;
        }
        // Only now is the database closed: a waiting successor may take over.
        try { mutex?.ReleaseMutex(); } catch (ApplicationException) { }
        return exit;
    }

    /// <summary>"--exit": asks the running instance to shut down cleanly and waits until it is gone (installer).</summary>
    internal static bool RequestExit()
    {
        if (!EventWaitHandle.TryOpenExisting(Instance.ExitEvent, out var ev)) return true; // not running
        // The copies running now (by name: an elevated instance's mutex cannot be opened from here).
        var running = Process.GetProcessesByName("ResourceLens").Where(p => p.Id != Environment.ProcessId).ToList();
        using (ev) ev.Set();
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (running.All(p => { try { return p.HasExited; } catch { return true; } })) return true;
            Thread.Sleep(200);
        }
        return false;
    }

    static void SignalShow()
    {
        try
        {
            if (EventWaitHandle.TryOpenExisting(Instance.ShowEvent, out var ev))
                using (ev) ev.Set();
        }
        catch { }
    }

    public static void RestartElevated()
    {
        try
        {
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--wait-previous" + RecordingPause.CarryOverArgument) { UseShellExecute = true, Verb = "runas" });
            Application.Exit();
        }
        catch (System.ComponentModel.Win32Exception) { /* UAC cancelled */ }
    }
}
