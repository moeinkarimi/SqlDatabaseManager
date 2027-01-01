using SqlDatabaseManager.Models;

namespace SqlDatabaseManager.Services;

public static class SqlText
{
    public static string Identifier(string value) => "[" + value.Replace("]", "]]") + "]";
    public static string Literal(string value) => "N'" + value.Replace("'", "''") + "'";
    public static string Modify(string db, string logical, string path) =>
        $"ALTER DATABASE {Identifier(db)} MODIFY FILE (NAME = {Literal(logical)}, FILENAME = {Literal(path)});";

    public static string Backup(string db, string path, BackupOptions options)
    {
        var target = options.Type switch
        {
            BackupType.Full or BackupType.Differential => "DATABASE",
            BackupType.TransactionLog => "LOG",
            _ => throw new ArgumentOutOfRangeException(nameof(options))
        };
        var clauses = new List<string>();
        if (options.UseCopyOnly) clauses.Add("COPY_ONLY");
        if (options.Type == BackupType.Differential) clauses.Add("DIFFERENTIAL");
        clauses.Add(options.Compression ? "COMPRESSION" : "NO_COMPRESSION");
        clauses.Add(options.Checksum ? "CHECKSUM" : "NO_CHECKSUM");
        clauses.Add("STATS = 10");
        return $"BACKUP {target} {Identifier(db)} TO DISK = {Literal(path)} WITH {string.Join(", ", clauses)};";
    }

    public static string VerifyBackup(string path, bool checksum) =>
        $"RESTORE VERIFYONLY FROM DISK = {Literal(path)}{(checksum ? " WITH CHECKSUM" : "")};";
}
