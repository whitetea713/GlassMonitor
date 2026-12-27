param([string]$ProbeHost)
$ErrorActionPreference = 'Stop'
$src = Join-Path $PSScriptRoot '..\src'
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /r:Microsoft.CSharp.dll /out:"$folder\LifecycleTest.exe" "$PSScriptRoot\LifecycleTest.cs" "$src\Shared\*.cs" "$src\GlassMonitor\EnhancedClient.cs"
if ($LASTEXITCODE) { throw 'Lifecycle test build failed' }
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /r:Microsoft.CSharp.dll /out:"$folder\Definition.exe" "$PSScriptRoot\TaskDefinitionTest.cs" "$PSScriptRoot\..\packaging\Deployment.cs" "$src\Shared\HostInstallation.cs" "$src\Shared\UiLanguage.cs"
if ($LASTEXITCODE) { throw 'Definition test build failed' }
& "$folder\Definition.exe"
if ($LASTEXITCODE) { throw 'Definition test failed' }
if ($ProbeHost) { & "$folder\LifecycleTest.exe" $ProbeHost }
else { & "$folder\LifecycleTest.exe" }
if ($LASTEXITCODE) { throw 'Lifecycle tests failed' }
