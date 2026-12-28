param([Parameter(Mandatory=$true)][string]$Release)
$ErrorActionPreference = 'Stop'
$release = (Resolve-Path $Release).Path
$stage = Split-Path $release
$fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
$folder = Join-Path $PSScriptRoot ('bin\' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $folder | Out-Null
$lines = @(Get-Content "$release\SHA256SUMS.txt")
if ($lines.Count -ne 2) { throw 'Expected two packages' }
function Assert-ReleaseVersion([string]$path) {
    $info = (Get-Item -LiteralPath $path).VersionInfo
    if ($info.ProductVersion -ne '0.3.4' -or $info.FileVersion -ne '0.3.4.0' -or
        [Reflection.AssemblyName]::GetAssemblyName($path).Version.ToString() -ne '0.3.4.0') {
        throw "Unexpected release version in $path"
    }
}
foreach ($edition in 'Basic','Enhanced') {
    $archives = @(Get-ChildItem -LiteralPath $release -Filter "*-$edition.zip")
    if ($archives.Count -ne 1) { throw 'Missing or duplicate archive' }
    $archive = $archives[0]
    if ($lines -notcontains ((Get-FileHash $archive.FullName).Hash + '  ' + $archive.Name)) { throw 'Bad ZIP checksum' }
    $app = "$folder\$edition"
    Expand-Archive -LiteralPath $archive.FullName -DestinationPath $app
    Assert-ReleaseVersion "$app\GlassMonitor.exe"
    foreach ($notice in 'LICENSE','PRIVACY.md') {
        if ((Get-FileHash "$app\$notice").Hash -ne (Get-FileHash "$PSScriptRoot\..\$notice").Hash) { throw "Bad $notice" }
    }
    if (!(Select-String -SimpleMatch '/tree/v0.3.4' -Quiet -Path "$app\README.md")) { throw 'Missing source link' }
    if (!(Test-Path "$app\portable.flag") -or !(Test-Path "$app\GlassMonitor.exe")) { throw 'Missing portable app' }
    if (Get-ChildItem -Path $app -Recurse -File | Where-Object {
        $_.FullName -ne "$app\licenses\PawnIO.Modules\include\pawnio.inc" -and
        $_.Name -match 'PawnIO|\.ini(?:\.|$)|\.dll$|\.sys$|\.msi$|\.bin$|SensorHost\.exe|Acceptance\.exe'
    }) {
        throw 'Unexpected files'
    }
    if ($edition -eq 'Basic') {
        if (@(Get-ChildItem -LiteralPath $app).Count -ne 5 -or !(Test-Path "$app\README.md")) { throw 'Basic isolation' }
    } else {
        if (!(Test-Path "$app\enhanced.flag") -or !(Test-Path "$app\licenses\PawnIO.Modules\COPYING")) { throw 'Missing notices or marker' }
        Assert-ReleaseVersion "$app\EnhancedSetup.exe"
        Assert-ReleaseVersion "$stage\host\SensorHost.exe"
        foreach ($notice in 'THIRD-PARTY-NOTICES.md','licenses\HidSharp-LICENSE.txt','licenses\System.Security.AccessControl-LICENSE.TXT','licenses\dependencies.json') {
            if (!(Test-Path -LiteralPath "$app\$notice")) { throw "Missing $notice" }
        }
        $base = (Resolve-Path "$PSScriptRoot\..\packaging\third-party").Path
        foreach ($source in Get-ChildItem $base -File -Recurse) {
            $relative = $source.FullName.Substring($base.Length)
            if ((Get-FileHash "$app\licenses$relative").Hash -ne (Get-FileHash $source.FullName).Hash) { throw "Bad $relative" }
        }
        $probe = Start-Process -FilePath "$stage\host\SensorHost.exe" -ArgumentList '--simulate',([guid]::NewGuid().ToString('N')) -WindowStyle Hidden -PassThru
        if (!$probe.WaitForExit(5000) -or $probe.ExitCode -ne 2) { throw 'Release host must reject simulation' }
        Write-Output 'PASS release host rejects developer CLI'
        $setup = [Reflection.Assembly]::LoadFile("$app\EnhancedSetup.exe")
        foreach ($assembly in @($setup, [Reflection.Assembly]::LoadFile("$stage\host\SensorHost.exe"))) {
            $policy = $assembly.GetCustomAttributesData() | Where-Object { $_.AttributeType.Name -eq 'DefaultDllImportSearchPathsAttribute' }
            if ($policy.ConstructorArguments[0].Value -ne 2048) { throw 'Missing System32 import policy' }
        }
        $files = @('SensorHost.exe') + @((Get-Content "$app\licenses\dependencies.json" -Raw | ConvertFrom-Json) |
            Where-Object asset | ForEach-Object { [IO.Path]::GetFileName($_.asset) })
        if ($setup.GetManifestResourceNames().Length -ne $files.Count) { throw 'Unexpected embedded payload' }
        foreach ($file in $files) {
            $stream = $setup.GetManifestResourceStream("payload.$file")
            try {
                if ((Get-FileHash -InputStream $stream -Algorithm SHA256).Hash -ne (Get-FileHash "$stage\host\$file").Hash) {
                    throw "Bad embedded file $file"
                }
            } finally { $stream.Dispose() }
        }
        Write-Output "PASS $($files.Count) embedded files"
    }
    Write-Output "PASS $edition ZIP"
}
if ((Get-FileHash "$folder\Basic\GlassMonitor.exe").Hash -ne (Get-FileHash "$folder\Enhanced\GlassMonitor.exe").Hash) {
    throw 'Mismatched clients'
}
Write-Output 'PASS same ordinary-permission client'
& "$fx\csc.exe" /nologo /platform:x64 /target:exe /r:System.Windows.Forms.dll,System.Drawing.dll /out:"$folder\LocalizationTest.exe" "$PSScriptRoot\LocalizationTest.cs"
if ($LASTEXITCODE) { throw 'Localization test build failed' }
& "$folder\LocalizationTest.exe" "$folder\Basic\GlassMonitor.exe" "$folder\Enhanced\EnhancedSetup.exe"
if ($LASTEXITCODE) { throw 'Localization tests failed' }
