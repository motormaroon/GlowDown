# Builds what goes on a GitHub release into dist\:
#   GlowDown-<version>-portable.zip   GlowDown.exe, GlowDown.ini, README.md, screenshots, LICENSE
#   GlowDown-Setup-<version>.exe      the per-user installer
#   SHA256SUMS.txt                    checksums of both
# The version is set once, in src\Program.cs. With -Publish it also creates the GitHub release
# v<version> with all three attached (needs gh). -Prerelease marks it as a pre-release.
param([switch]$Publish, [switch]$Prerelease, [string]$InnoCompiler)
$ErrorActionPreference = 'Stop'

function Find-InnoCompiler {
    $command = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($command) { return $command.Source }
    $folders = @("${env:ProgramFiles(x86)}\Inno Setup 6", "$env:ProgramFiles\Inno Setup 6", "$env:LOCALAPPDATA\Programs\Inno Setup 6")
    foreach ($key in 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
                     'HKLM:\Software\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1',
                     'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup 6_is1') {
        $location = (Get-ItemProperty $key -ErrorAction SilentlyContinue).InstallLocation
        if ($location) { $folders += $location }
    }
    foreach ($folder in $folders) {
        $path = Join-Path $folder 'ISCC.exe'
        if (Test-Path -LiteralPath $path) { return $path }
    }
    throw 'Inno Setup 6 was not found. Install it (winget install JRSoftware.InnoSetup) or pass -InnoCompiler with the path to ISCC.exe.'
}

& (Join-Path $PSScriptRoot 'build.ps1')   # builds and runs the self-test; stops here if it fails
$exe = Join-Path $PSScriptRoot 'GlowDown.exe'
$version = (Get-Item -LiteralPath $exe).VersionInfo.ProductVersion
$dist = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $dist | Out-Null

# Portable: a GlowDown.ini next to the exe is what makes a copy portable.
$stage = Join-Path $dist 'portable'
Remove-Item -Recurse -Force -LiteralPath $stage -ErrorAction SilentlyContinue
New-Item -ItemType Directory -Path $stage | Out-Null
Copy-Item -LiteralPath $exe, (Join-Path $PSScriptRoot 'README.md'), (Join-Path $PSScriptRoot 'LICENSE') -Destination $stage
$images = Join-Path $stage 'docs\images'
New-Item -ItemType Directory -Path $images -Force | Out-Null
if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'docs\images')) {
    Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'docs\images') -Filter '*.png' -File |
        Copy-Item -Destination $images
}
[System.IO.File]::WriteAllText((Join-Path $stage 'GlowDown.ini'), "; GlowDown settings. This file makes this copy portable; keep it next to GlowDown.exe.`r`n")
$zip = Join-Path $dist "GlowDown-$version-portable.zip"
Compress-Archive -Force -DestinationPath $zip -Path (Join-Path $stage '*')
Remove-Item -Recurse -Force -LiteralPath $stage

if (!$InnoCompiler) { $InnoCompiler = Find-InnoCompiler }
& $InnoCompiler /Qp (Join-Path $PSScriptRoot 'installer\GlowDown.iss')
if ($LASTEXITCODE -ne 0) { throw "The installer did not build (ISCC exit code $LASTEXITCODE)." }
$setup = Join-Path $dist "GlowDown-Setup-$version.exe"

# The sha256sum format: "<hash>  <file name>", one line each, LF endings.
$sums = Join-Path $dist 'SHA256SUMS.txt'
$lines = foreach ($file in $setup, $zip) {
    '{0}  {1}' -f (Get-FileHash -Algorithm SHA256 -LiteralPath $file).Hash.ToLowerInvariant(), (Split-Path $file -Leaf)
}
[System.IO.File]::WriteAllText($sums, ($lines -join "`n") + "`n")
Get-Item -LiteralPath $setup, $zip, $sums | Select-Object Name, Length

if ($Publish) {
    $tag = "v$version"
    # This version's section of CHANGELOG.md, then how to install.
    $changes = ''
    $log = Get-Content -Raw (Join-Path $PSScriptRoot 'CHANGELOG.md')
    $m = [regex]::Match($log, "(?ms)^## $([regex]::Escape($version))\s*\r?\n(.*?)(?=^## |\z)")
    if ($m.Success) { $changes = $m.Groups[1].Value.Trim() + "`n`n## Install`n`n" } else { throw "CHANGELOG.md has no section for $version." }
    $notes = $changes + @"
Two ways to get GlowDown $version. Both need 64-bit Windows 10 (1809) or later and nothing else.

- **GlowDown-Setup-$version.exe**: installs for you alone, with no administrator prompt. Adds a Start menu entry and an uninstaller in Settings > Apps, and can start GlowDown when you sign in. Settings are kept in the registry.
- **GlowDown-$version-portable.zip**: unzip anywhere and run GlowDown.exe. Settings and the log stay in that folder (GlowDown.ini, GlowDown.log).

Neither file is code-signed, so Windows SmartScreen may warn the first time: choose **More info**, then **Run anyway**. SHA256SUMS.txt has the checksums.
"@
    $flags = @('--title', "GlowDown $version", '--notes', $notes)
    if ($Prerelease) { $flags += '--prerelease' }
    gh release create $tag $setup $zip $sums @flags
    if ($LASTEXITCODE -ne 0) { throw 'gh release create failed.' }
}
