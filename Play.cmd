@echo off
setlocal
cd /d "%~dp0"
if not exist "%GODOT_BIN%" (
    echo Set GODOT_BIN to the Godot 4.8 .NET executable.
    pause
    exit /b 1
)
dotnet build game\Goose.csproj -m:1 -p:NuGetAudit=false --nologo
if errorlevel 1 (
    pause
    exit /b 1
)
if /i "%~1"=="--smoke" goto smoke
start "" "%GODOT_BIN%" --path "%~dp0game"
exit /b 0

:smoke
if not exist work mkdir work
set "CONSOLE=%GODOT_BIN:.exe=_console.exe%"
if not exist "%CONSOLE%" set "CONSOLE=%GODOT_BIN%"
"%CONSOLE%" --path "%~dp0game" --headless --resolution 1080x2400 --log-file "%~dp0work\smoke.log" --fixed-fps 60 --quit-after 60000 -- --smoke
if errorlevel 1 exit /b 1
findstr /c:"GOOSE SMOKE PASSED" work\smoke.log >nul
exit /b %errorlevel%
