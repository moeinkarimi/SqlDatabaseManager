using System.Data;
using System.IO;
using System.Security.Principal;
using Microsoft.Data.SqlClient;
using SqlDatabaseManager.Models;

namespace SqlDatabaseManager.Services;

public sealed class DatabaseService(string connectionString)
{
    // Each operation holds a dedicated master session and application lock.
    private async Task<SqlConnection> OpenAsync()
    {
        var c = new SqlConnection(connectionString);
        try { await c.OpenAsync(); return c; }
        catch { await c.DisposeAsync(); throw; }
    }
    private static SqlCommand Command(SqlConnection c, string sql)
        => new(sql, c) { CommandTimeout = 0 };
    private static async Task Execute(SqlConnection c, string sql)
    { using var cmd = Command(c, sql); await cmd.ExecuteNonQueryAsync(); }
    private static async Task<object?> Scalar(SqlConnection c, string sql)
    { using var cmd = Command(c, sql); return await cmd.ExecuteScalarAsync(); }
    public static string BuildConnection(string instance, bool windows, string user, string password, bool trust, bool encrypt = true) =>
        BuildConnection(instance, windows, user, password, trust,
            encrypt ? SqlConnectionEncryptOption.Mandatory : SqlConnectionEncryptOption.Optional);

    public static string BuildConnection(string connectionString)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new ArgumentException("Enter a SQL Server connection string.");

        SqlConnectionStringBuilder input;
        try { input = new SqlConnectionStringBuilder(connectionString); }
        catch (ArgumentException) { throw new ArgumentException("The SQL Server connection string is invalid."); }
        catch (FormatException) { throw new ArgumentException("The SQL Server connection string is invalid."); }

        if (input.Authentication is not (SqlAuthenticationMethod.NotSpecified or SqlAuthenticationMethod.SqlPassword)
            || (input.IntegratedSecurity && input.Authentication == SqlAuthenticationMethod.SqlPassword))
            throw new ArgumentException("Use Windows authentication or SQL Server authentication.");
        if (!string.IsNullOrEmpty(input.FailoverPartner) || !string.IsNullOrEmpty(input.AttachDBFilename))
            throw new ArgumentException("Remove Failover Partner and AttachDbFilename for a local connection.");

        return BuildConnection(input.DataSource, input.IntegratedSecurity, input.UserID, input.Password,
            input.TrustServerCertificate, input.Encrypt);
    }

    private static string BuildConnection(string instance, bool windows, string user, string password, bool trust,
        SqlConnectionEncryptOption encrypt)
    {
        instance = instance.Trim();
        if (instance.StartsWith("lpc:", StringComparison.OrdinalIgnoreCase)) instance = instance[4..];
        // Reject remote and network protocols, including aliases to remote hosts.
        var parts = instance.Split('\\');
        if (parts.Length > 2 || !(parts[0] == "." || parts[0].Equals("(local)", StringComparison.OrdinalIgnoreCase) ||
            parts[0].Equals("localhost", StringComparison.OrdinalIgnoreCase) || parts[0].Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase))
            || (parts.Length == 2 && (string.IsNullOrWhiteSpace(parts[1]) || parts[1].Any(c => !(char.IsLetterOrDigit(c) || c is '_' or '$')))))
            throw new ArgumentException("Enter . or .\\INSTANCE (local SQL Server only).");
        var b = new SqlConnectionStringBuilder
        {
            DataSource = "lpc:" + instance,
            InitialCatalog = "master",
            IntegratedSecurity = windows,
            TrustServerCertificate = trust,
            Pooling = false,
            ConnectTimeout = 15,
            ConnectRetryCount = 0,
            ApplicationName = "SqlDatabaseManager",
            Encrypt = encrypt
        };
        if (!windows) { b.UserID = user; b.Password = password; }
        return b.ConnectionString;
    }
    private static async Task<ServerInfo> CheckServer(SqlConnection c)
    {
        using var cmd = Command(c, """
            SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')),
                   CONVERT(nvarchar(128), SERVERPROPERTY('ComputerNamePhysicalNetBIOS')),
                   CONVERT(nvarchar(128), SERVERPROPERTY('InstanceName')),
                   CONVERT(int, SERVERPROPERTY('IsClustered')),
                   CONVERT(nvarchar(128), CONNECTIONPROPERTY('net_transport')),
                   IS_SRVROLEMEMBER('sysadmin');
            """);
        string name, machine, instance;
        using (var r = await cmd.ExecuteReaderAsync())
        {
            if (!await r.ReadAsync()) throw new InvalidOperationException("Cannot identify SQL Server.");
            name = r.GetString(0); machine = r.GetString(1); instance = r.IsDBNull(2) ? "" : r.GetString(2);
            if (!machine.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ||
                r.GetInt32(3) != 0 || !r.GetString(4).Equals("Shared memory", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Local shared-memory, non-clustered SQL Server required.");
            if (r.IsDBNull(5) || r.GetInt32(5) != 1) throw new UnauthorizedAccessException("SQL sysadmin membership required.");
        }
        var service = instance.Length == 0 ? "MSSQLSERVER" : "MSSQL$" + instance;
        var identity = @"NT SERVICE\" + service;
        var sid = ((SecurityIdentifier)new NTAccount(identity).Translate(typeof(SecurityIdentifier))).Value;
        return new(name, machine, identity, sid);
    }
    private const string InventorySql = """
        SELECT d.database_id, d.name, d.state_desc,
            CASE
                WHEN d.state_desc <> 'ONLINE' THEN 'Not online'
                WHEN d.user_access_desc <> 'MULTI_USER' THEN 'Not multi-user'
                WHEN d.source_database_id IS NOT NULL OR EXISTS (SELECT 1 FROM sys.databases s WHERE s.source_database_id=d.database_id) THEN 'Snapshot'
                WHEN d.group_database_id IS NOT NULL THEN 'Availability group'
                WHEN d.is_distributor=1 OR d.is_published=1 OR d.is_subscribed=1 OR d.is_merge_published=1 THEN 'Replication'
                WHEN EXISTS (SELECT 1 FROM sys.database_mirroring m WHERE m.database_id=d.database_id AND m.mirroring_guid IS NOT NULL) THEN 'Mirroring'
                WHEN EXISTS (SELECT 1 FROM msdb.dbo.log_shipping_primary_databases p WHERE p.primary_database=d.name) OR EXISTS (SELECT 1 FROM msdb.dbo.log_shipping_secondary_databases s WHERE s.secondary_database=d.name) THEN 'Log shipping'
                WHEN EXISTS (SELECT 1 FROM sys.master_files f WHERE f.database_id=d.database_id AND (f.type NOT IN (0,1) OR f.state<>0 OR f.is_sparse=1)) THEN 'Unsupported file type/state'
                ELSE 'Ready'
            END,
            COALESCE((SELECT SUM(CONVERT(bigint,f.size)*8192) FROM sys.master_files f WHERE f.database_id=d.database_id),0)
        FROM sys.databases d WHERE d.database_id>4 AND d.name<>N'distribution' ORDER BY d.name;
        """;
    private static async Task<List<DbFile>> Files(SqlConnection c, int id)
    {
        var list = new List<DbFile>();
        using var cmd = Command(c, "SELECT file_id,name,physical_name,type,CONVERT(bigint,size)*8192 FROM sys.master_files WHERE database_id=@id ORDER BY file_id;");
        cmd.Parameters.Add("@id", SqlDbType.Int).Value = id;
        using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) list.Add(new(r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetByte(3), r.GetInt64(4)));
        return list;
    }
    private static async Task<List<DatabaseRow>> Inventory(SqlConnection c)
    {
        var raw = new List<(int Id, string Name, string State, string Reason, long Bytes)>();
        using (var cmd = Command(c, InventorySql))
        using (var r = await cmd.ExecuteReaderAsync())
            while (await r.ReadAsync()) raw.Add((r.GetInt32(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt64(4)));
        var list = new List<DatabaseRow>();
        foreach (var d in raw)
        {
            var files = await Files(c, d.Id);
            list.Add(new()
            {
                Id = d.Id,
                Name = d.Name,
                State = d.State,
                Eligibility = d.Reason,
                Bytes = d.Bytes,
                Paths = string.Join(" | ", files.Select(f => f.Source))
            });
        }
        return list;
    }
    public async Task<(ServerInfo Server, List<DatabaseRow> Items)> ConnectAsync()
    {
        await using var c = await OpenAsync();
        return (await CheckServer(c), await Inventory(c));
    }
    private static async Task Lock(SqlConnection c)
    {
        var result = await Scalar(c, """
            DECLARE @r int;
            EXEC @r=sys.sp_getapplock @Resource=N'SqlDatabaseManager.Operation', @LockMode='Exclusive', @LockOwner='Session', @LockTimeout=0;
            SELECT @r;
            """);
        if (Convert.ToInt32(result) < 0) throw new InvalidOperationException("Another manager operation is running on this instance.");
    }
    private static async Task<DatabaseRow> Recheck(SqlConnection c, DatabaseRow database)
    {
        var row = (await Inventory(c)).SingleOrDefault(x => x.Id == database.Id && x.Name == database.Name);
        if (row is null || !row.Eligible) throw new InvalidOperationException($"Database no longer eligible: {database.Name} ({row?.Eligibility ?? "missing"})");
        return row;
    }
    private static async Task<bool> SqlFileExists(SqlConnection c, string path, bool directory = false)
    {
        using var cmd = Command(c, "EXEC master.dbo.xp_fileexist @path;");
        cmd.Parameters.Add("@path", SqlDbType.NVarChar, 4000).Value = path;
        using var r = await cmd.ExecuteReaderAsync();
        if (!await r.ReadAsync()) return false;
        return Convert.ToInt32(r.GetValue(directory ? 1 : 0)) == 1;
    }
    private static string RunId() => DateTime.Now.ToString("yyyyMMdd_HHmmss") + "_" + Guid.NewGuid().ToString("N")[..12];
    private static string NameSafe(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        return new string(name.Select(ch => invalid.Contains(ch) || ch == '.' ? '_' : ch).Take(64).ToArray()).Trim() + "_db";
    }
    private static async Task<string> Backup(SqlConnection c, DatabaseRow db, ServerInfo server, string root,
        string id, BackupOptions options, IProgress<ProgressInfo> progress)
    {
        var folder = FileSafety.CreatePrivateFolder(root, id + "_backup", server.ServiceSid);
        FileSafety.CheckSpace([(folder, db.Bytes)]);
        if (!await SqlFileExists(c, folder, true)) throw new IOException("SQL service cannot see backup directory.");
        var extension = options.Type == BackupType.TransactionLog ? ".trn" : ".bak";
        var path = Path.Combine(folder, NameSafe(db.Name) + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + extension);
        progress.Report(new($"Creating {options.TypeLabel.ToLowerInvariant()} backup for {db.Name}", 5));
        await Execute(c, SqlText.Backup(db.Name, path, options));
        progress.Report(new($"Backup written: {path}", 15));
        if (options.Verify)
        {
            try { await Execute(c, SqlText.VerifyBackup(path, options.Checksum)); }
            catch (SqlException ex) { throw new InvalidOperationException($"Backup verification failed for {path}. {ex.Message}", ex); }
            progress.Report(new($"Backup verified: {path}", 20));
        }
        return path;
    }
    private static async Task AssertPaths(SqlConnection c, DatabaseRow db, List<FileMove> plan, bool destination)
    {
        var state = await Scalar(c, $"SELECT state_desc FROM sys.databases WHERE database_id={db.Id} AND name={SqlText.Literal(db.Name)};");
        if (!string.Equals(state as string, "ONLINE", StringComparison.Ordinal))
            throw new InvalidOperationException("Database is not ONLINE.");
        var files = await Files(c, db.Id);
        if (!Matches(files, plan, destination)) throw new InvalidOperationException("SQL file paths do not match operation plan.");
    }
    private static bool Matches(List<DbFile> files, List<FileMove> plan, bool destination) =>
        files.Count == plan.Count && plan.All(p => files.Any(f => f.Id == p.Id && f.Logical == p.Logical &&
            string.Equals(f.Source, destination ? p.Destination : p.Source, StringComparison.OrdinalIgnoreCase)));
    private static async Task CheckIntegrity(SqlConnection c, string name, IProgress<ProgressInfo> progress)
    {
        progress.Report(new($"Running DBCC CHECKDB ({name})", 96));
        using var cmd = Command(c, $"DBCC CHECKDB ({SqlText.Literal(name)}) WITH NO_INFOMSGS, ALL_ERRORMSGS;");
        await cmd.ExecuteNonQueryAsync();
    }
    public async Task RunAsync(DatabaseRow db, Options options, bool migrate, IProgress<ProgressInfo> progress,
        BackupOptions? manualBackup = null)
    {
        await using var c = await OpenAsync();
        var server = await CheckServer(c);
        await Lock(c);
        db = await Recheck(c, db);
        var id = RunId();
        var backupRoot = FileSafety.LocalDirectory(options.BackupRoot, "Backup folder");
        if (!migrate)
        {
            await Backup(c, db, server, backupRoot, id, manualBackup ?? BackupOptions.Default, progress);
            progress.Report(new($"Backup completed for {db.Name}", 100));
            return;
        }
        var dataRoot = FileSafety.LocalDirectory(options.DataRoot, "Data folder");
        var logRoot = FileSafety.LocalDirectory(options.LogRoot, "Log folder");
        var files = await Files(c, db.Id);
        if (files.Count == 0 || files.Any(x => x.Type is not (0 or 1))) throw new InvalidOperationException("Unsupported file layout.");
        foreach (var f in files)
        {
            FileSafety.LocalDirectory(Path.GetDirectoryName(f.Source), $"Source folder for SQL file '{f.Logical}'");
            FileSafety.RejectReparse(f.Source);
            if (!File.Exists(f.Source)) throw new IOException($"Source file unavailable: {f.Source}");
        }
        var dataFolder = FileSafety.CreatePrivateFolder(dataRoot, id + "_data", server.ServiceSid);
        var logFolder = FileSafety.CreatePrivateFolder(logRoot, id + "_log", server.ServiceSid);
        if (!await SqlFileExists(c, dataFolder, true) || !await SqlFileExists(c, logFolder, true))
            throw new IOException("SQL service cannot see destination directories.");
        var plan = files.Select(f => new FileMove(f.Id, f.Logical, f.Source, Path.Combine(
            f.Type == 1 ? logFolder : dataFolder, $"{f.Id:D4}_{Path.GetFileName(f.Source)}"), f.Bytes)).ToList();
        FileSafety.CheckSpace(plan.Select(p => (p.Destination, p.Bytes)).Append((backupRoot, db.Bytes)));
        var store = new JournalStore(id);
        var journal = new MoveJournal { Database = db.Name, DatabaseId = db.Id, Machine = server.Machine, Instance = server.Instance, Files = plan };
        store.Save(journal); store.WriteRecovery(journal);
        progress.Report(new($"Recovery journal: {store.JournalPath}", 2));
        journal.Backup = await Backup(c, db, server, backupRoot, id, BackupOptions.Default, progress);
        journal.Stage = "BackupVerified"; store.Save(journal);
        // Check source files and metadata again after backup. Growth means re-plan.
        await Recheck(c, db);
        var fresh = await Files(c, db.Id);
        if (!Matches(fresh, plan, false) || fresh.Any(f => f.Bytes != plan.Single(p => p.Id == f.Id).Bytes))
            throw new InvalidOperationException("Files changed during backup. No database changes made; retry.");
        FileSafety.CheckSpace(plan.Select(p => (p.Destination, p.Bytes)));
        var dbSql = SqlText.Identifier(db.Name);
        bool offlineStarted = false;
        try
        {
            journal.Stage = "OfflineIntent"; store.Save(journal);
            offlineStarted = true;
            progress.Report(new($"Taking {db.Name} OFFLINE; active transactions will roll back.", 25));
            await Execute(c, $"ALTER DATABASE {dbSql} SET OFFLINE WITH ROLLBACK IMMEDIATE;");
            journal.Stage = "Offline"; store.Save(journal);
            if (!Matches(await Files(c, db.Id), plan, false)) throw new InvalidOperationException("Source metadata changed.");
            long done = 0, total = plan.Sum(p => p.Bytes);
            foreach (var p in plan)
            {
                await FileSafety.CopyVerifiedAsync(p, progress, done, total);
                done += p.Bytes;
                if (!await SqlFileExists(c, p.Destination)) throw new IOException($"SQL service cannot see copied file: {p.Destination}");
            }
            journal.Stage = "CopyVerified"; store.Save(journal);
            foreach (var p in plan)
            {
                journal.Stage = $"ModifyFileIntent:{p.Id}"; store.Save(journal);
                await Execute(c, SqlText.Modify(db.Name, p.Logical, p.Destination));
            }
            if (!Matches(await Files(c, db.Id), plan, true)) throw new InvalidOperationException("Destination metadata mismatch.");
            // This durable marker is deliberately written BEFORE the ONLINE command.
            // Never automatically reopen old files after the destination could have accepted writes.
            journal.Stage = "DestinationOnlineIntent"; journal.OnlineAttempted = true; store.Save(journal);
            progress.Report(new($"Bringing {db.Name} ONLINE at new location", 90));
            await Execute(c, $"ALTER DATABASE {dbSql} SET ONLINE;");
            await AssertPaths(c, db, plan, true);
            if (options.CheckDb) await CheckIntegrity(c, db.Name, progress);
            journal.Stage = "Completed"; store.Save(journal);
            progress.Report(new($"Migration completed: {db.Name}. Original files retained; review journal before cleanup.", 100));
        }
        catch (Exception ex)
        {
            journal.Error = ex.Message;
            if (offlineStarted && !journal.OnlineAttempted)
            {
                // Do not reconnect if the original session is unavailable; the application lock would be lost.
                try
                {
                    if (c.State != ConnectionState.Open) throw new InvalidOperationException("SQL session lost; use manual recovery.");
                    var state = await Scalar(c, $"SELECT state_desc FROM sys.databases WHERE database_id={db.Id} AND name={SqlText.Literal(db.Name)};");
                    if (Equals(state, "OFFLINE"))
                    {
                        var before = await Files(c, db.Id);
                        if (before.Count != plan.Count || !plan.All(p => before.Any(f => f.Id == p.Id && f.Logical == p.Logical &&
                            (string.Equals(f.Source, p.Source, StringComparison.OrdinalIgnoreCase) || string.Equals(f.Source, p.Destination, StringComparison.OrdinalIgnoreCase)))))
                            throw new InvalidOperationException("Unexpected file metadata; manual recovery required.");
                        foreach (var p in plan)
                        {
                            FileSafety.RejectReparse(p.Source);
                            if (!File.Exists(p.Source)) throw new IOException("Original file missing.");
                        }
                        journal.Stage = "RollbackIntent"; store.Save(journal);
                        foreach (var p in plan) await Execute(c, SqlText.Modify(db.Name, p.Logical, p.Source));
                        await Execute(c, $"ALTER DATABASE {dbSql} SET ONLINE;");
                    }
                    await AssertPaths(c, db, plan, false);
                    journal.Stage = "RolledBack"; store.Save(journal);
                    progress.Report(new($"Rollback verified for {db.Name}. Original files are active.", 0));
                }
                catch (Exception rollback)
                {
                    journal.Stage = "ManualRecoveryRequired"; journal.Error += " | Rollback: " + rollback.Message;
                    TrySave(store, journal, progress);
                    throw new InvalidOperationException($"Migration and automatic rollback failed. Do not delete files. See {store.JournalPath}", new AggregateException(ex, rollback));
                }
            }
            else
            {
                journal.Stage = "ManualRecoveryRequired"; TrySave(store, journal, progress);
            }
            throw new InvalidOperationException($"Migration failed ({journal.Stage}). Journal: {store.JournalPath}. {ex.Message}", ex);
        }
    }
    private static void TrySave(JournalStore store, MoveJournal j, IProgress<ProgressInfo> progress)
    {
        try { store.Save(j); } catch (Exception e) { progress.Report(new("Journal update failed: " + e.Message)); }
    }
}
