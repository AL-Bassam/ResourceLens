using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

namespace ResourceLens;

/// <summary>Small Win32 helpers of the Phase 4 windows (tray icon, card, widget).</summary>
internal static class BgNative
{
    [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
    [DllImport("user32.dll")] static extern uint GetGuiResources(IntPtr process, uint flags);
    [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(Point pt, uint flags);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    /// <summary>Edge length of a small icon at the system DPI (16 at 100%, 20 at 125%, 24 at 150%, 32 at 200%).</summary>
    public static int SmallIconSize()
    {
        try
        {
            int s = GetSystemMetricsForDpi(49 /* SM_CXSMICON */, GetDpiForSystem());
            return s is >= 16 and <= 64 ? s : 16;
        }
        catch { return 16; }
    }

    /// <summary>Above (or no longer above) every other window, without moving, resizing or activating it.</summary>
    public static void SetTopMost(IntPtr hwnd, bool top = true) =>
        SetWindowPos(hwnd, new IntPtr(top ? -1 : -2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 /* NOSIZE | NOMOVE | NOACTIVATE */);

    /// <summary>Effective DPI of the monitor holding a point (96 when it cannot be read).</summary>
    public static int DpiAt(Point pt)
    {
        try
        {
            IntPtr mon = MonitorFromPoint(pt, 2 /* MONITOR_DEFAULTTONEAREST */);
            if (mon != IntPtr.Zero && GetDpiForMonitor(mon, 0 /* MDT_EFFECTIVE_DPI */, out uint x, out _) == 0 && x >= 48) return (int)x;
        }
        catch { }
        return 96;
    }

    /// <summary>GDI and USER object counts of this process (GR_GDIOBJECTS, GR_USEROBJECTS): the leak detector.</summary>
    public static (int Gdi, int User) HandleCounts()
    {
        IntPtr p = System.Diagnostics.Process.GetCurrentProcess().Handle;
        return ((int)GetGuiResources(p, 0), (int)GetGuiResources(p, 1));
    }
}

/// <summary>Colours of the busy-ness levels used outside the page (tray icon, card, widget).</summary>
internal static class BgLevel
{
    /// <summary>
    /// The tray icon, tray card and widget colours, from the one threshold definition (<see cref="Thresholds"/>): red at
    /// the CPU alert level, amber <see cref="Thresholds.CpuMargin"/> points below it (the dashboard's --bad / --warn).
    /// </summary>
    public static Color ForCpu(double pct, int alertCpuPercent) =>
        pct >= alertCpuPercent ? Color.FromArgb(239, 68, 68) : pct >= alertCpuPercent - Thresholds.CpuMargin ? Color.FromArgb(245, 158, 11) : Color.FromArgb(99, 102, 241);

    /// <summary>The temperature colour, from <see cref="Thresholds"/> (red at the temperature alert, amber below it).</summary>
    public static Color ForTemp(double? c, AppSettings s) => Thresholds.Level("temp", c, s) switch
    {
        2 => Color.FromArgb(248, 113, 113),
        1 => Color.FromArgb(251, 191, 36),
        0 => Color.FromArgb(74, 222, 128),
        _ => Color.Gray,
    };
}

/// <summary>Draws the live tray icon: the CPU load as a number on a rounded square.</summary>
internal static class TrayIconArt
{
    /// <summary>What is drawn: 0–99 (a full 100% shows as 99, two digits is all a 16-pixel icon holds).</summary>
    public static int Shown(double? cpu) => cpu is null ? 0 : (int)Math.Min(99, Math.Round(Math.Max(0, cpu.Value)));

    public static Bitmap Render(int size, int number, Color fill, bool paused)
    {
        var bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.Clear(Color.Transparent);

        Color bg = paused ? Color.FromArgb(107, 114, 128) : fill;
        using (var path = Rounded(new RectangleF(0.5f, 0.5f, size - 1f, size - 1f), size * 0.24f))
        using (var brush = new SolidBrush(bg))
            g.FillPath(brush, path);

        // dark text on the amber (white on amber is hard to read), white on the others
        double lum = (0.299 * bg.R + 0.587 * bg.G + 0.114 * bg.B) / 255;
        using var text = new SolidBrush(lum > 0.62 ? Color.FromArgb(17, 24, 39) : Color.White);
        string s = number.ToString(System.Globalization.CultureInfo.InvariantCulture);
        float px = s.Length == 1 ? size * 0.80f : size * 0.64f;
        using var font = new Font("Segoe UI", px, FontStyle.Bold, GraphicsUnit.Pixel);
        using var fmt = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        // digits sit on the baseline, so the line box is centred a little low: lift the text by a twentieth
        // when paused the badge takes the lower-right corner, so the number moves up and to the left
        float dx = paused ? -size * 0.07f : 0f, dy = paused ? -size * 0.12f : -size * 0.04f;
        g.DrawString(s, font, text, new RectangleF(dx, dy, size, size), fmt);

        if (paused)
        {
            float d = size * 0.42f, x = size - d, y = size - d;
            using (var ring = new SolidBrush(Color.White)) g.FillEllipse(ring, x - 0.5f, y - 0.5f, d + 1f, d + 1f);
            using (var amber = new SolidBrush(Color.FromArgb(245, 158, 11))) g.FillEllipse(amber, x + d * 0.06f, y + d * 0.06f, d * 0.88f, d * 0.88f);
            using var bar = new SolidBrush(Color.FromArgb(17, 24, 39));
            float bw = Math.Max(1f, d * 0.14f), bh = d * 0.46f, by = y + (d - bh) / 2;
            g.FillRectangle(bar, x + d * 0.5f - bw * 1.4f, by, bw, bh);
            g.FillRectangle(bar, x + d * 0.5f + bw * 0.4f, by, bw, bh);
        }
        return bmp;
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
}

/// <summary>
/// Puts the rendered icon on a NotifyIcon. A new picture is made only when what it shows changes (the number, its
/// colour, the pause badge or the icon size); the icon it replaces is destroyed straight away, so the process holds
/// exactly one icon handle however long it runs.
/// </summary>
internal sealed class TrayIconManager : IDisposable
{
    readonly NotifyIcon _tray;
    Icon? _icon;
    IntPtr _handle;
    string _key = "";

    public TrayIconManager(NotifyIcon tray) => _tray = tray;

    /// <summary>The live icon is on the tray now.</summary>
    public bool Active => _icon is not null;

    /// <summary>Handles created so far (a test hook: it grows, the process's handle count must not).</summary>
    public int Renders { get; private set; }

    public void Show(double? cpu, bool paused, int alertCpuPercent, int size)
    {
        int n = TrayIconArt.Shown(cpu);
        Color fill = BgLevel.ForCpu(cpu ?? 0, alertCpuPercent);
        string key = $"{size}|{n}|{fill.ToArgb():x}|{paused}";
        if (key == _key && _icon is not null) return;
        _key = key;
        using var bmp = TrayIconArt.Render(size, n, fill, paused);
        IntPtr h = bmp.GetHicon();
        var icon = Icon.FromHandle(h); // does not own h: it is destroyed below, once the tray holds the new one
        var oldHandle = _handle;
        _tray.Icon = icon;
        _icon = icon;
        _handle = h;
        Renders++;
        if (oldHandle != IntPtr.Zero) BgNative.DestroyIcon(oldHandle);
    }

    /// <summary>Hands the tray back to the caller's icon and frees ours.</summary>
    public void Release(Icon replacement)
    {
        if (_icon is null) return;
        _tray.Icon = replacement;
        _icon.Dispose();
        _icon = null;
        if (_handle != IntPtr.Zero) BgNative.DestroyIcon(_handle);
        _handle = IntPtr.Zero;
        _key = "";
    }

    public void Dispose()
    {
        _icon?.Dispose();
        _icon = null;
        if (_handle != IntPtr.Zero) BgNative.DestroyIcon(_handle);
        _handle = IntPtr.Zero;
    }
}
