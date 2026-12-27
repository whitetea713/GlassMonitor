$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '..\src\GlassMonitor'
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
Copy-Item -LiteralPath "$src\bin\Release\GlassMonitor.exe" -Destination $folder
New-Item -ItemType File -Path "$folder\portable.flag" | Out-Null
$files = Get-ChildItem $src -File -Filter '*.cs'
if ($files | Select-String -Pattern 'PawnIO|schtasks|GlassCpu_Package|CpuReader|LibreHardwareMonitor|MemoryMappedFile|nvml|Process\.Start') {
    throw 'Unexpected hardware or helper dependency in the basic build.'
}
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /lib:"$fx\WPF" /r:WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Xaml.dll /win32manifest:"$src\Glass.manifest" /out:"$folder\Smoke.exe" "$PSScriptRoot\Smoke.cs"
if ($LASTEXITCODE) { throw 'Smoke build failed' }
& "$folder\Smoke.exe"
if ($LASTEXITCODE) { throw 'Smoke test failed' }
Write-Output 'PASS'
