$ErrorActionPreference = 'Stop'
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$src = Join-Path $PSScriptRoot '..\src\GlassMonitor'
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
New-Item -ItemType File -Path "$folder\portable.flag" | Out-Null

# This build must work without a Window, WPF assemblies or a sensor process.
& "$fx\csc.exe" /nologo /platform:x64 /out:"$folder\State.exe" "$PSScriptRoot\WidgetReplay.cs" `
    "$src\MonitorSnapshot.cs" "$src\WidgetState.cs" "$src\GpuSelection.cs" "$src\GpuAccess.cs" `
    "$src\Adapters.cs" "$src\Nvml.cs" "$src\CpuTopology.cs" "$src\..\Shared\Readings.cs" `
    "$src\..\Shared\CpuSources.cs" "$src\..\Shared\BoardSlots.cs" "$src\..\Shared\SensorProtocol.cs"
if ($LASTEXITCODE) { throw 'State build failed' }
& "$folder\State.exe"
if ($LASTEXITCODE) { throw 'State replay failed' }

# Inject the test entry point into an isolated build, never into GlassMonitor.exe.
Copy-Item -LiteralPath "$PSScriptRoot\WidgetReplay.cs" -Destination $folder
Set-Content -LiteralPath "$folder\Replay.targets" -Encoding UTF8 -Value '
<Project xmlns="http://schemas.microsoft.com/developer/msbuild/2003">
  <ItemGroup><Compile Include="$(MSBuildThisFileDirectory)WidgetReplay.cs" /></ItemGroup>
</Project>'
& "$fx\MSBuild.exe" "$src\GlassMonitor.csproj" /nologo /v:minimal /t:Build /p:Configuration=Release `
    "/p:CustomAfterMicrosoftCommonTargets=$folder\Replay.targets" "/p:IntermediateOutputPath=$folder\obj/" `
    "/p:OutputPath=$folder/" /p:OutputType=Exe /p:AssemblyName=Replay /p:DefineConstants=WPF_REPLAY `
    /p:StartupObject=GlassMonitor.WidgetReplay
if ($LASTEXITCODE) { throw 'WPF replay build failed' }
& "$folder\Replay.exe"
if ($LASTEXITCODE) { throw 'WPF replay failed' }
