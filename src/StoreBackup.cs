using System.Diagnostics;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace ResourceLens;

/// <summary>
/// The history file needs a schema change this version cannot record without, and the copy that must be taken first
/// could not be made. Nothing was changed.
/// </summary>
internal sealed class StoreUpgradeException(string reason, string? detail) : Exception($"history file not upgraded: backup failed ({reason}{(detail is null ? "" : ": " + detail)})")
{
    /// <summary>"no-space", "corrupt" (the history file itself is damaged), "write-failed" or "verify-failed".</summary>
    public string Reason { get; } = reason;
    public string? Detail { get; } = detail;
}

/// <summary>
/// Schema version and the backup that precedes every schema change.
///
/// The schema carries a number (PRAGMA user_version; files written before this code have 0 and are recognised by
/// their structure). When an existing file's schema has to change, a copy is taken first:
///   * with SQLite's online backup API — a consistent snapshot of a WAL database (a plain file copy is not), read
///     through the open connection, so nothing is closed or checkpointed for it;
///   * to "history.backup.tmp", then made a single self-contained file (no -wal beside it), checked with quick_check,
///     and only then renamed to history.backup-v&lt;old version&gt;-&lt;time&gt;.db — a half-written copy never carries a
///     backup's name;
///   * only if the disk has room for it; the newest <see cref="KeepBackups"/> are kept (newest by the file's own UTC
///     time, never by the local time in its name), older ones removed — the one just made is never among them.
/// No copy, no change: the schema is left exactly as it was. If this version can still record into the old schema it
/// does so and tries again at the next start; if it cannot, <see cref="StoreUpgradeException"/> stops the start with a
/// clear message. A file that needs no change is never copied.
/// </summary>
public sealed partial class Store
{
    /// <summary>
    /// 1 = first release; 2 = foreground window columns; 3 = sensor columns; 4 = per-process index dropped;
    /// 5 = battery columns (batt_pct, batt_state, batt_rate).
    /// Raise it with every schema change and add the step to <see cref="Migrate"/>.
    /// </summary>
    internal const int SchemaVersion = 5;

    /// <summary>Added in v5. <see cref="Insert"/>, <see cref="Rollup(SqliteConnection, long, long, bool)"/> and the queries use them only when present.</summary>
    internal static readonly string[] BatteryColumns = { "batt_pct", "batt_state", "batt_rate" };

    /// <summary>The file has the battery columns (v5). False only while an upgrade is postponed for lack of a backup.</summary>
    public bool HasBatteryColumns { get; private set; }

    internal static bool HasColumns(SqliteConnection c, IEnumerable<string> names)
    {
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using var q = c.CreateCommand();
        q.CommandText = "PRAGMA table_info(sys)";
        using var r = q.ExecuteReader();
        while (r.Read()) cols.Add(r.GetString(1));
        return names.All(cols.Contains);
    }

    /// <summary>
    /// Backups kept in all, the one just made included. Two, so that the copy from before a faulty upgrade survives
    /// the upgrade that fixes it; with a history file of ~160 MB that is at most ~320 MB of disk.
    /// </summary>
    internal const int KeepBackups = 2;

    /// <summary>Free space required beyond the size of the copy itself.</summary>
    const long BackupHeadroom = 128L * 1048576;

    const string BackupTemp = "history.backup.tmp";
    // ASCII digits only and the very end of the name (\z, not $, which also matches before a final newline): a name
    // with other digits or a trailing line break is not a backup's, so it is neither listed, parsed nor deleted.
    static readonly Regex BackupName = new(@"^history\.backup-v([0-9]{1,4})-([0-9]{8}-[0-9]{6})\.db\z", RegexOptions.CultureInvariant);

    static readonly string[] Tables = { "sys", "names", "proc", "inst", "iproc", "strings", "events" };
    static readonly string[] Indexes = { "proc_nid_ts", "inst_nid", "sys_boot", "events_ts" };
    static readonly string[] SensorColumns = { "cpu_temp", "cpu_temp_max", "gpu_temp", "gpu_temp_max", "cpu_mhz", "gpu_mhz", "pkg_power", "gpu_power", "gpu_ded", "gpu_shared", "fan_rpm" };

    /// <summary>What an existing file looks like, read without changing it.</summary>
    /// <param name="Empty">No tables at all: a new file.</param>
    /// <param name="Version">The schema version the file is at (its number, or inferred from its structure).</param>
    /// <param name="Stamped">The number is written in the file.</param>
    /// <param name="Complete">Every table, column and index of <see cref="SchemaVersion"/> is there, and nothing obsolete.</param>
    /// <param name="Recordable">This version's INSERTs and rollups work on it as it is (only indexes differ).</param>
    internal readonly record struct SchemaState(bool Empty, int Version, bool Stamped, bool Complete, bool Recordable)
    {
        public bool NeedsChange => !Empty && (!Complete || Version < SchemaVersion);
    }

    /// <summary>What <see cref="Upgrade"/> did (for the log, the tray notice and tests).</summary>
    /// <param name="From">Version found; 0 for a new file.</param>
    /// <param name="Backup">The copy taken before the change, when one was needed and made.</param>
    /// <param name="Postponed">Why the change was not made (then the schema is untouched).</param>
    internal sealed record UpgradeResult(int From, int To, string? Backup, long BackupBytes, long BackupMs, string? Postponed, string? Detail);

    /// <summary>After this start's upgrade: the backup that was made, or why the upgrade was postponed.</summary>
    internal static UpgradeResult? LastUpgrade { get; private set; }

    internal static SchemaState Inspect(SqliteConnection c)
    {
        var objects = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var q = c.CreateCommand())
        {
            q.CommandText = "SELECT name FROM sqlite_master WHERE type IN ('table', 'index') AND name NOT LIKE 'sqlite_%'";
            using var r = q.ExecuteReader();
            while (r.Read()) objects.Add(r.GetString(0));
        }
        if (objects.Count == 0) return new(true, 0, false, false, false);

        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var q = c.CreateCommand())
        {
            q.CommandText = "PRAGMA table_info(sys)";
            using var r = q.ExecuteReader();
            while (r.Read()) cols.Add(r.GetString(1));
        }
        long stamped;
        using (var q = c.CreateCommand())
        {
            q.CommandText = "PRAGMA user_version";
            stamped = Convert.ToInt64(q.ExecuteScalar());
        }
        bool tables = Tables.All(objects.Contains);
        bool foreground = cols.Contains("fg_iid") && cols.Contains("fg_title");
        bool sensors = SensorColumns.All(cols.Contains);
        bool oldIndex = objects.Contains("iproc_iid_ts");
        bool battery = BatteryColumns.All(cols.Contains);
        bool complete = tables && foreground && sensors && battery && !oldIndex && Indexes.All(objects.Contains);
        int inferred = !foreground ? 1 : !sensors ? 2 : oldIndex ? 3 : !battery ? 4 : SchemaVersion;
        int version = stamped > 0 ? (int)Math.Min(stamped, int.MaxValue) : inferred;
        // Recordable without the battery columns too: the writes and rollups leave them out while they are missing.
        return new(false, version, stamped > 0, complete, tables && foreground && sensors);
    }

    /// <summary>
    /// Brings the file behind <paramref name="c"/> to <see cref="SchemaVersion"/>, taking the backup first when an
    /// existing file has to change. <paramref name="freeSpace"/> is for tests (the disk's free bytes otherwise).
    /// </summary>
    internal static UpgradeResult Upgrade(SqliteConnection c, string dbPath, Func<long>? freeSpace = null)
    {
        var state = Inspect(c);
        if (state.Empty)
        {
            Exec(c, Schema);
            Exec(c, $"PRAGMA user_version={SchemaVersion};");
            return new(0, SchemaVersion, null, 0, 0, null, null);
        }
        if (state.Version > SchemaVersion)
        {
            // Written by a newer ResourceLens: never "migrated" backwards. Changes are add-only, so recording works.
            Log.Write($"database: schema v{state.Version} is newer than this version's v{SchemaVersion}; left as it is");
            return new(state.Version, state.Version, null, 0, 0, null, null);
        }
        if (!state.NeedsChange)
        {
            // Files from before the number existed: note it. The schema itself is not touched (no copy needed).
            if (!state.Stamped) Exec(c, $"PRAGMA user_version={SchemaVersion};");
            return new(state.Version, state.Version, null, 0, 0, null, null);
        }

        var sw = Stopwatch.StartNew();
        var (backup, bytes, reason, detail) = Backup(c, dbPath, state.Version, freeSpace);
        if (backup is null)
        {
            Log.Write($"database: schema v{state.Version} left unchanged, the backup could not be made ({reason}{(detail is null ? "" : ": " + detail)})");
            if (!state.Recordable) throw new StoreUpgradeException(reason!, detail);
            return new(state.Version, state.Version, null, 0, sw.ElapsedMilliseconds, reason, detail);
        }
        long backupMs = sw.ElapsedMilliseconds;
        StartupTrace.Mark("db backup");
        Stage = "migrate";
        try
        {
            // One transaction: either every step and the new number, or the file exactly as it was.
            using var tx = c.BeginTransaction();
            Migrate(c, tx);
            using (var v = c.CreateCommand())
            {
                v.Transaction = tx;
                v.CommandText = $"PRAGMA user_version={SchemaVersion};";
                v.ExecuteNonQuery();
            }
            tx.Commit();
        }
        catch (Exception ex) when (ex is not StoreUpgradeException)
        {
            Log.Write($"database: schema v{state.Version} left unchanged, the migration failed (backup kept as {Path.GetFileName(backup)})", ex);
            Prune(Path.GetDirectoryName(dbPath)!, backup); // a start that fails here again and again must not fill the disk with copies
            if (!state.Recordable) throw new StoreUpgradeException("migrate-failed", ex.Message);
            return new(state.Version, state.Version, backup, bytes, backupMs, "migrate-failed", ex.Message);
        }
        Prune(Path.GetDirectoryName(dbPath)!, backup);
        Log.Write($"database: schema v{state.Version} -> v{SchemaVersion}; backup {Path.GetFileName(backup)} ({bytes / 1048576} MB in {backupMs} ms), migration {sw.ElapsedMilliseconds - backupMs} ms");
        return new(state.Version, SchemaVersion, backup, bytes, backupMs, null, null);
    }

    /// <summary>Every schema step, each one safe to repeat. Add-only, apart from the v4 index removal. Note that
    /// <see cref="Schema"/> (run first) cannot add columns to an existing table: each new column needs its ALTER here.</summary>
    static void Migrate(SqliteConnection c, SqliteTransaction tx)
    {
        void Exec(SqliteConnection conn, string sql)
        {
            using var cmd = conn.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }
        Exec(c, Schema); // tables and indexes an older file lacks
        var cols = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        using (var q = c.CreateCommand())
        {
            q.Transaction = tx;
            q.CommandText = "PRAGMA table_info(sys)";
            using var r = q.ExecuteReader();
            while (r.Read()) cols.Add(r.GetString(1));
        }
        // v1 -> v2: foreground window columns
        foreach (var col in new[] { "fg_iid", "fg_title" })
            if (!cols.Contains(col)) Exec(c, $"ALTER TABLE sys ADD COLUMN {col} INTEGER;");
        // v2 -> v3: sensors (temperatures, clocks, power, GPU memory, fan)
        foreach (var col in SensorColumns)
            if (!cols.Contains(col)) Exec(c, $"ALTER TABLE sys ADD COLUMN {col} {(col is "gpu_ded" or "gpu_shared" or "fan_rpm" ? "INTEGER" : "REAL")};");
        // v3 -> v4: the per-process index is gone. It cost ~13 bytes per row and, being keyed by process, ~40 scattered
        // page writes per sample; per-process reads scan the time range of the primary key instead. (proc_nid_ts stays:
        // grouping a long range by application without it means sorting every row.)
        Exec(c, "DROP INDEX IF EXISTS iproc_iid_ts;");
        // v4 -> v5: battery charge, state and power (NULL on a PC without a battery, and in every older row)
        foreach (var col in BatteryColumns)
            if (!cols.Contains(col)) Exec(c, $"ALTER TABLE sys ADD COLUMN {col} {(col == "batt_pct" ? "REAL" : "INTEGER")};");
    }

    /// <summary>A verified copy of the database as it is now. Returns its path, or the reason there is none.</summary>
    static (string? Path, long Bytes, string? Reason, string? Detail) Backup(SqliteConnection c, string dbPath, int version, Func<long>? freeSpace)
    {
        Stage = "backup";
        string dir = Path.GetDirectoryName(dbPath)!;
        string tmp = Path.Combine(dir, BackupTemp);
        try
        {
            long size = 0;
            foreach (var f in new[] { dbPath, dbPath + "-wal" })
                if (File.Exists(f)) size += new FileInfo(f).Length;
            long free = freeSpace?.Invoke() ?? new DriveInfo(Path.GetPathRoot(Path.GetFullPath(dbPath))!).AvailableFreeSpace;
            if (free < size + BackupHeadroom) return (null, 0, "no-space", $"{free / 1048576} MB free, {(size + BackupHeadroom) / 1048576} MB needed");

            DeleteWithSideFiles(tmp); // left by a start that was interrupted mid-copy
            try
            {
                using (var dest = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tmp, Pooling = false }.ToString()))
                {
                    dest.Open();
                    c.BackupDatabase(dest);
                }
            }
            catch (Exception ex) { TryDelete(tmp); return (null, 0, BackupFailure(ex), ex.Message); }

            // The copy carries the source's WAL flag. Turn it into one self-contained file, then read every page of it.
            string? check;
            try
            {
                using var v = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = tmp, Mode = SqliteOpenMode.ReadWrite, Pooling = false }.ToString());
                v.Open();
                using var q = v.CreateCommand();
                q.CommandText = "PRAGMA journal_mode=DELETE";
                q.ExecuteScalar();
                q.CommandText = "PRAGMA quick_check";
                check = q.ExecuteScalar() as string;
            }
            catch (Exception ex) { check = ex.Message; }
            if (check != "ok") { TryDelete(tmp); return (null, 0, "verify-failed", check); }
            foreach (var suffix in new[] { "-wal", "-shm", "-journal" })
                try { File.Delete(tmp + suffix); } catch { }

            string final = Path.Combine(dir, $"history.backup-v{version}-{DateTime.Now:yyyyMMdd-HHmmss}.db");
            File.Move(tmp, final, false);
            return (final, new FileInfo(final).Length, null, null);
        }
        catch (Exception ex)
        {
            TryDelete(tmp);
            return (null, 0, "write-failed", ex.Message);
        }
    }

    /// <summary>Why the online backup itself failed: the disk, the history file being damaged, or anything else.</summary>
    internal static string BackupFailure(Exception ex) => ex is SqliteException se
        ? (se.SqliteErrorCode & 0xFF) switch
        {
            13 /* SQLITE_FULL */ => "no-space",
            11 /* SQLITE_CORRUPT */ or 26 /* SQLITE_NOTADB */ => "corrupt",
            _ => "write-failed",
        }
        : "write-failed";

    static void DeleteWithSideFiles(string path)
    {
        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
            if (File.Exists(path + suffix) || Directory.Exists(path + suffix)) File.Delete(path + suffix);
    }

    static void TryDelete(string path)
    {
        foreach (var suffix in new[] { "", "-wal", "-shm", "-journal" })
            try { File.Delete(path + suffix); } catch { }
    }

    /// <summary>
    /// Removes all but the newest <see cref="KeepBackups"/> backups. <paramref name="keep"/> — the backup this start
    /// has just made — is never removed, whatever the times of the others say (a clock set back, a copied file).
    /// </summary>
    internal static void Prune(string dir, string? keep)
    {
        try
        {
            string? kept = keep is null ? null : Path.GetFileName(keep);
            var others = Backups(dir).Where(b => !string.Equals(b.File, kept, StringComparison.OrdinalIgnoreCase));
            foreach (var old in others.Skip(kept is null ? KeepBackups : KeepBackups - 1))
                try { File.Delete(Path.Combine(dir, old.File)); } catch (Exception ex) { Log.Write("database: old backup", ex); }
        }
        catch (Exception ex) { Log.Write("database: old backups", ex); }
    }

    /// <summary>
    /// The kept backups, newest first: by the file's last-write time in UTC (set when the copy was written, unaffected
    /// by time zones and daylight saving), then by name. A file that cannot be read is left out; it never breaks the list.
    /// </summary>
    internal static List<(string File, long Size, int Version, string Stamp)> Backups(string dir)
    {
        var list = new List<(string File, long Size, int Version, string Stamp, DateTime Utc)>();
        try
        {
            if (!Directory.Exists(dir)) return new();
            foreach (var path in Directory.EnumerateFiles(dir, "history.backup-v*.db"))
            {
                try
                {
                    string file = Path.GetFileName(path);
                    var m = BackupName.Match(file);
                    if (!m.Success || !int.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int version)) continue;
                    var info = new FileInfo(path);
                    list.Add((file, info.Length, version, m.Groups[2].Value, info.LastWriteTimeUtc));
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return list.OrderByDescending(b => b.Utc).ThenByDescending(b => b.File, StringComparer.Ordinal)
            .Select(b => (b.File, b.Size, b.Version, b.Stamp)).ToList();
    }

    /// <summary>
    /// Deletes one backup by file name (the settings page). The name comes from the page: only a name of exactly the
    /// backup pattern, lying directly in the data folder, is accepted.
    /// </summary>
    internal static bool DeleteBackup(string dir, string? file)
    {
        if (file is null || !BackupName.IsMatch(file)) return false;
        string path = Path.Combine(dir, file);
        if (!File.Exists(path)) return false;
        File.Delete(path);
        return true;
    }
}
