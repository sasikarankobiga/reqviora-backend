@echo off
setlocal
pushd "%~dp0"
if errorlevel 1 exit /b 1

where dotnet >nul 2>nul
if errorlevel 1 (
    echo .NET SDK not found on PATH.
    pause
    exit /b 1
)

echo Checking .NET SDK...
dotnet --version
if errorlevel 1 goto fail

echo Restoring dependencies...
dotnet restore Reqviora.sln
if errorlevel 1 goto fail

set "ASPNETCORE_ENVIRONMENT=Development"
set "Cors__AllowedOrigins__0=https://localhost:3011"
set "AccountLinks__BaseUrl=https://localhost:3011"

echo Starting REQVIORA Backend on the isolated development origin...
echo API:       https://localhost:5266
echo Liveness:  https://localhost:5266/health/live
echo Readiness: https://localhost:5266/health/ready
echo Frontend:  https://localhost:3011
echo Protected demo ports 3001 and 5265 are not used.
echo Existing user-secrets are preserved. This launcher does not apply migrations.

dotnet run --project src/Reqviora.Api --no-launch-profile --urls https://localhost:5266

if errorlevel 1 goto fail
popd
exit /b 0

:fail
echo Backend startup failed.
echo Check the SDK, HTTPS development certificate, database configuration and JWT configuration.
popd
pause
exit /b 1
