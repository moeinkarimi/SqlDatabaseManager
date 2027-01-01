using SqlDatabaseManager.Services;
using SqlDatabaseManager.Models;
using System.Text.Json;

static void Expect(bool ok, string name)
{
    if (!ok) throw new Exception("FAIL: " + name);
    Console.WriteLine("PASS: " + name);
}
Expect(SqlText.Identifier("a]b") == "[a]]b]", "SQL identifier quoting");
Expect(SqlText.Literal("a'b") == "N'a''b'", "SQL literal quoting");
Expect(SqlText.Modify("Sales]","logical'","D:\\a'b.mdf") ==
       "ALTER DATABASE [Sales]]] MODIFY FILE (NAME = N'logical''', FILENAME = N'D:\\a''b.mdf');", "ALTER FILE escaping");
var backup = BackupOptions.Default;
Expect(SqlText.Backup("Sales]", "D:\\a'b.bak", backup) ==
       "BACKUP DATABASE [Sales]]] TO DISK = N'D:\\a''b.bak' WITH COPY_ONLY, COMPRESSION, CHECKSUM, STATS = 10;",
       "Default full backup preserves migration options");
Expect(SqlText.Backup("Sales", "diff.bak", backup with { Type = BackupType.Differential, Compression = false, Checksum = false }) ==
       "BACKUP DATABASE [Sales] TO DISK = N'diff.bak' WITH DIFFERENTIAL, NO_COMPRESSION, NO_CHECKSUM, STATS = 10;",
       "Differential backup uses selected settings without copy-only");
Expect(SqlText.Backup("Sales", "log.trn", backup with { Type = BackupType.TransactionLog }) ==
       "BACKUP LOG [Sales] TO DISK = N'log.trn' WITH COPY_ONLY, COMPRESSION, CHECKSUM, STATS = 10;",
       "Transaction log backup uses BACKUP LOG");
Expect(SqlText.VerifyBackup("log.trn", true) == "RESTORE VERIFYONLY FROM DISK = N'log.trn' WITH CHECKSUM;" &&
       SqlText.VerifyBackup("log.trn", false) == "RESTORE VERIFYONLY FROM DISK = N'log.trn';", "Verification honors checksum setting");
var id="test_"+Guid.NewGuid().ToString("N");
var store=new JournalStore(id);
try
{
    var journal=new MoveJournal{Database="db",DatabaseId=7,Instance="local",Machine="test",Files=[new(1,"db",@"C:\db.mdf",@"D:\db.mdf",4096)]};
    store.Save(journal);
    journal.OnlineAttempted=true;
    journal.Stage="DestinationOnlineIntent";
    store.Save(journal);
    store.WriteRecovery(journal);
    var read=JsonSerializer.Deserialize<MoveJournal>(File.ReadAllText(store.JournalPath));
    Expect(read?.OnlineAttempted==true && read.Stage=="DestinationOnlineIntent","Persisted online intent");
    Expect(!File.Exists(store.JournalPath+".tmp"),"Temporary journal replaced");
    Expect(File.ReadAllText(Path.Combine(store.DirectoryPath,"RECOVERY.sql")).Contains("-- ALTER DATABASE"),"Recovery SQL commented");
}
finally{Directory.Delete(store.DirectoryPath,true);}
