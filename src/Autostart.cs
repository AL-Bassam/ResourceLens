using System.Diagnostics;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ResourceLens;

/// <summary>
/// Normal autostart uses the HKCU Run key. "Elevated" autostart uses a logon Scheduled Task with highest
/// privileges (no UAC prompt at each logon), which enables per-process network tracking.
/// Only the user's own change of the start-up options in Settings (and the uninstaller) may raise a UAC prompt for the
/// task. Everything the app does by itself — the repair at start-up, a settings save from the pause or the ACPI notice —
/// works without one; a logon task left over from earlier settings is then offered in Settings as a button to remove.
/// </summary>
internal static class Autostart
{
    /// <summary>Whose the task named "ResourceLens" is.</summary>
    internal enum Owner { None, Ours, NotOurs }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string ValueName = "ResourceLens";
    const string TaskName = "ResourceLens";

    public static string ExePath => Environment.ProcessPath!;
    static string Command => $"\"{ExePath}\" --background";

    public static bool RunKeyEnabled()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(ValueName) is string;
    }

    static void SetRunKey(bool on)
    {
        using var k = Registry.CurrentUser.CreateSubKey(RunKey);
        if (on) k.SetValue(ValueName, Command);
        else if (k.GetValue(ValueName) is not null) k.DeleteValue(ValueName, false);
    }

    /// <summary>A task of that name is registered, whoever it belongs to (read-only).</summary>
    public static bool TaskRegistered() => TaskOwner() != Owner.None;

    /// <summary>The task is registered and runs as this account: the only one ResourceLens removes or relies on.</summary>
    public static bool TaskExists() => TaskOwner() == Owner.Ours;

    /// <summary>
    /// Reads the task's definition (read-only) and compares its principal with this process' account. Anything that
    /// cannot be verified — the definition cannot be read, it has more than one principal, the account name cannot be
    /// resolved — counts as not ours: it is never removed or relied on.
    /// </summary>
    internal static Owner TaskOwner()
    {
        var (code, output) = RunSchtasksOutput($"/Query /TN \"{TaskName}\" /XML");
        if (code != 0)
            return File.Exists(Path.Combine(Environment.SystemDirectory, "Tasks", TaskName)) ? Owner.NotOurs : Owner.None;
        return PrincipalIsCurrentUser(output) ? Owner.Ours : Owner.NotOurs;
    }

    /// <summary>
    /// The task definition names exactly one principal, and it is this process' account (by SID, or by a name that
    /// resolves to that SID). schtasks prints the definition in the console's code page whatever its XML header says,
    /// so only the UserId element is read, as text.
    /// </summary>
    internal static bool PrincipalIsCurrentUser(string xml)
    {
        var principals = Regex.Matches(xml, @"<Principal\b[^>]*>(.*?)</Principal>", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        if (principals.Count != 1) return false;
        var id = Regex.Match(principals[0].Groups[1].Value, @"<UserId>\s*([^<]*?)\s*</UserId>", RegexOptions.CultureInvariant);
        if (!id.Success || id.Groups[1].Value.Length == 0) return false;
        string? me = WindowsIdentity.GetCurrent().User?.Value;
        if (me is null) return false;
        string user = id.Groups[1].Value;
        try
        {
            string sid = user.StartsWith("S-1-", StringComparison.OrdinalIgnoreCase)
                ? new SecurityIdentifier(user).Value
                : new NTAccount(user).Translate(typeof(SecurityIdentifier)).Value;
            return string.Equals(sid, me, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    /// <summary>
    /// Applies the autostart settings. Returns null on success or an error code for the UI.
    /// <paramref name="mayPrompt"/>: the user has just changed the start-up options (or is uninstalling), so a UAC
    /// prompt for the logon task is the expected answer. Otherwise — the app acting by itself — the helper is used only
    /// when this instance is already elevated, and a logon task that should go is left for the user to remove
    /// (see <see cref="StaleTask"/>).
    /// </summary>
    public static string? Apply(AppSettings s, bool mayPrompt)
    {
        try
        {
            if (!s.Autostart || !s.AutostartElevated)
            {
                SetRunKey(s.Autostart);
                return RemoveTask(mayPrompt);
            }
            SetRunKey(false);
            if (!mayPrompt && !Native.IsUserAnAdmin()) return null;
            return RunElevatedHelper("autostart.register");
        }
        catch (Exception ex)
        {
            Log.Write("autostart", ex);
            return "error";
        }
    }

    static string? RemoveTask(bool mayPrompt)
    {
        if (TaskOwner() != Owner.Ours) return null; // none, or not ours: never removed
        if (!mayPrompt && !Native.IsUserAnAdmin())
        {
            Log.Write("autostart: an elevated logon task from earlier settings is still registered; Settings offers to remove it");
            return null;
        }
        return RunElevatedHelper("autostart.unregister");
    }

    /// <summary>
    /// The settings no longer ask for the elevated logon task, but this account's task is still registered (left by
    /// a start-up or a pause that may not prompt). Read-only; for the Settings page.
    /// </summary>
    public static bool StaleTask(AppSettings s) => (!s.Autostart || !s.AutostartElevated) && TaskExists();

    /// <summary>The Settings page's "remove" for <see cref="StaleTask"/>: the user's own click, so it may prompt.</summary>
    public static string? RemoveStaleTask(AppSettings s)
    {
        if (s.Autostart && s.AutostartElevated) return "in-use";
        if (!TaskExists()) return null;
        return RunElevatedHelper("autostart.unregister");
    }

    /// <summary>
    /// At startup: keep autostart working without prompting. A missing elevated logon task is re-created when this
    /// instance is already elevated; otherwise the normal Run entry stands in, so recording still begins at boot.
    /// Never raises a UAC prompt, and never replaces or removes a task that is not this account's.
    /// </summary>
    public static void Repair(AppSettings s)
    {
        try
        {
            if (!s.Autostart || !s.AutostartElevated) { Apply(s, mayPrompt: false); return; }
            switch (TaskOwner())
            {
                case Owner.Ours: SetRunKey(false); return;
                case Owner.NotOurs:
                    SetRunKey(true);
                    Log.Write("autostart: a logon task named ResourceLens exists but is not this account's (or cannot be read); left alone, starting normally at logon");
                    return;
            }
            // Only when already elevated: a repair at startup must never raise a UAC prompt.
            if (Native.IsUserAnAdmin() && ElevatedClient.Run("autostart.register") == ElevatedHelper.Ok)
            { SetRunKey(false); Log.Write("autostart: elevated logon task was missing; re-created"); return; }
            SetRunKey(true);
            Log.Write("autostart: elevated logon task is missing; starting normally at logon until it is enabled again in Settings");
        }
        catch (Exception ex) { Log.Write("autostart repair", ex); }
    }

    /// <summary>
    /// Registers / removes the logon task through the elevated helper's allow-list (one UAC prompt; none when this
    /// instance is already elevated). Returns null on success or an error code for the UI.
    /// </summary>
    static string? RunElevatedHelper(string op) => ElevatedClient.Run(op) switch
    {
        ElevatedHelper.Ok => null,
        ElevatedClient.UacCancelled => "uac-cancelled",
        ElevatedHelper.OtherUser => "other-user",
        ElevatedHelper.Protected => "not-ours",
        _ => "task-failed",
    };

    /// <summary>Creates the elevated logon task. Runs elevated only (the helper's "autostart.register").</summary>
    public static bool RegisterTask()
    {
        string user = $"{Environment.UserDomainName}\\{Environment.UserName}";
        string xml = $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>ResourceLens - resource history monitor</Description></RegistrationInfo>
              <Triggers>
                <LogonTrigger><Enabled>true</Enabled><UserId>{SecurityElement.Escape(user)}</UserId></LogonTrigger>
              </Triggers>
              <Principals>
                <Principal id="Author">
                  <UserId>{SecurityElement.Escape(user)}</UserId>
                  <LogonType>InteractiveToken</LogonType>
                  <RunLevel>HighestAvailable</RunLevel>
                </Principal>
              </Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <AllowHardTerminate>true</AllowHardTerminate>
                <StartWhenAvailable>true</StartWhenAvailable>
                <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
                <IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings>
                <AllowStartOnDemand>true</AllowStartOnDemand>
                <Enabled>true</Enabled>
                <Hidden>false</Hidden>
                <RunOnlyIfIdle>false</RunOnlyIfIdle>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>7</Priority>
              </Settings>
              <Actions Context="Author">
                <Exec><Command>{SecurityElement.Escape(ExePath)}</Command><Arguments>--background</Arguments></Exec>
              </Actions>
            </Task>
            """;
        // schtasks reads the definition from a file. It goes to Windows' own temp folder, where only administrators
        // can change a file once it exists, under a name nobody can predict and that must not exist yet: a program
        // running as the user cannot swap the definition between this write and the import. (The user's %TEMP%
        // would allow exactly that.)
        string tmp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp", $"resourcelens-task-{Guid.NewGuid():N}.xml");
        try
        {
            using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var w = new StreamWriter(f, System.Text.Encoding.Unicode))
                w.Write(xml);
            return RunSchtasks($"/Create /TN \"{TaskName}\" /XML \"{tmp}\" /F") == 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        finally { try { File.Delete(tmp); } catch { } }
    }

    /// <summary>
    /// Removes this account's logon task (the helper's "autostart.unregister", elevated). A task that is not this
    /// account's, or whose owner cannot be read, is refused (13) and left as it is; no task at all is a success.
    /// </summary>
    public static int UnregisterTask(bool dryRun) => TaskOwner() switch
    {
        Owner.None => ElevatedHelper.Ok,
        Owner.Ours => dryRun || RunSchtasks($"/Delete /TN \"{TaskName}\" /F") == 0 ? ElevatedHelper.Ok : ElevatedHelper.Failed,
        _ => ElevatedHelper.Protected,
    };

    static int RunSchtasks(string args) => RunSchtasksOutput(args).Code;

    static (int Code, string Output) RunSchtasksOutput(string args)
    {
        var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args)
        {
            CreateNoWindow = true, UseShellExecute = false,
            RedirectStandardOutput = true, RedirectStandardError = true,
            // the console code page, whatever it is: only ASCII parts of the output are read
            StandardOutputEncoding = Encoding.Latin1,
        };
        using var p = Process.Start(psi)!;
        var err = p.StandardError.ReadToEndAsync();
        string output = p.StandardOutput.ReadToEnd();
        err.Wait(15_000);
        if (!p.WaitForExit(15_000)) { try { p.Kill(); } catch { } return (-1, ""); }
        return (p.ExitCode, output);
    }
}
