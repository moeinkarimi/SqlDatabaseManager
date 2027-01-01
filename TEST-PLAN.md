# Validation checklist (not executed on Windows)
Use a disposable Windows VM, SQL Server Developer edition, two virtual fixed drives, and a database whose contents can be discarded. Verify retention and restore separately.

| Case | Expected result |
|---|---|
| Build WPF and run console tests | Clean build; tests report PASS |
| SQL Windows auth / SQL auth | Connect only with sysadmin, local shared memory |
| Remote server, missing shared memory, non-sysadmin | Rejected before any filesystem or SQL mutation |
| Normal DB with MDF + NDF + LDF | Backup verifies; all 3 files copied; paths updated; ONLINE |
| Multi-DB selection | Sequential migration, stop on first error |
| SQL file / DB name containing quote or bracket | Correct escaping; no injection |
| DB snapshot, source with snapshot, AG/replication/log shipping | Not eligible |
| Empty disk space, inaccessible root, junction | No offline mutation; failure logged |
| Backup permission denied or unsupported compression | Fail before OFFLINE |
| Existing output filename | No overwrite; CreateNew fails |
| Source grows during backup | Abort; original database stays ONLINE |
| Inject copy failure after OFFLINE | Rollback original paths and verify ONLINE |
| Inject failure after first MODIFY FILE | Restore original file paths and ONLINE |
| Kill process while copying / changing metadata | Inspect journal, reconcile SQL state manually, preserve files |
| Simulate lost network/session | No unsafe automatic rollback with lost lock |
| Force ONLINE failure or CHECKDB failure | ManualRecoveryRequired; no auto-reopen original |
| Successful post-move write | Row persists in destination, never switch to stale original |
| Stop after current | Current completes/recover; no next DB |
| Verify backup restore | Restore to disposable alternate database and validate contents |
| Old file cleanup | Only after independent checks, manually; new database stays ONLINE |

## Inspect SQL state
```sql
SELECT d.name, d.state_desc, f.file_id, f.name AS logical_name, f.physical_name
FROM sys.databases AS d JOIN sys.master_files AS f ON d.database_id=f.database_id
ORDER BY d.name, f.file_id;
```

## Test status in authoring environment
- ZIP integrity and XML syntax can be checked in Linux.
- The .NET SDK and Windows/SQL Server are unavailable, so no actual compilation, WPF launch, unit test execution, ACL test, backup/restore or migration test was performed.
