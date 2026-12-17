using System.Text.Json;

namespace ResourceLens;

/// <summary>Data methods shared by the WebView2 bridge and the debug dev server.</summary>
internal sealed class Api(TrayApp app)
{
    static long L(JsonElement p, string name) => p.GetProperty(name).GetInt64();
    static int I(JsonElement p, string name, int def) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) ? v.GetInt32() : def;

    public object? Query(string method, JsonElement p) => method switch
    {
        "init" => new
        {
            settings = app.Settings,
            version = Application.ProductVersion.Split('+')[0],
            isAdmin = Native.IsUserAnAdmin(),
            boot = app.Collector.BootTime,
            dataDir = AppSettings.DataDir,
            dbSize = app.Store.FileSize(),
            exePath = Environment.ProcessPath,
            networkStatus = app.Collector.NetworkStatus,
            autostartRunKey = Autostart.RunKeyEnabled(),
            live = app.Collector.Latest,
            ranges = app.Queries.Boots(),
            sensorSources = app.Collector.SensorSources,
            cpuName = HardwareInfo.Cpu().Name,
            gpuName = string.Join(", ", HardwareInfo.Gpus().Select(g => g.Name)),
            pause = app.PauseState,
            hasBattery = Native.HasBattery(),
            acpiNotice = app.Settings.AcpiNotice == 1,
            legacyTaskNotice = app.ManagesAutostart && app.Settings.LegacyTaskNotice == 1,
        },
        // ---- pause, privacy, backups ----
        "pauseState" => app.PauseState,
        "pauseSet" => PauseSet(S(p, "mode", "")),
        "acpiNoticeAnswer" => AcpiNoticeAnswer(p.ValueKind == JsonValueKind.Object && p.TryGetProperty("enable", out var ae) && ae.ValueKind == JsonValueKind.True),
        "knownApps" => KnownApps(),
        "backupInfo" => BackupInfo(),
        "backupDelete" => new { ok = Store.DeleteBackup(AppSettings.DataDir, S(p, "file", "")), backups = BackupInfo() },
        "legacyTask" => LegacyTask(),
        "legacyTaskRemove" => LegacyTaskRemove(),
        "legacyTaskDismiss" => LegacyTaskDismiss(),
        // ---- phase 4: the "show the window" shortcut (the spec is parsed strictly: HotkeySpec) ----
        "hotkeyStatus" => app.HotkeyStatus(),
        "hotkeyCheck" => new { state = app.HotkeyCheck(S(p, "spec", "")) },
        "live" => app.Collector.Latest,
        "ranges" => app.Queries.Boots(),
        "summary" => app.Queries.Summary(L(p, "from"), L(p, "to")),
        "system" => app.Queries.SystemSeries(L(p, "from"), L(p, "to"), I(p, "points", 900)),
        "processes" => app.Queries.TopProcesses(L(p, "from"), L(p, "to"), I(p, "limit", 200)),
        "process" => app.Queries.ProcessSeries(L(p, "nid"), L(p, "from"), L(p, "to"), I(p, "points", 600)),
        "insights" => app.Queries.Insights(L(p, "from"), L(p, "to"), app.Settings.AlertMemoryPercent),
        "dbInfo" => new { dbSize = app.Store.FileSize() },
        "moments" => app.Queries.Moments(S(p, "metric", "cpu"), L(p, "from"), L(p, "to"), S(p, "order", "top"),
            I(p, "offset", 0), I(p, "limit", 100), p.TryGetProperty("min", out var mn) && mn.ValueKind == JsonValueKind.Number ? mn.GetDouble() : null),
        "moment" => app.Queries.Moment(L(p, "t"), I(p, "span", 1), S(p, "metric", "cpu")),
        "appInstances" => app.Queries.AppInstances(L(p, "nid"), L(p, "from"), L(p, "to")),
        "appStack" => app.Queries.AppStack(L(p, "nid"), L(p, "from"), L(p, "to"), I(p, "points", 300), S(p, "metric", "mem")),
        "instance" => app.Queries.InstanceSeries(L(p, "iid"), L(p, "from"), L(p, "to"), I(p, "points", 500)),
        "events" => app.Queries.Events(L(p, "from"), L(p, "to")),
        // ---- Task Manager features ----
        "perf" => Perf().Snapshot(),
        "kill" => ProcessControl.Kill(I(p, "pid", 0), p.TryGetProperty("tree", out var tr) && tr.GetBoolean()),
        "killApp" => ProcessControl.KillApp(S(p, "name", "")),
        "priority" => ProcessControl.SetPriority(I(p, "pid", 0), S(p, "level", "normal")),
        "efficiency" => ProcessControl.SetEfficiency(I(p, "pid", 0), p.TryGetProperty("on", out var on) && on.GetBoolean()),
        "startupList" => StartupApps.List(),
        "startupSet" => StartupApps.SetEnabled(S(p, "id", ""), p.TryGetProperty("enabled", out var en) && en.GetBoolean()),
        "services" => ServicesInfo.List(),
        "serviceControl" => ServicesInfo.Control(S(p, "name", ""), S(p, "action", "")),
        "searchOnline" => Do(() => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(
            "https://www.bing.com/search?q=" + Uri.EscapeDataString(S(p, "q", ""))) { UseShellExecute = true })),
#if DEBUG
        // test hooks: write exports to a given path without a dialog
        "exportJsonTo" => ExportJson(S(p, "path", ""), L(p, "from"), L(p, "to"), S(p, "level", "summary") == "full", p.TryGetProperty("titles", out var tt) && tt.GetBoolean()),
        "exportCsvTo" => Do(() => app.Queries.ExportCsv(L(p, "from"), L(p, "to"), S(p, "path", ""), S(p, "kind", "system") == "processes")),
#endif
        "exportEstimate" => new Exporter(app.Store, app.Queries, app.Settings).Estimate(L(p, "from"), L(p, "to"), p.TryGetProperty("titles", out var et) && et.GetBoolean()),
        "clearData" => Clear(),
        "saveSettings" => SaveSettings(p),
        // ---- phase 8: the optional update notice (UpdateChecker.cs). No parameter names an address: the page can only open what a check found.
        "updateState" => UpdateState(false),
        "updateCheckNow" => UpdateState(true),
        "updateOpen" => new { ok = app.Updates.Last is { Status: UpdateStatus.Newer } r && UpdateChecker.OpenReleasePage(r.Url) },
        _ => Features.Query(method, p), // add-on modules (network, rules, counters)
    };

    object Clear() { app.Store.ClearAll(); return true; }

    /// <summary>
    /// What the update notice knows. <paramref name="check"/> asks GitHub once (only if the switch is on and the last attempt is not
    /// within <see cref="UpdateChecker.ManualGapMs"/>); this runs off the UI thread and waits for the short, time-limited request.
    /// </summary>
    object UpdateState(bool check)
    {
        var s = app.Settings;
        var u = app.Updates;
        var r = check ? u.RunAsync(true).GetAwaiter().GetResult() : u.Last;
        var status = !s.UpdateCheck ? "off" : r is null || r.Status == UpdateStatus.Off ? "none" : r.Status.ToString().ToLowerInvariant();
        return new { enabled = s.UpdateCheck, lastCheck = s.UpdateLastCheck, busy = u.Busy, status, version = r?.Version ?? "", current = UpdateChecker.Current.ToString(3) };
    }

    // One shared 1-second sampler for the Performance page; dropped a minute after the page stops asking.
    static PerfMonitor? _perf;
    static readonly object PerfGate = new();
    static readonly System.Threading.Timer PerfReaper = new(_ =>
    {
        lock (PerfGate)
        {
            if (_perf is not null && (DateTime.UtcNow - _perf.LastUsed).TotalSeconds > 60) { _perf.Dispose(); _perf = null; }
        }
    }, null, 30_000, 30_000);

    static PerfMonitor Perf()
    {
        lock (PerfGate) return _perf ??= new PerfMonitor();
    }
    static object Do(Action a) { a(); return true; }
    static string S(JsonElement p, string name, string def) =>
        p.ValueKind == JsonValueKind.Object && p.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : def;

    public object ExportJson(string path, long from, long to, bool full, bool titles)
    {
        new Exporter(app.Store, app.Queries, app.Settings).Write(path, from, to, full, titles);
        return new { path, size = new FileInfo(path).Length };
    }

    /// <summary>"15m", "1h", "restart", "manual" or "resume"; anything else is refused.</summary>
    object PauseSet(string mode)
    {
        if (app.SetPause(mode) is { } state) return new { ok = true, pause = state };
        return new { ok = false, error = "invalid" };
    }

    object AcpiNoticeAnswer(bool enable)
    {
        app.AnswerAcpiNotice(enable);
        return new { settings = app.Settings };
    }

    // ---- the elevated logon task 1.4.x may have left. Test runs on their own data folder never look at, or touch,
    //      the installed copy's task. ----

    /// <summary>Is this account's 1.4.x logon task there? (Read-only.)</summary>
    object LegacyTask() => new { exists = app.ManagesAutostart && Autostart.FindLegacyTask() == Autostart.Legacy.Ours };

    /// <summary>The user's "remove the old elevated startup task": one UAC prompt.</summary>
    object LegacyTaskRemove()
    {
        if (!app.ManagesAutostart) return new { ok = false, error = "not-managed", exists = false };
        string? error = app.RemoveLegacyTask();
        return new { ok = error is null, error, exists = app.LegacyTask == Autostart.Legacy.Ours };
    }

    object LegacyTaskDismiss()
    {
        if (app.ManagesAutostart) app.DismissLegacyTaskNotice();
        return new { ok = true };
    }

    /// <summary>The kept schema backups (newest first) and how many are kept.</summary>
    static object BackupInfo() => new
    {
        keep = Store.KeepBackups,
        files = Store.Backups(AppSettings.DataDir).Select(b => new { file = b.File, size = b.Size, version = b.Version, stamp = b.Stamp }).ToList(),
    };

    /// <summary>Applications that have had a window: suggestions for the list of apps whose titles are never recorded.</summary>
    object KnownApps()
    {
        var list = new List<object>();
        using var c = app.Store.OpenReader();
        using var q = c.CreateCommand();
        q.CommandText = "SELECT name, descr FROM names WHERE id IN (SELECT nid FROM inst WHERE title IS NOT NULL) ORDER BY name COLLATE NOCASE LIMIT 500";
        using var r = q.ExecuteReader();
        while (r.Read()) list.Add(new { name = r.GetString(0), descr = r.IsDBNull(1) ? null : r.GetString(1) });
        return list;
    }

    public object SaveSettings(JsonElement p)
    {
        var next = AppSettings.FromJson(p.GetProperty("settings"));
        // Owned by the app, not by the settings page: a page holding an older copy of the settings must not resume a
        // paused recording, extend a pause, or reopen the one-time notice.
        var now = app.Settings;
        next.PausedUntil = now.PausedUntil;
        next.AcpiNotice = now.AcpiNotice;
        next.LegacyTaskNotice = now.LegacyTaskNotice;
        next.KeepAppOwned(now); // the widget's remembered positions
        next.KeepUpdateOwned(now); // when the last update check ran, and which release was announced
        string? autostartError = app.ApplySettings(next);
        return new { settings = app.Settings, autostartError, autostartRunKey = Autostart.RunKeyEnabled(), hotkey = app.HotkeyStatus() };
    }
}
