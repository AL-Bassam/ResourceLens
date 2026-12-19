using System.Text.Json;
using Microsoft.Win32;

namespace ResourceLens;

/// <summary>
/// Deleting the user's own startup entries — the per-user Run key (HKCU) and the per-user Startup folder only — with a
/// way back: what is deleted is first kept in <c>startup-deleted.json</c> in the data folder, and "Restore" writes it
/// back to the same per-user place. Never all-users entries (they only get the elevated on/off switch), never the
/// app's own autostart value (Settings owns it).
///
/// The store is bounded: at most <see cref="MaxEntries"/> entries and <see cref="MaxStoreBytes"/> bytes of kept file
/// content (the oldest go first); a Startup-folder file larger than <see cref="MaxFileBytes"/> is not deleted at all
/// (nothing is deleted that could not be restored). The file is the user's, like the registry and the folder it
/// describes, and any program of the user could edit it; a restore therefore validates every field again and can only
/// ever write a Run value under HKCU or a new file directly in the user's Startup folder, never replacing one.
/// Security review 9 (M3): both are refused while ResourceLens runs as administrator; a file is deleted or restored only
/// if it is one of <see cref="FileTypes"/>, and only in the folder <see cref="StartupFolder"/> accepts.
/// </summary>
internal static class ModSysStartup
{
    public const string OwnRunValue = "ResourceLens";
    public const int MaxEntries = 30, MaxFileBytes = 1 << 20, MaxStoreBytes = 4 << 20, MaxValueChars = 4096;

    static string StorePath => Path.Combine(AppSettings.DataDir, "startup-deleted.json");
    static readonly object Gate = new();
    static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = true };

    public sealed class Entry
    {
        public string Key { get; set; } = "";
        /// <summary>"hkcu" or "folder".</summary>
        public string Source { get; set; } = "";
        /// <summary>The Run value name, or the file name in the Startup folder.</summary>
        public string Name { get; set; } = "";
        /// <summary>Run value: "String" or "ExpandString".</summary>
        public string? Kind { get; set; }
        /// <summary>Run value: its text, unexpanded.</summary>
        public string? Value { get; set; }
        /// <summary>Startup folder: the file's bytes (base64).</summary>
        public string? Data { get; set; }
        /// <summary>Its StartupApproved bytes (base64), if it had any (whether it was switched off).</summary>
        public string? Approved { get; set; }
        public long DeletedAt { get; set; }
    }

    sealed class StoreFile
    {
        public int Version { get; set; } = 1;
        public List<Entry> Entries { get; set; } = new();
    }

    static List<Entry> Load()
    {
        try
        {
            if (!File.Exists(StorePath) || new FileInfo(StorePath).Length > MaxStoreBytes * 2) return new();
            var f = JsonSerializer.Deserialize<StoreFile>(File.ReadAllText(StorePath), Json);
            return (f?.Entries ?? new()).Where(e => e is not null && Valid(e)).Take(MaxEntries).ToList();
        }
        catch (Exception ex) { Log.Write("startup store: read", ex); return new(); }
    }

    static void Save(List<Entry> entries)
    {
        Directory.CreateDirectory(AppSettings.DataDir);
        string tmp = StorePath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(new StoreFile { Entries = entries }, Json));
        File.Move(tmp, StorePath, true);
    }

    static long DataBytes(Entry e) => (e.Data?.Length ?? 0) + (e.Value?.Length ?? 0) * 2L + (e.Approved?.Length ?? 0);

    /// <summary>A Run value name: what <see cref="StartupApps.List"/> lists, without control characters.</summary>
    static bool RunNameOk(string? n) => n is { Length: > 0 and <= 260 } && !n.Any(char.IsControl);

    /// <summary>A plain file name that lands directly in the Startup folder.</summary>
    static bool FileNameOk(string? n) =>
        n is { Length: > 0 and <= 200 } && n.Trim() == n && n is not ("." or "..") && n.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && !n.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase) && !n.EndsWith('.');

    static byte[]? Bytes(string? b64, int max)
    {
        if (b64 is null) return null;
        try { var b = Convert.FromBase64String(b64); return b.Length <= max ? b : null; } catch { return null; }
    }

    /// <summary>Everything a restore relies on, checked on every entry read from the store.</summary>
    static bool Valid(Entry e)
    {
        if (e.Key is not { Length: 32 } || !e.Key.All(char.IsAsciiHexDigitLower)) return false;
        if (e.Approved is not null && Bytes(e.Approved, 64) is null) return false;
        return e.Source switch
        {
            "hkcu" => RunNameOk(e.Name) && e.Name != OwnRunValue && e.Kind is "String" or "ExpandString"
                && e.Value is { Length: <= MaxValueChars } v && !v.Contains('\0') && e.Data is null,
            "folder" => FileNameOk(e.Name) && e.Value is null && e.Kind is null && Bytes(e.Data, MaxFileBytes) is not null,
            _ => false,
        };
    }

    static object Fail(string code, string? detail = null) => new { ok = false, error = code, detail };

    /// <summary>The kept entries, newest first, for the page (commands redacted like the startup list).</summary>
    public static object List()
    {
        lock (Gate)
            return Load().OrderByDescending(e => e.DeletedAt).Select(e => new
            {
                key = e.Key, source = e.Source, name = e.Source == "folder" ? Path.GetFileNameWithoutExtension(e.Name) : e.Name, file = e.Name,
                command = e.Source == "hkcu" ? ProcessDetails.Redact(e.Value ?? "") : null,
                size = e.Data is null ? (long?)null : Bytes(e.Data, MaxFileBytes)?.Length,
                deletedAt = e.DeletedAt,
            }).ToList();
    }

    /// <summary>
    /// The file types a restore may write into the Startup folder (and so the only ones deleted, since nothing is deleted
    /// that could not be restored): shortcuts (.lnk, .url) — what installers and Windows put there — and the programs and
    /// scripts that Windows runs from it directly (.exe, .bat, .cmd, .vbs). Not .dll, .sys, .cpl, .manifest, .config or
    /// any other type another program loads from the folder it sits in; not .js, .wsf, .hta or .ps1 either (rare as real
    /// startup items, common in attacks, and .ps1 does not even run from there). Security review 9, M3.
    /// </summary>
    static readonly HashSet<string> FileTypes = new(StringComparer.OrdinalIgnoreCase) { ".lnk", ".url", ".exe", ".bat", ".cmd", ".vbs" };

    internal static bool FileTypeOk(string? name) => name is not null && FileTypes.Contains(Path.GetExtension(name));

    /// <summary>
    /// Delete and restore are refused while ResourceLens runs as administrator: the per-user Startup folder and Run key
    /// belong to the user, and so do the settings that say where the folder is (User Shell Folders, in HKCU) and the
    /// deleted-entries store. Any program of the user could point them at a system folder and let one click in the
    /// elevated app write or delete a file there with administrator rights. These items never need elevation.
    /// </summary>
    internal static string? ElevationRefusal(bool elevated) => elevated ? "elevated" : null;

    /// <summary>"hkcu|&lt;value&gt;" or "folder|&lt;file&gt;" from the startup list: keep it in the store, then delete it.</summary>
    public static object Delete(string id) => Delete(id, Native.IsUserAnAdmin());

    internal static object Delete(string id, bool elevated)
    {
        int bar = id.IndexOf('|');
        if (bar <= 0) return Fail("invalid");
        string source = id[..bar], name = id[(bar + 1)..];
        if (source == "hkcu" && name == OwnRunValue) return Fail("own");
        if (ElevationRefusal(elevated) is { } high) return Fail(high);
        lock (Gate)
        {
            try
            {
                var e = new Entry { Key = Guid.NewGuid().ToString("N"), Source = source, Name = name, DeletedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
                if (source == "hkcu")
                {
                    if (!RunNameOk(name)) return Fail("invalid");
                    using var run = Registry.CurrentUser.OpenSubKey(StartupApps.UserRunKey, writable: true);
                    if (run is null || !run.GetValueNames().Contains(name, StringComparer.Ordinal)) return Fail("not-found");
                    var kind = run.GetValueKind(name);
                    if (kind is not (RegistryValueKind.String or RegistryValueKind.ExpandString)) return Fail("unsupported");
                    string value = run.GetValue(name, "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
                    if (value.Length > MaxValueChars || value.Contains('\0')) return Fail("unsupported");
                    e.Kind = kind.ToString(); e.Value = value;
                    e.Approved = ApprovedBytes(StartupApps.UserApprovedRun, name);
                    Keep(e);
                    run.DeleteValue(name, throwOnMissingValue: false);
                    DeleteApproved(StartupApps.UserApprovedRun, name);
                }
                else if (source == "folder")
                {
                    if (!FileNameOk(name)) return Fail("invalid");
                    if (!FileTypeOk(name)) return Fail("file-type");
                    if (StartupFolder.Resolve(out string? why) is not { } dir) return Fail(why ?? "redirected");
                    string path = Path.Combine(dir, name);
                    if (!InFolder(dir, path)) return Fail("invalid");
                    var info = new FileInfo(path);
                    if (!info.Exists) return Fail("not-found");
                    if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return Fail("redirected"); // a link: not read, not deleted
                    if (info.Length > MaxFileBytes) return Fail("too-large");
                    e.Data = Convert.ToBase64String(File.ReadAllBytes(path));
                    e.Approved = ApprovedBytes(StartupApps.UserApprovedFolder, name);
                    Keep(e);
                    File.Delete(path);
                    DeleteApproved(StartupApps.UserApprovedFolder, name);
                }
                else return Fail("invalid"); // all-users entries are switched off, never deleted
                return new { ok = true, key = e.Key };
            }
            catch (UnauthorizedAccessException) { return Fail("access-denied"); }
            catch (Exception ex) { Log.Write("startup delete", ex); return Fail("failed", ex.Message); }
        }
    }

    /// <summary>Adds an entry to the store first (the deletion only happens once it is safely written).</summary>
    static void Keep(Entry e)
    {
        var list = Load();
        list.Add(e);
        list = list.OrderByDescending(x => x.DeletedAt).ToList();
        long total = 0;
        var kept = new List<Entry>();
        foreach (var x in list)
        {
            if (kept.Count >= MaxEntries || total + DataBytes(x) > MaxStoreBytes) continue; // the oldest go first
            kept.Add(x);
            total += DataBytes(x);
        }
        Save(kept);
    }

    /// <summary>
    /// Writes a kept entry back to the same per-user place. Never replaces an entry that exists now, never while elevated,
    /// and a file only of the types in <see cref="FileTypes"/>, directly in the Startup folder as Windows knows it.
    /// </summary>
    public static object Restore(string key) => Restore(key, Native.IsUserAnAdmin());

    internal static object Restore(string key, bool elevated)
    {
        if (ElevationRefusal(elevated) is { } high) return Fail(high);
        lock (Gate)
        {
            try
            {
                var list = Load();
                var e = list.FirstOrDefault(x => x.Key == key);
                if (e is null) return Fail("not-found");
                if (e.Source == "folder" && !FileTypeOk(e.Name)) return Fail("file-type");
                if (e.Source == "hkcu")
                {
                    using var run = Registry.CurrentUser.CreateSubKey(StartupApps.UserRunKey, writable: true);
                    if (run.GetValueNames().Contains(e.Name, StringComparer.OrdinalIgnoreCase)) return Fail("exists");
                    run.SetValue(e.Name, e.Value!, e.Kind == "ExpandString" ? RegistryValueKind.ExpandString : RegistryValueKind.String);
                    RestoreApproved(StartupApps.UserApprovedRun, e);
                }
                else
                {
                    if (StartupFolder.Resolve(out string? why) is not { } dir) return Fail(why ?? "redirected");
                    string path = Path.Combine(dir, e.Name);
                    if (!InFolder(dir, path)) return Fail("invalid");
                    if (File.Exists(path) || Directory.Exists(path)) return Fail("exists");
                    // CreateNew fails on any name that exists, a dangling link included; the new file is then checked where it really is
                    using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                    {
                        if (!StartupFolder.IsDirectlyIn(fs.SafeFileHandle, dir))
                        {
                            fs.Close();
                            try { File.Delete(path); } catch { }
                            return Fail("redirected");
                        }
                        fs.Write(Bytes(e.Data, MaxFileBytes)!);
                    }
                    RestoreApproved(StartupApps.UserApprovedFolder, e);
                }
                list.Remove(e);
                Save(list);
                return new { ok = true };
            }
            catch (UnauthorizedAccessException) { return Fail("access-denied"); }
            catch (Exception ex) { Log.Write("startup restore", ex); return Fail("failed", ex.Message); }
        }
    }

    /// <summary>Forgets a kept entry (it cannot be restored afterwards).</summary>
    public static object Forget(string key)
    {
        lock (Gate)
        {
            var list = Load();
            int n = list.RemoveAll(x => x.Key == key);
            if (n == 0) return Fail("not-found");
            Save(list);
            return new { ok = true };
        }
    }

    static bool InFolder(string dir, string path)
    {
        try
        {
            string full = Path.GetFullPath(path), folder = Path.GetFullPath(dir).TrimEnd('\\');
            return string.Equals(Path.GetDirectoryName(full), folder, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    static string? ApprovedBytes(string key, string name)
    {
        using var k = Registry.CurrentUser.OpenSubKey(key);
        return k?.GetValue(name) is byte[] { Length: > 0 and <= 64 } b ? Convert.ToBase64String(b) : null;
    }

    static void DeleteApproved(string key, string name)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(key, writable: true);
            k?.DeleteValue(name, throwOnMissingValue: false);
        }
        catch (Exception ex) { Log.Write("startup delete: approved value", ex); }
    }

    static void RestoreApproved(string key, Entry e)
    {
        if (Bytes(e.Approved, 64) is not { } b) return;
        using var k = Registry.CurrentUser.CreateSubKey(key, writable: true);
        if (k.GetValue(e.Name) is null) k.SetValue(e.Name, b, RegistryValueKind.Binary);
    }
}

/// <summary>
/// The per-user Startup folder that delete and restore may touch (security review 9, M3): the folder Windows names
/// (SHGetKnownFolderPath, FOLDERID_Startup), on a local drive, inside the user's profile folder (which Windows takes from
/// the machine's profile list, not from anything the user can edit), and really there: neither the folder nor any folder
/// above it is a link or junction (its final path is the same path). Anything else is "redirected" and nothing is done.
/// </summary>
internal static class StartupFolder
{
    static readonly Guid FolderIdStartup = new("B97D20BB-F46A-4C97-BA10-5E3608430854");
    static readonly Guid FolderIdProfile = new("5E6C858F-0E22-4760-9AFE-EA3317B67173");

    [System.Runtime.InteropServices.DllImport("shell32.dll")]
    static extern int SHGetKnownFolderPath(in Guid id, uint flags, IntPtr token, out IntPtr path);

    static string? Known(Guid id)
    {
        int hr = SHGetKnownFolderPath(in id, 0, IntPtr.Zero, out IntPtr p);
        try { return hr == 0 && p != IntPtr.Zero ? System.Runtime.InteropServices.Marshal.PtrToStringUni(p) : null; }
        finally { if (p != IntPtr.Zero) System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p); }
    }

    /// <summary>The folder, or null with the reason ("redirected" or "not-found").</summary>
    public static string? Resolve(out string? why) => Check(Known(FolderIdStartup), Known(FolderIdProfile), out why);

    /// <summary>The rule on its own (the self-test runs it on folders it makes itself).</summary>
    internal static string? Check(string? folder, string? profile, out string? why)
    {
        why = "redirected";
        if (!IconUtil.IsLocalFile(folder) || !IconUtil.IsLocalFile(profile)) return null;
        string f, home;
        try { f = Path.GetFullPath(folder).TrimEnd('\\'); home = Path.GetFullPath(profile).TrimEnd('\\'); }
        catch { return null; }
        if (!f.StartsWith(home + "\\", StringComparison.OrdinalIgnoreCase)) return null;
        var info = new DirectoryInfo(f);
        if (!info.Exists) { why = "not-found"; return null; }
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0) return null;
        if (!string.Equals(IconUtil.FinalPath(f)?.TrimEnd('\\'), f, StringComparison.OrdinalIgnoreCase)) return null;
        why = null;
        return f;
    }

    /// <summary>The open file lies directly in <paramref name="dir"/> (where it really is, not where its name says).</summary>
    public static bool IsDirectlyIn(Microsoft.Win32.SafeHandles.SafeFileHandle h, string dir) =>
        IconUtil.FinalPath(h) is { } p && string.Equals(Path.GetDirectoryName(p), dir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);
}
