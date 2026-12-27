$ErrorActionPreference = 'Stop'
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$src = Join-Path $PSScriptRoot '..\src'
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
Copy-Item -LiteralPath "$src\SensorHost\bin\Release\SensorHost.exe" -Destination $folder
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /out:"$folder\ProtocolTest.exe" "$PSScriptRoot\ProtocolTest.cs" "$src\Shared\Readings.cs" "$src\Shared\SensorProtocol.cs" "$src\Shared\SensorReader.cs"
if ($LASTEXITCODE) { throw 'Protocol tests build failed' }
& "$folder\ProtocolTest.exe" "$folder\SensorHost.exe"
if ($LASTEXITCODE) { throw 'Protocol tests failed' }
