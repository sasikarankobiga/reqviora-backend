[CmdletBinding()]
param(
    [Parameter(Mandatory)] [uri] $BaseUri,
    [string] $Path = '/health/live',
    [ValidateSet('GET', 'POST', 'PUT', 'PATCH', 'DELETE')] [string] $Method = 'GET',
    [string] $BodyPath,
    [ValidateNotNullOrEmpty()] [string] $ContentType = 'application/json',
    [string] $BearerTokenEnvironmentVariable,
    [ValidateRange(1, 10000)] [int] $RequestsPerUser = 20,
    [ValidateNotNullOrEmpty()] [int[]] $Concurrency = @(5, 10, 25, 50),
    [ValidateRange(1, 600)] [int] $TimeoutSeconds = 30,
    [ValidateRange(0, 1000)] [int] $WarmupRequests = 5,
    [int] $ProcessId = 0,
    [string] $OutputPath,
    [switch] $AllowRemoteIsolatedTarget
)

$ErrorActionPreference = 'Stop'

if (-not $BaseUri.IsAbsoluteUri) { throw 'BaseUri must be absolute.' }
if (-not $AllowRemoteIsolatedTarget -and -not $BaseUri.IsLoopback) {
    throw 'Non-loopback targets are blocked. Use an explicitly authorized isolated target with -AllowRemoteIsolatedTarget.'
}
if ($BaseUri.Scheme -notin @('http', 'https')) { throw 'BaseUri must use HTTP or HTTPS.' }
if ($BaseUri.UserInfo -or $BaseUri.Fragment) { throw 'BaseUri must not contain user information or a fragment.' }
# Resolve and validate before reading a body or token. An absolute or network-path
# reference can otherwise replace the authority of an approved BaseUri.
$target = [uri]::new($BaseUri, $Path)
if ($target.Scheme -ne $BaseUri.Scheme -or $target.IdnHost -ne $BaseUri.IdnHost -or
    $target.Port -ne $BaseUri.Port -or $target.UserInfo -or $target.Fragment) {
    throw 'Path must resolve to the approved BaseUri origin without user information or a fragment.'
}
if (-not $AllowRemoteIsolatedTarget -and -not $target.IsLoopback) {
    throw 'Non-loopback targets are blocked.'
}
if ($Concurrency | Where-Object { $_ -lt 1 -or $_ -gt 500 }) {
    throw 'Each concurrency value must be between 1 and 500.'
}
$body = $null
if ($BodyPath) {
    $resolvedBody = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($BodyPath)
    $bodyInfo = Get-Item -LiteralPath $resolvedBody
    if ($bodyInfo.Length -gt 1MB) { throw 'Request body must not exceed 1 MiB.' }
    $body = [IO.File]::ReadAllText($resolvedBody)
}
if ($body -and $Method -in @('GET', 'DELETE')) { throw "$Method does not accept -BodyPath in this harness." }
$bearerToken = if ($BearerTokenEnvironmentVariable) {
    [Environment]::GetEnvironmentVariable($BearerTokenEnvironmentVariable)
} else { $null }
if ($BearerTokenEnvironmentVariable -and [string]::IsNullOrWhiteSpace($bearerToken)) {
    throw "Bearer token environment variable '$BearerTokenEnvironmentVariable' is empty or missing."
}
if ($bearerToken -and -not $target.IsLoopback -and $target.Scheme -ne 'https') {
    throw 'Bearer authentication requires HTTPS for a non-loopback target.'
}

if (-not ('Reqviora.Performance.BackendLoadRunner' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

#nullable enable

namespace Reqviora.Performance;

public sealed record LoadResult(
    int Concurrency, int Requests, int Successes, int Errors, double ErrorRate,
    double ElapsedSeconds, double RequestsPerSecond, double MeanMilliseconds,
    double P50Milliseconds, double P95Milliseconds, double P99Milliseconds,
    double MaxMilliseconds, double? CpuSeconds, double? CpuPercent, long? WorkingSetBytes,
    IReadOnlyDictionary<string, int> StatusCounts);

public static class BackendLoadRunner
{
    public static async Task WarmAsync(Uri target, string method, string? body, string contentType,
        string? bearerToken, int count, int timeoutSeconds)
    {
        using var client = Client(timeoutSeconds, Math.Max(1, count));
        for (var i = 0; i < count; i++)
        {
            _ = await SendAsync(client, target, method, body, contentType, bearerToken, timeoutSeconds);
        }
    }

    public static async Task<LoadResult> RunAsync(
        Uri target, string method, string? body, string contentType, string? bearerToken,
        int concurrency, int requests, int timeoutSeconds, int processId)
    {
        using var client = Client(timeoutSeconds, concurrency);
        using var gate = new SemaphoreSlim(concurrency);
        var latencies = new ConcurrentBag<double>();
        var statuses = new ConcurrentDictionary<int, int>();
        var errors = 0;
        Process? process = null;
        TimeSpan cpuBefore = default;
        if (processId > 0)
        {
            process = Process.GetProcessById(processId);
            process.Refresh();
            cpuBefore = process.TotalProcessorTime;
        }

        var overall = Stopwatch.StartNew();
        var tasks = Enumerable.Range(0, requests).Select(async requestIndex =>
        {
            await gate.WaitAsync();
            var request = Stopwatch.StartNew();
            try
            {
                var status = await SendAsync(client, target, method, body, contentType, bearerToken, timeoutSeconds);
                statuses.AddOrUpdate(status, 1, (_, value) => value + 1);
                if (status < 200 || status >= 300) Interlocked.Increment(ref errors);
            }
            catch
            {
                statuses.AddOrUpdate(0, 1, (_, value) => value + 1);
                Interlocked.Increment(ref errors);
            }
            finally
            {
                request.Stop();
                latencies.Add(request.Elapsed.TotalMilliseconds);
                gate.Release();
            }
        }).ToArray();
        await Task.WhenAll(tasks);
        overall.Stop();

        double? cpu = null;
        double? cpuPercent = null;
        long? workingSet = null;
        if (process is not null)
        {
            process.Refresh();
            cpu = (process.TotalProcessorTime - cpuBefore).TotalSeconds;
            cpuPercent = Math.Min(100, cpu.Value /
                Math.Max(overall.Elapsed.TotalSeconds * Environment.ProcessorCount, 0.000001) * 100);
            workingSet = process.WorkingSet64;
            process.Dispose();
        }

        var ordered = latencies.OrderBy(value => value).ToArray();
        double Percentile(double p) => ordered.Length == 0 ? 0 :
            ordered[(int)Math.Ceiling(p * ordered.Length) - 1];
        var elapsed = Math.Max(overall.Elapsed.TotalSeconds, 0.000001);
        return new LoadResult(concurrency, requests, requests - errors, errors,
            requests == 0 ? 0 : (double)errors / requests, elapsed, requests / elapsed,
            ordered.Length == 0 ? 0 : ordered.Average(), Percentile(0.50), Percentile(0.95),
            Percentile(0.99), ordered.Length == 0 ? 0 : ordered[^1], cpu, cpuPercent, workingSet,
            statuses.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value));
    }

    private static async Task<int> SendAsync(HttpClient client, Uri target,
        string method, string? body, string contentType, string? bearerToken, int timeoutSeconds)
    {
        // ResponseHeadersRead alone does not enforce HttpClient.Timeout on body consumption.
        // Apply one deadline to both headers and body, and drain without buffering the payload.
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
        using var request = new HttpRequestMessage(new HttpMethod(method), target);
        if (!string.IsNullOrWhiteSpace(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        if (body is not null)
            request.Content = new StringContent(body, Encoding.UTF8, contentType);
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        await response.Content.CopyToAsync(Stream.Null, deadline.Token);
        return (int)response.StatusCode;
    }

    private static HttpClient Client(int timeoutSeconds, int maxConnections)
    {
        var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = maxConnections,
            AllowAutoRedirect = false,
            UseCookies = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(2)
        };
        return new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(timeoutSeconds) };
    }
}
'@
}

if ($WarmupRequests -gt 0) {
    $null = [Reqviora.Performance.BackendLoadRunner]::WarmAsync(
        $target, $Method, $body, $ContentType, $bearerToken,
        $WarmupRequests, $TimeoutSeconds).GetAwaiter().GetResult()
}

$results = foreach ($level in $Concurrency) {
    $requests = $level * $RequestsPerUser
    [Reqviora.Performance.BackendLoadRunner]::RunAsync(
        $target, $Method, $body, $ContentType, $bearerToken,
        $level, $requests, $TimeoutSeconds, $ProcessId).GetAwaiter().GetResult()
}

$report = [ordered]@{
    generatedAtUtc = [DateTimeOffset]::UtcNow
    target = $target.AbsoluteUri
    method = $Method
    contentType = if ($body) { $ContentType } else { $null }
    authenticated = -not [string]::IsNullOrWhiteSpace($bearerToken)
    host = [Environment]::MachineName
    harnessRuntime = [Environment]::Version.ToString()
    requestsPerUser = $RequestsPerUser
    warmupRequests = $WarmupRequests
    results = @($results)
}
$json = $report | ConvertTo-Json -Depth 8
if ($OutputPath) {
    $resolved = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
    $parent = Split-Path -Parent $resolved
    if ($parent -and -not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent | Out-Null
    }
    [IO.File]::WriteAllText($resolved, $json, [Text.UTF8Encoding]::new($false))
}
$json
