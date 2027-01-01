using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace SqlDatabaseManager.Models;
public abstract class Observable : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;
    protected void Raise([CallerMemberName] string? name = null) => PropertyChanged?.Invoke(this, new(name));
    protected bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    { if (EqualityComparer<T>.Default.Equals(field, value)) return false; field = value; Raise(name); return true; }
}
public sealed class DatabaseRow : Observable
{
    public required int Id { get; init; }
    public required string Name { get; init; }
    public required string State { get; init; }
    public required string Eligibility { get; init; }
    public required long Bytes { get; init; }
    public required string Paths { get; init; }
    public string Size => $"{Bytes / 1073741824d:N2} GB";
    public bool Eligible => Eligibility == "Ready";
    private bool selected;
    public bool Selected { get => selected; set => Set(ref selected, value); }
}
public sealed record DbFile(int Id, string Logical, string Source, int Type, long Bytes);
public sealed record FileMove(int Id, string Logical, string Source, string Destination, long Bytes);
public sealed record ServerInfo(string Instance, string Machine, string ServiceIdentity, string ServiceSid);
public sealed record Options(string DataRoot, string LogRoot, string BackupRoot, bool CheckDb);
public enum BackupType { Full, Differential, TransactionLog }
public sealed record BackupOptions(BackupType Type, bool Compression, bool Checksum, bool CopyOnly, bool Verify)
{
    public static BackupOptions Default { get; } = new(BackupType.Full, true, true, true, true);
    public bool UseCopyOnly => Type != BackupType.Differential && CopyOnly;
    public string TypeLabel => Type switch
    {
        BackupType.Full => "Full",
        BackupType.Differential => "Differential",
        BackupType.TransactionLog => "Transaction log",
        _ => throw new ArgumentOutOfRangeException(nameof(Type))
    };
}
public sealed record ProgressInfo(string Message, double Percent = -1);
public sealed class MoveJournal
{
    public required string Database { get; init; }
    public required int DatabaseId { get; init; }
    public required string Instance { get; init; }
    public required string Machine { get; init; }
    public required List<FileMove> Files { get; init; }
    public string Backup { get; set; } = "";
    public string Stage { get; set; } = "Planned";
    public bool OnlineAttempted { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset UpdatedUtc { get; set; }
}
