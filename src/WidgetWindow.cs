using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>
/// One 1-second sampler for every panel that wants live numbers (the gaming overlay and the desktop widget): each
/// holds a lease, the sampler lives while any lease does, and a reading younger than 0.9 s is handed out again — two
/// panels never make the readings (PDH rates, CPU deltas) shorter or noisier by asking in turn.
/// </summary>
internal sealed class SamplerLease : IDisposable
{
    static readonly object Gate = new();
    static OverlaySampler? _sampler;
    static int _leases;
    static OverlaySampler.Data? _last;
    static long _at;
    bool _released;

    public SamplerLease()
    {
        lock (Gate) { _sampler ??= new OverlaySampler(); _leases++; }
    }

    public OverlaySampler.Data Read()
    {
        lock (Gate)
        {
            long now = Environment.TickCount64;
            if (_last is null || now - _at >= 900) { _last = _sampler!.Read(); _at = now; }
            return _last;
        }
    }

    public void Dispose()
    {
        lock (Gate)
        {
            if (_released) return;
            _released = true;
            if (--_leases == 0) { _sampler?.Dispose(); _sampler = null; _last = null; }
        }
    }
}

/// <summary>
/// Desktop widget: a small panel with the same items as the gaming overlay, but an ordinary window that can be
/// dragged, remembers where it was left on each monitor, can be click-through, and (by default) is not above other
/// windows. Per-pixel alpha (layered window); it never takes focus.
/// </summary>
internal sealed class WidgetWindow : Form
{
    const int WS_EX_LAYERED = 0x80000, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;

    readonly System.Windows.Forms.Timer _timer = new() { Interval = 1000 };
    readonly SamplerLease _sampler = new();
    readonly Action<string> _command;
    readonly Action<string, int, int> _savePos;
    AppSettings _s;
    bool _placed;
    Size _size;
    bool _paused;

    public WidgetWindow(AppSettings s, Action<string> command, Action<string, int, int> savePos)
    {
        _s = s;
        _command = command;
        _savePos = savePos;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = s.WidgetOnTop;
        Text = "ResourceLens widget";
        _timer.Tick += (_, _) => Tick();
        Load += (_, _) => { Tick(); _timer.Start(); };
        Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            // read by the Form constructor, before this class's own constructor has set _s
            cp.ExStyle |= WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | (_s?.WidgetClickThrough == true ? WS_EX_TRANSPARENT : 0);
            return cp;
        }
    }

    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hwnd, int index);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr hwnd, int index, int value);

    /// <summary>New settings: click-through and window level change in place, the picture is redrawn.</summary>
    public void Apply(AppSettings s)
    {
        _s = s;
        if (IsHandleCreated)
        {
            int ex = GetWindowLong(Handle, -20);
            int want = s.WidgetClickThrough ? ex | WS_EX_TRANSPARENT : ex & ~WS_EX_TRANSPARENT;
            if (want != ex) SetWindowLong(Handle, -20, want);
            if (TopMost != s.WidgetOnTop) TopMost = s.WidgetOnTop;
        }
        Tick();
    }

    /// <summary>Recording is paused: the widget says so in its last row.</summary>
    public void SetPaused(bool paused)
    {
        if (_paused == paused) return;
        _paused = paused;
        Tick();
    }

    /// <summary>Back to the default corner of the monitor it is on.</summary>
    public void ResetPosition() { _placed = false; Tick(); SaveCurrent(); }

    // ------------------------------------------------------------------ position

    static string KeyOf(Screen s) => s.DeviceName;

    /// <summary>Where the window's top-left goes: the remembered spot on the remembered monitor, clamped so it stays reachable.</summary>
    Point Resolve(Size size)
    {
        var all = Screen.AllScreens;
        var scr = all.FirstOrDefault(x => KeyOf(x) == _s.WidgetMonitor) ?? Screen.PrimaryScreen ?? all[0];
        int margin = (int)(14 * DeviceDpi / 96f);
        var b = scr.Bounds;
        int x, y;
        if (_s.WidgetPositions.TryGetValue(KeyOf(scr), out var p)) { x = b.Left + p.X; y = b.Top + p.Y; }
        else { x = b.Right - size.Width - margin; y = b.Top + margin; }
        // at least a corner of it must stay on a monitor, whatever the monitors were when it was left
        int keep = Math.Min(40, Math.Min(size.Width, size.Height));
        x = Math.Clamp(x, b.Left - size.Width + keep, b.Right - keep);
        y = Math.Clamp(y, b.Top, b.Bottom - keep);
        return new Point(x, y);
    }

    void SaveCurrent()
    {
        if (!IsHandleCreated || !Visible) return;
        var scr = Screen.FromRectangle(Bounds);
        _savePos(KeyOf(scr), Bounds.Left - scr.Bounds.Left, Bounds.Top - scr.Bounds.Top);
    }

    void OnDisplayChanged(object? sender, EventArgs e)
    {
        if (IsHandleCreated && !IsDisposed) BeginInvoke(() => { _placed = false; Tick(); });
    }

    // ------------------------------------------------------------------ window messages

    protected override void WndProc(ref Message m)
    {
        switch (m.Msg)
        {
            case 0x0084: // WM_NCHITTEST: the whole panel drags like a title bar
                m.Result = (IntPtr)2; // HTCAPTION
                return;
            case 0x0021: // WM_MOUSEACTIVATE: clicking it must not take the keyboard from the program being used
                m.Result = (IntPtr)3; // MA_NOACTIVATE
                return;
            case 0x0232: // WM_EXITSIZEMOVE: a drag ended
                base.WndProc(ref m);
                SaveCurrent();
                return;
            case 0x00A3: // WM_NCLBUTTONDBLCLK
                _command("open");
                return;
            case 0x00A5: // WM_NCRBUTTONUP
                ShowMenu();
                return;
        }
        base.WndProc(ref m);
    }

    void ShowMenu()
    {
        bool ar = _s.Language == "ar";
        var menu = new ContextMenuStrip { RightToLeft = ar ? RightToLeft.Yes : RightToLeft.No };
        menu.Items.Add(ar ? "فتح ResourceLens" : "Open ResourceLens", null, (_, _) => _command("open"));
        menu.Items.Add(new ToolStripSeparator());
        var top = new ToolStripMenuItem(ar ? "فوق النوافذ" : "Above other windows") { Checked = _s.WidgetOnTop };
        top.Click += (_, _) => _command("ontop");
        menu.Items.Add(top);
        var thru = new ToolStripMenuItem(ar ? "تمرير النقرات (يمنع تحريكه من هنا)" : "Click-through (cannot be moved from here)") { Checked = _s.WidgetClickThrough };
        thru.Click += (_, _) => _command("clickthrough");
        menu.Items.Add(thru);
        menu.Items.Add(ar ? "إعادة الموضع" : "Reset position", null, (_, _) => _command("reset"));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(ar ? "إخفاء المراقب" : "Hide the widget", null, (_, _) => _command("hide"));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(Cursor.Position);
    }

    // ------------------------------------------------------------------ drawing

    static readonly Color CCpu = Color.FromArgb(129, 140, 248), CGpu = Color.FromArgb(244, 114, 182), CRam = Color.FromArgb(34, 211, 238),
        CNet = Color.FromArgb(52, 211, 153), CPow = Color.FromArgb(251, 191, 36), CDim = Color.FromArgb(160, 168, 186), CVal = Color.FromArgb(245, 247, 250);

    static string Mhz(double? v) => v is null ? "—" : v >= 1000 ? $"{v / 1000:0.00} GHz" : $"{v:0} MHz";
    static string Bytes(double? b) => b is null ? "—" : b >= 1073741824 ? $"{b / 1073741824:0.0} GB" : $"{b / 1048576:0} MB";
    static string Rate(double? b) => b is null ? "—" : b >= 1048576 ? $"{b / 1048576:0.0} MB/s" : $"{b / 1024:0} KB/s";

    void Tick()
    {
        try
        {
            if (!IsHandleCreated) return;
            var d = _sampler.Read();
            var items = new HashSet<string>(_s.WidgetItems);
            var rows = new List<(string Label, Color Color, List<(string Text, Color Color)> Values)>();
            bool ar = _s.Language == "ar";

            var cpu = new List<(string, Color)>();
            if (items.Contains("cpu")) cpu.Add(($"{d.Cpu:0}%", BgLevel.ForCpu(d.Cpu, _s.AlertCpuPercent) is var lv && lv.R > 200 ? lv : CVal));
            if (items.Contains("cpuTemp") && d.CpuTemp is not null) cpu.Add(($"{d.CpuTemp:0}°C", BgLevel.ForTemp(d.CpuTemp, _s)));
            if (items.Contains("cpuClock") && d.CpuMhz is not null) cpu.Add((Mhz(d.CpuMhz), CDim));
            if (cpu.Count > 0) rows.Add(("CPU", CCpu, cpu));

            var gpu = new List<(string, Color)>();
            if (items.Contains("gpu")) gpu.Add(($"{d.Gpu:0}%", CVal));
            if (items.Contains("gpuTemp") && d.GpuTemp is not null) gpu.Add(($"{d.GpuTemp:0}°C", BgLevel.ForTemp(d.GpuTemp, _s)));
            if (items.Contains("gpuClock") && d.GpuMhz is not null) gpu.Add((Mhz(d.GpuMhz), CDim));
            if (gpu.Count > 0) rows.Add(("GPU", CGpu, gpu));

            if (items.Contains("vram") && d.Vram is not null) rows.Add(("VRAM", CGpu, new() { (Bytes(d.Vram), CVal) }));
            if (items.Contains("ram")) rows.Add(("RAM", CRam, new() { (Bytes(d.RamUsed), CVal), ($"{d.RamPct:0}%", CDim) }));
            if (items.Contains("power") && d.Power is not null) rows.Add(("PWR", CPow, new() { ($"{d.Power:0.0} W", CVal) }));
            if (items.Contains("net") && d.NetRx is not null) rows.Add(("NET", CNet, new() { ($"↓ {Rate(d.NetRx)}", CVal), ($"↑ {Rate(d.NetTx)}", CDim) }));
            if (items.Contains("fan") && d.Fan is not null) rows.Add(("FAN", CDim, new() { ($"{d.Fan} RPM", CVal) }));
            if (items.Contains("time")) rows.Add(("", CDim, new() { (DateTime.Now.ToString("HH:mm"), CDim) }));
            if (_paused) rows.Add(("II", CPow, new() { (ar ? "التسجيل متوقف" : "Recording paused", CPow) }));
            if (rows.Count == 0) rows.Add(("ResourceLens", CCpu, new()));

            Render(rows);
        }
        catch (Exception ex) { Log.Write("widget", ex); }
    }

    void Render(List<(string Label, Color Color, List<(string Text, Color Color)> Values)> rows)
    {
        float dpi = DeviceDpi / 96f;
        float pt = 10.5f * _s.WidgetScale / 100f * dpi;
        using var fLabel = new Font("Segoe UI", pt, FontStyle.Bold, GraphicsUnit.Point);
        using var fValue = new Font("Segoe UI Semibold", pt, FontStyle.Regular, GraphicsUnit.Point);
        int pad = (int)(9 * dpi), gap = (int)(10 * dpi), lineGap = (int)(2 * dpi);

        using var probe = new Bitmap(1, 1);
        using var mg = Graphics.FromImage(probe);
        mg.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var fmt = StringFormat.GenericTypographic;
        SizeF M(string s, Font f) => s.Length == 0 ? SizeF.Empty : mg.MeasureString(s, f, int.MaxValue, fmt);

        float labelW = rows.Max(r => M(r.Label, fLabel).Width);
        int colCount = Math.Max(1, rows.Max(r => r.Values.Count));
        var colW = new float[colCount];
        foreach (var r in rows) for (int i = 0; i < r.Values.Count; i++) colW[i] = Math.Max(colW[i], M(r.Values[i].Text, fValue).Width);
        float lineH = Math.Max(M("CPU", fLabel).Height, M("0%", fValue).Height) + lineGap;
        int w = (int)Math.Ceiling(pad * 2 + labelW + (labelW > 0 ? gap : 0) + colW.Sum() + gap * Math.Max(0, colCount - 1));
        int h = (int)Math.Ceiling(pad * 2 + lineH * rows.Count - lineGap);

        using var bmp = new Bitmap(Math.Max(w, 10), Math.Max(h, 10), System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(Color.Transparent);
            int alphaBg = (int)(255 * _s.WidgetOpacity / 100.0);
            using (var path = Rounded(new RectangleF(0, 0, bmp.Width - 1, bmp.Height - 1), 8 * dpi))
            using (var bg = new SolidBrush(Color.FromArgb(alphaBg, 12, 14, 20)))
            using (var border = new Pen(Color.FromArgb(Math.Min(255, alphaBg / 2 + 20), 255, 255, 255), 1))
            {
                g.FillPath(bg, path);
                g.DrawPath(border, path);
            }
            float y = pad;
            foreach (var r in rows)
            {
                float x = pad;
                if (labelW > 0)
                {
                    using var lb = new SolidBrush(r.Color);
                    g.DrawString(r.Label, fLabel, lb, x, y, fmt);
                    x += labelW + gap;
                }
                for (int i = 0; i < r.Values.Count; i++)
                {
                    using var vb = new SolidBrush(r.Values[i].Color);
                    g.DrawString(r.Values[i].Text, fValue, vb, x, y, fmt);
                    x += colW[i] + gap;
                }
                y += lineH;
            }
        }
        Present(bmp);
    }

    static GraphicsPath Rounded(RectangleF r, float rad)
    {
        var p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    // ------------------------------------------------------------------ layered window plumbing

    [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct SIZE { public int Cx, Cy; }
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct BLEND { public byte Op, Flags, Alpha, Format; }

    [DllImport("user32.dll", SetLastError = true)]
    static extern bool UpdateLayeredWindow(IntPtr hwnd, IntPtr hdcDst, IntPtr pptDst, ref SIZE size, IntPtr hdcSrc, ref POINT src, int key, ref BLEND blend, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr hwnd);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    void Present(Bitmap bmp)
    {
        _size = bmp.Size;
        if (!_placed)
        {
            var at = Resolve(_size);
            SetWindowPos(Handle, IntPtr.Zero, at.X, at.Y, 0, 0, 0x0001 | 0x0004 | 0x0010 /* NOSIZE | NOZORDER | NOACTIVATE */);
            _placed = true;
        }
        IntPtr screen = GetDC(IntPtr.Zero), mem = CreateCompatibleDC(screen), hbmp = bmp.GetHbitmap(Color.FromArgb(0)), old = SelectObject(mem, hbmp);
        try
        {
            var size = new SIZE { Cx = bmp.Width, Cy = bmp.Height };
            var src = new POINT();
            var blend = new BLEND { Op = 0, Flags = 0, Alpha = 255, Format = 1 /* AC_SRC_ALPHA */ };
            // no destination point: the window stays where the user dragged it, only its picture and size change
            UpdateLayeredWindow(Handle, screen, IntPtr.Zero, ref size, mem, ref src, 0, ref blend, 2 /* ULW_ALPHA */);
        }
        finally
        {
            SelectObject(mem, old);
            DeleteObject(hbmp);
            DeleteDC(mem);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            _timer.Dispose();
            _sampler.Dispose();
        }
        base.Dispose(disposing);
    }
}
