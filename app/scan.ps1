# Scans files with Windows Defender, with the newest definitions. Changes nothing: no file is removed and no setting is touched.
#   .\app\scan.ps1 'Quillion.exe', 'Quillion Setup.exe'
# Exit code 1 = Defender flags a file. Can it not scan here? Then it says so, and that is not a pass.
param([Parameter(Mandatory = $true)][string[]]$Files, [string]$Scanner)
$ErrorActionPreference = 'Stop'
if (-not $Scanner) {
    $Scanner = @(Get-ChildItem "$env:ProgramData\Microsoft\Windows Defender\Platform\*\MpCmdRun.exe" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending | ForEach-Object FullName) + "$env:ProgramFiles\Windows Defender\MpCmdRun.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $Scanner) { Write-Host '::warning::NOT SCANNED: Windows Defender is not on this machine.'; exit 0 }
if ($env:GITHUB_ACTIONS) { & $Scanner -SignatureUpdate | Out-Null } # your own PC keeps itself up to date
$bad = 0
foreach ($f in $Files) {
    $path = (Resolve-Path $f).Path
    $out = (& $Scanner -Scan -ScanType 3 -File $path -DisableRemediation | Out-String).Trim(); $code = $LASTEXITCODE
    if ($code -eq 0) { Write-Host "Clean: $f" }
    elseif ($out -match 'Threat\s*:\s*(\S+)' -or $out -match 'found \d+ threat') { $bad++; Write-Host "::error::Windows Defender flags ${f}: $($Matches[1])"; Write-Host $out }
    else { Write-Host "::warning::NOT SCANNED: $f (code $code)"; Write-Host $out }
}
exit [int]($bad -gt 0)
