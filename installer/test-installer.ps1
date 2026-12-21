# Installs and uninstalls a test build of the installer (a separate product name, so it never
# touches a real GlowDown install or a running copy) into .installer-validation\ in this repo.
# Checks: per-user install into a path with spaces, exact payload, Start menu and desktop
# shortcuts, uninstall registration, start-up entry on/off and kept on update, clean uninstall,
# and that uninstall leaves a start-up entry that belongs to another copy alone.
# The existing "GlowDown" start-up entry, if any, is put back afterwards.
param([string]$InnoCompiler)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$work = Join-Path $root '.installer-validation'
$install = Join-Path $work 'Installed App'
New-Item -ItemType Directory -Path $work -Force | Out-Null
if (!$InnoCompiler) { $InnoCompiler = (Get-Command ISCC.exe -ErrorAction Stop).Source }
& $InnoCompiler /Qp /DInstallerTest (Join-Path $PSScriptRoot 'GlowDown.iss')
if ($LASTEXITCODE -ne 0) { throw 'Test installer compilation failed' }
$setup = Join-Path $root 'dist\GlowDown-Setup-Test.exe'
$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
$key = Get-Item $runKey
$original = $key.GetValue('GlowDown', $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
$originalKind = if ($null -ne $original) { $key.GetValueKind('GlowDown') } else { $null }
$uninstallKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\GlowDown-Installer-Validation_is1'
$startLink = Join-Path ([Environment]::GetFolderPath('Programs')) 'GlowDown Installer Validation.lnk'
$desktop = Join-Path ([Environment]::GetFolderPath('Desktop')) 'GlowDown Installer Validation.lnk'
$expected = '"' + (Join-Path $install 'GlowDown.exe') + '"'
function Get-Run { (Get-Item $runKey).GetValue('GlowDown') }
function Install-Test([string]$Tasks, [string]$LogName) {
    $arguments = @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART', ('/DIR="' + $install + '"'), ('/LOG="' + (Join-Path $work $LogName) + '"'))
    if ($Tasks -ne 'inherit') { $arguments += $Tasks }
    $p = Start-Process $setup -ArgumentList $arguments -WindowStyle Hidden -PassThru -Wait
    if ($p.ExitCode -ne 0) { throw "Install failed: $($p.ExitCode)" }
}
function Uninstall-Test {
    $u = Join-Path $install 'unins000.exe'
    if (Test-Path -LiteralPath $u) {
        $p = Start-Process $u -ArgumentList @('/VERYSILENT', '/SUPPRESSMSGBOXES', '/NORESTART') -WindowStyle Hidden -PassThru -Wait
        if ($p.ExitCode -ne 0) { throw "Uninstall failed: $($p.ExitCode)" }
        for ($i = 0; $i -lt 50 -and (Test-Path -LiteralPath $u); $i++) { Start-Sleep -Milliseconds 100 }
    }
}
try {
    Install-Test '/TASKS=autostart,desktopicon' 'install.log'
    if ((Get-FileHash (Join-Path $install 'GlowDown.exe')).Hash -ne (Get-FileHash (Join-Path $root 'GlowDown.exe')).Hash) { throw 'Installed exe differs from the build' }
    if (Test-Path -LiteralPath (Join-Path $install 'GlowDown.ini')) { throw 'An installed copy must not be portable (no GlowDown.ini)' }
    if ((Get-Run) -ne $expected) { throw 'Start-up entry is missing or not quoted' }
    if (!(Test-Path $uninstallKey) -or (Get-ItemProperty $uninstallKey).DisplayVersion -ne (Get-Item (Join-Path $root 'GlowDown.exe')).VersionInfo.ProductVersion) { throw 'Uninstall registration is missing' }
    if (!(Test-Path -LiteralPath $startLink) -or !(Test-Path -LiteralPath $desktop)) { throw 'Shortcuts are missing' }
    $shell = New-Object -ComObject WScript.Shell
    if ($shell.CreateShortcut($startLink).TargetPath -ne (Join-Path $install 'GlowDown.exe')) { throw 'Start menu shortcut points elsewhere' }
    Install-Test 'inherit' 'update.log'
    if ((Get-Run) -ne $expected) { throw 'An update lost the start-up entry' }
    Install-Test '/TASKS=' 'autostart-off.log'
    if ($null -ne (Get-Run)) { throw 'Turning start-up off left the entry' }
    Install-Test 'inherit' 'update-off.log'
    if ($null -ne (Get-Run)) { throw 'An update turned start-up back on' }
    Install-Test '/TASKS=autostart' 'autostart-on.log'
    Uninstall-Test
    if ((Test-Path $uninstallKey) -or (Test-Path -LiteralPath (Join-Path $install 'GlowDown.exe')) -or (Test-Path -LiteralPath $desktop) -or (Test-Path -LiteralPath $startLink)) { throw 'Uninstall left files, shortcuts or its registration' }
    if ($null -ne (Get-Run)) { throw 'Uninstall left its start-up entry' }
    Install-Test '/TASKS=autostart' 'reinstall.log'
    $other = '"C:\Tools\GlowDown\GlowDown.exe"'
    Set-ItemProperty $runKey -Name GlowDown -Value $other
    Uninstall-Test
    if ((Get-Run) -ne $other) { throw "Uninstall removed another copy's start-up entry" }
    'PASS: per-user install (spaced path), exact exe, not portable, shortcuts, uninstall registration, start-up on/off kept across updates, clean uninstall, another copy''s start-up entry left alone.'
} finally {
    try { Uninstall-Test } finally {
        $k = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Software\Microsoft\Windows\CurrentVersion\Run', $true)
        try {
            if ($null -eq $original) { $k.DeleteValue('GlowDown', $false) } else { $k.SetValue('GlowDown', $original, $originalKind) }
        } finally { $k.Close() }
        Remove-Item -LiteralPath $setup -ErrorAction SilentlyContinue
    }
}
