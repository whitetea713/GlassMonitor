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
    $dir = (New-Item -ItemType Directory -Path "$stage\Unified").FullName
    Copy-Item -LiteralPath $app -Destination $dir
    Copy-Item LICENSE,PRIVACY.md -Destination $dir
    New-Item -ItemType File -Path "$dir\portable.flag" | Out-Null
    if (!$BasicOnly) {
        $bundle = (New-Item -ItemType Directory -Path "$stage\Installed").FullName
        Copy-Item -LiteralPath $app -Destination $bundle
        Copy-Item LICENSE,PRIVACY.md -Destination $bundle
        Copy-Item packaging\Unified.md "$bundle\README.md"
        Copy-Item packaging\Unified.md "$dir\README.md"
        $licenses = "$bundle\licenses"
        New-Item -ItemType Directory -Path $licenses | Out-Null
        (Get-Content THIRD-PARTY-NOTICES.md -Raw -Encoding utf8).Replace('src/SensorHost/dependencies.json','licenses/dependencies.json') | Set-Content "$bundle\THIRD-PARTY-NOTICES.md" -Encoding utf8
        Copy-Item packaging\third-party\* $licenses -Recurse
        Copy-Item src\SensorHost\dependencies.json $licenses
        # This build is shared directly, without a public source tag. Include
        # corresponding source in the same installer, never a working tree dump.
        $src = New-Item -ItemType Directory -Path "$stage\source"
        Copy-Item LICENSE,PRIVACY.md,THIRD-PARTY-NOTICES.md,build.cmd,GlassMonitor.sln $src.FullName
        foreach ($part in 'src\GlassMonitor','src\SensorHost','src\Shared','packaging') {
            $dest = New-Item -ItemType Directory -Path "$src\$part"
            Get-ChildItem -LiteralPath $part -File | Where-Object {
                $_.Extension -in '.cs','.csproj','.manifest','.iss' -or
                $_.Name -in 'dependencies.json','Build.ps1','Restore.ps1','Unified.md','GlassMonitor.ico'
            } | Copy-Item -Destination $dest.FullName
        }
        Copy-Item packaging\third-party "$src\packaging" -Recurse
        Copy-Item tests\DeploymentAcceptance.cs -Destination (New-Item -ItemType Directory -Path "$src\tests").FullName
        [IO.Compression.ZipFile]::CreateFromDirectory($src.FullName, "$licenses\GlassMonitor-$version-source.zip")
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
        # The official, unmodified installer is separate from the host's payload.
        $driver = "src\SensorHost\obj\packages\PawnIO_setup-2.2.0.exe"
        if (!(Test-Path -LiteralPath $driver)) {
            Invoke-WebRequest 'https://github.com/namazso/PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe' -OutFile $driver -UseBasicParsing
        }
        if ((Get-FileHash -LiteralPath $driver).Hash -ne '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032' -or
            (Get-AuthenticodeSignature -LiteralPath $driver).Status -ne 'Valid') { throw 'Unexpected PawnIO installer or signature' }
        & "$fx\csc.exe" /nologo /platform:x64 /target:winexe /win32icon:src\GlassMonitor\GlassMonitor.ico /r:Microsoft.CSharp.dll,System.Windows.Forms.dll,System.Drawing.dll,System.ServiceProcess.dll /win32manifest:src\GlassMonitor\Glass.manifest "/out:$bundle\EnhancedSetup.exe" @resources "/resource:$driver,GlassMonitor.PawnIO" packaging\Setup.cs packaging\Deployment.cs packaging\PawnSetup.cs src\Shared\HostInstallation.cs src\Shared\UiLanguage.cs src\GlassMonitor\LocalizedDialog.cs
        if ($LASTEXITCODE) { throw 'Installer build failed' }
        function Build-ReleaseClient([string]$target, [string]$companion) {
            $digest = Join-Path $stage 'companion.txt'
            (Get-FileHash -LiteralPath $companion).Hash | Set-Content -LiteralPath $digest -Encoding ascii
            & "$fx\MSBuild.exe" src\GlassMonitor\GlassMonitor.csproj /nologo /v:minimal /t:Rebuild /p:Configuration=Release /p:Platform=x64 "/p:CompanionHash=$digest"
            if ($LASTEXITCODE) { throw 'Client build failed' }
            Copy-Item -LiteralPath $app -Destination $target -Force
        }
        Build-ReleaseClient $bundle "$bundle\EnhancedSetup.exe"
        $tool = "$stage\compiler"
        $archive = "$stage\compiler.zip"
        $cache = "src\SensorHost\obj\packages\tools.innosetup.7.1.1.nupkg"
        if (!(Test-Path $cache)) {
            Invoke-WebRequest 'https://api.nuget.org/v3-flatcontainer/tools.innosetup/7.1.1/tools.innosetup.7.1.1.nupkg' -OutFile $archive -UseBasicParsing
        } else { Copy-Item $cache $archive }
        if ((Get-FileHash $archive).Hash -ne '116CC1548C861F2F9BB9AEF9B3017ED834E49804B6435853A8B6BA2E8F76BA67') {
            throw 'Unexpected Inno Setup compiler package'
        }
        if (!(Test-Path $cache)) { Copy-Item $archive $cache }
        [IO.Compression.ZipFile]::ExtractToDirectory($archive, $tool)
        Copy-Item "$tool\tools\license.txt" "$licenses\InnoSetup-LICENSE.txt"
        $compiler = "$tool\tools\ISCC.exe"
        & $compiler --quiet "--define=Bundle=$bundle" "--output-dir=$dir" packaging\GlassMonitor.iss
        if ($LASTEXITCODE) { throw 'Setup build failed' }
        # One installer for direct downloads and portable-to-installed upgrades.
        Copy-Item -LiteralPath "$dir\Install.exe" -Destination "$out\GlassMonitor-Setup.exe"
        Build-ReleaseClient $dir "$dir\Install.exe"
        Copy-Item "$bundle\THIRD-PARTY-NOTICES.md" $dir
        Copy-Item $licenses $dir -Recurse
        if ($PrepareAcceptance) {
            $check = (New-Item -ItemType Directory -Path "$stage\test").FullName
            & $compiler --quiet --define=Acceptance "--define=Bundle=$bundle" "--output-dir=$check" packaging\GlassMonitor.iss
            if ($LASTEXITCODE) { throw 'Test setup build failed' }
            New-Item -ItemType File -Path "$check\enhanced.flag" | Out-Null
            & "$fx\csc.exe" /nologo /platform:x64 /target:exe /define:ACCEPTANCE /r:Microsoft.CSharp.dll /win32manifest:src\GlassMonitor\Glass.manifest "/out:$check\DeploymentAcceptance.exe" @resources tests\DeploymentAcceptance.cs packaging\Deployment.cs src\Shared\*.cs src\GlassMonitor\EnhancedClient.cs
            if ($LASTEXITCODE) { throw 'Acceptance test build failed' }
        }
    }
    if ($BasicOnly) { $prefix += '-dev' }
    [IO.Compression.ZipFile]::CreateFromDirectory($dir, "$out\$prefix.zip")
    Get-ChildItem $out -File | Sort-Object Name | ForEach-Object {
        (Get-FileHash $_.FullName).Hash.ToLowerInvariant() + '  ' + $_.Name
    } | Set-Content "$out\SHA256SUMS.txt" -Encoding ascii
    Write-Output $out
} finally { Pop-Location }
