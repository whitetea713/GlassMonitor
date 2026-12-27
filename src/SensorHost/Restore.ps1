# Run before building the solution. No package scripts or tools are executed.
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$cache = Join-Path $PSScriptRoot 'obj\packages'
$lib = Join-Path $PSScriptRoot 'obj\locked'
New-Item -ItemType Directory -Force -Path $cache,$lib | Out-Null
$packages = Get-Content "$PSScriptRoot\dependencies.json" -Raw | ConvertFrom-Json
$expected = foreach ($item in $packages) { if ($item.asset) { [IO.Path]::GetFileName($item.asset) } }
foreach ($file in (Get-ChildItem -LiteralPath $lib -Filter '*.dll')) {
    if ($expected -notcontains $file.Name) { throw "Unexpected dependency $($file.Name)" }
}
foreach ($pkg in $packages) {
    $id = $pkg.id.ToLowerInvariant()
    $file = "$id.$($pkg.version).nupkg"
    $path = Join-Path $cache $file
    if (!(Test-Path -LiteralPath $path)) {
        Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/$id/$($pkg.version)/$file" -OutFile "$path.tmp" -UseBasicParsing
        if ((Get-FileHash "$path.tmp").Hash -ne $pkg.sha256) { throw "Download hash mismatch for $file" }
        Move-Item -LiteralPath "$path.tmp" -Destination $path
    }
    if ((Get-FileHash $path).Hash -ne $pkg.sha256) { throw "Cache hash mismatch for $file" }
    if (!$pkg.asset) { continue } # System.Management is supplied by .NET Framework
    $zip = [IO.Compression.ZipFile]::OpenRead($path)
    try {
        if ($id -eq 'librehardwaremonitorlib') {
            $ref = New-Item -ItemType Directory -Force -Path "$PSScriptRoot\obj\reference"
            [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('ref/net472/LibreHardwareMonitorLib.dll'),
                (Join-Path $ref.FullName 'LibreHardwareMonitorLib.dll'), $true)
        }
        $asset = $zip.GetEntry($pkg.asset)
        if (!$asset) { throw "Missing $($pkg.asset)" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($asset, (Join-Path $lib $asset.Name), $true)
    } finally { $zip.Dispose() }
}
Write-Output 'SensorHost dependencies verified.'
