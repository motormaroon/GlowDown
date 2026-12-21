# Builds tools\Probe.exe with the C# compiler that ships with Windows (no SDK needed).
$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
& $compiler /nologo /target:exe /platform:x64 /optimize+ /langversion:5 "/out:$PSScriptRoot\Probe.exe" `
    /reference:System.Management.dll "$PSScriptRoot\Probe.cs" "$PSScriptRoot\CameraDetails.cs" "$PSScriptRoot\RoomMeter.cs" "$PSScriptRoot\..\src\MediaFoundation.cs"
if ($LASTEXITCODE -ne 0) { throw 'Probe build failed.' }
Write-Output "Built tools\Probe.exe"
