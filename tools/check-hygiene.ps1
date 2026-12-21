<#
  Privacy check for GlowDown. Fails when a file about to be committed (or, with
  -All, any tracked file) contains something that should not be public:
  email addresses, keys and tokens, or paths and names from this computer.

  The pre-commit hook in .githooks runs it with -Staged. Run it with -All
  before making the repository public.

  Nothing machine-specific is written in this file: the local user name and
  computer name are read at run time, so they never end up in the repo.
#>
param([switch]$Staged, [switch]$All)
$ErrorActionPreference = 'Stop'
Set-Location (git rev-parse --show-toplevel)

# Commit identity must be a GitHub no-reply address.
$email = git config user.email
if ($email -notmatch '@users\.noreply\.github\.com$') {
    Write-Host "hygiene: git user.email is not a GitHub no-reply address. Set one with:"
    Write-Host "  git config user.email <id>+<login>@users.noreply.github.com"
    exit 1
}

$files = if ($All) { git ls-files } else { git diff --cached --name-only --diff-filter=ACMR }
$files = @($files | Where-Object { $_ -and (Test-Path $_) -and $_ -ne 'tools/check-hygiene.ps1' })

# Emails other than no-reply addresses are flagged.
$allowedEmail = '(@users\.noreply\.github\.com|noreply@anthropic\.com|@example\.(com|org))$'
$rules = @(
    @{ Name = 'email address';     Pattern = '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}' ; Email = $true }
    @{ Name = 'private key';       Pattern = '-----BEGIN [A-Z ]*PRIVATE KEY-----' }
    @{ Name = 'GitHub token';      Pattern = '\b(ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{30,}|github_pat_[A-Za-z0-9_]{30,}' }
    @{ Name = 'API key';           Pattern = '\bsk-[A-Za-z0-9_-]{20,}|\bAKIA[0-9A-Z]{16}\b|\bAIza[0-9A-Za-z_-]{35}\b' }
    @{ Name = 'user folder path';  Pattern = '[A-Za-z]:\\\\?Users\\\\?[^\\\s"''<>]+' }
    @{ Name = 'device instance id';Pattern = '\b(USB|HID|PCI|DISPLAY)\\VID_[0-9A-F]{4}&PID_[0-9A-F]{4}(&MI_[0-9A-F]{2})?\\[0-9A-Z&]{6,}' }
)
$names = @($env:USERNAME, $env:COMPUTERNAME) | Where-Object { $_ -and $_.Length -ge 3 }
foreach ($n in $names) { $rules += @{ Name = 'local user or computer name'; Pattern = '(?i)\b' + [regex]::Escape($n) + '\b' } }

$problems = 0
foreach ($f in $files) {
    $bytes = [IO.File]::ReadAllBytes($f)
    if ($bytes.Length -gt 0 -and ($bytes[0..([Math]::Min(8000, $bytes.Length) - 1)] -contains 0)) { continue } # binary
    $lines = [IO.File]::ReadAllLines($f)
    for ($i = 0; $i -lt $lines.Length; $i++) {
        foreach ($r in $rules) {
            foreach ($m in [regex]::Matches($lines[$i], $r.Pattern)) {
                if ($r.Email -and $m.Value -match $allowedEmail) { continue }
                if ($lines[$i] -match 'hygiene:\s*allow') { continue }
                Write-Host ("hygiene: {0}:{1}: {2}" -f $f, ($i + 1), $r.Name)
                $problems++
            }
        }
    }
}
if ($problems) {
    Write-Host "hygiene: $problems problem(s). Remove them, or end the line with 'hygiene: allow' if it is safe to publish."
    exit 1
}
Write-Host "hygiene: $($files.Count) file(s) checked, nothing private found."
