using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ResourceLens;

/// <summary>
/// "Export this page to CSV": the page sends the table it is showing ({name, header[], rows[][]}); this validates it
/// (it comes from the page, so it is untrusted), asks where to save, and writes UTF-8 with a byte-order mark (Excel
/// then reads Arabic text correctly) with CRLF line ends. A text cell that starts with = + - @ tab or CR is prefixed
/// with an apostrophe so a spreadsheet never runs it as a formula.
/// </summary>
internal static partial class CsvExport
{
    public const int MaxRows = 200_000, MaxColumns = 64, MaxCells = 3_000_000, MaxCellChars = 4000, MaxHeaderChars = 200;

    public sealed record Table(string Name, List<string> Header, List<object?[]> Rows);

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9._-]{0,59}\z")]
    private static partial Regex NameRule();

    /// <summary>One text cell as it is written: formula-safe, then quoted when it needs to be.</summary>
    public static string Escape(string s)
    {
        var sb = new StringBuilder(s.Length + 2);
        foreach (char c in s) sb.Append(char.IsControl(c) && c is not ('\t' or '\r' or '\n') ? ' ' : c);
        s = sb.ToString();
        if (s.Length > 0 && s[0] is '=' or '+' or '-' or '@' or '\t' or '\r') s = "'" + s;
        bool quote = s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 || s.StartsWith(' ') || s.EndsWith(' ');
        return quote ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    /// <summary>A number the way a spreadsheet reads it in every locale: invariant, no thousands separator.</summary>
    public static string Number(double v) =>
        double.IsFinite(v) ? (v == Math.Floor(v) && Math.Abs(v) < 1e15 ? ((long)v).ToString(CultureInfo.InvariantCulture) : v.ToString("R", CultureInfo.InvariantCulture)) : "";

    public static string Cell(object? v) => v switch
    {
        null => "",
        string s => Escape(s.Length > MaxCellChars ? s[..MaxCellChars] : s),
        bool b => b ? "true" : "false",
        double d => Number(d),
        long l => l.ToString(CultureInfo.InvariantCulture),
        _ => Escape(Convert.ToString(v, CultureInfo.InvariantCulture) ?? ""),
    };

    /// <summary>Checks the page's table and copies it out; null with a short error code for anything that does not fit the limits.</summary>
    public static Table? Parse(JsonElement p, out string error)
    {
        error = "invalid";
        if (p.ValueKind != JsonValueKind.Object) return null;
        if (!p.TryGetProperty("name", out var n) || n.ValueKind != JsonValueKind.String || n.GetString() is not { } name || !NameRule().IsMatch(name)) return null;
        if (!p.TryGetProperty("header", out var h) || h.ValueKind != JsonValueKind.Array || h.GetArrayLength() is 0 or > MaxColumns) return null;
        var header = new List<string>();
        foreach (var c in h.EnumerateArray())
        {
            if (c.ValueKind != JsonValueKind.String) return null;
            string t = c.GetString()!;
            header.Add(t.Length > MaxHeaderChars ? t[..MaxHeaderChars] : t);
        }
        if (!p.TryGetProperty("rows", out var r) || r.ValueKind != JsonValueKind.Array) return null;
        int count = r.GetArrayLength();
        if (count > MaxRows || (long)count * header.Count > MaxCells) { error = "too-big"; return null; }
        var rows = new List<object?[]>(count);
        foreach (var row in r.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() > header.Count) return null;
            var cells = new object?[header.Count];
            int i = 0;
            foreach (var c in row.EnumerateArray())
            {
                cells[i++] = c.ValueKind switch
                {
                    JsonValueKind.String => c.GetString(),
                    JsonValueKind.Number => c.TryGetInt64(out long l) ? l : c.GetDouble(),
                    JsonValueKind.True => true,
                    JsonValueKind.False => false,
                    JsonValueKind.Null => null,
                    _ => throw new FormatException("cell"), // an object or array inside a cell
                };
            }
            rows.Add(cells);
        }
        error = "";
        return new Table(name, header, rows);
    }

    public static void Write(string path, Table t)
    {
        using var w = new StreamWriter(path, false, new UTF8Encoding(true)) { NewLine = "\r\n" };
        w.WriteLine(string.Join(',', t.Header.Select(Escape)));
        foreach (var row in t.Rows) w.WriteLine(string.Join(',', row.Select(Cell)));
    }

    /// <summary>The bridge's "exportPageCsv" (UI thread): validate, ask where, write. Never throws for a bad request.</summary>
    public static object Save(IWin32Window owner, JsonElement p)
    {
        Table? table;
        string error;
        try { table = Parse(p, out error); }
        catch (FormatException) { table = null; error = "invalid"; }
        if (table is null) return new { ok = false, error };
        using var dlg = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv",
            FileName = $"ResourceLens-{table.Name}-{DateTime.Now:yyyyMMdd-HHmm}.csv",
        };
        if (dlg.ShowDialog(owner) != DialogResult.OK) return new { ok = true, cancelled = true };
        try { Write(dlg.FileName, table); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log.Write("export page csv", ex);
            return new { ok = false, error = "write-failed" };
        }
        return new { ok = true, path = dlg.FileName, rows = table.Rows.Count };
    }
}
