@echo off
setlocal
pushd "%~dp0"
set "builder=%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\MSBuild.exe"
if not exist "%builder%" (
    echo Missing 64-bit .NET Framework MSBuild.
    popd
    exit /b 1
)
"%builder%" GlassMonitor.sln /nologo /t:Rebuild /p:Configuration=Release /p:Platform=x64 /v:minimal
set "result=%errorlevel%"
popd
exit /b %result%
