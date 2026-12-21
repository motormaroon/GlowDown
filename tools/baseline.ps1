<#
  Record one diagnostic round: three room readings at the current
  screen brightness, then three each at 5% and 100%, then the original
  brightness again. Output also goes to probe\baseline-<name>.txt (git-ignored).
#>
param([Parameter(Mandatory)][string]$Name)
$ErrorActionPreference = 'Stop'
$probe = Join-Path $PSScriptRoot 'Probe.exe'
$outDir = Join-Path (Split-Path $PSScriptRoot) 'probe'
New-Item -ItemType Directory -Force $outDir | Out-Null
$out = Join-Path $outDir "baseline-$Name.txt"

$methods = Get-CimInstance -Namespace root\wmi WmiMonitorBrightnessMethods
function Set-Level([int]$level) {
    Invoke-CimMethod -InputObject $methods -MethodName WmiSetBrightness -Arguments @{ Timeout = 0; Brightness = [byte]$level } | Out-Null
    Start-Sleep -Milliseconds 800
}
$orig = (Get-CimInstance -Namespace root\wmi WmiMonitorBrightness).CurrentBrightness
try {
    & {
        "== $Name  ($(Get-Date -Format 'HH:mm'))"
        foreach ($level in @($orig, 5, 100)) {
            Set-Level $level
            "-- screen $level%"
            & $probe light 3
        }
    } | Tee-Object -FilePath $out
}
finally { Set-Level $orig }
"screen restored to $((Get-CimInstance -Namespace root\wmi WmiMonitorBrightness).CurrentBrightness)%"
