# SQL Database Manager
Windows WPF / C# / .NET 10 / MVVM — source release (v0.1)

**IMPORTANT: This is an uncompiled source release. It has not been built or tested against a running SQL Server in the authoring environment. Do not use it on production data until you build it and complete TEST-PLAN.md on a disposable local SQL Server instance.**

## Build / run
- Windows x64, .NET 10 SDK, SQL Server 2012+ with a supported Windows installation (target validation recommended: SQL Server 2019/2022/2025).
- Visual Studio with the .NET Desktop Development workload and .NET 10 support, or command line.
- Internet access to your trusted NuGet feed is required for restore. Review dependencies and vulnerability reports before production use.
- On Windows:

```powershell
dotnet restore SqlDatabaseManager.csproj
dotnet build SqlDatabaseManager.csproj -c Release
dotnet run --project Tests/SqlDatabaseManager.Tests.csproj -c Release
dotnet publish SqlDatabaseManager.csproj -c Release -r win-x64 --self-contained true -o publish
```

Alternatively run `powershell -ExecutionPolicy Bypass -File .\publish.ps1` if you trust the script. Run the resulting `publish\SqlDatabaseManager.exe` as administrator on the actual SQL Server machine. Keep the complete publish folder together. The provided ZIP contains source, not an EXE.

## Features and operation
1. Connect to `.` or `.\INSTANCE` using Windows authentication or SQL authentication. Local shared memory must be enabled. A SQL sysadmin and elevated local Windows identity are required; this is NOT a remote management app.
2. Select one or several eligible user databases. System databases are hidden; disallowed configurations are shown but cannot be selected.
3. Set data/log/backup roots on fixed local Windows drives. Use restricted NTFS directories with sufficient space, preferably separate physical disks.
4. **Backup selected**: creates a new date/time-stamped COPY_ONLY full backup with COMPRESSION and CHECKSUM, then RESTORE VERIFYONLY WITH CHECKSUM. No existing backup is overwritten. Unsupported compression editions fail; no silent uncompressed fallback. VERIFYONLY does not replace a test restore.
5. **Migrate selected**: requires backup, rechecks configuration and file size, checks available disk space by destination drive, grants SQL per-service SID full control on *new operation subdirectories only*, tests caller folder writes and SQL folder visibility, takes the DB offline, copies every ordinary data/log file using CreateNew, verifies length and SHA-256, modifies SQL file paths, brings it online, verifies recorded paths/state, and optionally runs DBCC CHECKDB. The files are copied sequentially.
6. Every database gets its own data/log subfolder and unique name (prefixed by file_id). Old files remain intact. Batch stops on first error; you may stop after the current database. There is no cancellation during a SQL operation/copy.
7. Logs/operation journals open with **Open logs & journals**. JSON stores old/new paths, database ID, instance, backup and stage. Recovery SQL is commented out for manual review.

## Safety model and limitations
- Run during maintenance: stop IIS apps, SQL Agent jobs and other writers before clicking Migrate. OFFLINE WITH ROLLBACK IMMEDIATE disconnects sessions and rolls back in-flight work. Downtime includes full copying and SHA-256 reread, plus SQL recovery. Backup runs while ONLINE. File growth during backup may trigger an intentional stop.
- Backup and file-copy space requirements are conservative allocated-size estimates plus 64 MiB per drive. Compression, concurrent disk use, transaction log growth, filesystem overhead and quotas mean this is not a guarantee. No remote UNC paths, clustered instances, junctions, symlinks, snapshots (including source DBs with snapshots), AG, replication/distributor, mirroring, log shipping, sparse/offline/nonstandard files, or non-MULTI_USER databases. FILESTREAM and memory-optimized container files are excluded via file types. Other special deployments require independent review.
- SQL PATH visibility checks and explicit ACL grant are not a complete effective permissions audit; explicit Deny, root traversal rules, unusual service identities, disk compression/encryption policies, antivirus, quotas, and storage problems may still prevent IO. Restrict parents to appropriate administrators and SQL service principals. Inherited permissions on created subdirectories are preserved; review them before storing confidential data. The service SID has FullControl on only new folders as recommended by Microsoft. The app never modifies permissions of existing DB files.
- The session application lock coordinates instances of this tool only, not external SQL administrators. Do not change the database, files, SQL instance or root ACLs during operations. The app assumes trusted local administrators and folders.
- Automatic rollback only before destination ONLINE intent, using the original live SQL session and retained files. If connection is lost, catalog mismatch occurs, rollback itself fails, or ONLINE has been attempted, automation stops and requires DBA intervention. This is necessary because destination files may already contain newer committed data. No blind rollback, automatic restore, or deletion. An application crash/power failure needs manual investigation with the journal; journal flush/replace is best effort, not a transactional SQL/filesystem protocol.
- If CHECKDB fails after destination is online, no automatic old-file rollback. Keep both sets, review SQL error log and recover under DBA supervision.
- To reclaim source drive space after a successful migration: confirm journal Completed, verify sys.master_files paths for ALL databases, run CHECKDB and a test restore of the backup, make an additional current backup, and confirm the source files are not in use by another instance. Then manually remove only known old files. Old copies become stale immediately after destination writes. No automatic source deletion.
- SQL sysadmin credentials are kept in process memory only, not persisted by the app. TrustServerCertificate defaults to false. Logs contain DB names and local paths and should be protected.
- Progress is stage-based and byte-based during copying, not an accurate ETA. Backup/DBCC display stage status; SQL STATS messages are not parsed.

## File layout
- MainWindow.xaml: WPF view, code behind only password access, log scrolling and close protection.
- ViewModels/: observable selection, commands, UI state.
- Models/: inventory rows, migration plan, journal.
- Services/: SQL execution, disk/ACL/SHA256, SQL quoting and durable-ish journal.
- Tests/: small executable smoke tests (no SQL connection). TEST-PLAN.md covers integration.

## References
- Microsoft: https://learn.microsoft.com/en-us/sql/relational-databases/databases/move-user-databases
- Microsoft: https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/configure-file-system-permissions-for-database-engine-access
