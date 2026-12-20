using Microsoft.Data.Sqlite;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace Caja.Windows;

internal static class ProfileFolder
{
    static readonly Guid Documents = new("FDD39AD0-238F-46AF-ADB4-6C85480369C7");
    static string Local => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Caja");

    internal static string MutexName(string directory) => @"Local\CajaOffline-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(directory)))[..16];

    internal static string Resolve()
    {
        if (DocumentsDirectory() is not { } documents) return Local;
        var folder = Path.Combine(documents, "Caja");
        try
        {
            Directory.CreateDirectory(folder);
            using var probe = new FileStream(Path.Combine(folder, Guid.NewGuid().ToString("N")),
                FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
            return folder;
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
        return Local;
    }

    static string? DocumentsDirectory()
    {
        int result = SHGetKnownFolderPath(in Documents, 0, 0, out var path);
        try { return result == 0 ? Marshal.PtrToStringUni(path) : null; }
        finally { Marshal.FreeCoTaskMem(path); }
    }

    internal static bool Migrate(string destination) => Migrate(destination, DocumentsDirectory(), Local,
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppContext.BaseDirectory);

    internal static bool Migrate(string destination, string? documents, string local, string desktop, string application)
    {
        var database = Path.Combine(destination, "caja.db");
        if (File.Exists(database)) return true;
        var nested = FindNestedProfiles(documents, destination);
        if (nested.Length > 1)
        {
            MessageBox(0, "找到多个旧版 Caja 资料目录。请在旧版确认正在使用的资料并备份，将其他副本暂时移出文档目录后，再打开新版。", "Caja", 0x30);
            return false;
        }
        var legacy = new[] { local, Path.Combine(local, "Offline"),
            desktop.Length == 0 ? "" : Path.Combine(desktop, "Caja"), desktop,
            Path.Combine(application, "Offline"), application };
        var source = nested.SingleOrDefault() ??
            legacy.FirstOrDefault(folder => folder.Length > 0 && File.Exists(Path.Combine(folder, "caja.db")));
        if (source == null) return true;

        // Use the mutex name from previous Caja releases to avoid importing
        // while the old instance still accepts edits.
        using var legacyInstance = new Mutex(true, MutexName(source), out bool first);
        if (!first)
        {
            MessageBox(0, "请先退出旧版 Caja（包括通知区域中的实例），再重新打开，以导入原有资料。", "Caja", 0x40);
            return false;
        }

        var pending = database + ".import";
        File.Delete(pending);
        try
        {
            using (var existing = Connection(Path.Combine(source, "caja.db"), SqliteOpenMode.ReadOnly))
            using (var copy = Connection(pending, SqliteOpenMode.ReadWriteCreate))
            {
                existing.Open();
                copy.Open();
                existing.BackupDatabase(copy);
            }
            ImportFile(Path.Combine(source, "model.bin"), Path.Combine(destination, "model.bin"));
            var backups = Path.Combine(source, "Backups");
            if (Directory.Exists(backups))
            {
                var targetBackups = Directory.CreateDirectory(Path.Combine(destination, "Backups")).FullName;
                foreach (var backup in Directory.EnumerateFiles(backups, "Caja-*.db"))
                    ImportFile(backup, Path.Combine(targetBackups, Path.GetFileName(backup)));
            }
            File.Move(pending, database);
            return true;
        }
        finally { File.Delete(pending); }
    }

    internal static string[] FindNestedProfiles(string? documents, string destination)
    {
        if (documents == null || !Directory.Exists(documents)) return [];
        var options = new EnumerationOptions
        {
            IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System
        };
        string canonical = Path.GetFullPath(destination);
        return Directory.EnumerateDirectories(documents, "*", options)
            .Select(parent => Path.Combine(parent, "Caja"))
            .Where(folder => !Path.GetFullPath(folder).Equals(canonical, StringComparison.OrdinalIgnoreCase))
            .Where(IsCajaProfile).Take(2).ToArray();
    }

    static bool IsCajaProfile(string folder)
    {
        var database = Path.Combine(folder, "caja.db");
        if (!File.Exists(database)) return false;
        try
        {
            if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(database) & FileAttributes.ReparsePoint) != 0) return false;
            using var connection = Connection(database, SqliteOpenMode.ReadOnly);
            connection.Open();
            using var check = connection.CreateCommand();
            check.CommandText = "PRAGMA user_version";
            if (!Equals(check.ExecuteScalar(), 1L)) return false;
            check.CommandText = """
                SELECT (SELECT COUNT(*) FROM sqlite_schema WHERE type='table' AND name IN ('docs','changes')) = 2
                   AND (SELECT COUNT(*) FROM pragma_table_info('docs') WHERE name IN ('bucket','id','body','expires','revision')) = 5
                   AND (SELECT COUNT(*) FROM pragma_table_info('changes') WHERE name IN ('revision','bucket','id','deleted')) = 4
                """;
            return Equals(check.ExecuteScalar(), 1L);
        }
        catch (SqliteException) { return false; }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    static void ImportFile(string source, string destination)
    {
        if (!File.Exists(source) || File.Exists(destination)) return;
        var pending = destination + ".import";
        try
        {
            File.Copy(source, pending, overwrite: true);
            File.Move(pending, destination);
        }
        finally { File.Delete(pending); }
    }

    static SqliteConnection Connection(string file, SqliteOpenMode mode) =>
        new(new SqliteConnectionStringBuilder { DataSource = file, Mode = mode, Pooling = false }.ToString());

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(nint hwnd, string text, string title, uint type);
}
