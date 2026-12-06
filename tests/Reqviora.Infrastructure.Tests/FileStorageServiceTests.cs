using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class FileStorageServiceTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), $"reqviora-storage-{Guid.NewGuid():N}");

    [Fact]
    public async Task Clean_file_is_written_to_private_relative_path()
    {
        var scanner = new StubScanner(FileThreatScanStatus.Clean);
        var service = Service(scanner, requireAntivirus: true);
        var bytes = Encoding.UTF8.GetBytes("safe requirement");

        await using var upload = new MemoryStream(bytes);
        var path = await service.SaveAsync(upload, "requirements.txt");

        Assert.False(Path.IsPathRooted(path));
        Assert.DoesNotContain("requirements", path, StringComparison.OrdinalIgnoreCase);
        await using var stored = await service.OpenReadAsync(path);
        using var reader = new MemoryStream();
        await stored.CopyToAsync(reader);
        Assert.Equal(bytes, reader.ToArray());
        Assert.Equal(bytes, scanner.Bytes);
    }

    [Fact]
    public async Task Storage_stops_reading_at_limit_before_scanning_or_writing()
    {
        var scanner = new StubScanner(FileThreatScanStatus.Clean);
        var service = Service(scanner, requireAntivirus: true);
        await using var upload = new MemoryStream(new byte[4096]);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync(upload, "oversized.txt"));

        Assert.Equal(1025, upload.Position);
        Assert.Empty(scanner.Bytes);
        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Infected_file_is_always_rejected_before_write()
    {
        var service = Service(new StubScanner(FileThreatScanStatus.Infected), requireAntivirus: false);
        await using var upload = new MemoryStream([1, 2, 3]);

        await Assert.ThrowsAsync<InvalidDataException>(() => service.SaveAsync(upload, "infected.txt"));

        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Unavailable_scanner_fails_closed_when_required()
    {
        var service = Service(new StubScanner(FileThreatScanStatus.Unavailable), requireAntivirus: true);
        await using var upload = new MemoryStream([1, 2, 3]);

        await Assert.ThrowsAsync<IOException>(() => service.SaveAsync(upload, "pending.txt"));

        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Unavailable_scanner_can_be_explicitly_allowed_outside_production()
    {
        var service = Service(new StubScanner(FileThreatScanStatus.Unavailable), requireAntivirus: false);
        await using var upload = new MemoryStream([1, 2, 3]);

        var path = await service.SaveAsync(upload, "local.txt");

        Assert.True(File.Exists(Path.Combine(_root, path.Replace('/', Path.DirectorySeparatorChar))));
    }

    [Theory]
    [InlineData("../outside.txt")]
    [InlineData("/absolute.txt")]
    public async Task Invalid_read_path_cannot_escape_private_root(string path)
    {
        var service = Service(new StubScanner(FileThreatScanStatus.Clean), requireAntivirus: true);
        await Assert.ThrowsAsync<InvalidDataException>(() => service.OpenReadAsync(path));
    }

    [Fact]
    public async Task Delete_removes_only_a_private_relative_file()
    {
        var service = Service(new StubScanner(FileThreatScanStatus.Clean), requireAntivirus: true);
        await using var upload = new MemoryStream([1, 2, 3]);
        var path = await service.SaveAsync(upload, "temporary.txt");

        await service.DeleteAsync(path);

        Assert.Empty(Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories));
        await Assert.ThrowsAsync<InvalidDataException>(() => service.DeleteAsync("../outside.txt"));
    }

    [Fact]
    public async Task Local_storage_does_not_issue_public_or_signed_urls()
    {
        var service = Service(new StubScanner(FileThreatScanStatus.Clean), requireAntivirus: true);
        await using var upload = new MemoryStream([1]);
        var path = await service.SaveAsync(upload, "private.txt");
        Assert.Null(await service.CreateSignedReadUrlAsync(path, TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public async Task Inventory_finds_uploads_when_the_current_culture_uses_dots_in_dates()
    {
        var previous = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            var service = Service(new StubScanner(FileThreatScanStatus.Clean), true);
            using var upload = new MemoryStream([1, 2, 3]);
            var day = DateOnly.FromDateTime(DateTime.UtcNow);
            var path = await service.SaveAsync(upload, "requirements.txt");
            var inventory = await service.ListAsync(day, default);
            if (day != DateOnly.FromDateTime(DateTime.UtcNow) && inventory.Objects.Length == 0)
                inventory = await service.ListAsync(day.AddDays(1), default);
            Assert.Equal(path, Assert.Single(inventory.Objects).Key);
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Theory]
    [InlineData("read")]
    [InlineData("delete")]
    [InlineData("upload")]
    [InlineData("signed URL")]
    public async Task Private_file_operations_reject_linked_directories(string operation)
    {
        var storage = Directory.CreateDirectory(Path.Combine(_root, "private")).FullName;
        var outside = Directory.CreateDirectory(Path.Combine(_root, "fixture")).FullName;
        var now = DateTime.UtcNow;
        var year = now.ToString("yyyy", CultureInfo.InvariantCulture);
        var file = Path.Combine(outside, "sentinel.txt");
        await File.WriteAllTextAsync(file, "disposable fixture");
        var link = Path.Combine(storage, year);
        CreateDirectoryLink(link, outside);
        try
        {
            var service = Service(new StubScanner(FileThreatScanStatus.Clean), true, storage);
            await using var upload = new MemoryStream([1, 2, 3]);
            var path = $"{year}/sentinel.txt";
            Func<Task> action = operation switch
            {
                "read" => async () => { await using var result = await service.OpenReadAsync(path); },
                "delete" => () => service.DeleteAsync(path),
                "upload" => () => service.SaveAsync(upload, "requirements.txt"),
                "signed URL" => () => service.CreateSignedReadUrlAsync(path, TimeSpan.FromMinutes(1)),
                _ => throw new ArgumentException("Unknown fixture operation.", nameof(operation))
            };
            await Assert.ThrowsAsync<InvalidDataException>(action);
            Assert.Equal("disposable fixture", await File.ReadAllTextAsync(file));
            Assert.Single(Directory.EnumerateFileSystemEntries(outside));
        }
        finally
        {
            Directory.Delete(link);
        }
    }

    private static void CreateDirectoryLink(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        // Junctions exercise the same reparse-point guard without requiring administrator privileges.
        var start = new ProcessStartInfo("powershell.exe") { UseShellExecute = false, CreateNoWindow = true };
        foreach (var argument in new[] { "-NoProfile", "-NonInteractive", "-Command",
            "New-Item -ItemType Junction -Path $env:REQVIORA_TEST_LINK -Target $env:REQVIORA_TEST_TARGET -ErrorAction Stop | Out-Null" })
            start.ArgumentList.Add(argument);
        start.Environment["REQVIORA_TEST_LINK"] = link;
        start.Environment["REQVIORA_TEST_TARGET"] = target;
        using var process = Process.Start(start)!;
        Assert.True(process.WaitForExit(10_000));
        Assert.Equal(0, process.ExitCode);
    }

    private FileStorageService Service(IFileThreatScanner scanner, bool requireAntivirus, string? root = null) => new(
        Options.Create(new StorageOptions
        {
            RootPath = root ?? _root,
            MaxFileBytes = 1024,
            RequireAntivirus = requireAntivirus
        }),
        scanner,
        NullLogger<FileStorageService>.Instance);

    public void Dispose()
    {
        if (Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }

    private sealed class StubScanner(FileThreatScanStatus status) : IFileThreatScanner
    {
        public byte[] Bytes { get; private set; } = [];

        public async Task<FileThreatScanResult> ScanAsync(
            Stream content,
            CancellationToken cancellationToken = default)
        {
            using var buffer = new MemoryStream();
            await content.CopyToAsync(buffer, cancellationToken);
            Bytes = buffer.ToArray();
            return new(status);
        }
    }
}
