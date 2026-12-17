using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>Owns the collector, the tray icon and (on demand) the dashboard window.</summary>
internal sealed partial class TrayApp : ApplicationContext
{
    readonly NotifyIcon _tray;
    readonly Store _store;
    readonly Collector _collector;
    readonly Control _ui; // marshals collector events to the UI thread
    readonly RegisteredWaitHandle _showWait, _exitWait;
    AppSettings _settings;
    MainForm? _form;

    public Store Store => _store;
    public Collector Collector => _collector;
    public Queries Queries { get; }
    public AppSettings Settings => _settings;

    public static Icon AppIcon { get; } = LoadIcon();

    static Icon LoadIcon()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("app.ico");
        return s is null ? SystemIcons.Application : new Icon(s);
    }

#if DEBUG
    DevServer? _dev;
#endif

    readonly bool _devMode;
    volatile bool _trimDue;
    DateTime _trimAt;

    public TrayApp(EventWaitHandle showEvent, EventWaitHandle exitEvent, bool openWindow, bool devMode = false)
    {
        _devMode = devMode;
        _ui = new Control();
        _ui.CreateControl();

        _settings = AppSettings.Load();
        Store.Damaged += () => _ui.BeginInvoke(() => Restart("database damaged"));
        Native.BecomeBackgroundFriendly();
        if (_settings.EfficiencyMode && !openWindow) Native.SetEfficiencyMode(true);
        StartupTrace.Mark("settings");

        // The icon comes first: opening the history takes a moment on a large file (an integrity check of every page,
        // and once per schema change a backup), and that now happens off this thread. Its menu and clicks are wired
        // up once there is something to open.
        _tray = new NotifyIcon { Icon = AppIcon, Text = "ResourceLens", Visible = true };
        StartupTrace.Mark("tray");
        try { _store = OpenStore(); }
        catch
        {
            _tray.Visible = false;
            _tray.Dispose();
            _ui.Dispose();
            throw;
        }
        StartupTrace.Mark("store");
        Queries = new Queries(_store);
        _collector = new Collector(_store, () => _settings);
        _collector.Updated += OnUpdated;
        _collector.Alert += (title, body) => _ui.BeginInvoke(() => ShowBalloon(title, body));
        _collector.Notice += (title, body) => _ui.BeginInvoke(() => ShowNotice(title, body));
        _collector.Start();
        StartupTrace.Mark("collector");
        _watchdog.Tick += (_, _) => { CheckRecorder(); if (RecordingPause.State(_settings).Paused != _shownPaused) RefreshPause(); };
        _watchdog.Start();

        _tray.DoubleClick += (_, _) => ShowWindow();
        _tray.BalloonTipClicked += (_, _) => BalloonClicked();
        BuildMenu();
        if (RecordingPause.State(_settings).Paused) RefreshPause();

        _showWait = ThreadPool.RegisterWaitForSingleObject(showEvent,
            (_, _) => _ui.BeginInvoke(ShowWindow), null, Timeout.Infinite, false);
        // "ResourceLens.exe --exit" (the installer / uninstaller) asks for a clean shutdown.
        _exitWait = ThreadPool.RegisterWaitForSingleObject(exitEvent,
            (_, _) => _ui.BeginInvoke(ExitApp), null, Timeout.Infinite, true);

        if (Store.LastRepair is { } repair)
            ShowNotice(Ar ? "تم إصلاح سجل البيانات" : "History database repaired",
                Ar ? $"كان ملف السجل تالفاً، فاستُعيد منه {repair.Rows:N0} سجل وحُفظت النسخة التالفة باسم {Path.GetFileName(repair.Backup)}."
                   : $"The history file was damaged: {repair.Rows:N0} rows were recovered and the damaged copy was kept as {Path.GetFileName(repair.Backup)}.");
        else NoticeUpgrade();

        // Register on first run and keep the Run entry pointing at this exe (it may have been moved). Then look, read-only,
        // for the elevated logon task an earlier version may have left: never removed without the user's click.
        if (ManagesAutostart)
            Task.Run(() =>
            {
                Autostart.Repair(_settings);
                CheckLegacyTask();
            });
#if DEBUG
        if (devMode) { _dev = new DevServer(this); _collector.WantDetail = true; }
#endif

        _hotkey = new HotkeyWindow(() => _ui.BeginInvoke(ToggleOverlay), () => _ui.BeginInvoke(ShowWindow));
        UpdateOverlay();
        StartUpdateChecks(); // the optional update notice (off by default; TrayUpdate.cs)
        StartupTrace.Ready();

        if (openWindow) ShowWindow();
    }

    bool Ar => _settings.Language == "ar";

    // Dev-server and test runs (own data folder) leave the installed copy's autostart entry alone.
    internal bool ManagesAutostart => !_devMode && !AppSettings.IsTestDataDir;

    // ---------------- opening the history ----------------

    /// <summary>
    /// Opens the history on a worker thread while this (UI) thread keeps handling messages, so the tray icon is alive
    /// from the first moment. A start that takes more than two seconds says what it is doing.
    /// </summary>
    Store OpenStore()
    {
        var open = Task.Run(() => new Store());
        StartupNotice? notice = null;
        var sw = Stopwatch.StartNew();
        try
        {
            while (!open.IsCompleted)
            {
                Application.DoEvents();
                if (notice is null && sw.ElapsedMilliseconds >= 2000) { notice = new StartupNotice(Ar); notice.Show(); }
                notice?.SetStage(Store.Stage);
                Thread.Sleep(15);
            }
        }
        finally { notice?.Close(); notice?.Dispose(); }
        return open.GetAwaiter().GetResult(); // rethrows what the constructor threw
    }

    /// <summary>A schema change at this start: say where the backup is — or that there is none and nothing was changed.</summary>
    void NoticeUpgrade()
    {
        if (Store.LastUpgrade is not { } up) return;
        if (up.Postponed is { } why)
            ShowNotice(Ar ? "لم يُحدَّث سجل البيانات" : "History file not updated",
                (Ar ? "تعذّر أخذ نسخة احتياطية قبل تحديث ملف السجل، فتُرك كما هو والتسجيل مستمر. ستُعاد المحاولة عند التشغيل التالي. السبب: "
                    : "The history file could not be backed up before updating it, so it was left as it is and recording continues. ResourceLens will try again at the next start. Reason: ")
                + UpgradeReason(why, up.Detail, Ar));
        else if (up.Backup is { } file)
            ShowNotice(Ar ? "تم تحديث سجل البيانات" : "History file updated",
                Ar ? $"حُفظت قبل التحديث نسخة احتياطية باسم {Path.GetFileName(file)} ({up.BackupBytes / 1048576.0:0} MB). يمكن حذفها من الإعدادات ← البيانات."
                   : $"A backup was kept first as {Path.GetFileName(file)} ({up.BackupBytes / 1048576.0:0} MB). You can delete it in Settings > Data.");
    }

    static string UpgradeReason(string reason, string? detail, bool ar) => reason switch
    {
        "no-space" => (ar ? "لا توجد مساحة كافية على القرص" : "not enough free disk space") + (detail is null ? "" : $" ({detail})"),
        "verify-failed" => ar ? "النسخة الاحتياطية لم تجتز فحص السلامة" : "the backup did not pass its integrity check",
        "corrupt" => (ar ? "ملف السجل نفسه تالف، فلا يمكن أخذ نسخة سليمة منه" : "the history file itself is damaged, so no sound copy of it can be taken") + (detail is null ? "" : $" ({detail})"),
        "migrate-failed" => (ar ? "فشل التحديث وأُعيد الملف كما كان" : "the update failed and was rolled back") + (detail is null ? "" : $" ({detail})"),
        _ => (ar ? "تعذّرت كتابة النسخة الاحتياطية في مجلد البيانات" : "the backup could not be written to the data folder") + (detail is null ? "" : $" ({detail})"),
    };

    /// <summary>The app cannot start: the history needs a change it cannot record without, and no backup could be made.</summary>
    public static void ShowUpgradeBlocked(StoreUpgradeException ex)
    {
        bool ar = AppSettings.Load().Language == "ar";
        bool corrupt = ex.Reason == "corrupt";
        string msg = ar
            ? "تعذّر على ResourceLens أخذ نسخة احتياطية من سجل البيانات قبل تحديثه، فلم يُغيَّر الملف ولم يبدأ التسجيل.\n\nالسبب: "
              + UpgradeReason(ex.Reason, ex.Detail, true)
              + (corrupt
                  ? "\n\nيمكنك نقل الملف history.db من مجلد البيانات إلى مكان آخر ليبدأ ResourceLens سجلاً جديداً (ويبقى الملف القديم معك)، ثم شغّله من جديد:\n"
                  : "\n\nوفّر مساحة على القرص أو تحقق من إمكانية الكتابة في مجلد البيانات، ثم شغّل ResourceLens من جديد:\n") + AppSettings.DataDir
            : "ResourceLens could not back up its history before updating it, so the file was left unchanged and recording has not started.\n\nReason: "
              + UpgradeReason(ex.Reason, ex.Detail, false)
              + (corrupt
                  ? "\n\nYou can move history.db out of the data folder so that ResourceLens starts a new history (the old file stays with you), then start ResourceLens again:\n"
                  : "\n\nFree some disk space or check that the data folder is writable, then start ResourceLens again:\n") + AppSettings.DataDir;
        MessageBox.Show(msg, "ResourceLens", MessageBoxButtons.OK, MessageBoxIcon.Warning,
            MessageBoxDefaultButton.Button1, ar ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0);
    }

    // ---------------- recorder watchdog ----------------

    // Recording is the point of the app: if the sampling loop gets stuck (a driver or system call that never
    // returns), note where in errors.log and start a fresh instance instead of silently not recording.
    readonly System.Windows.Forms.Timer _watchdog = new() { Interval = 30_000 };
    readonly long _startedAt = Environment.TickCount64;
    bool _stallLogged;

    void CheckRecorder()
    {
        var (stage, ms) = _collector.Progress;
        if (ms < 120_000) { _stallLogged = false; return; }
        if (!_stallLogged) { _stallLogged = true; Log.Write($"watchdog: recording stuck for {ms / 1000}s at '{stage}'"); }
        // An instance the watchdog started waits 30 minutes before it may do the same (no restart loops).
        bool mayRestart = !Environment.GetCommandLineArgs().Contains("--restarted") || Environment.TickCount64 - _startedAt > 1_800_000;
        if (ms >= 300_000 && mayRestart && !_devMode) RestartRecorder(stage);
    }

    void RestartRecorder(string stage)
    {
        Log.Write($"watchdog: restarting (stuck at '{stage}')");
        try
        {
            // Inherits this process's token: an elevated instance stays elevated without a UAC prompt.
            Process.Start(new ProcessStartInfo(Environment.ProcessPath!, "--background --wait-previous --restarted" + RecordingPause.CarryOverArgument) { UseShellExecute = false });
        }
        catch (Exception ex) { Log.Write("watchdog restart", ex); return; }
        _tray.Visible = false;
        Environment.Exit(0); // a normal shutdown would wait for the stuck thread
    }

    // ---------------- gaming overlay ----------------

    OverlayWindow? _overlay;
    readonly HotkeyWindow _hotkey;

    void UpdateOverlay()
    {
        UpdateBackground(); // live tray icon, card, desktop widget, show-window shortcut (TrayBackground.cs)
        _hotkey.SetEnabled(_settings.OverlayHotkey);
        if (_settings.OverlayEnabled)
        {
            if (_overlay is null || _overlay.IsDisposed) { _overlay = new OverlayWindow(_settings); _overlay.Show(); }
            else _overlay.Apply(_settings);
        }
        else if (_overlay is not null) { _overlay.Close(); _overlay.Dispose(); _overlay = null; }
        BuildMenu();
    }

    /// <summary>Ctrl+Shift+O and the tray menu: show / hide the overlay (remembered in settings).</summary>
    public void ToggleOverlay()
    {
        var next = _settings.Clone();
        next.OverlayEnabled = !next.OverlayEnabled;
        ApplySettings(next);
        _form?.PushSettings(_settings);
    }

    void BuildMenu()
    {
        var menu = new ContextMenuStrip { RightToLeft = Ar ? RightToLeft.Yes : RightToLeft.No, ShowImageMargin = true };
        menu.Items.Add(Ar ? "فتح لوحة المراقبة" : "Open dashboard", null, (_, _) => ShowWindow());
        var ov = new ToolStripMenuItem(Ar ? "الشاشة العائمة (Ctrl+Shift+O)" : "Gaming overlay (Ctrl+Shift+O)") { Checked = _settings.OverlayEnabled };
        ov.Click += (_, _) => ToggleOverlay();
        menu.Items.Add(ov);
        menu.Items.Add(WidgetMenuItem());
        menu.Items.Add(new ToolStripSeparator());
        var pause = RecordingPause.State(_settings);
        if (pause.Paused)
        {
            menu.Items.Add(new ToolStripMenuItem(PauseText(pause)) { Enabled = false });
            menu.Items.Add(Ar ? "استئناف التسجيل الآن" : "Resume recording now", null, (_, _) => SetPause("resume"));
        }
        else
        {
            var p = new ToolStripMenuItem(Ar ? "إيقاف التسجيل مؤقتاً" : "Pause recording");
            p.DropDownItems.Add(Ar ? "15 دقيقة" : "15 minutes", null, (_, _) => SetPause("15m"));
            p.DropDownItems.Add(Ar ? "ساعة واحدة" : "1 hour", null, (_, _) => SetPause("1h"));
            p.DropDownItems.Add(Ar ? "حتى إعادة تشغيل ResourceLens" : "Until ResourceLens restarts", null, (_, _) => SetPause("restart"));
            p.DropDownItems.Add(Ar ? "حتى أستأنفه بنفسي" : "Until I resume it", null, (_, _) => SetPause("manual"));
            menu.Items.Add(p);
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Ar ? "خروج (إيقاف التسجيل)" : "Exit (stop recording)", null, (_, _) => ExitApp());
        _tray.ContextMenuStrip?.Dispose();
        _tray.ContextMenuStrip = menu;
    }

    // ---------------- pausing the recording ----------------

    bool _shownPaused;
    static Icon? _pausedIcon;

    string PauseText(PauseState p) => p.Mode switch
    {
        "timed" => (Ar ? "التسجيل متوقف حتى " : "Recording paused until ") + DateTimeOffset.FromUnixTimeMilliseconds(p.Until ?? 0).LocalDateTime.ToString("HH:mm"),
        "restart" => Ar ? "التسجيل متوقف حتى إعادة التشغيل" : "Recording paused until restart",
        _ => Ar ? "التسجيل متوقف حتى تستأنفه" : "Recording paused until you resume it",
    };

    public PauseState PauseState => RecordingPause.State(_settings);

    /// <summary>
    /// Tray menu and dashboard: "15m", "1h", "restart", "manual" or "resume". Returns the new state, or null for an
    /// unknown mode. Safe from any thread.
    /// </summary>
    public PauseState? SetPause(string mode)
    {
        if (_ui.InvokeRequired) return (PauseState?)_ui.Invoke(() => SetPause(mode));
        var next = _settings.Clone();
        if (!RecordingPause.Apply(next, mode)) return null;
        ApplySettings(next); // saved: a timed or manual pause survives a restart; also wakes the recorder
        RefreshPause();
        return PauseState;
    }

    /// <summary>Tray icon, tooltip, menu and the open dashboard follow the pause state (UI thread).</summary>
    void RefreshPause()
    {
        var p = PauseState;
        _shownPaused = p.Paused;
        RefreshBackgroundPause(p.Paused);
        if (p.Paused) SetTrayText(Tip("ResourceLens — " + PauseText(p)));
        BuildMenu();
        _form?.PushPause(p);
    }

    static string Tip(string text) => text.Length > 127 ? text[..127] : text;

    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);

    /// <summary>The app icon with an amber "pause" badge in its corner.</summary>
    static Icon MakePausedIcon()
    {
        using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var baseIcon = new Icon(AppIcon, 32, 32)) g.DrawIcon(baseIcon, new Rectangle(0, 0, 32, 32));
            using var amber = new SolidBrush(Color.FromArgb(245, 158, 11));
            g.FillEllipse(amber, 12, 12, 20, 20);
            g.FillRectangle(Brushes.White, 18, 17, 3, 10);
            g.FillRectangle(Brushes.White, 23, 17, 3, 10);
        }
        IntPtr h = bmp.GetHicon();
        try { using var wrapped = Icon.FromHandle(h); return (Icon)wrapped.Clone(); }
        finally { DestroyIcon(h); }
    }

    // ---------------- ACPI thermal zone: one-time notice ----------------

    // The ACPI thermal zone used to be read on every PC; it is now off by default where there is a battery. On a PC
    // where it was the only CPU temperature, the reading silently disappears with the upgrade: say so once, with a
    // way back. Decided from what the sensors answer during the first minutes (slow sources get their time).
    bool _acpiSettled;
    int _acpiReadings;

    void CheckAcpiNotice(LiveSnapshot s)
    {
        if (_acpiSettled) return;
        var set = _settings;
        if (set.AcpiNotice != 0) { _acpiSettled = true; return; }
        // Only "automatic" on a PC with a battery switched the source off without being asked.
        if (set.AcpiThermal is not null || !Native.HasBattery()) { SettleAcpiNotice(2); return; }
        if (!set.TrackSensors || s.Sensors is null) return; // nothing to judge by (yet)
        if (s.Sensors.CpuTemp is not null) { SettleAcpiNotice(2); return; } // another source answers
        if (Environment.TickCount64 - _startedAt < 180_000 || ++_acpiReadings < 12) return;
        bool had = false;
        try
        {
            using var c = _store.OpenReader();
            using var q = c.CreateCommand();
            q.CommandText = "SELECT EXISTS(SELECT 1 FROM sys WHERE cpu_temp IS NOT NULL)";
            had = Convert.ToInt64(q.ExecuteScalar()) != 0;
        }
        catch (Exception ex) { Log.Write("acpi notice", ex); return; }
        SettleAcpiNotice(had ? 1 : 2);
    }

    void SettleAcpiNotice(int state)
    {
        _acpiSettled = true;
        _ui.BeginInvoke(() =>
        {
            if (_settings.AcpiNotice != 0) return;
            var next = _settings.Clone();
            next.AcpiNotice = state;
            ApplySettings(next);
            if (state != 1) return;
            Log.Write("sensors: the ACPI thermal zone is off by default on this battery-powered PC and no other CPU temperature source answers; notice shown");
            ShowNotice(Ar ? "حرارة المعالج لم تعد تُقرأ" : "CPU temperature is no longer read",
                Ar ? "قراءة منطقة ACPI الحرارية أصبحت مغلقة افتراضياً على الأجهزة التي فيها بطارية، وكانت المصدر الوحيد لحرارة المعالج هنا. افتح ResourceLens لإعادة تفعيلها إن أردت."
                   : "Reading the ACPI thermal zone is now off by default on PCs with a battery, and it was the only CPU temperature source here. Open ResourceLens to turn it back on if you want it.");
            _form?.PushAcpiNotice();
        });
    }

    // ---------------- the elevated logon task 1.4.x may have left ----------------

    /// <summary>What the last read-only look found (None until it has run).</summary>
    internal Autostart.Legacy LegacyTask { get; private set; } = Autostart.Legacy.None;

    /// <summary>
    /// Looks for the task (read-only). Found for the first time: one tray notice, and the dialog when the window is
    /// open (now or later). Gone: the notice is settled. Never removes anything.
    /// </summary>
    void CheckLegacyTask()
    {
        Autostart.Legacy found;
        try { found = Autostart.FindLegacyTask(); }
        catch (Exception ex) { Log.Write("autostart: old logon task", ex); return; }
        LegacyTask = found;
        if (found == Autostart.Legacy.NotOurs)
            Log.Write("autostart: a logon task named ResourceLens exists but is not this account's 1.4.x task (or cannot be read); left alone");
        _ui.BeginInvoke(() =>
        {
            int state = _settings.LegacyTaskNotice;
            if (found != Autostart.Legacy.Ours) { if (state == 1) SettleLegacyTaskNotice(2); return; }
            if (state != 0) { if (state == 1) _form?.PushLegacyTaskNotice(); return; }
            SettleLegacyTaskNotice(1);
            Log.Write("autostart: the elevated logon task of an earlier version is still registered; notice shown");
            ShowNotice(Ar ? "مهمة بدء قديمة بصلاحيات المسؤول" : "Old administrator start-up task",
                Ar ? "ما زالت مهمة أنشأها إصدار سابق تشغّل ResourceLens بصلاحيات المسؤول عند كل تسجيل دخول. افتح ResourceLens لإزالتها."
                   : "A task created by an earlier version still starts ResourceLens with administrator rights at every sign-in. Open ResourceLens to remove it.");
            _form?.PushLegacyTaskNotice();
        });
    }

    void SettleLegacyTaskNotice(int state)
    {
        if (_ui.InvokeRequired) { _ui.Invoke(() => SettleLegacyTaskNotice(state)); return; }
        if (_settings.LegacyTaskNotice == state) return;
        var next = _settings.Clone();
        next.LegacyTaskNotice = state;
        ApplySettings(next);
    }

    /// <summary>The notice or Settings: "remove the old elevated startup task" (the user's click: one UAC prompt).</summary>
    public string? RemoveLegacyTask()
    {
        string? error = Autostart.RemoveLegacyTask();
        LegacyTask = Autostart.FindLegacyTask();
        SettleLegacyTaskNotice(2);
        return error;
    }

    /// <summary>The notice's "not now": it is not shown again; Settings keeps offering the removal.</summary>
    public void DismissLegacyTaskNotice() => SettleLegacyTaskNotice(2);

    /// <summary>The dashboard's answer to the notice: turn the ACPI reading back on, or leave it off. Either way it is settled.</summary>
    public void AnswerAcpiNotice(bool enable)
    {
        if (_ui.InvokeRequired) { _ui.Invoke(() => AnswerAcpiNotice(enable)); return; }
        var next = _settings.Clone();
        if (enable) next.AcpiThermal = true;
        next.AcpiNotice = 2;
        ApplySettings(next);
        _form?.PushSettings(_settings);
    }

    void OnUpdated(LiveSnapshot s)
    {
        string tip = $"ResourceLens\nCPU {s.Cpu ?? 0:0}%   RAM {s.MemUsed * 100.0 / Math.Max(1, s.MemTotal):0}%   GPU {s.Gpu ?? 0:0}%";
        if (s.Sensors is { } sn && (sn.CpuTemp is not null || sn.GpuTemp is not null))
            tip += $"\nCPU {sn.CpuTemp:0}°C   GPU {sn.GpuTemp:0}°C";
        var pause = s.Paused ? PauseState : null;
        if (pause is { Paused: true }) tip = "ResourceLens — " + PauseText(pause) + tip["ResourceLens".Length..];
        bool pauseChanged = s.Paused != _shownPaused;
        _ui.BeginInvoke(() =>
        {
            if (pauseChanged && PauseState.Paused != _shownPaused) RefreshPause();
            BackgroundUpdate(s, Tip(tip));
            _form?.PushLive(s);
        });
        CheckAcpiNotice(s);
        if (_trimDue && DateTime.UtcNow >= _trimAt) { _trimDue = false; Native.TrimWorkingSet(); }
    }

    void ShowBalloon(string title, string body)
    {
        _balloonAction = null;
        _tray.BalloonTipTitle = (Ar ? "استهلاك مرتفع: " : "High usage: ") + title;
        _tray.BalloonTipText = body;
        _tray.BalloonTipIcon = ToolTipIcon.Warning;
        _tray.ShowBalloonTip(8000);
    }

    void ShowNotice(string title, string body)
    {
        _balloonAction = null;
        _tray.BalloonTipTitle = title;
        _tray.BalloonTipText = body.Length > 250 ? body[..250] + "…" : body;
        _tray.BalloonTipIcon = ToolTipIcon.Info;
        _tray.ShowBalloonTip(10000);
    }

    /// <summary>Starts a fresh instance that takes over once this one has closed the database, then exits.</summary>
    void Restart(string why)
    {
        if (_devMode) return;
        Log.Write($"restarting ({why})");
        string args = (_form is null ? "--background " : "") + "--wait-previous" + RecordingPause.CarryOverArgument;
        try { Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = false }); }
        catch (Exception ex) { Log.Write("restart", ex); return; }
        ExitApp();
    }

    public void ShowWindow()
    {
        if (_form is null || _form.IsDisposed)
        {
            _collector.WantDetail = true;
            Native.SetEfficiencyMode(false);
            _form = new MainForm(this);
            // Closing the window frees the browser engine's memory; recording continues in the tray.
            _form.FormClosed += (_, _) =>
            {
                _form = null;
                _collector.WantDetail = false;
                if (_settings.EfficiencyMode) Native.SetEfficiencyMode(true);
                GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                // Give WebView2 a moment to unload, then return the freed pages to Windows.
                _trimAt = DateTime.UtcNow.AddSeconds(10);
                _trimDue = true;
            };
            _form.Show();
        }
        if (_form.WindowState == FormWindowState.Minimized) _form.WindowState = FormWindowState.Normal;
        _form.Activate();
        _form.BringToFront();
    }

    /// <summary>Saves and applies settings. Autostart is the Run entry only: nothing here asks for administrator rights.</summary>
    public string? ApplySettings(AppSettings next)
    {
        var prev = _settings;
        next.Save();
        _settings = next;
        string? autostartError = null;
        if (ManagesAutostart && (prev.Autostart != next.Autostart || (next.Autostart && !Autostart.RunKeyEnabled())))
            autostartError = Autostart.Apply(next);
        // windows / menus must be touched on the UI thread (the dev server calls in from a worker thread)
        if (_ui.InvokeRequired) _ui.Invoke(UpdateOverlay); else UpdateOverlay();
        if (_form is null) Native.SetEfficiencyMode(next.EfficiencyMode);
        _collector.Poke();
        return autostartError;
    }

    public void ExitApp()
    {
        _form?.Close();
        _tray.Visible = false;
        ExitThread();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _showWait.Unregister(null);
            _exitWait.Unregister(null);
            _watchdog.Dispose();
            _updateTimer?.Dispose();
            _overlay?.Dispose();
            _hotkey.Dispose();
            DisposeBackground();
#if DEBUG
            _dev?.Dispose();
#endif
            _collector.Dispose();
            _store.Dispose();
            _tray.Dispose();
            _ui.Dispose();
        }
        base.Dispose(disposing);
    }
}

/// <summary>Shown when opening the history takes more than a moment (backup before a schema change, repair, a huge file).</summary>
internal sealed class StartupNotice : Form
{
    readonly Label _label;
    readonly bool _ar;

    public StartupNotice(bool ar)
    {
        _ar = ar;
        Text = "ResourceLens";
        Icon = TrayApp.AppIcon;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        ControlBox = false;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.CenterScreen;
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(460, 110);
        RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No;
        RightToLeftLayout = ar;
        _label = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, Padding = new Padding(18), Font = new Font("Segoe UI", 10f) };
        Controls.Add(_label);
        SetStage("");
    }

    // It reports progress; it must not take the keyboard from whatever the user is doing.
    protected override bool ShowWithoutActivation => true;

    public void SetStage(string stage)
    {
        string text = stage switch
        {
            "backup" => _ar ? "يأخذ ResourceLens نسخة احتياطية من سجل البيانات قبل تحديثه…\nيحدث هذا مرة واحدة بعد التحديث."
                            : "ResourceLens is backing up its history before updating it…\nThis happens once after an update.",
            "migrate" => _ar ? "جارٍ تحديث سجل البيانات…" : "Updating the history…",
            "compact" => _ar ? "جارٍ ضغط سجل البيانات…" : "Compacting the history…",
            "repair" => _ar ? "جارٍ استعادة سجل البيانات من ملف تالف…" : "Recovering the history from a damaged file…",
            _ => _ar ? "جارٍ فحص سجل البيانات…" : "Checking the history…",
        };
        if (_label.Text != text) { _label.Text = text; _label.Update(); }
    }
}
