$ErrorActionPreference = 'Stop'
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$src = Join-Path $PSScriptRoot '..\src'
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
Copy-Item -Path "$src\SensorHost\obj\locked\*.dll" -Destination $folder
& "$fx\csc.exe" /nologo /platform:x64 /optimize+ /target:exe /main:TelemetryTest /r:System.Management.dll `
    "/r:$src\SensorHost\obj\reference\LibreHardwareMonitorLib.dll" "/out:$folder\TelemetryTest.exe" `
    "$PSScriptRoot\ThermalStatusTest.cs" "$PSScriptRoot\TelemetryTest.cs" "$src\SensorHost\*.cs" `
    "$src\Shared\*.cs" "$src\GlassMonitor\Adapters.cs" "$src\GlassMonitor\GpuAccess.cs"
if ($LASTEXITCODE) { throw 'Telemetry build failed' }
& "$folder\TelemetryTest.exe"
if ($LASTEXITCODE) { throw 'Telemetry tests failed' }
