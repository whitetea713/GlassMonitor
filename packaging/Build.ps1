param([switch]$BasicOnly, [switch]$PrepareAcceptance)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot)
try {
    $fx = "$env:SystemRoot\Microsoft.NET\Framework64\v4.0.30319"
    $build = [guid]::NewGuid().ToString('N').Substring(0, 10)
    $stage = (New-Item -ItemType Directory -Path "artifacts\$build").FullName
    $out = (New-Item -ItemType Directory -Path "$stage\release").FullName
    if ($BasicOnly) { .\build.cmd basic } else { .\build.cmd }
    if ($LASTEXITCODE) { throw 'Build failed' }
    $app = 'src\GlassMonitor\bin\Release\GlassMonitor.exe'
    $version = (Get-Item $app).VersionInfo.ProductVersion
    $prefix = "GlassMonitor-$version-win-x64"
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    function Publish-Bundle([string]$edition) {
        $dir = "$stage\$edition"
        Copy-Item -LiteralPath $app -Destination $dir
        Copy-Item LICENSE,PRIVACY.md -Destination $dir
        New-Item -ItemType File -Path "$dir\portable.flag" | Out-Null
        Copy-Item -LiteralPath "packaging\$edition.md" -Destination "$dir\README.md"
        [IO.Compression.ZipFile]::CreateFromDirectory($dir, "$out\$prefix-$edition.zip")
    }
    New-Item -ItemType Directory -Path "$stage\Basic" | Out-Null
    Publish-Bundle Basic
    if (!$BasicOnly) {
        $bundle = "$stage\Enhanced"
        $licenses = "$bundle\licenses"
        New-Item -ItemType Directory -Path $licenses | Out-Null
        New-Item -ItemType File -Path "$bundle\enhanced.flag" | Out-Null
        (Get-Content THIRD-PARTY-NOTICES.md -Raw -Encoding utf8).Replace('src/SensorHost/dependencies.json','licenses/dependencies.json') | Set-Content "$bundle\THIRD-PARTY-NOTICES.md" -Encoding utf8
        Copy-Item packaging\third-party\* $licenses -Recurse
        Copy-Item src\SensorHost\dependencies.json $licenses
        # No console window when the task starts. Keep the developer CLI build separate.
        & "$fx\MSBuild.exe" src\SensorHost\SensorHost.csproj /nologo /v:minimal /t:Rebuild /p:Configuration=Release /p:Platform=x64 /p:OutputType=WinExe /p:DefineConstants=MANAGED_ONLY "/p:OutputPath=$stage\host"
        if ($LASTEXITCODE) { throw 'Managed host build failed' }
        $payload = @('SensorHost.exe')
        foreach ($pkg in (Get-Content src\SensorHost\dependencies.json -Raw | ConvertFrom-Json)) {
            $path = "src\SensorHost\obj\packages\$($pkg.id).$($pkg.version).nupkg"
            if ((Get-FileHash $path).Hash -ne $pkg.sha256) { throw "Bad package $path" }
            $zip = [IO.Compression.ZipFile]::OpenRead((Resolve-Path $path).Path)
            try {
                if ($pkg.asset) {
                    $file = $zip.GetEntry($pkg.asset)
                    $stream = $file.Open()
                    try { $expected = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
                    finally { $stream.Dispose() }
                    if ((Get-FileHash "$stage\host\$($file.Name)").Hash -ne $expected) { throw "Wrong asset $($file.Name)" }
                    $payload += $file.Name
                }
                foreach ($notice in $zip.Entries | Where-Object Name -Match '^(LICENSE|THIRD-PARTY-NOTICES)\.txt$') {
                    [IO.Compression.ZipFileExtensions]::ExtractToFile($notice, "$licenses\$($pkg.id)-$($notice.Name)")
                }
            } finally { $zip.Dispose() }
        }
        $resources = foreach ($file in $payload) { "/resource:$stage\host\$file,payload.$file" }
        & "$fx\csc.exe" /nologo /platform:x64 /target:winexe /r:Microsoft.CSharp.dll,System.Windows.Forms.dll,System.Drawing.dll /win32manifest:src\GlassMonitor\Glass.manifest "/out:$bundle\EnhancedSetup.exe" @resources packaging\Setup.cs packaging\Deployment.cs src\Shared\HostInstallation.cs src\Shared\UiLanguage.cs src\GlassMonitor\LocalizedDialog.cs
        if ($LASTEXITCODE) { throw 'Installer build failed' }
        Publish-Bundle Enhanced
        if ($PrepareAcceptance) {
            $check = (New-Item -ItemType Directory -Path "$stage\test").FullName
            New-Item -ItemType File -Path "$check\enhanced.flag" | Out-Null
            & "$fx\csc.exe" /nologo /platform:x64 /target:exe /define:ACCEPTANCE /r:Microsoft.CSharp.dll /win32manifest:src\GlassMonitor\Glass.manifest "/out:$check\DeploymentAcceptance.exe" @resources tests\DeploymentAcceptance.cs packaging\Deployment.cs src\Shared\*.cs src\GlassMonitor\EnhancedClient.cs
            if ($LASTEXITCODE) { throw 'Acceptance test build failed' }
        }
    }
    Get-ChildItem $out -Filter *.zip | ForEach-Object {
        (Get-FileHash $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name
    } | Set-Content "$out\SHA256SUMS.txt" -Encoding ascii
    Write-Output $out
} finally { Pop-Location }
