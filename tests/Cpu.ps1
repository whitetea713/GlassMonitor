param([switch]$Probe)
$ErrorActionPreference = 'Stop'
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$src = Join-Path $PSScriptRoot '..\src'
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /out:"$folder\CpuTest.exe" "$PSScriptRoot\CpuTest.cs" "$src\Shared\*.cs"
if ($LASTEXITCODE) { throw 'CPU test build failed' }
if ($Probe) { & "$folder\CpuTest.exe" "$src\SensorHost\bin\Release\SensorHost.exe" }
else { & "$folder\CpuTest.exe" }
if ($LASTEXITCODE) { throw 'CPU tests failed' }
