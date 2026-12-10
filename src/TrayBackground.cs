namespace ResourceLens;

/// <summary>
/// Phase 4 of <see cref="TrayApp"/>: the live tray icon, the hover card, the desktop widget and the "show the window"
/// shortcut. Everything here runs on the UI thread; <see cref="UpdateBackground"/> is the one place that makes the
/// running state match the settings.
/// </summary>
internal sealed partial class TrayApp
{
    TrayIconManager? _liveIcon;
    TrayCard? _card;
    WidgetWindow? _widget;
    LiveSnapshot? _lastSnap;
    bool _trayWired;

    T OnUi<T>(Func<T> f) => _ui.InvokeRequired ? (T)_ui.Invoke(f)! : f();

    /// <summary>Makes the icon, card, widget and shortcut match the settings (start-up and every save).</summary>
    void UpdateBackground()
    {
        var s = _settings;

        if (!_trayWired)
        {
            _trayWired = true;
            _tray.MouseMove += (_, _) => { if (_settings.TrayCard) CardHover(); };
            _tray.MouseDown += (_, _) => _card?.HideCard();
        }

        if (s.LiveTrayIcon) { _liveIcon ??= new TrayIconManager(_tray); ShowLiveIcon(); }
        else if (_liveIcon is { Active: true }) _liveIcon.Release(PauseState.Paused ? _pausedIcon ??= MakePausedIcon() : AppIcon);

        // The card replaces the system tooltip while it is on (two pop-ups for one hover would overlap).
        if (!s.TrayCard) _card?.HideCard();
        SetTrayText(_lastTip ?? "ResourceLens");

        if (s.WidgetEnabled)
        {
            try
            {
                if (_widget is null || _widget.IsDisposed)
                {
                    _widget = new WidgetWindow(s, WidgetCommand, SaveWidgetPosition);
                    _widget.SetPaused(PauseState.Paused);
                    _widget.Show();
                }
                else _widget.Apply(s);
            }
            catch (Exception ex) // a panel that cannot be made must never stop settings from being applied
            {
                Log.Write("desktop widget", ex);
                _widget?.Dispose();
                _widget = null;
            }
        }
        else if (_widget is not null) { _widget.Close(); _widget.Dispose(); _widget = null; }

        _hotkey.SetShow(s.ShowHotkey);
    }

    string? _lastTip;

    void SetTrayText(string text)
    {
        _lastTip = text;
        _tray.Text = _settings.TrayCard ? "" : text;
    }

    /// <summary>Each collector update (UI thread): the tooltip text, the live icon, the card, the widget's pause line.</summary>
    void BackgroundUpdate(LiveSnapshot s, string tip)
    {
        _lastSnap = s;
        SetTrayText(tip);
        if (_settings.LiveTrayIcon) ShowLiveIcon();
        _card?.Refresh(s, PauseState, _settings);
    }

    void ShowLiveIcon()
    {
        if (_liveIcon is null || _lastSnap is null) return; // until the first sample the plain icon stays
        _liveIcon.Show(_lastSnap.Cpu, PauseState.Paused, _settings.AlertCpuPercent, BgNative.SmallIconSize());
    }

    /// <summary>The paused / running state changed: the icon and the widget follow.</summary>
    void RefreshBackgroundPause(bool paused)
    {
        if (_settings.LiveTrayIcon && _liveIcon is not null && _lastSnap is not null) ShowLiveIcon();
        else _tray.Icon = paused ? _pausedIcon ??= MakePausedIcon() : AppIcon;
        _widget?.SetPaused(paused);
    }

    void CardHover()
    {
        _card ??= new TrayCard();
        _card.Touch(_lastSnap, PauseState, _settings, IsDarkTheme(), Cursor.Position);
    }

    bool IsDarkTheme()
    {
        if (_settings.Theme == "dark") return true;
        if (_settings.Theme == "light") return false;
        try { return Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is int v && v == 0; }
        catch { return true; }
    }

    // ---------------- widget ----------------

    /// <summary>The widget's own menu and double-click: "open", "hide", "clickthrough", "ontop", "reset".</summary>
    void WidgetCommand(string cmd)
    {
        switch (cmd)
        {
            case "open": ShowWindow(); return;
            case "reset": _widget?.ResetPosition(); return;
        }
        var next = _settings.Clone();
        switch (cmd)
        {
            case "hide": next.WidgetEnabled = false; break;
            case "clickthrough": next.WidgetClickThrough = !next.WidgetClickThrough; break;
            case "ontop": next.WidgetOnTop = !next.WidgetOnTop; break;
            default: return;
        }
        ApplySettings(next);
        _form?.PushSettings(_settings);
    }

    /// <summary>The user let go of the widget somewhere: remember it for that monitor. No page refresh: the page's draft is untouched.</summary>
    internal void SaveWidgetPosition(string monitor, int x, int y)
    {
        var next = _settings.Clone();
        next.WidgetMonitor = monitor;
        next.WidgetPositions[monitor] = new WidgetPos { X = x, Y = y };
        try { next.Save(); _settings = next; }
        catch (Exception ex) { Log.Write("widget position", ex); }
    }

    /// <summary>Tray menu: show / hide the desktop widget (remembered in settings).</summary>
    public void ToggleWidget()
    {
        var next = _settings.Clone();
        next.WidgetEnabled = !next.WidgetEnabled;
        ApplySettings(next);
        _form?.PushSettings(_settings);
    }

    ToolStripMenuItem WidgetMenuItem()
    {
        var item = new ToolStripMenuItem(Ar ? "مراقب سطح المكتب" : "Desktop widget") { Checked = _settings.WidgetEnabled };
        item.Click += (_, _) => ToggleWidget();
        return item;
    }

    // ---------------- "show the window" shortcut ----------------

    static string StateName(HotkeyState s) => s switch
    {
        HotkeyState.None => "none", HotkeyState.Ok => "ok", HotkeyState.Invalid => "invalid",
        HotkeyState.SameAsOverlay => "overlay", _ => "conflict",
    };

    /// <summary>What became of the saved shortcut: <c>{ spec, state: none | ok | invalid | overlay | conflict }</c>.</summary>
    internal object HotkeyStatus() => OnUi<object>(() => new { spec = _settings.ShowHotkey, state = StateName(_hotkey.ShowState) });

    /// <summary>Would this combination be accepted now? Returns the state name; nothing stays registered.</summary>
    internal string HotkeyCheck(string spec) => OnUi(() => StateName(_hotkey.Check(spec)));

    // ---------------- test hooks (--check) ----------------

    /// <summary>What the background pieces are doing now, with this process's GDI and USER object counts.</summary>
    internal object BackgroundInfo() => OnUi<object>(() =>
    {
        var (gdi, user) = BgNative.HandleCounts();
        return new
        {
            liveIcon = _liveIcon?.Active ?? false,
            liveIconRenders = _liveIcon?.Renders ?? 0,
            widget = _widget is { IsDisposed: false, Visible: true } w ? new { x = w.Left, y = w.Top, w = w.Width, h = w.Height } : null,
            hotkey = StateName(_hotkey.ShowState),
            gdi,
            user,
        };
    });

    /// <summary>Draws the hover card as it would look (a taskbar corner of the main screen) into a PNG, then hides it again.</summary>
    internal bool CardPreview(string path) => OnUi(() =>
    {
        if (_lastSnap is null) return false;
        _card ??= new TrayCard();
        var wa = Screen.PrimaryScreen!.WorkingArea;
        _card.Touch(_lastSnap, PauseState, _settings, IsDarkTheme(), new Point(wa.Right - 40, wa.Bottom));
        using var bmp = new Bitmap(_card.Width, _card.Height);
        _card.DrawToBitmap(bmp, new Rectangle(Point.Empty, _card.Size));
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        _card.HideCard();
        return true;
    });

    /// <summary>Copies the screen area under the desktop widget into a PNG.</summary>
    internal bool WidgetShot(string path) => OnUi(() =>
    {
        if (_widget is not { IsDisposed: false, Visible: true } w) return false;
        using var bmp = new Bitmap(w.Width, w.Height);
        using (var g = Graphics.FromImage(bmp)) g.CopyFromScreen(w.Left, w.Top, 0, 0, bmp.Size, CopyPixelOperation.SourceCopy);
        bmp.Save(path, System.Drawing.Imaging.ImageFormat.Png);
        return true;
    });

    void DisposeBackground()
    {
        _card?.Dispose();
        _widget?.Dispose();
        _liveIcon?.Dispose();
    }
}
