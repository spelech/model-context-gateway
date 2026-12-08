@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"

REM Load optional .env overrides from the portable directory
if exist ".env" (
    for /f "usebackq tokens=* delims=" %%A in (".env") do (
        set "line=%%A"
        if not "!line!"=="" (
            if not "!line:~0,1!"=="#" (
                for /f "tokens=1,* delims==" %%K in ("!line!") do (
                    if not "%%K"=="" set "%%K=%%L"
                )
            )
        )
    )
)

if "%ASPNETCORE_ENVIRONMENT%"=="" set "ASPNETCORE_ENVIRONMENT=Production"
if "%MCG_AUTO_CERT%"=="" set "MCG_AUTO_CERT=true"
if "%MCG_PORT%"=="" set "MCG_PORT=8080"
if "%ASPNETCORE_URLS%"=="" set "ASPNETCORE_URLS=http://localhost:%MCG_PORT%"

echo ============================================================
echo  Model Context Gateway ^(MCG^) - Portable Edition
echo ============================================================
echo  Dashboard:    %ASPNETCORE_URLS%
echo  MCP Endpoint: %ASPNETCORE_URLS%/sse
echo  Admin MCP:    %ASPNETCORE_URLS%/admin
echo  Data Folder:  %~dp0data
echo  Press Ctrl+C to stop.
echo ============================================================
echo.

"%~dp0mcg.exe" %*
set "EXIT_CODE=%ERRORLEVEL%"

if not "%EXIT_CODE%"=="0" (
    echo.
    echo Model Context Gateway exited with code %EXIT_CODE%.
    pause
)
exit /b %EXIT_CODE%
