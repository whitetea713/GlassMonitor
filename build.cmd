@echo off
setlocal
pushd "%~dp0"
set "builder=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if not exist "%builder%" (
    echo Missing 64-bit .NET Framework MSBuild.
    popd
    exit /b 1
)
set "target=GlassMonitor.sln"
if /i "%~1"=="basic" (
    set "target=src\GlassMonitor\GlassMonitor.csproj"
) else (
    set "PSModulePath=%SystemRoot%\System32\WindowsPowerShell\v1.0\Modules"
    "%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -File "src\SensorHost\Restore.ps1"
    if errorlevel 1 (
        popd
        exit /b 1
    )
)
"%builder%" "%target%" /nologo /t:Rebuild /p:Configuration=Release /p:Platform=x64 /v:minimal
set "result=%errorlevel%"
popd
exit /b %result%
