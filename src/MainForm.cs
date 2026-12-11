using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace ResourceLens;

/// <summary>Dashboard window: hosts the HTML UI in WebView2 and answers its JSON requests.</summary>
internal sealed class MainForm : Form
{
    /// <summary>
    /// The page's own address. Under the reserved top-level domain .example (RFC 2606/6761: it is never delegated, so
    /// no one can register it and it never resolves to a real server), and served only by <see cref="OnResource"/>.
    /// Until 1.4.x it was "resourcelens.app", a name under a real, registrable domain.
    /// </summary>
    internal const string Host = "resourcelens.example";
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    readonly TrayApp _app;
    readonly Api _api;
    readonly WebView2 _web;
    bool _ready, _checking;
    WindowPicker? _picker;

    public MainForm(TrayApp app)
    {
        _app = app;
        _api = new Api(app);
        Text = "ResourceLens";
        Icon = TrayApp.AppIcon;
        StartPosition = FormStartPosition.CenterScreen;
        var wa = Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1600, 900);
        Size = new Size(Math.Min(1440, wa.Width - 60), Math.Min(920, wa.Height - 60));
        MinimumSize = new Size(900, 600);
        if (AppCheck.WindowCss is { } css)
        {
            // fixed size for README pictures (CSS pixels at this screen's scale)
            StartPosition = FormStartPosition.Manual;
            Location = Point.Empty;
            Size = new Size(css.Width * DeviceDpi / 96, css.Height * DeviceDpi / 96);
        }
        bool dark = app.Settings.Theme != "light";
        BackColor = dark ? Color.FromArgb(11, 13, 18) : Color.FromArgb(244, 246, 250);

        _web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = BackColor };
        Controls.Add(_web);
        HandleCreated += (_, _) => Native.SetDarkTitleBar(Handle, dark);
        // Minimized: stop rendering entirely (no GPU/CPU spent on the dashboard while gaming).
        Resize += (_, _) =>
        {
            ReportPresence();
            if (_web.CoreWebView2 is null) return;
            bool visible = WindowState != FormWindowState.Minimized;
            if (_web.Visible != visible) _web.Visible = visible;
        };
        Load += async (_, _) => await InitAsync();
        // The 1-second history buffer runs while the window is on screen (phase 3, s24).
        Shown += (_, _) => ReportPresence();
        VisibleChanged += (_, _) => ReportPresence();
    }

    void ReportPresence() => MainWindowPresence.Set(!IsDisposed && Visible && WindowState != FormWindowState.Minimized);

    async Task InitAsync()
    {
        try
        {
            // No browser add-ons (ad-block lists, speech, spell-check data…) or shader cache: the page is local and
            // these would otherwise take ~25 MB of the user's disk.
            string args = "--disable-features=msSmartScreenProtection --disable-component-update --disable-gpu-shader-disk-cache";
            if (!_app.Settings.SmoothScrolling) args += " --disable-smooth-scrolling";
            // The release check takes pictures while other windows may cover this one: keep drawing when covered.
            if (AppCheck.ReportPath is not null)
                args = args.Replace("msSmartScreenProtection", "msSmartScreenProtection,CalculateNativeWinOcclusion") + " --disable-backgrounding-occluded-windows";
            string folder = Path.Combine(AppSettings.DataDir, "WebView2");
            PruneBrowserData(folder);
            var env = await CoreWebView2Environment.CreateAsync(null, folder, new CoreWebView2EnvironmentOptions(args));
            await _web.EnsureCoreWebView2Async(env);
        }
        catch (Exception ex)
        {
            Log.Write("webview2", ex);
            bool ar = _app.Settings.Language == "ar";
            string msg = ar
                ? "تعذّر فتح نافذة ResourceLens لأنها تحتاج إلى مكوّن Microsoft Edge WebView2. التسجيل في الخلفية مستمر.\n\nهل تريد فتح صفحة تنزيل المكوّن؟"
                : "ResourceLens could not open its window: it needs the Microsoft Edge WebView2 Runtime. Recording continues in the background.\n\nOpen the WebView2 download page?";
            if (MessageBox.Show(this, msg + "\n\n" + ex.Message, "ResourceLens", MessageBoxButtons.YesNo, MessageBoxIcon.Error,
                    MessageBoxDefaultButton.Button1, ar ? MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign : 0) == DialogResult.Yes)
                try { Process.Start(new ProcessStartInfo("https://developer.microsoft.com/microsoft-edge/webview2/") { UseShellExecute = true }); } catch { }
            Close();
            return;
        }

        var core = _web.CoreWebView2;
        core.Settings.AreDevToolsEnabled = Debugger.IsAttached;
        core.Settings.AreDefaultContextMenusEnabled = Debugger.IsAttached;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsZoomControlEnabled = false;
        core.Settings.AreBrowserAcceleratorKeysEnabled = Debugger.IsAttached;
        // The page is the app's own and needs none of the browser's conveniences.
        core.Settings.AreHostObjectsAllowed = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;
        // Every request to the page's host is answered here — from documents, and from service and shared workers too
        // (the three-argument form; a runtime too old for it falls back to documents only, which is all the page uses).
        try { core.AddWebResourceRequestedFilter($"https://{Host}/*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All); }
        catch (Exception ex) when (ex is NotImplementedException or InvalidCastException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            Log.Write("webview2: request filter for all sources not available; documents only", ex);
            core.AddWebResourceRequestedFilter($"https://{Host}/*", CoreWebView2WebResourceContext.All);
        }
        core.WebResourceRequested += OnResource;
        core.WebMessageReceived += OnMessage;
        if (AppCheck.ReportPath is not null) await core.AddScriptToExecuteOnDocumentCreatedAsync(AppCheck.ErrorHook);
        // The window shows the app's own pages and nothing else: whatever asks to go elsewhere (a link, a script, a
        // redirect, a frame; about:, data:, file: and every other scheme included) is refused, in the top-level
        // page and in frames alike. New windows, downloads and permission requests are refused as well.
        core.NavigationStarting += (_, e) => { if (!IsOwnPage(e.Uri)) { e.Cancel = true; NoteBlocked("navigation", e.Uri); } };
        core.FrameNavigationStarting += (_, e) => { if (!IsOwnPage(e.Uri)) { e.Cancel = true; NoteBlocked("frame navigation", e.Uri); } };
        core.NewWindowRequested += (_, e) => { e.Handled = true; NoteBlocked("new window", e.Uri); };
        core.DownloadStarting += (_, e) => { e.Cancel = true; NoteBlocked("download", e.DownloadOperation.Uri); };
        core.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        core.NavigationCompleted += (_, e) =>
        {
            if (!e.IsSuccess || !IsOwnPage(core.Source)) return; // a refused navigation completes too, unsuccessfully
            _ready = true;
            if (AppCheck.ReportPath is not null && !_checking) { _checking = true; _ = AppCheck.Run(_app, _api, core, _app.ExitApp); }
        };
        core.Navigate($"https://{Host}/index.html");
    }

    /// <summary>The app's own pages: https, the virtual host, nothing else.</summary>
    internal static bool IsOwnPage(string? uri) =>
        Uri.TryCreate(uri, UriKind.Absolute, out var u) && u.Scheme == Uri.UriSchemeHttps && u.IsDefaultPort
        && u.UserInfo.Length == 0 && string.Equals(u.Host, Host, StringComparison.OrdinalIgnoreCase);

    int _blocked;

    /// <summary>The first few refusals of a window go to errors.log (a page stuck in a loop must not fill it).</summary>
    void NoteBlocked(string what, string? uri)
    {
        if (++_blocked > 5) return;
        string where = Uri.TryCreate(uri, UriKind.Absolute, out var u) ? (u.Scheme is "http" or "https" ? $"{u.Scheme}://{u.Host}" : u.Scheme + ":") : "?";
        Log.Write($"window: {what} to {where} refused");
    }

    /// <summary>What the page may load and run: its own files. No inline script, no eval, no frames, no outside address.</summary>
    const string ContentPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data: blob:; " +
        "font-src 'self'; connect-src 'self'; frame-src 'none'; object-src 'none'; base-uri 'self'; form-action 'none'";

    /// <summary>Removes browser components downloaded by earlier versions (the window is closed, so nothing holds them).</summary>
    static void PruneBrowserData(string folder)
    {
        string root = Path.Combine(folder, "EBWebView");
        foreach (var name in new[] { "Subresource Filter", "component_crx_cache", "Speech Recognition", "hyphen-data",
                     "GrShaderCache", "ShaderCache", "Trust Protection Lists", "ZxcvbnData", "OnDeviceHeadSuggestModel" })
        {
            try { if (Directory.Exists(Path.Combine(root, name))) Directory.Delete(Path.Combine(root, name), true); } catch { }
        }
    }

    // ---------------- static files + icons ----------------

    void OnResource(object? sender, CoreWebView2WebResourceRequestedEventArgs e)
    {
        var uri = new Uri(e.Request.Uri);
        string path = Uri.UnescapeDataString(uri.AbsolutePath.TrimStart('/'));
        Stream? stream = null;
        string mime = "application/octet-stream";

        if (path.StartsWith("icon/") && long.TryParse(path[5..], out long nid))
        {
            var bytes = _app.Store.GetIcon(nid);
            if (bytes is not null) { stream = new MemoryStream(bytes); mime = "image/png"; }
        }
        else if (path == "fileicon" && uri.Query.StartsWith("?p="))
        {
            var bytes = IconUtil.Png(Uri.UnescapeDataString(uri.Query[3..]));
            if (bytes is not null) { stream = new MemoryStream(bytes); mime = "image/png"; }
        }
        else
        {
            stream = UiResources.Open(path);
            mime = Path.GetExtension(path).ToLowerInvariant() switch
            {
                ".html" => "text/html; charset=utf-8",
                ".js" => "text/javascript; charset=utf-8",
                ".css" => "text/css; charset=utf-8",
                ".woff2" => "font/woff2",
                ".svg" => "image/svg+xml",
                ".png" => "image/png",
                _ => mime,
            };
        }

        var env = _web.CoreWebView2.Environment;
        e.Response = stream is null
            ? env.CreateWebResourceResponse(null, 404, "Not Found", "")
            : env.CreateWebResourceResponse(stream, 200, "OK",
                $"Content-Type: {mime}\nCache-Control: {(path.StartsWith("icon/") || path == "fileicon" ? "max-age=86400" : "no-cache")}" +
                $"\nX-Content-Type-Options: nosniff\nContent-Security-Policy: {ContentPolicy}");
    }

    // ---------------- bridge ----------------

    void Post(object payload)
    {
        if (IsDisposed || _web.CoreWebView2 is null) return;
        _web.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(payload, Json));
    }

    public void PushLive(LiveSnapshot s)
    {
        if (_ready) Post(new { @event = "live", data = s });
    }

    /// <summary>Settings changed outside the page (tray menu / hotkey).</summary>
    public void PushSettings(AppSettings s)
    {
        if (_ready) Post(new { @event = "settings", data = s });
    }

    /// <summary>Recording was paused or resumed (tray menu, another page, or a timed pause that ran out).</summary>
    public void PushPause(PauseState p)
    {
        if (_ready) Post(new { @event = "pause", data = p });
    }

    /// <summary>The one-time notice about the elevated logon task an earlier version left is due while the window is open.</summary>
    public void PushLegacyTaskNotice()
    {
        if (_ready) Post(new { @event = "legacyTaskNotice" });
    }

    /// <summary>The one-time notice about the ACPI thermal zone is due while the window is open.</summary>
    public void PushAcpiNotice()
    {
        if (_ready) Post(new { @event = "acpiNotice" });
    }

    async void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        // Only the app's own page talks to the bridge (frames and other origins cannot be loaded, and are not heard).
        if (!IsOwnPage(e.Source)) return;
        JsonElement msg, p;
        int id;
        string method;
        try
        {
            msg = JsonDocument.Parse(e.WebMessageAsJson).RootElement;
            id = msg.GetProperty("id").GetInt32();
            method = msg.GetProperty("method").GetString() ?? "";
            p = msg.TryGetProperty("params", out var pp) ? pp : default;
        }
        catch { return; } // not a request

        try
        {
            object? result = method switch
            {
                // UI-thread methods (dialogs, shell)
                "exportCsv" => ExportCsv(p),
                "exportJson" => await ExportJsonAsync(p),
                "exportPageCsv" => CsvExport.Save(this, p), // the table the page is showing (validated in CsvExport.Parse)
                "openDataFolder" => Shell(AppSettings.DataDir),
                "openFileLocation" => ShowInExplorer(p.ValueKind == JsonValueKind.Object && p.TryGetProperty("path", out var fp) && fp.ValueKind == JsonValueKind.String ? fp.GetString() : null),
                "restartAsAdmin" => Do(Program.RestartElevated),
                "exitApp" => Do(_app.ExitApp),
                "saveSettings" => SaveSettings(p),
                "pickWindow" => (_picker ??= new WindowPicker((name, data) => Post(new { @event = name, data }))).Handle(p),
                "pickFile" => PickFile(),
                // Data queries run off the UI thread
                _ => await Task.Run(() => _api.Query(method, p)),
            };
            Post(new { id, result });
        }
        catch (Exception ex)
        {
            Log.Write($"bridge {method}", ex);
            Store.Note(ex);
            Post(new { id, error = ex.Message });
        }
    }

    static long L(JsonElement p, string name) => p.GetProperty(name).GetInt64();
    static object? Do(Action a) { a(); return true; }

    object SaveSettings(JsonElement p)
    {
        var result = _api.SaveSettings(p);
        Native.SetDarkTitleBar(Handle, _app.Settings.Theme != "light");
        return result;
    }

    /// <summary>"Which program holds this file?": the user picks one FILE in the system dialog; only a local drive path is handed back.</summary>
    object PickFile()
    {
        using var dlg = new OpenFileDialog { CheckFileExists = true, CheckPathExists = true, Multiselect = false, DereferenceLinks = true, Title = "ResourceLens" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return new { ok = false, error = "cancelled" };
        if (!IconUtil.IsLocalFile(dlg.FileName) || !File.Exists(dlg.FileName)) return new { ok = false, error = "invalid" };
        return new { ok = true, path = dlg.FileName };
    }

    object? ExportCsv(JsonElement p)
    {
        bool processes = p.GetProperty("kind").GetString() == "processes";
        using var dlg = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = $"ResourceLens-{(processes ? "processes" : "system")}-{DateTime.Now:yyyyMMdd-HHmm}.csv",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return null;
        _app.Queries.ExportCsv(L(p, "from"), L(p, "to"), dlg.FileName, processes);
        return dlg.FileName;
    }

    async Task<object?> ExportJsonAsync(JsonElement p)
    {
        bool full = p.GetProperty("level").GetString() == "full";
        bool titles = p.TryGetProperty("titles", out var t) && t.GetBoolean();
        using var dlg = new SaveFileDialog
        {
            Filter = "JSON (*.json)|*.json",
            FileName = $"ResourceLens-{(full ? "full" : "ai-summary")}-{DateTime.Now:yyyyMMdd-HHmm}.json",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return null;
        long from = L(p, "from"), to = L(p, "to");
        string path = dlg.FileName;
        // Large ranges can take a few seconds: build the file off the UI thread.
        return await Task.Run(() => _api.ExportJson(path, from, to, full, titles));
    }

    static object? Shell(string path)
    {
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{path}\"") { UseShellExecute = true });
        return true;
    }

    /// <summary>The path comes from the page: only an existing file on a local drive is shown (see <see cref="IconUtil.IsLocalFile"/>).</summary>
    static object? ShowInExplorer(string? path)
    {
        if (!IconUtil.IsLocalFile(path) || !File.Exists(path)) return false;
        Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
        return true;
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        _ready = false;
        MainWindowPresence.Set(false);
        _picker?.Dispose();
        _web.Dispose();
        base.OnFormClosed(e);
    }
}
