using System.Drawing;
using System.Drawing.Imaging;

namespace ResourceLens;

internal static class IconUtil
{
    static readonly Dictionary<string, byte[]?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A plain path on a local drive ("C:\…"). Every path that comes from the system or the user's data (a Run value, a
    /// shortcut's target, a process image, a path history saw, one the dashboard hands back) is checked with this before
    /// any file access: a share ("\\server\…", "\\?\UNC\…"), a device or extended path ("\\?\…", "\\.\…"), anything
    /// relative, and a drive letter mapped to a network share (DRIVE_REMOTE) are never touched — merely looking at a share
    /// connects to it (SMB or WebDAV, with the user's NTLM credentials). Security review 9, L1.
    /// </summary>
    public static bool IsLocalFile([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? path) =>
        IsLocalText(path) && LocalDrive(path[0]);

    /// <summary>The text part of <see cref="IsLocalFile"/> (for the self-test; no drive is asked).</summary>
    internal static bool IsLocalText([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? path) =>
        path is { Length: >= 4 and <= 1024 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\'
        && path.IndexOfAny(BadPathChars) < 0 && path.IndexOf(':', 2) < 0 && !path.Any(char.IsControl);

    static readonly char[] BadPathChars = { '"', '<', '>', '|', '*', '?', '/' };

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    static extern uint GetDriveTypeW(string root);

    /// <summary>
    /// The drive's type from the process's device map (no I/O for a mapped drive, so asking does not connect): a network
    /// drive (4, DRIVE_REMOTE) and a letter that is not a drive (0 unknown, 1 no root) are not local.
    /// </summary>
    internal static bool LocalDrive(char letter) => DriveTypeIsLocal(GetDriveTypeW(char.ToUpperInvariant(letter) + @":\"));

    /// <summary>The decision on a GetDriveType answer: fixed, removable, CD-ROM and RAM disks are local.</summary>
    internal static bool DriveTypeIsLocal(uint type) => type is 2 or 3 or 5 or 6;

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern Microsoft.Win32.SafeHandles.SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr sa, uint disposition, uint flags, IntPtr template);

    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
    static extern unsafe uint GetFinalPathNameByHandleW(Microsoft.Win32.SafeHandles.SafeFileHandle h, char* buf, uint size, uint flags);

    /// <summary>
    /// Where a local file or folder really is (links, junctions and 8.3 names resolved), as "C:\…"; null when it cannot be
    /// opened, is not local, or resolves to a network path. Opened with no data access (attributes only).
    /// </summary>
    public static string? FinalPath(string? path)
    {
        if (!IsLocalFile(path)) return null;
        using var h = CreateFileW(path, 0x80 /* FILE_READ_ATTRIBUTES */, 7 /* FILE_SHARE_READ | WRITE | DELETE */, IntPtr.Zero,
            3 /* OPEN_EXISTING */, 0x02000000 /* FILE_FLAG_BACKUP_SEMANTICS: folders too */, IntPtr.Zero);
        return h.IsInvalid ? null : FinalPath(h);
    }

    /// <summary>The path of an open handle, as <see cref="FinalPath(string)"/>.</summary>
    public static unsafe string? FinalPath(Microsoft.Win32.SafeHandles.SafeFileHandle h)
    {
        char* buf = stackalloc char[1024];
        uint n = GetFinalPathNameByHandleW(h, buf, 1024, 0 /* FILE_NAME_NORMALIZED | VOLUME_NAME_DOS */);
        if (n == 0 || n >= 1024) return null;
        string s = new(buf, 0, (int)n);
        if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return null;
        s = s.StartsWith(@"\\?\", StringComparison.Ordinal) ? s[4..] : s;
        return IsLocalText(s) ? s : null;
    }

    /// <summary>32×32 PNG of a local file's icon (exe, lnk, …), or null.</summary>
    public static byte[]? Png(string? path)
    {
        if (!IsLocalFile(path) || !File.Exists(path)) return null;
        lock (Cache)
        {
            if (Cache.TryGetValue(path, out var cached)) return cached;
            byte[]? png = null;
            try
            {
                using var ico = Icon.ExtractAssociatedIcon(path);
                if (ico is not null)
                {
                    using var bmp = new Bitmap(32, 32, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                        using var big = new Icon(ico, 32, 32);
                        g.DrawIcon(big, new Rectangle(0, 0, 32, 32));
                    }
                    using var ms = new MemoryStream();
                    bmp.Save(ms, ImageFormat.Png);
                    png = ms.ToArray();
                }
            }
            catch { }
            if (Cache.Count > 500) Cache.Clear();
            return Cache[path] = png;
        }
    }
}
