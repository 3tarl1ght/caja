using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Caja.Local;

public record Change(long Revision, string Collection, string Id, bool Deleted);
public interface IWorkspace : IDisposable
{
    IReadOnlyList<Change> Since(long revision, int limit = 500);
    event Action<Change>? Committed;
    List<T> List<T>(string bucket) where T : class;
    T? Get<T>(string bucket, string id) where T : class;
    void Put<T>(string bucket, string id, T item, DateTimeOffset? expires = null) where T : class;
    void Delete(string bucket, string id);
    void Write(params Workspace.Edit[] edits);
    int Sweep();
    void Backup(string destination);
    BackupSummary Inspect(string source);
    void Restore(string source);
}
public record BackupSummary(int Tasks, int Plans, int Favorites, int Reports, int Sessions,
    int DailyCompletions = 0, int DailyNotes = 0, int Countdowns = 0);
// An optional host owns all device discovery, credentials, transports and UI.
// The disconnected composition root doesn't load external assemblies.
public interface IWorkspaceExtension : IDisposable
{
    void Attach(IWorkspace workspace);
}
public interface ITransferTarget
{
    Task DeliverAsync(string itemId, Stream content, string mediaType, DateTimeOffset expires, CancellationToken token);
}

// One instance per workspace. All commands arrive on the UI dispatcher.
// Documents carry no account identifiers. The journal contains only keys and versions.
public sealed class Workspace : IWorkspace, IDisposable
{
    readonly SqliteConnection db;
    readonly TimeProvider time;
    public event Action<Change>? Committed;
    public Workspace(string path, TimeProvider? time = null)
    {
        this.time = time ?? TimeProvider.System;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        db = new(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        using var version = Command("PRAGMA user_version");
        if (Convert.ToInt32(version.ExecuteScalar()) > 1) throw new InvalidDataException("资料来自更高版本的 Caja，请先升级。");
        using var init = Command("""
          PRAGMA journal_mode=WAL;
          PRAGMA secure_delete=ON;
          PRAGMA busy_timeout=5000;
          BEGIN IMMEDIATE;
          CREATE TABLE IF NOT EXISTS docs (bucket TEXT NOT NULL,id TEXT NOT NULL,body TEXT NOT NULL,expires INTEGER,revision INTEGER NOT NULL,PRIMARY KEY(bucket,id));
          CREATE INDEX IF NOT EXISTS ttl ON docs(expires) WHERE expires IS NOT NULL;
          CREATE TABLE IF NOT EXISTS changes (revision INTEGER PRIMARY KEY AUTOINCREMENT,bucket TEXT NOT NULL,id TEXT NOT NULL,deleted INTEGER NOT NULL);
          PRAGMA user_version=1;
          COMMIT;
          """);
        init.ExecuteNonQuery();
        Sweep();
    }
    SqliteCommand Command(string sql, params (string key, object? value)[] values)
    {
        var c = db.CreateCommand(); c.CommandText = sql;
        foreach (var v in values) c.Parameters.AddWithValue("$" + v.key, v.value ?? DBNull.Value);
        return c;
    }
    long Now => time.GetUtcNow().ToUnixTimeMilliseconds();
    public List<T> List<T>(string bucket) where T : class
    {
        using var c = Command("SELECT body FROM docs WHERE bucket=$b AND (expires IS NULL OR expires>$n) ORDER BY revision DESC", ("b", bucket), ("n", Now));
        using var r = c.ExecuteReader();
        var result = new List<T>();
        while (r.Read()) result.Add(JsonSerializer.Deserialize<T>(r.GetString(0)) ?? throw new InvalidDataException(bucket));
        return result;
    }
    public T? Get<T>(string bucket, string id) where T : class
    {
        using var c = Command("SELECT body FROM docs WHERE bucket=$b AND id=$i AND (expires IS NULL OR expires>$n)", ("b", bucket), ("i", id), ("n", Now));
        return c.ExecuteScalar() is string s ? JsonSerializer.Deserialize<T>(s) : null;
    }
    public IReadOnlyList<Change> Since(long revision, int limit = 500)
    {
        using var c = Command("SELECT revision,bucket,id,deleted FROM changes WHERE revision>$r ORDER BY revision LIMIT $l", ("r", revision), ("l", Math.Clamp(limit, 1, 5000)));
        using var r = c.ExecuteReader(); var list = new List<Change>();
        while (r.Read()) list.Add(new(r.GetInt64(0), r.GetString(1), r.GetString(2), r.GetBoolean(3)));
        return list;
    }
    public record Edit(string Bucket, string Id, string? Body, long? Expires = null)
    {
        public static Edit Save<T>(string bucket, string id, T item, DateTimeOffset? expires = null) where T : class =>
            new(bucket, id, JsonSerializer.Serialize(item), expires?.ToUnixTimeMilliseconds());
    }
    public void Put<T>(string bucket, string id, T item, DateTimeOffset? expires = null) where T : class => Write(Edit.Save(bucket, id, item, expires));
    public void Delete(string bucket, string id) => Write(new Edit(bucket, id, null));
    public void Write(params Edit[] edits)
    {
        if (edits.Length == 0) return;
        using var tx = db.BeginTransaction();
        var changed = new List<Change>();
        foreach (var e in edits)
        {
            ArgumentException.ThrowIfNullOrEmpty(e.Id);
            using var j = Command("INSERT INTO changes(bucket,id,deleted) VALUES($b,$i,$d) RETURNING revision", ("b", e.Bucket), ("i", e.Id), ("d", e.Body == null));
            j.Transaction = tx;
            var rev = Convert.ToInt64(j.ExecuteScalar());
            using var c = e.Body == null ? Command("DELETE FROM docs WHERE bucket=$b AND id=$i", ("b", e.Bucket), ("i", e.Id)) :
                Command("INSERT OR REPLACE INTO docs(bucket,id,body,expires,revision) VALUES($b,$i,$v,$e,$r)", ("b", e.Bucket), ("i", e.Id), ("v", e.Body), ("e", e.Expires), ("r", rev));
            c.Transaction = tx; c.ExecuteNonQuery(); changed.Add(new(rev, e.Bucket, e.Id, e.Body == null));
        }
        tx.Commit();
        foreach (var change in changed) Committed?.Invoke(change);
    }
    public int Sweep()
    {
        List<Edit> removals = [];
        using (var c = Command("SELECT bucket,id FROM docs WHERE expires<=$n", ("n", Now)))
        using (var r = c.ExecuteReader()) while (r.Read()) removals.Add(new(r.GetString(0), r.GetString(1), null));
        Write(removals.ToArray());
        if (removals.Count != 0) { using var checkpoint = Command("PRAGMA wal_checkpoint(TRUNCATE)"); checkpoint.ExecuteNonQuery(); }
        return removals.Count;
    }
    public void Backup(string destination)
    {
        if (File.Exists(destination)) throw new IOException("备份文件已存在。");
        var stage = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var copy = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = stage, Pooling = false }.ToString());
            copy.Open(); db.BackupDatabase(copy);
            using var c = copy.CreateCommand();
            c.CommandText = "PRAGMA journal_mode=DELETE; PRAGMA secure_delete=ON; DELETE FROM docs WHERE bucket IN ('transfer','session') OR expires IS NOT NULL; DELETE FROM changes WHERE bucket IN ('transfer','session'); VACUUM;";
            c.ExecuteNonQuery();
            copy.Close();
            File.Move(stage, destination);
        }
        finally { if (File.Exists(stage)) File.Delete(stage); }
    }
    const string RestoredCollections = "('tasks','task-categories','plans','countdowns','work','favorites','reports','daily','report-notes')";

    // Use the same validated snapshot for preview and restore. Older backups contain
    // timestamps on tasks but no daily rows. Rebuild those before the atomic write.
    static List<Edit> ReadSnapshot(string source)
    {
        using var copy = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = source,
            Pooling = false,
            Mode = SqliteOpenMode.ReadOnly
        }.ToString());
        copy.Open();
        using var cmd = copy.CreateCommand();
        cmd.CommandText = "PRAGMA trusted_schema=OFF; PRAGMA integrity_check";
        if (!Equals(cmd.ExecuteScalar(), "ok")) throw new InvalidDataException("备份完整性检查失败。");
        cmd.CommandText = "PRAGMA user_version";
        if (Convert.ToInt32(cmd.ExecuteScalar()) != 1) throw new InvalidDataException("备份版本不兼容。");
        var edits = new List<Edit>();
        var tasks = new List<TodoItem>();
        cmd.CommandText = $"SELECT bucket,id,body FROM docs WHERE bucket IN {RestoredCollections} AND expires IS NULL ORDER BY revision";
        using var reader = cmd.ExecuteReader();
        while (reader.Read())
        {
            string json = reader.GetString(2);
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) throw new InvalidDataException("备份文档格式错误。");
            var d = new Edit(reader.GetString(0), reader.GetString(1), json);
            var task = d.Bucket == "tasks" ? JsonSerializer.Deserialize<TodoItem>(json) : null;
            bool ok = d.Bucket switch
            {
                "tasks" => task is { Title: not null, Category: not null, Note: not null } && task.Id == d.Id && Agenda.Valid(task),
                TaskCategory.Bucket => JsonSerializer.Deserialize<TaskCategory>(json) is { } category
                    && category.Name == d.Id && TaskCategory.IsValid(category.Name),
                Countdown.Bucket => JsonSerializer.Deserialize<Countdown>(json) is { Valid: true } timer && timer.Id == d.Id,
                "plans" => JsonSerializer.Deserialize<Plan>(json) is { Tasks: not null, Blocks: not null, Periods: not null } p && p.Key == d.Id && Planner.Compute(p).Focus > 0,
                "work" => JsonSerializer.Deserialize<WorkLog>(json) is { Seconds: > 0 },
                "reports" => JsonSerializer.Deserialize<ReportEntry>(json) is { Kind: not null, Sources: not null, Body: not null } r && r.Id == d.Id,
                "favorites" => JsonSerializer.Deserialize<FavoriteEntry>(json) is { Title: not null, Body: not null, Category: not null, Source: not null } f && f.Id == d.Id,
                DailyRecord.Bucket => JsonSerializer.Deserialize<DailyRecord>(json) is { TaskId.Length: > 0, Title: not null } row
                                      && row.Completed != default && row.Id == d.Id,
                DailyReportNote.Bucket => JsonSerializer.Deserialize<DailyReportNote>(json) is { Body: not null } note && note.Id == d.Id,
                _ => false
            };
            if (!ok) throw new InvalidDataException("备份内容不完整。");
            if (task != null) tasks.Add(task);
            edits.Add(d);
        }
        var existing = edits.Where(e => e.Bucket == DailyRecord.Bucket).Select(e => e.Id);
        edits.AddRange(DailyRecord.Missing(tasks, existing));
        return edits;
    }
    public BackupSummary Inspect(string source)
    {
        var docs = ReadSnapshot(source);
        int Count(string kind) => docs.Count(d => d.Bucket == kind);
        return new(Count("tasks"), Count("plans"), Count("favorites"), Count("reports"), Count("work"),
            Count(DailyRecord.Bucket), Count(DailyReportNote.Bucket), Count(Countdown.Bucket));
    }
    public void Restore(string source)
    {
        var snapshot = ReadSnapshot(source);
        var edits = new List<Edit>();
        using (var local = Command($"SELECT bucket,id FROM docs WHERE bucket IN {RestoredCollections}"))
        using (var rows = local.ExecuteReader())
            while (rows.Read()) edits.Add(new(rows.GetString(0), rows.GetString(1), null));
        edits.AddRange(snapshot);
        Write(edits.ToArray());
    }
    public void Dispose() => db.Dispose();
}

