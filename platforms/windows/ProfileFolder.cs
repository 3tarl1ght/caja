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
        int result = SHGetKnownFolderPath(in Documents, 0, 0, out var path);
        try
        {
            if (result == 0)
            {
                var folder = Path.Combine(Marshal.PtrToStringUni(path)!, "江苏有线镇江分公司", "Caja");
                try
                {
                    Directory.CreateDirectory(folder);
                    // Verify write access even when the directory already exists.
                    using var probe = new FileStream(Path.Combine(folder, Guid.NewGuid().ToString("N")),
                        FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
                    return folder;
                }
                catch (UnauthorizedAccessException) { }
                catch (IOException) { }
            }
        }
        finally { Marshal.FreeCoTaskMem(path); }
        return Local;
    }

    internal static bool Migrate(string destination)
    {
        var database = Path.Combine(destination, "caja.db");
        if (File.Exists(database)) return true;
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        var legacy = new[] { Path.Combine(Local, "Offline"), Path.Combine(desktop, "Caja"),
            desktop, Path.Combine(AppContext.BaseDirectory, "Offline"), AppContext.BaseDirectory };
        var source = legacy.FirstOrDefault(folder => folder.Length > 0 && File.Exists(Path.Combine(folder, "caja.db")));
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
