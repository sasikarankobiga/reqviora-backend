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

set ASPNETCORE_ENVIRONMENT=Development

echo Starting REQVIORA Backend...
echo API: http://127.0.0.1:5265
echo Readiness: http://127.0.0.1:5265/health/ready

dotnet run --project src/Reqviora.Api --no-launch-profile --urls http://127.0.0.1:5265

if errorlevel 1 goto fail
popd
exit /b 0

:fail
echo Backend startup failed.
echo Check SDK, database and JWT configuration.
popd
pause
exit /b 1
