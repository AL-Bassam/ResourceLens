using System.Drawing.Drawing2D;
using System.Drawing.Text;

namespace ResourceLens;

/// <summary>
/// The card that appears while the pointer rests on the tray icon: CPU, memory, GPU, disk, network and temperature,
/// the busiest applications, and whether recording is paused. A small borderless window that never takes focus; it
/// goes away when the pointer has left the icon (a short timer that runs only while the card is visible).
/// </summary>
internal sealed class TrayCard : Form
{
    sealed record Row(string Label, string Value, double? Frac, Color Color);

    readonly System.Windows.Forms.Timer _watch = new() { Interval = 150 };
    List<Row> _rows = new();
    string _title = "ResourceLens", _status = "";
    bool _ar, _dark;
    float _scale = 1f;
    long _lastMove;

    public TrayCard()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        DoubleBuffered = true;
        Text = "ResourceLens card";
        _watch.Tick += (_, _) => { if (!Visible) { _watch.Stop(); return; } if (Environment.TickCount64 - _lastMove > 450 && !Bounds.Contains(Cursor.Position)) HideCard(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ClassStyle |= 0x20000;                // CS_DROPSHADOW
            cp.ExStyle |= 0x80 | 0x08000000;         // TOOLWINDOW (no Alt-Tab) | NOACTIVATE
            return cp;
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x02E0) return; // WM_DPICHANGED: this card sizes itself from the monitor it opens on
        if (m.Msg == 0x0021) { m.Result = (IntPtr)3; return; } // WM_MOUSEACTIVATE: MA_NOACTIVATE
        base.WndProc(ref m);
    }

    /// <summary>The pointer is still moving over the icon: keep the card, and refresh what it shows.</summary>
    public void Touch(LiveSnapshot? s, PauseState pause, AppSettings set, bool dark, Point cursor)
    {
        _lastMove = Environment.TickCount64;
        _ar = set.Language == "ar";
        _dark = dark;
        Fill(s, pause, set);
        if (!Visible) Open(cursor);
        else Invalidate();
    }

    /// <summary>New data while the card is up (called from the collector's update).</summary>
    public void Refresh(LiveSnapshot? s, PauseState pause, AppSettings set)
    {
        if (!Visible) return;
        Fill(s, pause, set);
        Invalidate();
    }

    public void HideCard()
    {
        _watch.Stop();
        if (Visible) Hide();
    }

    // ------------------------------------------------------------------ content

    static string Pct(double? v) => v is null ? "—" : $"{v.Value:0}%";
    static string Rate(double? b) => b is null ? "—" : b >= 1048576 ? $"{b / 1048576:0.0} MB/s" : $"{b / 1024:0} KB/s";
    static string Gb(double b) => b >= 1073741824 ? $"{b / 1073741824:0.0} GB" : $"{b / 1048576:0} MB";

    void Fill(LiveSnapshot? s, PauseState pause, AppSettings set)
    {
        bool ar = _ar;
        var rows = new List<Row>();
        _title = "ResourceLens";
        _status = pause.Paused
            ? (ar ? "التسجيل متوقف مؤقتاً" : "Recording is paused")
            : (ar ? $"يسجّل كل {set.IntervalSeconds} ث" : $"Recording every {set.IntervalSeconds} s");
        if (s is null) { _rows = new() { new Row(ar ? "لا بيانات بعد" : "No data yet", "", null, Color.Gray) }; return; }

        rows.Add(new Row(ar ? "المعالج" : "CPU", Pct(s.Cpu), (s.Cpu ?? 0) / 100, BgLevel.ForCpu(s.Cpu ?? 0, set.AlertCpuPercent)));
        double memPct = s.MemUsed * 100.0 / Math.Max(1, s.MemTotal);
        rows.Add(new Row(ar ? "الذاكرة" : "Memory", $"{Gb(s.MemUsed)} / {Gb(s.MemTotal)}  ({memPct:0}%)", memPct / 100, Color.FromArgb(34, 211, 238)));
        if (s.Gpu is not null) rows.Add(new Row(ar ? "كرت الشاشة" : "GPU", Pct(s.Gpu), s.Gpu / 100, Color.FromArgb(244, 114, 182)));
        if (s.DiskR is not null || s.DiskW is not null)
            rows.Add(new Row(ar ? "القرص" : "Disk", $"↓ {Rate(s.DiskR)}   ↑ {Rate(s.DiskW)}", null, Color.FromArgb(251, 191, 36)));
        if (s.NetRx is not null || s.NetTx is not null)
            rows.Add(new Row(ar ? "الشبكة" : "Network", $"↓ {Rate(s.NetRx)}   ↑ {Rate(s.NetTx)}", null, Color.FromArgb(52, 211, 153)));
        if (s.Sensors is { } sn && (sn.CpuTemp is not null || sn.GpuTemp is not null))
        {
            string t = string.Join("   ", new[]
            {
                sn.CpuTemp is { } ct ? $"CPU {ct:0}°C" : null,
                sn.GpuTemp is { } gt ? $"GPU {gt:0}°C" : null,
            }.Where(x => x is not null));
            rows.Add(new Row(ar ? "الحرارة" : "Temp", t, null, BgLevel.ForTemp(sn.CpuTemp ?? sn.GpuTemp, set)));
        }
        foreach (var p in s.Processes.OrderByDescending(p => p.Cpu).Take(3).Where(p => p.Cpu >= 0.5))
            rows.Add(new Row("  " + (p.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? p.Name[..^4] : p.Name), $"{p.Cpu:0.0}%", null, Color.Gray));
        _rows = rows;
    }

    // ------------------------------------------------------------------ geometry and painting

    Font F(float pt, FontStyle st = FontStyle.Regular) => new("Segoe UI", pt * _scale, st, GraphicsUnit.Point);

    void Open(Point cursor)
    {
        _scale = BgNative.DpiAt(cursor) / 96f;
        int w = (int)(300 * _scale);
        int h = (int)((50 + _rows.Count * 22 + 8) * _scale);
        var screen = Screen.FromPoint(cursor);
        var wa = screen.WorkingArea;
        var full = screen.Bounds;
        int gap = (int)(8 * _scale);
        int x = Math.Clamp(cursor.X - w / 2, wa.Left + gap, Math.Max(wa.Left + gap, wa.Right - w - gap));
        int y;
        // above the taskbar when it is at the bottom, below it when at the top; beside it when it is at a side
        if (wa.Bottom < full.Bottom) y = wa.Bottom - h - gap;
        else if (wa.Top > full.Top) y = wa.Top + gap;
        else y = Math.Clamp(cursor.Y - h / 2, wa.Top + gap, Math.Max(wa.Top + gap, wa.Bottom - h - gap));
        if (wa.Left > full.Left) x = wa.Left + gap;
        else if (wa.Right < full.Right) x = wa.Right - w - gap;
        SetBounds(x, y, w, h);
        Region?.Dispose();
        using (var path = RoundedPath(new RectangleF(0, 0, w, h), 10 * _scale)) Region = new Region(path);
        if (!Visible) Show();
        BgNative.SetTopMost(Handle);
        _watch.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        Color bg = _dark ? Color.FromArgb(20, 23, 31) : Color.FromArgb(250, 251, 253);
        Color fg = _dark ? Color.FromArgb(232, 234, 240) : Color.FromArgb(15, 23, 42);
        Color muted = _dark ? Color.FromArgb(150, 158, 175) : Color.FromArgb(100, 110, 130);
        Color track = _dark ? Color.FromArgb(46, 51, 64) : Color.FromArgb(226, 230, 238);
        g.Clear(bg);
        float s = _scale, pad = 14 * s, w = Width;
        using var fT = F(10f, FontStyle.Bold);
        using var fS = F(8.5f);
        using var fL = F(9f);
        using var fV = F(9f, FontStyle.Bold);
        using var near = new StringFormat(StringFormat.GenericTypographic) { Alignment = _ar ? StringAlignment.Far : StringAlignment.Near, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
        using var far = new StringFormat(StringFormat.GenericTypographic) { Alignment = _ar ? StringAlignment.Near : StringAlignment.Far, FormatFlags = StringFormatFlags.NoWrap | StringFormatFlags.MeasureTrailingSpaces };
        using var textB = new SolidBrush(fg);
        using var mutedB = new SolidBrush(muted);

        float y = 10 * s;
        var inner = new RectangleF(pad, y, w - pad * 2, 20 * s);
        g.DrawString(_title, fT, textB, inner, near);
        y += 20 * s;
        g.DrawString(_status, fS, mutedB, new RectangleF(pad, y, w - pad * 2, 16 * s), near);
        y += 20 * s;
        foreach (var r in _rows)
        {
            var area = new RectangleF(pad, y, w - pad * 2, 20 * s);
            using (var lb = new SolidBrush(r.Frac is null && r.Label.StartsWith("  ") ? muted : r.Color)) g.FillEllipse(lb, _ar ? area.Right - 7 * s : area.Left, y + 7 * s, 7 * s, 7 * s);
            var labelArea = new RectangleF(area.Left + (_ar ? 0 : 12 * s), y, area.Width - 12 * s, 20 * s);
            g.DrawString(r.Label.TrimStart(), fL, mutedB, labelArea, near);
            g.DrawString(r.Value, fV, textB, new RectangleF(area.Left + (_ar ? 0 : 74 * s), y, area.Width - 74 * s, 20 * s), far);
            if (r.Frac is { } f)
            {
                float bx = area.Left + (_ar ? 0 : 12 * s), bw = area.Width - 12 * s - 0, by = y + 18 * s;
                using var tb = new SolidBrush(track);
                g.FillRectangle(tb, bx, by, bw, 2 * s);
                using var fb = new SolidBrush(r.Color);
                float fw = bw * (float)Math.Clamp(f, 0, 1);
                g.FillRectangle(fb, _ar ? bx + bw - fw : bx, by, fw, 2 * s);
            }
            y += 22 * s;
        }
        using var border = new Pen(Color.FromArgb(60, _dark ? Color.White : Color.Black), 1);
        using var bp = RoundedPath(new RectangleF(0.5f, 0.5f, Width - 1f, Height - 1f), 10 * s);
        g.DrawPath(border, bp);
    }

    static GraphicsPath RoundedPath(RectangleF r, float rad)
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

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _watch.Dispose(); Region?.Dispose(); }
        base.Dispose(disposing);
    }
}
