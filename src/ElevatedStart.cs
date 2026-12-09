using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace ResourceLens;

/// <summary>
/// What an elevated ResourceLens process accepts from its own command line. The same exe runs elevated through the
/// logon task, through "restart with administrator rights", and for anyone who answers a UAC prompt for it, so an
/// elevated start must not turn into "write this file anywhere" or "run this diagnostic as administrator":
/// every switch that writes to a path named on the command line, or runs a diagnostic, is refused there.
/// `--selftest-admin` is the one diagnostic meant to run elevated; it writes only its fixed report, through
/// <see cref="WriteNewFile"/>.
/// </summary>
internal static class ElevatedStart
{
    /// <summary>Refused as they are (exact switch, or the switch followed by "=").</summary>
    static readonly string[] Refused =
    [
        "--check",          // --check=<folder>: report, exports and pictures written to any folder
        "--check-size",     // window size for --check pictures
        "--shots",          // --check pictures
        "--startup-trace",  // --startup-trace=<file>: written to any path
        "--selftest",       // the ordinary self-test (its own report, its own data); --selftest-admin is separate
        "--bench",
        "--probe-sensors",
        "--acpi",           // --acpi=on|off, for --probe-sensors
        "--devserver",      // the debug build's local web server
    ];

    /// <summary>The first switch an elevated process refuses, or null when every switch is accepted.</summary>
    public static string? RefusedSwitch(string[] args)
    {
        foreach (var a in args)
            foreach (var r in Refused)
                if (a.Equals(r, StringComparison.OrdinalIgnoreCase) || a.StartsWith(r + "=", StringComparison.OrdinalIgnoreCase))
                    return r;
        return null;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int GetFinalPathNameByHandleW(SafeFileHandle h, StringBuilder buf, int size, int flags);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern int GetLongPathNameW(string shortPath, StringBuilder buf, int size);

    [DllImport("kernel32.dll", SetLastError = true)]
    static extern bool SetFileInformationByHandle(SafeFileHandle h, int infoClass, ref byte deleteFile, int size);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    const uint GENERIC_WRITE = 0x40000000, DELETE = 0x00010000, CREATE_NEW = 1, FILE_ATTRIBUTE_NORMAL = 0x80;

    /// <summary>
    /// Writes a new file at exactly <paramref name="path"/> from an elevated process, in a folder the user can write
    /// to (the report of `--selftest-admin` in %TEMP%). Whatever has that name already is removed first (a link is
    /// removed, not followed); the file is then created new — never opened if it exists — and, once open, its real
    /// location is compared with the intended one. If a link or junction sent it elsewhere, the new file is deleted
    /// again and nothing is written. Returns false when the file was not written.
    /// </summary>
    public static bool WriteNewFile(string path, string text)
    {
        string full = Path.GetFullPath(path);
        try { if (File.Exists(full) || Directory.Exists(full)) File.Delete(full); } catch { return false; }
        // Created new (never an existing file opened), with the right to delete it again through this same handle.
        var h = CreateFileW(full, GENERIC_WRITE | DELETE, 0, IntPtr.Zero, CREATE_NEW, FILE_ATTRIBUTE_NORMAL, IntPtr.Zero);
        if (h.IsInvalid) { h.Dispose(); return false; }
        using var fs = new FileStream(h, FileAccess.Write);
        if (!SamePath(Final(h), LongName(Path.GetDirectoryName(full)!) is { } dir ? Path.Combine(dir, Path.GetFileName(full)) : null))
        {
            byte delete = 1;
            SetFileInformationByHandle(h, 4 /* FileDispositionInfo */, ref delete, 1); // removed when the handle closes
            return false;
        }
        fs.Write(new UTF8Encoding(false).GetBytes(text));
        return true;
    }

    static string? Final(SafeFileHandle h)
    {
        var sb = new StringBuilder(1024);
        int n = GetFinalPathNameByHandleW(h, sb, sb.Capacity, 0);
        if (n <= 0 || n >= sb.Capacity) return null;
        string s = sb.ToString();
        return s.StartsWith(@"\\?\UNC\", StringComparison.Ordinal) ? @"\\" + s[8..] : s.StartsWith(@"\\?\", StringComparison.Ordinal) ? s[4..] : s;
    }

    static string? LongName(string dir)
    {
        var sb = new StringBuilder(1024);
        int n = GetLongPathNameW(dir, sb, sb.Capacity);
        return n <= 0 || n >= sb.Capacity ? null : sb.ToString();
    }

    static bool SamePath(string? a, string? b) =>
        a is not null && b is not null && string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}
