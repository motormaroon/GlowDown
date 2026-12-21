# Builds GlowDown.exe from src\*.cs with the C# compiler that ships with Windows (no SDK needed),
# then runs the self-test.
param([switch]$NoTest)
$ErrorActionPreference = 'Stop'
$exe = Join-Path $PSScriptRoot 'GlowDown.exe'
# A copy that was just told to exit may need a moment to finish.
for ($i = 0; $i -lt 50 -and (Get-Process GlowDown -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }); $i++) { Start-Sleep -Milliseconds 100 }
if (Get-Process GlowDown -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) {
    throw 'Exit GlowDown from its tray menu (or run GlowDown.exe --exit) before rebuilding.'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$icon = Join-Path $PSScriptRoot 'GlowDown.ico'
$iconArg = if (Test-Path $icon) { "/win32icon:$icon" } else { $null }
$sources = Get-ChildItem (Join-Path $PSScriptRoot 'src') -Filter *.cs | ForEach-Object { $_.FullName }
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /warnaserror+ /langversion:5 "/out:$exe" `
    /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:System.Web.Extensions.dll $iconArg $sources
if ($LASTEXITCODE -ne 0) { throw 'GlowDown build failed.' }
Write-Output "Built GlowDown.exe"
if (-not $NoTest) {
    $p = Start-Process $exe -ArgumentList '--self-test' -Wait -PassThru -WindowStyle Hidden
    $report = Get-Content (Join-Path $PSScriptRoot 'GlowDown.self-test.txt')
    if ($p.ExitCode -ne 0) { $report | Where-Object { $_ -match 'FAIL' } }
    $report | Select-Object -Last 1
    if ($p.ExitCode -ne 0) { throw 'Self-test failed.' }
}
