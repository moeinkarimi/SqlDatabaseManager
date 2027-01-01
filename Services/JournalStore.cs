using System.IO;
using System.Text.Json;
using SqlDatabaseManager.Models;
namespace SqlDatabaseManager.Services;

public sealed class JournalStore
{
    public static string Root { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SqlDatabaseManager");
    public string DirectoryPath { get; }
    public string JournalPath => Path.Combine(DirectoryPath, "journal.json");
    public JournalStore(string id)
    {
        DirectoryPath = Path.Combine(Root, "Operations", id);
        Directory.CreateDirectory(DirectoryPath);
    }
    public void Save(MoveJournal j)
    {
        j.UpdatedUtc = DateTimeOffset.UtcNow;
        var temp = JournalPath + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, 4096, FileOptions.WriteThrough))
        {
            JsonSerializer.Serialize(stream, j, new JsonSerializerOptions { WriteIndented = true });
            stream.Flush(true);
        }
        File.Move(temp, JournalPath, true);
    }
    public void WriteRecovery(MoveJournal j)
    {
        var db = SqlText.Identifier(j.Database);
        var lines = new List<string> {
            "-- MANUAL RECOVERY ONLY. Connect to the exact instance in journal.json.",
            "-- STOP application writers first. Inspect journal.json and actual SQL state.",
            "-- NEVER use old files if OnlineAttempted is true or new files may have accepted writes.",
            "-- Do not execute this entire script. Review and execute individual lines.",
            "USE master;",
            $"SELECT name, state_desc FROM sys.databases WHERE database_id = {j.DatabaseId};",
            $"SELECT file_id, name, physical_name FROM sys.master_files WHERE database_id = {j.DatabaseId};",
            "-- Only if no destination ONLINE was attempted and all original files are intact:",
            $"-- ALTER DATABASE {db} SET OFFLINE WITH ROLLBACK IMMEDIATE;"
        };
        lines.AddRange(j.Files.Select(f => "-- " + SqlText.Modify(j.Database, f.Logical, f.Source)));
        lines.Add($"-- ALTER DATABASE {db} SET ONLINE;");
        lines.Add("-- If destination ONLINE was attempted: retain BOTH sets, investigate current state; do not use old files blindly.");
        File.WriteAllLines(Path.Combine(DirectoryPath, "RECOVERY.sql"), lines);
    }
}
