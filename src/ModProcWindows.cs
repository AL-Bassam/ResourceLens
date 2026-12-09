using System.Text.Json;

namespace ResourceLens;

/// <summary>
/// The top-level windows of one process and what may be done to them: show (bring to front), minimize, maximize,
/// restore, close (WM_CLOSE: the program is asked to close itself, never killed), and always-on-top on or off. The
/// calls that would wait for another program's message loop (ShowWindow, SetWindowPos) use their asynchronous forms,
/// so a hung program cannot freeze ResourceLens.
/// </summary>
internal static class ProcWindows
{
    public sealed record Win(long Hwnd, string Title, string Class, bool Minimized, bool Maximized, bool Topmost, bool Cloaked);

    /// <summary>The desktop itself, the taskbar and their helpers: not "windows of a program" to close or hide.</summary>
    static readonly HashSet<string> ShellClasses = new(StringComparer.Ordinal)
    {
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd", "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland",
        "XamlExplorerHostIslandWindow",
    };

    public static readonly string[] Actions = { "show", "minimize", "maximize", "restore", "close", "topmost", "untopmost" };

    public static bool IsShellClass(string cls) => ShellClasses.Contains(cls);

    /// <summary>Titled, visible top-level windows of the process (at most 40). Titles are read live and never stored.</summary>
    public static List<Win> ListFor(uint pid)
    {
        var list = new List<Win>();
        ProcNative.ForEachTopWindow(h =>
        {
            if (ProcNative.WindowPid(h) != pid || !ProcNative.IsWindowVisible(h)) return true;
            string cls = ProcNative.ClassName(h);
            if (ShellClasses.Contains(cls)) return true;
            string title = Native.GetWindowTitle(h) ?? "";
            if (title.Length == 0) return true;
            long ex = ProcNative.GetWindowLongPtr(h, ProcNative.GWL_EXSTYLE);
            list.Add(new Win(h.ToInt64(), title.Length > 200 ? title[..200] : title, cls, ProcNative.IsIconic(h), ProcNative.IsZoomed(h),
                (ex & ProcNative.WS_EX_TOPMOST) != 0, ProcNative.IsCloaked(h)));
            return list.Count < 40;
        });
        return list;
    }

    /// <summary>
    /// One action on one window of the process named by <paramref name="pid"/> and <paramref name="started"/>. The window
    /// must still be a top-level window of that process. Returns null on success (the request was made; the page
    /// asks for the list again to see the result) or a code. <paramref name="foreground"/> tells whether "show" got to the front
    /// (Windows only lets the program the user is working in take the foreground, which ResourceLens is while its button is pressed).
    /// </summary>
    public static string? Act(uint pid, long started, long hwnd, string action, out bool foreground)
    {
        foreground = false;
        if (Array.IndexOf(Actions, action) < 0 || hwnd <= 0 || hwnd > uint.MaxValue) return "invalid";
        if (ProcPolicy.Open(pid, started, 0, ProcAct.Window, out var proc) is { } refused) return refused;
        using (proc)
        {
            var h = new IntPtr(hwnd);
            if (!ProcNative.IsWindow(h)) return "window-gone";
            if (ProcNative.WindowPid(h) != pid || ProcNative.GetAncestor(h, 2 /* GA_ROOT */) != h) return "window-mismatch";
            if (ShellClasses.Contains(ProcNative.ClassName(h))) return "shell";
            switch (action)
            {
                case "show":
                    if (ProcNative.IsIconic(h)) ProcNative.ShowWindowAsync(h, ProcNative.SW_RESTORE);
                    foreground = ProcNative.SetForegroundWindow(h);
                    break;
                case "minimize": ProcNative.ShowWindowAsync(h, ProcNative.SW_MINIMIZE); break;
                case "maximize": ProcNative.ShowWindowAsync(h, ProcNative.SW_MAXIMIZE); break;
                case "restore": ProcNative.ShowWindowAsync(h, ProcNative.SW_RESTORE); break;
                case "close": ProcNative.PostMessage(h, ProcNative.WM_CLOSE, 0, 0); break;
                case "topmost":
                case "untopmost":
                    ProcNative.SetWindowPos(h, action == "topmost" ? ProcNative.HWND_TOPMOST : ProcNative.HWND_NOTOPMOST, 0, 0, 0, 0,
                        ProcNative.SWP_NOMOVE | ProcNative.SWP_NOSIZE | ProcNative.SWP_NOACTIVATE | ProcNative.SWP_ASYNCWINDOWPOS);
                    break;
            }
            return null;
        }
    }

    /// <summary>
    /// The program a window belongs to. A modern (UWP) app's frame window belongs to ApplicationFrameHost; the app's own
    /// process owns a child "CoreWindow" inside it, and that is the one meant.
    /// </summary>
    public static uint RealPid(IntPtr root)
    {
        uint pid = ProcNative.WindowPid(root);
        if (ProcNative.ClassName(root) != "ApplicationFrameWindow") return pid;
        uint inner = 0;
        ProcNative.ForEachChildWindow(root, c =>
        {
            uint cp = ProcNative.WindowPid(c);
            if (cp != pid && cp != 0 && ProcNative.ClassName(c) == "Windows.UI.Core.CoreWindow") { inner = cp; return false; }
            return true;
        });
        return inner != 0 ? inner : pid;
    }
}

/// <summary>What is under the pointer: the window's program, and whether the program may be acted on.</summary>
internal sealed record PickTarget(IntPtr Root, uint Pid, long Started, string Name, string Title, string? Error)
{
    public bool Self => Error == "self";
}

/// <summary>
/// "Pick a program by dragging onto its window". The page starts it when the user presses the pointer button on the
/// crosshair; from then until the button is released ResourceLens reads the pointer position and the button with
/// <c>GetCursorPos</c> / <c>GetAsyncKeyState</c> every 40 ms (no hook, no capture, nothing kept), outlines the window
/// under the pointer with a click-through frame, and reports the program at release. Escape or 30 seconds cancel it.
/// Runs on the UI thread.
/// </summary>
internal sealed class WindowPicker : IDisposable
{
    readonly Action<string, object?> _push;
    readonly System.Windows.Forms.Timer _timer = new() { Interval = 40 };
    FrameForm? _frame;
    bool _active;
    int _vk;
    DateTime _deadline;
    IntPtr _lastRoot;

    public WindowPicker(Action<string, object?> push)
    {
        _push = push;
        _timer.Tick += (_, _) => Tick();
    }

    /// <summary>The bridge method: phase "begin" or "cancel".</summary>
    public object Handle(JsonElement p)
    {
        string phase = p.ValueKind == JsonValueKind.Object && p.TryGetProperty("phase", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        switch (phase)
        {
            case "begin":
                if (_active) return new { ok = true };
                _vk = ProcNative.GetSystemMetrics(23 /* SM_SWAPBUTTON */) != 0 ? 0x02 : 0x01; // the user's primary button
                if ((ProcNative.GetAsyncKeyState(_vk) & 0x8000) == 0) return new { ok = false, error = "not-held" };
                _active = true;
                _deadline = DateTime.UtcNow.AddSeconds(30);
                _lastRoot = IntPtr.Zero;
                _timer.Start();
                return new { ok = true };
            case "cancel":
                Stop();
                return new { ok = true };
            default:
                return new { ok = false, error = "invalid" };
        }
    }

    /// <summary>The program under a screen point (pure lookup; also used by the tests).</summary>
    public static PickTarget? At(ProcNative.POINT pt)
    {
        IntPtr hwnd = ProcNative.WindowFromPoint(pt);
        return hwnd == IntPtr.Zero ? null : Describe(ProcNative.GetAncestor(hwnd, 2 /* GA_ROOT */) is var r && r != IntPtr.Zero ? r : hwnd);
    }

    /// <summary>The program that owns a top-level window, with the refusal that would apply to it (null Error = may be acted on).</summary>
    public static PickTarget? Describe(IntPtr root)
    {
        uint pid = ProcWindows.RealPid(root);
        if (pid == 0) return null;
        string title = Native.GetWindowTitle(root) ?? "";
        if (title.Length > 80) title = title[..80];
        if (ProcPolicy.IsSelf(pid)) return new PickTarget(root, pid, 0, "ResourceLens", title, "self");
        IntPtr h = Native.OpenProcess(ProcNative.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return new PickTarget(root, pid, 0, "", title, "access-denied");
        try
        {
            long started = ProcNative.CreatedMs(h);
            string image = ProcNative.ImageName(h) ?? "";
            string name = image.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? image[..^4] : image;
            string? error = ProcWindows.IsShellClass(ProcNative.ClassName(root)) ? "shell" : ProcPolicy.Refuse(h, pid, started, name, ProcAct.Window);
            return new PickTarget(root, pid, started, image, title, error);
        }
        finally { Native.CloseHandle(h); }
    }

    void Tick()
    {
        try
        {
            if (DateTime.UtcNow > _deadline || (ProcNative.GetAsyncKeyState(0x1B /* VK_ESCAPE */) & 0x8000) != 0) { Finish(cancelled: true, null); return; }
            ProcNative.GetCursorPos(out var pt);
            var t = At(pt);
            // The outline is ours too (when it is hit at all): keep the last real target while the pointer is over it.
            if (t is { Self: true } && t.Root == (_frame?.Handle ?? IntPtr.Zero)) t = null;
            if (t is not null && t.Root != _lastRoot)
            {
                _lastRoot = t.Root;
                if (t.Error is null && ProcNative.VisibleBounds(t.Root, out var r)) ShowFrame(r); else HideFrame();
                _push("pickHover", new { pid = t.Pid, name = t.Name, title = t.Title, error = t.Error });
            }
            if ((ProcNative.GetAsyncKeyState(_vk) & 0x8000) == 0) Finish(cancelled: false, t);
        }
        catch (Exception ex) { Log.Write("picker", ex); Stop(); }
    }

    void Finish(bool cancelled, PickTarget? t)
    {
        Stop();
        if (cancelled) { _push("pickResult", new { ok = false, error = "cancelled" }); return; }
        if (t is null) { _push("pickResult", new { ok = false, error = "no-window" }); return; }
        _push("pickResult", t.Error is null
            ? new { ok = true, pid = t.Pid, started = t.Started, name = t.Name, title = t.Title, hwnd = t.Root.ToInt64(), error = (string?)null }
            : new { ok = false, pid = t.Pid, started = t.Started, name = t.Name, title = t.Title, hwnd = t.Root.ToInt64(), error = (string?)t.Error });
    }

    void Stop()
    {
        _timer.Stop();
        _active = false;
        HideFrame();
    }

    void ShowFrame(ProcNative.RECT r)
    {
        _frame ??= new FrameForm();
        _frame.Place(new Rectangle(r.Left, r.Top, Math.Max(1, r.Right - r.Left), Math.Max(1, r.Bottom - r.Top)));
    }

    void HideFrame() { if (_frame is { Visible: true }) _frame.Hide(); }

    public void Dispose()
    {
        Stop();
        _timer.Dispose();
        _frame?.Dispose();
    }

    /// <summary>A hollow rectangle drawn over the window under the pointer: topmost, never activated, and invisible to mouse clicks.</summary>
    sealed class FrameForm : Form
    {
        public FrameForm()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            BackColor = Color.FromArgb(99, 102, 241); // --accent
            Opacity = 0.9;
        }

        protected override bool ShowWithoutActivation => true;

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x20 /* WS_EX_TRANSPARENT */ | 0x80 /* WS_EX_TOOLWINDOW */ | 0x08000000 /* WS_EX_NOACTIVATE */;
                return cp;
            }
        }

        public void Place(Rectangle bounds)
        {
            const int Thickness = 4;
            Bounds = bounds;
            var outer = new Rectangle(0, 0, bounds.Width, bounds.Height);
            var hollow = new Region(outer);
            hollow.Exclude(Rectangle.Inflate(outer, -Thickness, -Thickness));
            var old = Region;
            Region = hollow;
            old?.Dispose();
            if (!Visible) Show();
        }
    }
}
