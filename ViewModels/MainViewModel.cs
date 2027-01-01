using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using SqlDatabaseManager.Models;
using SqlDatabaseManager.Services;

namespace SqlDatabaseManager.ViewModels;

public enum ConnectionInput { ServerAndCredentials, ConnectionString }
public enum LoginType { Windows, SqlServer }

public sealed class RelayCommand(Action action, Func<bool>? can = null) : ICommand
{
    public bool CanExecute(object? parameter) => can?.Invoke() ?? true;
    public void Execute(object? parameter) => action();
    public event EventHandler? CanExecuteChanged;
    public void Refresh() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
}
public sealed class MainViewModel : Observable
{
    private DatabaseService? service;
    private bool busy, stop, connected;
    private string instance = ".", user = "sa", dataRoot, logRoot, backupRoot, status = "Disconnected", logText = "";
    private ConnectionInput connectionMode;
    private LoginType authentication;
    private bool encrypt = true, trust = false, checkDb = true;
    private double percent;
    private readonly string logFile = Path.Combine(JournalStore.Root, "Logs", DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
    public ObservableCollection<DatabaseRow> Databases { get; } = [];
    public string Instance { get => instance; set => Set(ref instance, value); }
    public string User { get => user; set => Set(ref user, value); }
    public string DataRoot { get => dataRoot; set => Set(ref dataRoot, value); }
    public string LogRoot { get => logRoot; set => Set(ref logRoot, value); }
    public string BackupRoot { get => backupRoot; set => Set(ref backupRoot, value); }
    public ConnectionInput ConnectionMode
    {
        get => connectionMode;
        set
        {
            if (!Set(ref connectionMode, value)) return;
            Raise(nameof(UsesConnectionString));
            Raise(nameof(UsesServerFields));
        }
    }
    public bool UsesConnectionString => ConnectionMode == ConnectionInput.ConnectionString;
    public bool UsesServerFields => !UsesConnectionString;
    public LoginType Authentication
    {
        get => authentication;
        set { if (Set(ref authentication, value)) Raise(nameof(SqlAuth)); }
    }
    public bool SqlAuth => Authentication == LoginType.SqlServer;
    public bool Encrypt { get => encrypt; set => Set(ref encrypt, value); }
    public bool Trust { get => trust; set => Set(ref trust, value); }
    public bool CheckDb { get => checkDb; set => Set(ref checkDb, value); }
    public string Status { get => status; private set => Set(ref status, value); }
    public string LogText { get => logText; private set => Set(ref logText, value); }
    public double Percent { get => percent; private set => Set(ref percent, value); }
    public bool Busy { get => busy; private set { if (Set(ref busy, value)) { Raise(nameof(Idle)); Refresh(); } } }
    public bool Idle => !Busy;
    public bool Connected { get => connected; private set { if (Set(ref connected, value)) Refresh(); } }
    public string SelectionSummary => $"{Databases.Count(x => x.Selected && x.Eligible)} selected / {Databases.Where(x => x.Selected && x.Eligible).Sum(x => x.Bytes) / 1073741824d:N2} GB";
    public Func<string> ReadPassword { private get; set; } = () => "";
    public Func<string> ReadConnectionString { private get; set; } = () => "";
    public BackupOptions ManualBackupOptions { get; set; } = BackupOptions.Default;
    public RelayCommand ConnectCommand { get; }
    public RelayCommand RefreshCommand { get; }
    public RelayCommand SelectAllCommand { get; }
    public RelayCommand ClearCommand { get; }
    public RelayCommand BackupCommand { get; }
    public RelayCommand MoveCommand { get; }
    public RelayCommand StopCommand { get; }
    public RelayCommand DataBrowse { get; }
    public RelayCommand LogBrowse { get; }
    public RelayCommand BackupBrowse { get; }
    public RelayCommand OpenLogsCommand { get; }
    public MainViewModel()
    {
        var defaultDrive = new DriveInfo(@"D:\").DriveType == DriveType.Fixed
            ? @"D:\"
            : Path.GetPathRoot(Environment.SystemDirectory)!;
        dataRoot = Path.Combine(defaultDrive, "SQL", "Data");
        logRoot = Path.Combine(defaultDrive, "SQL", "Logs");
        backupRoot = Path.Combine(defaultDrive, "SQL", "Backups");

        ConnectCommand = new(() => _ = Connect(), () => Idle);
        RefreshCommand = new(() => _ = Load(), () => Idle && Connected);
        SelectAllCommand = new(() => Select(true), () => Idle && Connected);
        ClearCommand = new(() => Select(false), () => Idle && Connected);
        BackupCommand = new(() => _ = Run(false), CanRun);
        MoveCommand = new(() => _ = Run(true), CanRun);
        StopCommand = new(() => { stop = true; Log("Stop requested; current database will finish or recover first."); }, () => Busy && !stop);
        DataBrowse = new(() => Browse(DataRoot, s => DataRoot = s), () => Idle);
        LogBrowse = new(() => Browse(LogRoot, s => LogRoot = s), () => Idle);
        BackupBrowse = new(() => Browse(BackupRoot, s => BackupRoot = s), () => Idle);
        OpenLogsCommand = new(() => { try { Directory.CreateDirectory(JournalStore.Root); Process.Start(new ProcessStartInfo(JournalStore.Root) { UseShellExecute = true }); } catch (Exception ex) { MessageBox.Show(ex.Message); } });
        Log("Run on the SQL Server itself as a Windows administrator. Shared memory and SQL sysadmin are required.");
    }
    private bool CanRun() => Idle && Connected && Databases.Any(d => d.Selected && d.Eligible);
    private void Refresh()
    {
        foreach (var command in new[] { ConnectCommand, RefreshCommand, SelectAllCommand, ClearCommand, BackupCommand, MoveCommand, StopCommand, DataBrowse, LogBrowse, BackupBrowse })
            command?.Refresh();
        Raise(nameof(SelectionSummary));
    }
    private void Select(bool value) { foreach (var d in Databases) d.Selected = value && d.Eligible; Refresh(); }
    private void Browse(string initial, Action<string> assign)
    {
        var d = new OpenFolderDialog { Title = "Select local SQL folder", Multiselect = false };
        if (Directory.Exists(initial)) d.InitialDirectory = initial;
        if (d.ShowDialog() == true) assign(d.FolderName);
    }
    private void Log(string s)
    {
        var line = $"{DateTime.Now:HH:mm:ss}  {s}";
        LogText += line + Environment.NewLine;
        try { Directory.CreateDirectory(Path.GetDirectoryName(logFile)!); File.AppendAllText(logFile, line + Environment.NewLine); }
        catch (Exception ex) { LogText += "Log write failed: " + ex.Message + Environment.NewLine; }
    }
    private async Task Connect()
    {
        Busy = true; stop = false; Connected = false; service = null; Status = "Connecting...";
        try
        {
            var connectionString = UsesConnectionString
                ? DatabaseService.BuildConnection(ReadConnectionString())
                : DatabaseService.BuildConnection(Instance, !SqlAuth, User, SqlAuth ? ReadPassword() : "", Trust, Encrypt);
            var candidate = new DatabaseService(connectionString);
            var result = await Task.Run(candidate.ConnectAsync);
            service = candidate; Populate(result.Items); Connected = true;
            Status = $"Connected: {result.Server.Instance}";
            Log($"Connected to {result.Server.Instance}; SQL service SID: {result.Server.ServiceIdentity}");
        }
        catch (Exception ex) { Status = "Connection failed"; Log(ex.Message); Databases.Clear(); }
        finally { Busy = false; }
    }
    private void Populate(List<DatabaseRow> items)
    {
        var selected = Databases.Where(d => d.Selected).Select(d => d.Id).ToHashSet();
        Databases.Clear();
        foreach (var d in items)
        {
            d.Selected = d.Eligible && selected.Contains(d.Id);
            d.PropertyChanged += (s, e) => { if (e.PropertyName == nameof(DatabaseRow.Selected)) Refresh(); };
            Databases.Add(d);
        }
        Refresh();
    }
    private async Task Load()
    {
        if (service is null) return;
        Busy = true; stop = false;
        try { var result = await Task.Run(service.ConnectAsync); Populate(result.Items); Log("Database list refreshed."); }
        catch (Exception ex) { Log(ex.Message); Connected = false; Status = "Connection lost"; }
        finally { Busy = false; }
    }
    private async Task Run(bool move)
    {
        if (service is null) return;
        var chosen = Databases.Where(d => d.Eligible && d.Selected).ToArray();
        if (chosen.Length == 0) return;
        var options = new Options(DataRoot, LogRoot, BackupRoot, CheckDb);
        var backup = ManualBackupOptions;
        var msg = move
          ? "Migration disconnects users and rolls back active transactions. Stop application writers and SQL maintenance jobs before continuing. A verified backup is mandatory. Old files are retained; never delete them until verified. Continue?"
          : DescribeBackup(backup, chosen.Length);
        if (MessageBox.Show(msg, move ? "Confirm migration" : "Confirm backup", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
        Busy = true; stop = false; Percent = 0; int succeeded = 0; bool failed = false;
        Status = move ? "Migrating databases..." : "Backing up databases...";
        var active = service;
        try
        {
            for (int i = 0; i < chosen.Length; i++)
            {
                if (stop) break;
                var row = chosen[i]; int index = i;
                var progress = new Progress<ProgressInfo>(p => { Log($"[{row.Name}] {p.Message}"); if (p.Percent >= 0) Percent = (index + Math.Clamp(p.Percent, 0, 100) / 100d) * 100 / chosen.Length; });
                try { await Task.Run(() => active.RunAsync(row, options, move, progress, backup)); succeeded++; }
                catch (Exception ex) { failed = true; Log($"ERROR [{row.Name}]: {ex.Message}"); break; }
            }
            Status = $"{succeeded}/{chosen.Length} completed" + (failed ? " — stopped on error" : stop ? " — stopped" : "");
            Log(Status);
            if (succeeded == chosen.Length) Percent = 100;
            try { var result = await Task.Run(active.ConnectAsync); Populate(result.Items); }
            catch (Exception ex) { Connected = false; Log("Refresh failed: " + ex.Message); }
        }
        finally { Busy = false; }
    }

    private static string DescribeBackup(BackupOptions backup, int databaseCount)
    {
        var summary = $"Create {backup.TypeLabel.ToLowerInvariant()} backups for {databaseCount} selected database(s)?"
            + $"\n\nCompression: {(backup.Compression ? "On" : "Off")}"
            + $"\nChecksum: {(backup.Checksum ? "On" : "Off")}"
            + $"\nCopy-only: {(backup.UseCopyOnly ? "On" : "Off")}"
            + $"\nVerify after backup: {(backup.Verify ? "On" : "Off")}";
        return (backup.Type, backup.UseCopyOnly) switch
        {
            (BackupType.Full, false) => summary + "\n\nA regular full backup changes the base for future differential backups.",
            (BackupType.TransactionLog, false) => summary + "\n\nA regular log backup can allow log truncation. Retain the file as part of your restore chain.",
            _ => summary
        };
    }
}
