using Reqviora.Application.Common.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Reqviora.Infrastructure.Services;

public sealed class FileStorageService(
    IOptions<StorageOptions> options,
    IFileThreatScanner threatScanner,
    ILogger<FileStorageService> logger) : IFileStorageService, IPrivateObjectInventory
{
    public string InventoryScope
    {
        get
        {
            var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Value.RootPath));
            return StorageInventoryRules.Hash("local\n" + (OperatingSystem.IsWindows() ? root.ToUpperInvariant() : root));
        }
    }

    public async Task<string> SaveAsync(Stream content, string fileName, CancellationToken cancellationToken = default)
    {
        var value = options.Value;
        var root = Path.GetFullPath(value.RootPath);
        CheckDirectoryPath(new DirectoryInfo(root), create: true);
        var extension = Path.GetExtension(Path.GetFileName(fileName));
        var prefix = StorageInventoryRules.Prefix(DateOnly.FromDateTime(DateTime.UtcNow));
        var relative = Path.Combine(prefix, $"{Guid.NewGuid():N}{extension}");

        using var buffer = await StorageUploadBuffer.ReadAsync(content, value.MaxFileBytes, cancellationToken);
        var scan = await threatScanner.ScanAsync(buffer, cancellationToken);
        if (scan.Status == FileThreatScanStatus.Infected)
            throw new InvalidDataException("File was rejected by antivirus scanning.");
        if (scan.Status == FileThreatScanStatus.Unavailable && value.RequireAntivirus)
            throw new IOException("The antivirus scanner is unavailable.");
        if (scan.Status == FileThreatScanStatus.Unavailable)
            logger.LogWarning("File storage is proceeding because antivirus is explicitly optional in this environment.");
        buffer.Position = 0;
        cancellationToken.ThrowIfCancellationRequested();
        var destination = ResolvePrivatePath(relative, createParent: true);
        var created = false;
        try
        {
            await using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                81920, FileOptions.Asynchronous | FileOptions.WriteThrough);
            created = true;
            await buffer.CopyToAsync(file, cancellationToken);
        }
        catch
        {
            if (created)
            {
                try { File.Delete(ResolvePrivatePath(relative)); }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    logger.LogWarning("A partial private upload could not be removed.");
                }
            }
            throw;
        }
        return relative.Replace('\\', '/');
    }

    public Task<Stream> OpenReadAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolvePrivatePath(storagePath);
        Stream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return Task.FromResult(stream);
    }

    public Task DeleteAsync(string storagePath, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var path = ResolvePrivatePath(storagePath);
        if (File.Exists(path))
            File.Delete(path);
        return Task.CompletedTask;
    }

    public Task<Uri?> CreateSignedReadUrlAsync(
        string storagePath,
        TimeSpan lifetime,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        _ = ResolvePrivatePath(storagePath);
        return Task.FromResult<Uri?>(null);
    }

    public Task<PrivateInventoryPage> ListAsync(DateOnly day, CancellationToken ct)
    {
        var scope = InventoryScope;
        var prefix = StorageInventoryRules.Prefix(day);
        var directory = InventoryDirectory(prefix, ct);
        if (directory is null) return Task.FromResult(new PrivateInventoryPage(scope, [], 0, false));

        var objects = new List<InventoryObject>();
        var ignored = 0;
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            ct.ThrowIfCancellationRequested();
            if (objects.Count + ignored == StorageInventoryRules.MaxEntries)
                return Task.FromResult(new PrivateInventoryPage(scope, objects.ToArray(), ignored, true));
            if (entry is not FileInfo file || (entry.Attributes & FileAttributes.ReparsePoint) != 0 ||
                !StorageInventoryRules.ManagedFileName().IsMatch(file.Name))
            {
                ignored++;
                continue;
            }
            objects.Add(Describe(file, prefix));
        }
        return Task.FromResult(new PrivateInventoryPage(scope, objects.ToArray(), ignored, false));
    }

    public Task<PrivateInventoryBatch> ListPageAsync(DateOnly day, int limit, string? continuation, CancellationToken ct)
    {
        if (continuation is not null && !StorageInventoryRules.ManagedFileName().IsMatch(continuation))
            throw new ArgumentException("Invalid local storage continuation.");
        var prefix = StorageInventoryRules.Prefix(day);
        var directory = InventoryDirectory(prefix, ct);
        if (directory is null) return Task.FromResult(new PrivateInventoryBatch([], 0, null));

        // Directory iteration order varies by filesystem. Retain only the least limit+1
        // managed names after the cursor, in ordinal order.
        var next = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var entry in directory.EnumerateFileSystemInfos())
        {
            ct.ThrowIfCancellationRequested();
            if (entry is not FileInfo || (entry.Attributes & FileAttributes.ReparsePoint) != 0 ||
                !StorageInventoryRules.ManagedFileName().IsMatch(entry.Name) ||
                StringComparer.Ordinal.Compare(entry.Name, continuation) <= 0)
                continue;
            next.Add(entry.Name);
            if (next.Count > limit + 1) next.Remove(next.Max!);
        }
        var names = next.Take(limit).ToArray();
        var objects = new List<InventoryObject>();
        foreach (var name in names)
        {
            ct.ThrowIfCancellationRequested();
            var file = new FileInfo(Path.Combine(directory.FullName, name));
            if (!file.Exists || (file.Attributes & FileAttributes.ReparsePoint) != 0) continue;
            objects.Add(Describe(file, prefix));
        }
        return Task.FromResult(new PrivateInventoryBatch(objects.ToArray(), names.Length - objects.Count,
            next.Count > limit ? names[^1] : null));
    }

    private DirectoryInfo? InventoryDirectory(string prefix, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var directory = new DirectoryInfo(Path.Combine(Path.GetFullPath(options.Value.RootPath), prefix));
        return CheckDirectoryPath(directory) ? directory : null;
    }

    private static InventoryObject Describe(FileInfo file, string prefix)
    {
        var created = file.CreationTimeUtc;
        var modified = file.LastWriteTimeUtc;
        var changed = modified > created ? modified : created;
        return new(prefix + "/" + file.Name, changed, $"{changed.Ticks}:{file.Length}");
    }

    private static bool CheckDirectoryPath(DirectoryInfo directory, bool create = false)
    {
        if (directory.Parent is { } parent && !CheckDirectoryPath(parent, create)) return false;
        var attributes = ReadAttributes(directory.FullName);
        if (attributes is { } existing)
        {
            if ((existing & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new InvalidDataException("Private storage requires ordinary directories.");
            return true;
        }
        if (!create) return false;
        directory.Create();
        if ((File.GetAttributes(directory.FullName) & (FileAttributes.Directory | FileAttributes.ReparsePoint))
            != FileAttributes.Directory)
            throw new InvalidDataException("Private storage requires ordinary directories.");
        return true;
    }

    private string ResolvePrivatePath(string storagePath, bool createParent = false)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.Value.RootPath));
        if (string.IsNullOrWhiteSpace(storagePath) || Path.IsPathRooted(storagePath))
            throw new InvalidDataException("Invalid storage path.");
        var path = Path.GetFullPath(Path.Combine(root, storagePath));
        var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (path.Equals(root, comparison) || !path.StartsWith(prefix, comparison))
            throw new InvalidDataException("Invalid storage path.");
        if (CheckDirectoryPath(new DirectoryInfo(Path.GetDirectoryName(path)!), createParent) &&
            ReadAttributes(path) is { } attributes &&
            (attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Private storage requires an ordinary file.");
        return path;
    }

    private static FileAttributes? ReadAttributes(string path)
    {
        try { return File.GetAttributes(path); }
        catch (Exception error) when (error is FileNotFoundException or DirectoryNotFoundException)
        {
            return null;
        }
    }
}
