using System.Drawing;
using System.Drawing.Imaging;

namespace ResourceLens;

internal static class IconUtil
{
    static readonly Dictionary<string, byte[]?> Cache = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// A plain path on a drive ("C:\…"). The paths the dashboard hands back (icon of a startup entry, "open file
    /// location") are checked with this first: a share ("\\server\…"), a device or extended path ("\\?\…", "\\.\…")
    /// or anything relative is never touched — merely looking at a share would connect to it.
    /// </summary>
    public static bool IsLocalFile([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] string? path) =>
        path is { Length: >= 4 and <= 1024 } && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\'
        && path.IndexOfAny(BadPathChars) < 0 && path.IndexOf(':', 2) < 0 && !path.Any(char.IsControl);

    static readonly char[] BadPathChars = { '"', '<', '>', '|', '*', '?', '/' };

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
