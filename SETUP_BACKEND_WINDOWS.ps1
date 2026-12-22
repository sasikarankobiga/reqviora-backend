$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$project = 'src/Reqviora.Api'

function Set-LocalSecret {
    param([string]$Name, [string]$Value)

    @{ $Name = $Value } | ConvertTo-Json -Compress |
        & dotnet user-secrets set --project $project

    if ($LASTEXITCODE -ne 0) {
        throw "Configuration failed: $Name"
    }
}

Write-Host 'REQVIORA Backend Setup' -ForegroundColor Cyan

& dotnet --version
if ($LASTEXITCODE -ne 0) {
    throw 'Install the SDK required by global.json.'
}

& dotnet restore Reqviora.sln
if ($LASTEXITCODE -ne 0) {
    throw 'Dependency restore failed.'
}

$existing = & dotnet user-secrets list --project $project
if ($LASTEXITCODE -ne 0) {
    throw 'Unable to read local configuration.'
}

if (-not ($existing -match '^ConnectionStrings:ReqvioraDatabase\s*=\s*\S')) {
    $secure = Read-Host 'Enter authorized PostgreSQL connection string' -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)

    try {
        $connection = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
        if ([string]::IsNullOrWhiteSpace($connection)) {
            throw 'Database connection string is required.'
        }
        Set-LocalSecret 'ConnectionStrings:ReqvioraDatabase' $connection
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
        Remove-Variable connection -ErrorAction SilentlyContinue
    }
}
else {
    Write-Host 'Existing database configuration preserved.'
}

if (-not ($existing -match '^Jwt:Key\s*=\s*\S')) {
    $bytes = New-Object byte[] 64
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($bytes)
        Set-LocalSecret 'Jwt:Key' ([Convert]::ToBase64String($bytes))
    }
    finally {
        $rng.Dispose()
    }
}
else {
    Write-Host 'Existing JWT key preserved.'
}

Remove-Variable existing -ErrorAction SilentlyContinue

Write-Host 'Base configuration completed.' -ForegroundColor Green
Write-Host 'Configure SMTP and AI credentials separately using the setup guides.'
Write-Host 'Trust the local ASP.NET HTTPS development certificate once with: dotnet dev-certs https --trust'
Write-Host 'Run RUN_BACKEND_WINDOWS.bat to start the isolated API on https://localhost:5266.'
Write-Host 'Verify https://localhost:5266/health/ready'
Write-Host 'This setup does not apply database migrations.'
