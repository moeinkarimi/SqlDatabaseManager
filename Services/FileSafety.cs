using System.IO;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using SqlDatabaseManager.Models;

namespace SqlDatabaseManager.Services;

public static class FileSafety
{
    public static string LocalDirectory(string? input, string description = "Folder")
    {
        var trimmed = input?.Trim();
        if (string.IsNullOrEmpty(trimmed) || !Path.IsPathFullyQualified(trimmed))
            throw new InvalidOperationException($"{description} '{input}' must be an absolute path on a local fixed drive, such as C:\\SQL\\Data.");
        var path = Path.GetFullPath(trimmed);
        var root = Path.GetPathRoot(path)!;
        if (root.Length != 3 || root[1] != ':')
            throw new InvalidOperationException($"{description} '{path}' must use a drive-letter path on a local fixed drive.");
        var driveType = new DriveInfo(root).DriveType;
        if (driveType != DriveType.Fixed)
            throw new InvalidOperationException($"{description} '{path}' must be on a local fixed drive. Windows reports {root} as {driveType}.");
        RejectReparse(path);
        return path;
    }
    public static void RejectReparse(string path)
    {
        string? current = path;
        while (!string.IsNullOrEmpty(current))
        {
            if ((File.Exists(current) || Directory.Exists(current)) &&
                File.GetAttributes(current).HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidOperationException($"Reparse points are not supported: {current}");
            current = Path.GetDirectoryName(current);
        }
    }
    public static string CreatePrivateFolder(string root, string id, string sid)
    {
        root = LocalDirectory(root);
        Directory.CreateDirectory(root);
        var folder = Path.Combine(root, id);
        if (Directory.Exists(folder) || File.Exists(folder)) throw new IOException("Operation directory already exists.");
        var info = Directory.CreateDirectory(folder);
        RejectReparse(folder);
        var acl = info.GetAccessControl();
        // Keep inherited access; add explicit SQL service SID access only to the newly created folder.
        acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid), FileSystemRights.FullControl,
            InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
        info.SetAccessControl(acl);
        Directory.SetLastWriteTimeUtc(folder, DateTime.UtcNow);
        var probe = Path.Combine(folder, ".write-test");
        using (File.Open(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None)) { }
        File.Delete(probe);
        return folder;
    }
    public static void CheckSpace(IEnumerable<(string Path, long Bytes)> needs)
    {
        foreach (var group in needs.GroupBy(x => Path.GetPathRoot(x.Path)!, StringComparer.OrdinalIgnoreCase))
        {
            var drive = new DriveInfo(group.Key);
            var bytes = checked(group.Sum(x => x.Bytes) + 64L * 1024 * 1024);
            if (drive.AvailableFreeSpace < bytes)
                throw new IOException($"Insufficient free space on {drive.Name}: need {bytes:N0} bytes; available {drive.AvailableFreeSpace:N0}.");
        }
    }
    public static async Task CopyVerifiedAsync(FileMove file, IProgress<ProgressInfo> progress, long done, long total)
    {
        RejectReparse(file.Source); RejectReparse(file.Destination);
        using var src = new FileStream(file.Source, FileMode.Open, FileAccess.Read, FileShare.Read, 1024 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);
        if (src.Length != file.Bytes) throw new IOException("Source size changed; stop and re-plan.");
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1024 * 1024]; long copied = 0;
        await using (var dst = new FileStream(file.Destination, FileMode.CreateNew, FileAccess.Write, FileShare.None, buffer.Length, FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            int read;
            while ((read = await src.ReadAsync(buffer.AsMemory())) != 0)
            {
                hash.AppendData(buffer, 0, read);
                await dst.WriteAsync(buffer.AsMemory(0, read));
                copied += read;
                if (copied % (64L * 1024 * 1024) < buffer.Length || copied == file.Bytes)
                    progress.Report(new($"Copying {Path.GetFileName(file.Source)}", 30 + 55d * (done + copied) / Math.Max(1, total)));
            }
            await dst.FlushAsync();
            dst.Flush(true);
        }
        var expected = hash.GetHashAndReset();
        await using var verify = File.OpenRead(file.Destination);
        var actual = await SHA256.HashDataAsync(verify);
        if (copied != file.Bytes || verify.Length != file.Bytes || !CryptographicOperations.FixedTimeEquals(expected, actual))
            throw new IOException("Copied file failed SHA-256 verification.");
    }
}
