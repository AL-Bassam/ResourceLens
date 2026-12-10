using System.Drawing.Imaging;
using System.Text;
using System.Text.Json;

namespace ResourceLens;

/// <summary>
/// The parts of `--selftest` that cover Phase 4: the shortcut text, the new settings' limits, the CSV writer and its
/// formula guard, the tray icon pictures at every size, and that making many icons leaves the handle counts where they
/// were. Nothing here registers a shortcut or shows a window.
/// </summary>
internal static partial class SelfTest
{
    static bool CheckBackground(StringBuilder sb)
    {
        var c = new Checks(sb, "background");
        try
        {
            // ---- shortcut text
            foreach (var (text, canon) in new[]
            {
                ("Ctrl+Alt+R", "Ctrl+Alt+R"), ("ctrl+alt+r", "Ctrl+Alt+R"), (" Alt + Ctrl + F12 ", "Ctrl+Alt+F12"),
                ("Win+Shift+Space", "Shift+Win+Space"), ("Ctrl+Alt+Shift+Win+9", "Ctrl+Alt+Shift+Win+9"), ("control+Delete", "Ctrl+Delete"), ("Ctrl+F24", "Ctrl+F24"),
            })
            {
                bool ok = HotkeySpec.TryParse(text, out _, out _, out string got);
                c.That($"accepts '{text}'", ok && got == canon, got);
            }
            foreach (string bad in new[]
            {
                "", " ", "R", "Shift+R", "Ctrl+", "+R", "Ctrl+Ctrl+R", "Ctrl+A+B", "Ctrl+F25", "Ctrl+F0", "Ctrl+Esc", "Ctrl+Alt", "Ctrl+\u0001A", "Ctrl+Alt+" + new string('x', 60),
                "Ctrl+Alt+Shift+Win", "Ctrl + Alt + ;", "Ctrl+Alt+Numpad1", "Ctrl+Alt+R\u0000",
            })
                c.That($"refuses '{bad.Replace('\u0001', '?').Replace('\u0000', '?')}'", !HotkeySpec.TryParse(bad, out _, out _, out _));
            c.That("null refused", !HotkeySpec.TryParse(null, out _, out _, out _));
            HotkeySpec.TryParse("Ctrl+Alt+Shift+F5", out uint mods, out uint vk, out _);
            c.That("modifier bits and key code", mods == (HotkeySpec.Ctrl | HotkeySpec.Alt | HotkeySpec.Shift) && vk == 0x74, $"{mods} {vk}");

            // ---- settings limits
            var s = new AppSettings
            {
                WidgetOpacity = 5, WidgetScale = 999, WidgetItems = new() { "cpu", "bogus", "cpu", "net" },
                ShowHotkey = "Shift+A", WidgetMonitor = "bad\u0001name",
            };
            for (int i = 0; i < 40; i++) s.WidgetPositions[$"DISPLAY{i}"] = new WidgetPos { X = i * 1_000_000, Y = -5_000_000 };
            s.WidgetPositions["bad\u0002key"] = new WidgetPos();
            s.Normalize();
            c.That("opacity clamped", s.WidgetOpacity == 10, s.WidgetOpacity.ToString());
            c.That("scale clamped", s.WidgetScale == 200, s.WidgetScale.ToString());
            c.That("items filtered and de-duplicated", string.Join(",", s.WidgetItems) == "cpu,net", string.Join(",", s.WidgetItems));
            c.That("an invalid shortcut is dropped", s.ShowHotkey == "");
            c.That("a monitor name with control characters is dropped", s.WidgetMonitor == "");
            c.That("positions capped and bounded", s.WidgetPositions.Count == AppSettings.MaxWidgetMonitors
                && s.WidgetPositions.Values.All(p => Math.Abs(p.X) <= 100_000 && Math.Abs(p.Y) <= 100_000) && !s.WidgetPositions.ContainsKey("bad\u0002key"));
            c.That("a valid shortcut is stored canonically", new Func<bool>(() => { var t = new AppSettings { ShowHotkey = "alt+ctrl+q" }; t.Normalize(); return t.ShowHotkey == "Ctrl+Alt+Q"; })());
            var fresh = new AppSettings();
            c.That("defaults: no shortcut, widget off, icon and card on", fresh.ShowHotkey == "" && !fresh.WidgetEnabled && fresh.LiveTrayIcon && fresh.TrayCard);
            var round = JsonSerializer.Deserialize<AppSettings>(JsonSerializer.Serialize(s));
            c.That("settings round-trip through JSON", round is not null && round.WidgetPositions.Count == s.WidgetPositions.Count);
            var older = JsonSerializer.Deserialize<AppSettings>("{\"language\":\"ar\",\"overlayEnabled\":true}")!;
            older.Normalize();
            c.That("a settings file from before Phase 4 loads with the defaults", older.ShowHotkey == "" && !older.WidgetEnabled && older.WidgetItems.Count > 0 && older.WidgetOpacity == 85);

            // ---- CSV
            c.That("formula '=' guarded", CsvExport.Escape("=1+1") == "'=1+1");
            foreach (string lead in new[] { "+1", "-1", "@SUM(A1)", "\tx" })
                c.That($"formula '{lead.Replace("\t", "\\t")}' guarded", CsvExport.Escape(lead).TrimStart('"').StartsWith("'" + lead[0]));
            c.That("CR-led cell guarded and quoted", CsvExport.Escape("\rx") == "\"'\rx\"", CsvExport.Escape("\rx"));
            c.That("comma quoted", CsvExport.Escape("a,b") == "\"a,b\"");
            c.That("quote doubled", CsvExport.Escape("a\"b") == "\"a\"\"b\"");
            c.That("newline quoted", CsvExport.Escape("a\nb") == "\"a\nb\"");
            c.That("plain text unchanged", CsvExport.Escape("chrome.exe") == "chrome.exe");
            c.That("Arabic text unchanged", CsvExport.Escape("المعالج") == "المعالج");
            c.That("a minus sign in the middle is not touched", CsvExport.Escape("a-b") == "a-b");
            c.That("numbers are never prefixed", CsvExport.Cell(-3.0) == "-3" && CsvExport.Cell(-2.5) == "-2.5" && CsvExport.Cell(12L) == "12");
            c.That("numbers use '.' whatever the language", CsvExport.Cell(1234.5) == "1234.5");
            c.That("not-a-number is empty", CsvExport.Cell(double.NaN) == "" && CsvExport.Cell(null) == "");

            using (var doc = JsonDocument.Parse("{\"name\":\"live\",\"header\":[\"app\",\"cpu\"],\"rows\":[[\"=cmd|' /C calc'!A0\",1.5],[\"x\",null],[\"المعالج\"]]}"))
            {
                var table = CsvExport.Parse(doc.RootElement, out string err);
                c.That("a valid table is accepted", table is not null && table.Rows.Count == 3 && err == "", err);
                if (table is not null)
                {
                    string file = Path.Combine(Path.GetTempPath(), $"rl-selftest-{Environment.ProcessId}.csv");
                    try
                    {
                        CsvExport.Write(file, table);
                        byte[] bytes = File.ReadAllBytes(file);
                        c.That("UTF-8 byte-order mark", bytes.Length > 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF);
                        string text = new UTF8Encoding(false).GetString(bytes, 3, bytes.Length - 3);
                        string[] lines = text.Split("\r\n");
                        c.That("CRLF line ends, one line per row and a closing one", lines.Length == 5 && lines[4] == "", lines.Length.ToString());
                        c.That("header line", lines[0] == "app,cpu", lines[0]);
                        c.That("a formula in a cell is written inert", lines[1].StartsWith("'=cmd"), lines[1]);
                        c.That("a short row is padded", lines[3] == "المعالج,", lines[3]);
                    }
                    finally { try { File.Delete(file); } catch { } }
                }
            }
            bool Refused(string json, string? code = null)
            {
                using var d = JsonDocument.Parse(json);
                try { return CsvExport.Parse(d.RootElement, out string e) is null && (code is null || e == code); }
                catch (FormatException) { return true; }
            }
            c.That("missing name refused", Refused("{\"header\":[\"a\"],\"rows\":[]}"));
            c.That("name with a path refused", Refused("{\"name\":\"..\\\\x\",\"header\":[\"a\"],\"rows\":[]}"));
            c.That("name with a slash refused", Refused("{\"name\":\"a/b\",\"header\":[\"a\"],\"rows\":[]}"));
            c.That("empty header refused", Refused("{\"name\":\"x\",\"header\":[],\"rows\":[]}"));
            c.That("a non-text heading refused", Refused("{\"name\":\"x\",\"header\":[1],\"rows\":[]}"));
            c.That("a row longer than the header refused", Refused("{\"name\":\"x\",\"header\":[\"a\"],\"rows\":[[1,2]]}"));
            c.That("an object in a cell refused", Refused("{\"name\":\"x\",\"header\":[\"a\"],\"rows\":[[{\"k\":1}]]}"));
            c.That("rows that are not arrays refused", Refused("{\"name\":\"x\",\"header\":[\"a\"],\"rows\":[\"no\"]}"));
            c.That("a body that is not an object refused", Refused("[1,2]"));
            var big = new StringBuilder("{\"name\":\"x\",\"header\":[\"a\"],\"rows\":[");
            for (int i = 0; i <= CsvExport.MaxRows; i++) big.Append(i == 0 ? "[1]" : ",[1]");
            big.Append("]}");
            c.That("more rows than the limit refused", Refused(big.ToString(), "too-big"));

            // ---- tray icon pictures and handles
            foreach (int size in new[] { 16, 20, 24, 32 })
                foreach (var (n, paused) in new[] { (0, false), (7, false), (42, false), (99, false), (42, true) })
                {
                    using var bmp = TrayIconArt.Render(size, n, BgLevel.ForCpu(n, 90), paused);
                    int opaque = 0;
                    for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) if (bmp.GetPixel(x, y).A > 200) opaque++;
                    c.That($"icon {size}px '{n}'{(paused ? " paused" : "")} is drawn", bmp.Width == size && bmp.Height == size && opaque > size * size / 2, $"{opaque} opaque pixels");
                }
            using (var a = TrayIconArt.Render(16, 8, Color.Blue, false))
            using (var b = TrayIconArt.Render(16, 88, Color.Blue, false))
            {
                bool differ = false;
                for (int y = 0; y < 16 && !differ; y++) for (int x = 0; x < 16; x++) if (a.GetPixel(x, y) != b.GetPixel(x, y)) { differ = true; break; }
                c.That("different numbers give different pictures", differ);
            }
            c.That("the shown number is 0-99", TrayIconArt.Shown(100) == 99 && TrayIconArt.Shown(-4) == 0 && TrayIconArt.Shown(null) == 0 && TrayIconArt.Shown(41.6) == 42);

            using (var ni = new NotifyIcon { Visible = false })
            using (var mgr = new TrayIconManager(ni))
            {
                int[] sizes = { 16, 20, 24, 32 };
                for (int i = 0; i < 30; i++) mgr.Show(i % 100, i % 7 == 0, 90, sizes[i % 4]); // warm-up: GDI+ and the font cache settle
                var (g0, u0) = BgNative.HandleCounts();
                for (int i = 0; i < 400; i++) mgr.Show((i * 7) % 100, i % 11 == 0, 90, sizes[i % 4]);
                var (g1, u1) = BgNative.HandleCounts();
                c.That("400 icon changes leave the handle counts flat", Math.Abs(g1 - g0) <= 3 && Math.Abs(u1 - u0) <= 3, $"GDI {g0}->{g1}, USER {u0}->{u1}");
                c.That("an unchanged picture is not made again", new Func<bool>(() => { int r = mgr.Renders; mgr.Show(0, false, 90, 16); mgr.Show(0, false, 90, 16); return mgr.Renders - r <= 1; })());
                mgr.Release(SystemIcons.Application);
                c.That("releasing hands the tray back", !mgr.Active);
                var (g2, u2) = BgNative.HandleCounts();
                sb.AppendLine($"  tray icon handles: GDI {g0}->{g1}->{g2}, USER {u0}->{u1}->{u2} over {mgr.Renders} pictures");
            }

            // ---- a picture sheet to look at, on request only (RESOURCELENS_ICONSHEET=<png path>)
            if (Environment.GetEnvironmentVariable("RESOURCELENS_ICONSHEET") is { Length: > 0 } sheet) IconSheet(sheet);
        }
        catch (Exception ex) { c.That("no exception", false, ex.ToString()); }
        return c.Done();
    }

    /// <summary>The icon at 16, 20, 24 and 32 px on a dark and a light taskbar, each enlarged 6 times without smoothing (to judge legibility).</summary>
    static void IconSheet(string path)
    {
        const int Zoom = 6;
        int[] sizes = { 16, 20, 24, 32 };
        var rows = new (int n, double cpu, bool paused)[] { (4, 4, false), (37, 37, false), (88, 88, false), (99, 100, false), (42, 42, true) };
        using var sheet = new Bitmap(sizes.Sum(s => s * Zoom + 16) * 2 + 24, rows.Length * (32 * Zoom + 12) + 12);
        using var g = Graphics.FromImage(sheet);
        g.Clear(Color.Gray);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
        for (int half = 0; half < 2; half++)
        {
            int x0 = 8 + half * (sheet.Width / 2);
            using (var back = new SolidBrush(half == 0 ? Color.FromArgb(32, 32, 32) : Color.FromArgb(243, 243, 243)))
                g.FillRectangle(back, half * (sheet.Width / 2), 0, sheet.Width / 2, sheet.Height);
            for (int r = 0; r < rows.Length; r++)
            {
                int x = x0, y = 6 + r * (32 * Zoom + 12);
                foreach (int size in sizes)
                {
                    using var bmp = TrayIconArt.Render(size, rows[r].n, BgLevel.ForCpu(rows[r].cpu, 90), rows[r].paused);
                    g.DrawImage(bmp, new Rectangle(x, y, size * Zoom, size * Zoom), 0, 0, size, size, GraphicsUnit.Pixel);
                    x += size * Zoom + 16;
                }
            }
        }
        sheet.Save(path, ImageFormat.Png);
    }
}
