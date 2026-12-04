using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Options;
using Reqviora.Application.Common.Interfaces;
using Reqviora.Infrastructure.Services;

namespace Reqviora.Infrastructure.Tests;

public sealed class ClamAvFileThreatScannerTests
{
    [Theory]
    [InlineData("stream: OK\0", FileThreatScanStatus.Clean)]
    [InlineData("stream: Test.Signature FOUND\0", FileThreatScanStatus.Infected)]
    public async Task ClamAv_protocol_result_is_mapped_without_exposing_signature(
        string response,
        FileThreatScanStatus expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = RespondAsync(listener, response);
        var scanner = Scanner(((IPEndPoint)listener.LocalEndpoint).Port);
        var bytes = Encoding.UTF8.GetBytes("uploaded bytes");
        using var content = new MemoryStream(bytes);

        var result = await scanner.ScanAsync(content);

        Assert.Equal(expected, result.Status);
        Assert.Equal(bytes, await server);
    }

    [Fact]
    public async Task Connection_failure_returns_unavailable_after_bounded_attempts()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        using var content = new MemoryStream([1]);

        var result = await Scanner(port, maxAttempts: 2).ScanAsync(content);

        Assert.Equal(FileThreatScanStatus.Unavailable, result.Status);
    }

    [Fact]
    public async Task Caller_cancellation_is_not_converted_to_scanner_unavailability()
    {
        using var content = new MemoryStream([1]);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Scanner(1).ScanAsync(content, cancellation.Token));
    }

    [Theory]
    [InlineData("stream: NOT OK\0")]
    [InlineData("stream: OK")]
    [InlineData("stream: scanning ERROR; OK unavailable\0")]
    [InlineData("stream: FOUND")]
    public async Task Incomplete_or_malformed_reply_never_marks_upload_clean(string response)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = RespondAsync(listener, response);
        using var content = new MemoryStream([1, 2, 3]);
        var result = await Scanner(((IPEndPoint)listener.LocalEndpoint).Port).ScanAsync(content);
        Assert.Equal(FileThreatScanStatus.Unavailable, result.Status);
        await server;
    }

    [Theory]
    [InlineData("stream: OK\0", FileThreatScanStatus.Clean)]
    [InlineData("stream: OK.Test.Signature FOUND\0", FileThreatScanStatus.Infected)]
    public async Task Fragmented_response_is_classified_only_after_terminator(
        string response, FileThreatScanStatus expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = RespondAsync(listener, response, splitAt: 10);
        using var content = new MemoryStream([1, 2, 3]);
        var result = await Scanner(((IPEndPoint)listener.LocalEndpoint).Port).ScanAsync(content);
        Assert.Equal(expected, result.Status);
        await server;
    }

    [Fact]
    public async Task Oversized_reply_is_unavailable()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var server = RespondAsync(listener, new string('x', 1024));
        using var content = new MemoryStream([1, 2, 3]);
        var result = await Scanner(((IPEndPoint)listener.LocalEndpoint).Port).ScanAsync(content);
        Assert.Equal(FileThreatScanStatus.Unavailable, result.Status);
        await server;
    }

    [LiveProviderFact("clamav-local")]
    public async Task Real_local_clamav_distinguishes_clean_and_standard_test_file()
    {
        var port = int.Parse(Environment.GetEnvironmentVariable("REQVIORA_TEST_CLAMAV_PORT")
            ?? throw new InvalidOperationException("Local ClamAV test port is required."));
        var scanner = Scanner(port);
        using var clean = new MemoryStream(Encoding.ASCII.GetBytes("Synthetic clean upload fixture."));
        // Standard harmless EICAR antivirus test string, not executable malware.
        using var eicar = new MemoryStream(Encoding.ASCII.GetBytes(
            @"X5O!P%@AP[4\PZX54(P^)7CC)7}$EICAR-STANDARD-ANTIVIRUS-TEST-FILE!$H+H*"));
        Assert.Equal(68, eicar.Length);
        Assert.Equal(FileThreatScanStatus.Clean, (await scanner.ScanAsync(clean)).Status);
        Assert.Equal(FileThreatScanStatus.Infected, (await scanner.ScanAsync(eicar)).Status);
    }

    private static ClamAvFileThreatScanner Scanner(int port, int maxAttempts = 1) => new(
        Options.Create(new StorageOptions
        {
            ClamAvHost = IPAddress.Loopback.ToString(),
            ClamAvPort = port,
            AntivirusMaxAttempts = maxAttempts,
            AntivirusRetryDelayMilliseconds = 0,
            AntivirusTimeoutSeconds = 2
        }));

    private static async Task<byte[]> RespondAsync(TcpListener listener, string response, int? splitAt = null)
    {
        using var client = await listener.AcceptTcpClientAsync();
        await using var stream = client.GetStream();
        var command = new byte[10];
        await ReadExactlyAsync(stream, command);
        Assert.Equal("zINSTREAM\0", Encoding.ASCII.GetString(command));
        using var content = new MemoryStream();
        var sizeBytes = new byte[4];
        while (true)
        {
            await ReadExactlyAsync(stream, sizeBytes);
            var size = BinaryPrimitives.ReadInt32BigEndian(sizeBytes);
            if (size == 0) break;
            var chunk = new byte[size];
            await ReadExactlyAsync(stream, chunk);
            content.Write(chunk);
        }
        var bytes = Encoding.UTF8.GetBytes(response);
        if (splitAt is { } split)
        {
            await stream.WriteAsync(bytes.AsMemory(0, split));
            await Task.Delay(100);
            await stream.WriteAsync(bytes.AsMemory(split));
        }
        else
            await stream.WriteAsync(bytes);
        return content.ToArray();
    }

    private static async Task ReadExactlyAsync(Stream stream, byte[] buffer)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset));
            if (read == 0) throw new EndOfStreamException();
            offset += read;
        }
    }
}
