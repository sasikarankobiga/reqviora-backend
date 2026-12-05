$ErrorActionPreference = 'Stop'
$repository = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$harness = Join-Path $repository 'tools/performance/Invoke-BackendLoad.ps1'
$body = Join-Path $repository 'src/Reqviora.Api/appsettings.json'

function Assert-ThrowsLike([scriptblock] $Action, [string] $Pattern) {
    try {
        & $Action
        throw "Expected failure matching '$Pattern'."
    } catch {
        if ($_.Exception.Message -notlike $Pattern) { throw }
    }
}

Assert-ThrowsLike {
    & $harness -BaseUri 'https://example.com' -RequestsPerUser 1 -Concurrency 1 -WarmupRequests 0 | Out-Null
} '*Non-loopback targets are blocked*'

Assert-ThrowsLike {
    & $harness -BaseUri 'http://127.0.0.1:1' -Method GET -BodyPath $body `
        -RequestsPerUser 1 -Concurrency 1 -WarmupRequests 0 | Out-Null
} '*GET does not accept -BodyPath*'

Assert-ThrowsLike {
    & $harness -BaseUri 'http://127.0.0.1:1' `
        -BearerTokenEnvironmentVariable 'REQVIORA_INTENTIONALLY_MISSING_PERF_TOKEN' `
        -RequestsPerUser 1 -Concurrency 1 -WarmupRequests 0 | Out-Null
} '*is empty or missing*'

$result = & $harness -BaseUri 'http://127.0.0.1:1' -Method POST -BodyPath $body `
    -RequestsPerUser 1 -Concurrency 1 -WarmupRequests 0 | ConvertFrom-Json
if ($result.method -ne 'POST' -or $result.authenticated -or $result.results[0].Errors -ne 1) {
    throw 'The synthetic failure result did not preserve method/auth/error metadata.'
}
if ($null -eq $result.results[0].PSObject.Properties['CpuPercent']) {
    throw 'The load result is missing CpuPercent.'
}

Write-Output 'Backend load harness safety and result-contract checks passed.'
