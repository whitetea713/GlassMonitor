param([Parameter(Mandatory=$true)][string]$Stage, [string]$PreviousStage)
$ErrorActionPreference = 'Stop'
$stage = (Resolve-Path -LiteralPath $Stage).Path
$version = '0.5.4'
$numeric = '0.5.4.0'
$dir = "$env:LOCALAPPDATA\Programs\GlassMonitor.Acceptance"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GlassMonitor.Acceptance_is1'
$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Glass Monitor (test).lnk'
$prefs = "$env:LOCALAPPDATA\GlassMonitor.Acceptance"
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$command = '"'+$dir+'\GlassMonitor.exe"'
function Assert-IsolatedSetup([string]$root, [string]$fileVersion) {
    $file = Get-Item -LiteralPath "$root\test\Install.exe"
    if ($file.VersionInfo.ProductName.Trim() -ne 'Glass Monitor (test)' -or
        $file.VersionInfo.FileVersion.Trim() -ne $fileVersion -or
        (Get-Item -LiteralPath "$root\Installed\GlassMonitor.exe").VersionInfo.FileVersion.Trim() -ne $fileVersion) {
        throw "Expected isolated installer and matching client $fileVersion"
    }
}
Assert-IsolatedSetup $stage $numeric
$firstStage = $stage
$firstVersion = $version
if ($PreviousStage) {
    $firstStage = (Resolve-Path -LiteralPath $PreviousStage).Path
    $old = (Get-Item "$firstStage\Installed\GlassMonitor.exe").VersionInfo
    $firstVersion = $old.ProductVersion
    if ($old.FileVersion -notin '0.4.5.0','0.5.0.0','0.5.0.101','0.5.1.0','0.5.2.0','0.5.3.0') { throw 'Unrecognized prior build' }
    Assert-IsolatedSetup $firstStage $old.FileVersion
}
foreach ($p in $dir,$key,$link,$prefs) { if(Test-Path -LiteralPath $p) {throw 'Refusing to overwrite existing installation'} }
if ((Get-Item -LiteralPath $run).GetValueNames() -contains 'GlassMonitor.Acceptance') {throw 'Existing test Run key'}
function Invoke-TestInstaller([string]$file, [string]$language) {
    $child = Start-Process -FilePath $file -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LANG=$language" -WindowStyle Hidden -Wait -PassThru
    if ($child.ExitCode -ne 0) {throw "Setup failed with $($child.ExitCode)"}
}
function Assert-Installed([string]$root, [string]$expected) {
    $entry = Get-ItemProperty -LiteralPath $key
    if ($entry.DisplayVersion -ne $expected -or $entry.UninstallString -ne ('"'+$dir+'\unins000.exe"')) {throw 'Uninstall registration'}
    if (!(Test-Path -LiteralPath $link) -or (New-Object -ComObject WScript.Shell).CreateShortcut($link).TargetPath -ne "$dir\GlassMonitor.exe") {throw 'Start shortcut'}
    if (Test-Path -LiteralPath "$dir\portable.flag") {throw 'Installed portable flag'}
    if ((Get-Item -LiteralPath "$dir\GlassMonitor.exe").VersionInfo.ProductVersion -ne $expected) {throw 'Wrong installed client'}
    if ((Get-Item -LiteralPath "$dir\EnhancedSetup.exe").VersionInfo.ProductVersion -ne (Get-Item "$root\Installed\EnhancedSetup.exe").VersionInfo.ProductVersion) {throw 'Unexpected host updater'}
    foreach ($f in Get-ChildItem -LiteralPath "$root\Installed" -Recurse -File) {
        $rel = $f.FullName.Substring("$root\Installed\".Length)
        if ((Get-FileHash -LiteralPath $f.FullName).Hash -ne (Get-FileHash -LiteralPath "$dir\$rel").Hash) {throw "Mismatch $rel"}
    }
    "PASS $expected installed payload, Start shortcut and Windows uninstall registration"
}
$settings = @{
    'Glass.ini' = 'position'
    'Glass.ini.language' = 'en'
    'Glass.ini.gpu' = 'adapter'
    'Glass.ini.mode' = 'enhanced'
    'other.txt' = 'untouched'
}
function Assert-Preferences {
    foreach ($name in $settings.Keys) {
        if ((Get-Content -LiteralPath "$prefs\$name" -Raw) -cne $settings[$name]) {throw "Lost setting $name"}
    }
}
try {
    Invoke-TestInstaller "$firstStage\test\Install.exe" en
    Assert-Installed $firstStage $firstVersion
    New-Item -ItemType Directory $prefs | Out-Null
    foreach ($name in $settings.Keys) { Set-Content -LiteralPath "$prefs\$name" -Value $settings[$name] -NoNewline -Encoding ASCII }
    Set-ItemProperty -LiteralPath $run -Name 'GlassMonitor.Acceptance' -Value $command
    Invoke-TestInstaller "$stage\test\Install.exe" zh
    Assert-Installed $stage $version
    Assert-Preferences
    if ((Get-ItemProperty -LiteralPath $run).'GlassMonitor.Acceptance' -ne $command) {throw 'Update lost startup'}
    "PASS $firstVersion -> $version with preferences and startup"
} finally {
    if ((Test-Path -LiteralPath $key) -and (Test-Path -LiteralPath "$dir\unins000.exe")) {
        Invoke-TestInstaller "$dir\unins000.exe" zh
    }
    if ((Get-Item -LiteralPath $run).GetValueNames() -contains 'GlassMonitor.Acceptance') {
        Remove-ItemProperty -LiteralPath $run -Name 'GlassMonitor.Acceptance'
        throw 'Startup entry left behind'
    }
}
if ((Test-Path -LiteralPath $link) -or (Test-Path -LiteralPath $key) -or (Test-Path -LiteralPath $dir)) {throw 'Incomplete removal'}
Assert-Preferences
foreach ($name in $settings.Keys) { Remove-Item -LiteralPath "$prefs\$name" }
[IO.Directory]::Delete($prefs, $false)
'PASS uninstall removes shortcut, Run entry, program and registration while preserving settings'
