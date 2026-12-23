$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$project = 'src/Reqviora.Api'

function ConvertTo-NpgsqlConnectionString {
    param([Parameter(Mandatory = $true)][string]$Value)

    $value = $Value.Trim()
    if ([string]::IsNullOrWhiteSpace($value)) {
        throw 'The database connection input is empty.'
    }

    $builder = [System.Data.Common.DbConnectionStringBuilder]::new()

    if ($value -match '^(?i:postgres|postgresql)://') {
        # Supabase Dashboard commonly copies a PostgreSQL URI. Convert it to the
        # keyword=value syntax expected by Npgsql. Decode URI-escaped credentials
        # before the builder safely re-quotes values such as passwords with ';'.
        $uri = [Uri]::new($value)
        if ($uri.Scheme -notin @('postgres', 'postgresql') -or
            [string]::IsNullOrWhiteSpace($uri.Host)) {
            throw 'The PostgreSQL URI is invalid.'
        }

        $escapedUserInfo = $uri.GetComponents(
            [UriComponents]::UserInfo,
            [UriFormat]::UriEscaped
        )
        $separator = $escapedUserInfo.IndexOf(':')
        if ($separator -lt 1 -or $separator -eq ($escapedUserInfo.Length - 1)) {
            throw 'The PostgreSQL URI must contain a username and password.'
        }

        $username = [Uri]::UnescapeDataString($escapedUserInfo.Substring(0, $separator))
        $password = [Uri]::UnescapeDataString($escapedUserInfo.Substring($separator + 1))
        $database = [Uri]::UnescapeDataString($uri.AbsolutePath.TrimStart('/'))
        $port = if ($uri.IsDefaultPort -or $uri.Port -lt 1) { 5432 } else { $uri.Port }

        if ([string]::IsNullOrWhiteSpace($database)) {
            throw 'The PostgreSQL URI must include a database name.'
        }
        if ($uri.Host.EndsWith('.pooler.supabase.com', [StringComparison]::OrdinalIgnoreCase) -and $port -eq 6543) {
            throw 'Use the Supabase Session Pooler (port 5432), not the Transaction Pooler (port 6543), for the persistent backend.'
        }

        $builder['Host'] = $uri.Host
        $builder['Port'] = $port
        $builder['Database'] = $database
        $builder['Username'] = $username
        $builder['Password'] = $password
        $builder['SSL Mode'] = 'Require'
        $builder['Timeout'] = 15
        $builder['Command Timeout'] = 30
        $builder['Application Name'] = 'REQVIORA'
    }
    else {
        # Also accept an already Npgsql-compatible keyword=value connection string.
        $builder.ConnectionString = $value
        foreach ($required in @('Host', 'Port', 'Database', 'Username', 'Password')) {
            if (-not $builder.ContainsKey($required) -or
                [string]::IsNullOrWhiteSpace([string]$builder[$required])) {
                throw "The Npgsql connection string is missing the required '$required' setting."
            }
        }

        if ($builder.ContainsKey('SSL Mode')) {
            $sslMode = [string]$builder['SSL Mode']
            if ($sslMode -in @('Disable', 'Allow', 'Prefer')) {
                $builder['SSL Mode'] = 'Require'
            }
        }
        else {
            $builder['SSL Mode'] = 'Require'
        }

        if (-not $builder.ContainsKey('Application Name')) {
            $builder['Application Name'] = 'REQVIORA'
        }
    }

    return $builder.ConnectionString
}

function Set-LocalSecret {
    param(
        [Parameter(Mandatory = $true)][string]$Name,
        [Parameter(Mandatory = $true)][string]$Value
    )

    # The value is not written to console output or committed to the repository.
    & dotnet user-secrets set $Name $Value --project $project
    if ($LASTEXITCODE -ne 0) {
        throw "Configuration failed for user secret: $Name"
    }
}

Write-Host 'REQVIORA Backend Setup' -ForegroundColor Cyan

& dotnet --version
if ($LASTEXITCODE -ne 0) {
    throw 'Install the SDK selected by global.json.'
}

& dotnet restore Reqviora.sln
if ($LASTEXITCODE -ne 0) {
    throw 'Dependency restore failed.'
}

$existing = @(& dotnet user-secrets list --project $project)
if ($LASTEXITCODE -ne 0) {
    throw 'Unable to read local user-secrets. Confirm UserSecretsId in the API project.'
}

$connectionLine = $existing |
    Where-Object { $_ -match '^ConnectionStrings:ReqvioraDatabase\s*=' } |
    Select-Object -First 1

$normalizedConnection = $null
if ($connectionLine) {
    $storedValue = $connectionLine -replace '^ConnectionStrings:ReqvioraDatabase\s*=\s*', ''
    try {
        $normalizedConnection = ConvertTo-NpgsqlConnectionString -Value $storedValue
        if ($normalizedConnection -ne $storedValue) {
            Set-LocalSecret 'ConnectionStrings:ReqvioraDatabase' $normalizedConnection
            Write-Host 'Existing database connection secret was normalized for Npgsql.'
        }
        else {
            Write-Host 'Existing Npgsql database connection secret validated and preserved.'
        }
    }
    catch {
        # Do not print the stored value or parser exception, as either may contain sensitive input.
        Write-Host 'The saved database connection is not in a supported format. Please re-enter it securely.' -ForegroundColor Yellow
        $normalizedConnection = $null
    }
}

if (-not $normalizedConnection) {
    $secure = Read-Host 'Paste the Supabase Session Pooler connection URI or Npgsql keyword=value string (input hidden)' -AsSecureString
    $ptr = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure)

    try {
        $rawConnection = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($ptr)
        $normalizedConnection = ConvertTo-NpgsqlConnectionString -Value $rawConnection
        Set-LocalSecret 'ConnectionStrings:ReqvioraDatabase' $normalizedConnection
        Write-Host 'Npgsql-compatible database connection secret saved.'
    }
    finally {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($ptr)
        Remove-Variable rawConnection -ErrorAction SilentlyContinue
        Remove-Variable normalizedConnection -ErrorAction SilentlyContinue
        Remove-Variable secure -ErrorAction SilentlyContinue
    }
}

$jwtLine = $existing |
    Where-Object { $_ -match '^Jwt:Key\s*=' } |
    Select-Object -First 1

if (-not $jwtLine) {
    $bytes = New-Object byte[] 64
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    try {
        $rng.GetBytes($bytes)
        Set-LocalSecret 'Jwt:Key' ([Convert]::ToBase64String($bytes))
    }
    finally {
        $rng.Dispose()
        [Array]::Clear($bytes, 0, $bytes.Length)
    }
}
else {
    Write-Host 'Existing JWT key preserved.'
}

Remove-Variable existing -ErrorAction SilentlyContinue
Remove-Variable connectionLine -ErrorAction SilentlyContinue
Remove-Variable storedValue -ErrorAction SilentlyContinue
Remove-Variable normalizedConnection -ErrorAction SilentlyContinue

Write-Host 'Base configuration completed.' -ForegroundColor Green
Write-Host 'The connection input was normalized to Npgsql keyword=value format.'
Write-Host 'No database migrations were run.'
Write-Host 'Run RUN_BACKEND_WINDOWS.bat to start the isolated API on https://localhost:5266.'
Write-Host 'Verify https://localhost:5266/health/ready'
