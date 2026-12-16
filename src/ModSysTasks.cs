using System.Reflection;
using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>
/// Scheduled tasks outside Windows' own <c>\Microsoft\</c> folder, read-only (changing them is left to Task Scheduler).
///
/// Read through the Task Scheduler's scripting interface (COM "Schedule.Service") by late binding: IDispatch calls via
/// <see cref="Type.InvokeMember"/>, the same mechanism <see cref="StartupApps"/> uses for shortcuts. That needs no new
/// package and no generated interop types, works in the trimmed build because the project keeps built-in COM interop
/// (BuiltInComInteropSupport), and avoids parsing schtasks output (its text and dates follow the display language).
/// The \Microsoft folder tree is not even entered. Tasks the user may not read (other accounts', some system ones)
/// are simply not returned by Windows; the page says so.
/// </summary>
internal static class ModSysTasks
{
    const int MaxTasks = 1000, MaxFolders = 400;
    const BindingFlags Get = BindingFlags.GetProperty, Call = BindingFlags.InvokeMethod;

    static object? Invoke(object o, string name, BindingFlags how, params object?[] args) =>
        o.GetType().InvokeMember(name, how, null, o, args);

    static void Release(object? o)
    {
        if (o is not null && Marshal.IsComObject(o)) try { Marshal.FinalReleaseComObject(o); } catch { }
    }

    /// <summary>The tasks, or an error code ("unavailable") when the Task Scheduler cannot be asked.</summary>
    public static object List()
    {
        var tasks = new List<object>();
        object? service = null;
        try
        {
            var type = Type.GetTypeFromProgID("Schedule.Service");
            if (type is null) return new { ok = false, error = "unavailable", tasks };
            service = Activator.CreateInstance(type)!;
            Invoke(service, "Connect", Call);
            object root = Invoke(service, "GetFolder", Call, "\\")!;
            int folders = 0;
            Walk(root, tasks, ref folders);
            return new { ok = true, tasks, truncated = tasks.Count >= MaxTasks || folders >= MaxFolders };
        }
        catch (Exception ex)
        {
            Log.Write("scheduled tasks", ex);
            return new { ok = false, error = "unavailable", tasks };
        }
        finally { Release(service); }
    }

    static void Walk(object folder, List<object> tasks, ref int folders)
    {
        try
        {
            if (++folders > MaxFolders) return;
            object col = Invoke(folder, "GetTasks", Call, 1 /* TASK_ENUM_HIDDEN */)!;
            try
            {
                int n = Convert.ToInt32(Invoke(col, "Count", Get));
                for (int i = 1; i <= n && tasks.Count < MaxTasks; i++)
                {
                    object task = Invoke(col, "Item", Get, i)!;
                    try { tasks.Add(Describe(task)); }
                    catch (Exception ex) { Log.Write("scheduled task", ex); }
                    finally { Release(task); }
                }
            }
            finally { Release(col); }

            object subs = Invoke(folder, "GetFolders", Call, 0)!;
            try
            {
                int n = Convert.ToInt32(Invoke(subs, "Count", Get));
                for (int i = 1; i <= n; i++)
                {
                    object sub = Invoke(subs, "Item", Get, i)!;
                    try
                    {
                        string path = Invoke(sub, "Path", Get) as string ?? "";
                        // Windows' own tasks: not listed, not even walked
                        if (path.Equals(@"\Microsoft", StringComparison.OrdinalIgnoreCase) || path.StartsWith(@"\Microsoft\", StringComparison.OrdinalIgnoreCase)) continue;
                        Walk(sub, tasks, ref folders);
                    }
                    finally { Release(sub); }
                }
            }
            finally { Release(subs); }
        }
        finally { Release(folder); }
    }

    static long? Time(object? v) => v is DateTime d && d.Year > 1900 ? new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Local)).ToUnixTimeMilliseconds() : null;

    static readonly Dictionary<int, string> TriggerKinds = new()
    {
        [0] = "event", [1] = "time", [2] = "daily", [3] = "weekly", [4] = "monthly", [5] = "monthly", [6] = "idle",
        [7] = "registration", [8] = "boot", [9] = "logon", [11] = "session",
    };

    static object Describe(object task)
    {
        string name = Invoke(task, "Name", Get) as string ?? "";
        string path = Invoke(task, "Path", Get) as string ?? "";
        int state = Convert.ToInt32(Invoke(task, "State", Get));
        bool enabled = Convert.ToBoolean(Invoke(task, "Enabled", Get));
        long? last = null, next = null;
        int? result = null;
        try { last = Time(Invoke(task, "LastRunTime", Get)); } catch { }
        try { next = Time(Invoke(task, "NextRunTime", Get)); } catch { }
        try { result = Convert.ToInt32(Invoke(task, "LastTaskResult", Get)); } catch { }

        var triggers = new List<string>();
        string? exe = null, command = null, author = null;
        object? def = null;
        try
        {
            def = Invoke(task, "Definition", Get);
            if (def is not null)
            {
                object? info = Invoke(def, "RegistrationInfo", Get);
                try { author = info is null ? null : Invoke(info, "Author", Get) as string; } finally { Release(info); }
                object? trig = Invoke(def, "Triggers", Get);
                try
                {
                    int n = trig is null ? 0 : Convert.ToInt32(Invoke(trig, "Count", Get));
                    for (int i = 1; i <= n && i <= 10; i++)
                    {
                        object t = Invoke(trig!, "Item", Get, i)!;
                        try
                        {
                            int kind = Convert.ToInt32(Invoke(t, "Type", Get));
                            string k = TriggerKinds.GetValueOrDefault(kind, "other");
                            if (!triggers.Contains(k)) triggers.Add(k);
                        }
                        finally { Release(t); }
                    }
                }
                finally { Release(trig); }
                object? acts = Invoke(def, "Actions", Get);
                try
                {
                    int n = acts is null ? 0 : Convert.ToInt32(Invoke(acts, "Count", Get));
                    for (int i = 1; i <= n && exe is null; i++)
                    {
                        object a = Invoke(acts!, "Item", Get, i)!;
                        try
                        {
                            if (Convert.ToInt32(Invoke(a, "Type", Get)) != 0 /* TASK_ACTION_EXEC */) { command ??= "com"; continue; }
                            exe = Invoke(a, "Path", Get) as string;
                            string args = Invoke(a, "Arguments", Get) as string ?? "";
                            command = ProcessDetails.Redact(args.Length > 0 ? $"{exe} {args}" : exe ?? "");
                        }
                        finally { Release(a); }
                    }
                }
                finally { Release(acts); }
            }
        }
        catch { /* a definition this account may not read: the task is still listed */ }
        finally { Release(def); }

        string folder = path.Length > name.Length ? path[..^name.Length] : "\\";
        string? full = exe is null ? null : Environment.ExpandEnvironmentVariables(exe.Trim('"'));
        return new
        {
            name, folder, enabled,
            state = state switch { 1 => "disabled", 2 => "queued", 3 => "ready", 4 => "running", _ => "unknown" },
            lastRun = last, nextRun = next, lastResult = result, triggers, command, author,
            path = full is not null && Path.IsPathFullyQualified(full) ? full : null,
        };
    }
}
