param([switch]$Probe,[switch]$Elevate,[switch]$Soak)
$ErrorActionPreference='Stop'
$src=Join-Path $PSScriptRoot '..\src'
$folder=Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
& "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:exe /r:System.Management.dll /out:"$folder\HardwareTest.exe" "$PSScriptRoot\FirmwareFansTest.cs" "$src\SensorHost\FirmwareFans.cs" "$src\SensorHost\AsusFanStatus.cs" "$PSScriptRoot\HardwareTest.cs" "$src\Shared\*.cs" "$src\SensorHost\BoardReadings.cs" "$src\GlassMonitor\Adapters.cs" "$src\GlassMonitor\GpuAccess.cs"
if ($LASTEXITCODE) {throw 'Hardware test build failed'}
& "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /platform:x64 /target:exe /out:"$folder\DiagnosticsTest.exe" "$PSScriptRoot\DiagnosticsTest.cs" "$src\Shared\*.cs" "$src\SensorHost\BoardReadings.cs"
if ($LASTEXITCODE) {throw 'Diagnostics test build failed'}
& "$folder\DiagnosticsTest.exe"
if ($LASTEXITCODE) {throw 'Diagnostics test failed'}
$params=@()
if ($Probe) { $params += "$src\SensorHost\bin\Release\SensorHost.exe" }
if ($Elevate -and !$Probe) { throw 'Elevation requires explicit -Probe' }
if ($Soak -and !$Probe) { throw 'Soak requires explicit -Probe' }
if ($Elevate) { $params += 'elevate' }
if ($Soak) { $params += 'soak' }
& "$folder\HardwareTest.exe" @params
if ($LASTEXITCODE) {throw 'Hardware test failed'}
if (!$Probe) {
    $fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
    $build = "$src\SensorHost\bin\Release"
    Copy-Item "$build\*.dll","$build\SensorHost.exe" -Destination $folder
    & "$fx\csc.exe" /nologo /platform:x64 /optimize+ "/r:$fx\netstandard.dll" "/r:$folder\HidSharp.dll" "/r:$folder\LibreHardwareMonitorLib.dll" "/out:$folder\HistoryTest.exe" "$PSScriptRoot\HistoryTest.cs"
    if ($LASTEXITCODE) {throw 'History test build failed'}
    & "$folder\HistoryTest.exe"
    if ($LASTEXITCODE) {throw 'History test failed'}
}
if ($Probe) { Write-Output "Captured samples in $folder" }
