param([Parameter(Mandatory=$true)][string]$Stage)
$ErrorActionPreference = 'Stop'
$stage = (Resolve-Path $Stage).Path
$dir = "$env:LOCALAPPDATA\Programs\GlassMonitor.Acceptance"
$key = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GlassMonitor.Acceptance_is1'
$link = Join-Path ([Environment]::GetFolderPath('Programs')) 'Glass Monitor (test).lnk'
$prefs = "$env:LOCALAPPDATA\GlassMonitor.Acceptance"
$setup = "$stage\test\Install.exe"
if ((Get-Item $setup).VersionInfo.ProductName.Trim() -ne 'Glass Monitor (test)') { throw 'Expected isolated installer' }
foreach ($p in $dir,$key,$link,$prefs) { if(Test-Path $p) {throw 'Refusing to overwrite existing installation'} }
$run = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if ((Get-ItemProperty $run).'GlassMonitor.Acceptance') {throw 'Existing test Run key'}
function Invoke-TestInstaller([string]$file, [string]$language) {
    $child = Start-Process -FilePath $file -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART',"/LANG=$language" -WindowStyle Hidden -Wait -PassThru
    if ($child.ExitCode -ne 0) {throw "Setup failed with $($child.ExitCode)"}
}
try {
    Invoke-TestInstaller $setup en
    $entry = Get-ItemProperty $key
    if ($entry.DisplayVersion -ne '0.4.6-preview.2' -or $entry.UninstallString -ne ('"'+$dir+'\unins000.exe"')) {throw 'Uninstall registration'}
    if (!(Test-Path $link) -or (New-Object -ComObject WScript.Shell).CreateShortcut($link).TargetPath -ne "$dir\GlassMonitor.exe") {throw 'Start shortcut'}
    if (Test-Path "$dir\portable.flag") {throw 'Installed portable flag'}
    foreach ($f in Get-ChildItem "$stage\Installed" -Recurse -File) {
        $rel = $f.FullName.Substring("$stage\Installed\".Length)
        if ((Get-FileHash $f.FullName).Hash -ne (Get-FileHash "$dir\$rel").Hash) {throw "Mismatch $rel"}
    }
    'PASS installed payload, Start shortcut and Windows uninstall registration'
    New-Item -ItemType Directory $prefs | Out-Null
    Set-Content "$prefs\Glass.ini.language" 'en'
    Set-Content "$prefs\other.txt" 'untouched'
    Set-ItemProperty $run -Name 'GlassMonitor.Acceptance' -Value ('"'+$dir+'\GlassMonitor.exe"')
    Invoke-TestInstaller $setup zh
    if ((Get-Content "$prefs\Glass.ini.language") -ne 'en' -or !(Test-Path $link) -or
        (Get-ItemProperty $run).'GlassMonitor.Acceptance' -ne ('"'+$dir+'\GlassMonitor.exe"')) {throw 'Update lost settings or startup'}
    'PASS reinstall over existing installation with preferences'
} finally {
    if ((Test-Path $key) -and (Test-Path "$dir\unins000.exe")) {
        Invoke-TestInstaller "$dir\unins000.exe" zh
    }
    if ((Get-ItemProperty $run).'GlassMonitor.Acceptance') {
        Remove-ItemProperty $run -Name 'GlassMonitor.Acceptance'
        throw 'Startup entry left behind'
    }
}
if ((Test-Path $link) -or (Test-Path $key) -or (Test-Path $dir)) {throw 'Incomplete removal'}
if ((Get-Content "$prefs\Glass.ini.language") -ne 'en' -or (Get-Content "$prefs\other.txt") -ne 'untouched') {throw 'Settings lost'}
Remove-Item -LiteralPath "$prefs\Glass.ini.language","$prefs\other.txt"
[IO.Directory]::Delete($prefs, $false)
'PASS uninstall removes shortcut, Run entry, program and registration while preserving settings'
