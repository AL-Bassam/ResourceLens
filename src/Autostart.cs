using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ResourceLens;

/// <summary>
/// Autostart is the per-user HKCU Run entry, and nothing else: it never needs administrator rights and never raises a
/// UAC prompt.
///
/// Versions up to 1.4.x also offered "start with Windows as administrator", a logon task (\ResourceLens) with highest
/// privileges. That option is gone: the task started, at every sign-in and without a prompt, an exe in a folder the
/// user's own programs can write to. A task such a version left behind is only ever detected (read-only) and offered
/// to the user for removal — in a one-time notice and in Settings — through the elevated helper's
/// "autostart.unregister", which removes it only after verifying that it is that task: the single principal is this
/// account and the single action runs a ResourceLens.exe. Nothing here creates a task, and nothing removes one
/// unless the user asks (the notice, Settings, or uninstalling).
/// </summary>
internal static class Autostart
{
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

    /// <summary>Applies the autostart setting (the Run entry). Returns null on success or "error" for the UI.</summary>
    public static string? Apply(AppSettings s)
    {
        try { SetRunKey(s.Autostart); return null; }
        catch (Exception ex) { Log.Write("autostart", ex); return "error"; }
    }

    /// <summary>
    /// At startup: keep the Run entry pointing at this exe (it may have been moved), and turn it on for users who had
    /// chosen "start as administrator" in 1.4.x (that version removed the entry in favour of the task).
    /// </summary>
    public static void Repair(AppSettings s)
    {
        try { if (s.Autostart) SetRunKey(true); }
        catch (Exception ex) { Log.Write("autostart repair", ex); }
    }

    // ---------------- the logon task an earlier version may have left ----------------

    internal enum Legacy { None, Ours, NotOurs }

    /// <summary>
    /// Is the \ResourceLens task there, and is it the one ResourceLens 1.4.x created for this account? Read-only
    /// (schtasks /Query /XML). A task of that name that cannot be read, or does not pass <see cref="IsLegacyTask"/>,
    /// is <see cref="Legacy.NotOurs"/>: never removed.
    /// </summary>
    internal static Legacy FindLegacyTask()
    {
        var (code, output) = RunSchtasksOutput($"/Query /TN \"{TaskName}\" /XML");
        if (code != 0)
            return File.Exists(Path.Combine(Environment.SystemDirectory, "Tasks", TaskName)) ? Legacy.NotOurs : Legacy.None;
        return IsLegacyTask(output) ? Legacy.Ours : Legacy.NotOurs;
    }

    /// <summary>The definition has exactly one principal, this account, and exactly one action, which runs a ResourceLens.exe.</summary>
    internal static bool IsLegacyTask(string xml) => PrincipalIsCurrentUser(xml) && RunsResourceLens(xml);

    /// <summary>
    /// The definition names exactly one principal, and it is this process' account (by SID, or by a name that resolves
    /// to that SID). schtasks prints the definition in the console's code page whatever its XML header says, so only
    /// single elements are read, as text.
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
    /// Exactly one action, an Exec whose command is a file named ResourceLens.exe (the folder is not compared: the
    /// console code page may have mangled it, and the app may have been moved since).
    /// </summary>
    internal static bool RunsResourceLens(string xml)
    {
        var actions = Regex.Matches(xml, @"<Actions\b[^>]*>(.*?)</Actions>", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        if (actions.Count != 1) return false;
        string body = actions[0].Groups[1].Value;
        if (Regex.IsMatch(body, @"<(ComHandler|SendEmail|ShowMessage)\b", RegexOptions.CultureInvariant)) return false;
        var execs = Regex.Matches(body, @"<Exec\b[^>]*>(.*?)</Exec>", RegexOptions.Singleline | RegexOptions.CultureInvariant);
        if (execs.Count != 1) return false;
        var cmd = Regex.Match(execs[0].Groups[1].Value, @"<Command>\s*([^<]*?)\s*</Command>", RegexOptions.CultureInvariant);
        if (!cmd.Success) return false;
        string command = cmd.Groups[1].Value.Trim().Trim('"');
        int slash = command.LastIndexOfAny(['\\', '/']);
        return string.Equals(slash >= 0 ? command[(slash + 1)..] : command, "ResourceLens.exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The helper's "autostart.unregister" (elevated; also its dry run). Verified again here, in the process that
    /// acts: no task = nothing to do (0); the legacy task of this account = removed (0, or 20 if schtasks fails);
    /// anything else = refused (13), untouched.
    /// </summary>
    public static int UnregisterLegacyTask(bool dryRun) => FindLegacyTask() switch
    {
        Legacy.None => ElevatedHelper.Ok,
        Legacy.Ours => dryRun || RunSchtasks($"/Delete /TN \"{TaskName}\" /F") == 0 ? ElevatedHelper.Ok : ElevatedHelper.Failed,
        _ => ElevatedHelper.Protected,
    };

    /// <summary>
    /// The user's "remove the old elevated startup task" (the notice, Settings, or uninstalling): one UAC prompt.
    /// Returns null when the task is gone (or was never there), otherwise an error code for the UI.
    /// </summary>
    public static string? RemoveLegacyTask() => FindLegacyTask() switch
    {
        Legacy.None => null,
        Legacy.NotOurs => "not-ours",
        _ => ElevatedClient.Run("autostart.unregister") switch
        {
            ElevatedHelper.Ok => null,
            ElevatedClient.UacCancelled => "uac-cancelled",
            ElevatedHelper.OtherUser => "other-user",
            ElevatedHelper.Protected => "not-ours",
            _ => "task-failed",
        },
    };

    /// <summary>
    /// Uninstalling: the Run entry goes, and so does this account's legacy task (one UAC prompt, part of the uninstall
    /// the user started) — left behind, it would start whatever exe is later put at that path, elevated, at sign-in.
    /// </summary>
    public static void Uninstall()
    {
        try { SetRunKey(false); } catch (Exception ex) { Log.Write("uninstall: autostart", ex); }
        try { if (RemoveLegacyTask() is { } error) Log.Write("uninstall: old logon task not removed (" + error + ")"); }
        catch (Exception ex) { Log.Write("uninstall: old logon task", ex); }
    }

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
