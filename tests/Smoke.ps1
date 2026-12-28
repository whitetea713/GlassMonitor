param([string]$Replay, [switch]$CycleGpu, [switch]$RequireNvml, [switch]$ExpectPassive)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '..\src\GlassMonitor'
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
Copy-Item -LiteralPath "$src\bin\Release\GlassMonitor.exe" -Destination $folder
New-Item -ItemType File -Path "$folder\portable.flag" | Out-Null
if ($Replay) { Copy-Item -LiteralPath $Replay -Destination "$folder\sample.bin" }
$files = Get-ChildItem $src -File -Filter '*.cs'
if (($files | Select-String -Pattern 'schtasks|GlassCpu_Package|CpuReader|LibreHardwareMonitor|MemoryMappedFile|Verb\s*=\s*"runas"') -or
    ($files | Where-Object Name -notin 'Installation.cs','App.cs' | Select-String -Pattern 'PawnIO|Process\.Start')) {
    throw 'Unexpected hardware or helper dependency in the basic build.'
}
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /out:"$folder\ReadingsTest.exe" "$PSScriptRoot\ReadingsTest.cs" "$src\..\Shared\Readings.cs" "$src\Adapters.cs" "$src\Nvml.cs" "$src\GpuAccess.cs" "$src\GpuSelection.cs" "$src\..\Shared\UiLanguage.cs"
if ($LASTEXITCODE) { throw 'Sensor tests build failed' }
& "$folder\ReadingsTest.exe"
if ($LASTEXITCODE) { throw 'Sensor tests failed' }
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /lib:"$fx\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll /win32manifest:"$src\Glass.manifest" /out:"$folder\Smoke.exe" "$PSScriptRoot\Smoke.cs"
if ($LASTEXITCODE) { throw 'Smoke build failed' }
if ($RequireNvml -and $ExpectPassive) { throw "Choose a single GPU test mode." }
$mode = if ($RequireNvml) { "Nvml" } elseif ($ExpectPassive) { "Passive" } else { "Default" }
if ($CycleGpu) { & "$folder\Smoke.exe" $mode cycle }
else { & "$folder\Smoke.exe" $mode }
if ($LASTEXITCODE) { throw 'Smoke test failed' }
Write-Output 'PASS'
