# Builds everything and runs every test. Puts nothing online and changes nothing on this PC.
#   .\tools\check.ps1             all of it (a few minutes)
#   .\tools\check.ps1 -Quick      without the long app test
#   .\tools\check.ps1 -Release    also: is this version ready to go out? (numbers, notes, video, Defender)
# Do not build while a test Quillion.exe runs: the file is in use then.
param([switch]$Quick, [switch]$Release)
$root = Split-Path $PSScriptRoot -Parent; Set-Location $root
$script:bad = 0
function Write-Result($name, $good, $more) { if ($good) { Write-Host "ok    $name" } else { $script:bad++; Write-Host "FAIL  $name`n$more" -ForegroundColor Red } }

# 1. the scripts, all at the same time: they need no build
$tests = 'worker/test.mjs', 'discord/beta.test.mjs', 'discord/posts.test.mjs', 'discord/refresh.test.mjs', 'chat/names.test.mjs'
$jobs = foreach ($t in $tests) { Start-Job -Name $t -ScriptBlock { Set-Location $using:root; $o = & node $using:t 2>&1 | Out-String; [pscustomobject]@{ Code = $LASTEXITCODE; Text = $o } } }

# 2. build
$built = $true
foreach ($b in 'app\build.ps1', 'app\build-setup.ps1', 'plugins\build.ps1') {
    $o = & powershell -NoProfile -ExecutionPolicy Bypass -File $b 2>&1 | Out-String; $good = $LASTEXITCODE -eq 0
    Write-Result "build $b" $good $o; if (-not $good) { $built = $false; break }
}
foreach ($j in $jobs) { $r = $j | Wait-Job | Receive-Job; Write-Result $j.Name ($r.Code -eq 0) $r.Text; Remove-Job $j }

# 3. the app itself, with a pretend person in a folder of its own
if ($built -and -not $Quick) {
    $dir = Join-Path $env:TEMP ('quillion-test-' + [guid]::NewGuid().ToString('N').Substring(0, 8)); New-Item -ItemType Directory $dir | Out-Null
    $p = Start-Process "$root\Quillion.exe" -ArgumentList "--profiletest `"$dir`"" -PassThru
    if (-not $p.WaitForExit(300000)) { $p.Kill(); Write-Result 'app test' $false 'It did not finish in 5 minutes.' }
    elseif (-not (Test-Path "$dir\profile.txt")) { Write-Result 'app test' $false "It stopped without a report (code $($p.ExitCode))." }
    else {
        $lines = @(Get-Content "$dir\profile.txt"); $fail = @($lines | Where-Object { $_ -notmatch '^ok ' })
        Write-Result "app test, $($lines.Count) checks. Pictures: $dir" ($lines.Count -gt 200 -and $fail.Count -eq 0) ($fail -join "`n")
    }
}

# 4. ready to go out?
if ($Release) {
    $v = [regex]::Match((Get-Content app\App.cs -Raw), 'const string Version = "([\d.]+)"').Groups[1].Value
    $app = Get-Content app\App.cs -Raw; $setup = Get-Content app\Setup.cs -Raw
    Write-Result "version $v is the same everywhere" ($app -match [regex]::Escape("AssemblyFileVersion(`"$v.0`")") -and $app -match [regex]::Escape("AssemblyVersion(`"$v.0`")") -and $setup -match [regex]::Escape("Version = `"$v`"") -and $setup -match [regex]::Escape("AssemblyFileVersion(`"$v.0`")") -and $setup -match [regex]::Escape("AssemblyVersion(`"$v.0`")")) 'Look in app\App.cs and app\Setup.cs.'
    Write-Result "v$v has no tag yet" (-not (git tag -l "v$v")) 'This version is already out: give it a new number.'
    Write-Result 'release notes' ((Get-Content app\RELEASE_NOTES.md -Raw) -match '(?m)^- ') 'app\RELEASE_NOTES.md has no lines.'
    Write-Result 'before/after video' ((Test-Path "site\video\v$v.mp4") -and (Test-Path "site\video\v$v-small.mp4") -and ((Get-Content site\video\index.json -Raw | ConvertFrom-Json) -contains $v)) "Needs site\video\v$v.mp4, v$v-small.mp4 and `"$v`" in index.json."
    Write-Result 'everything is committed' (-not (git status --porcelain)) (git status --short | Out-String)
    if ($built) { $o = & powershell -NoProfile -ExecutionPolicy Bypass -Command "& .\app\scan.ps1 'Quillion.exe','Quillion Setup.exe'; exit `$LASTEXITCODE" 2>&1 | Out-String; Write-Result 'Windows Defender' ($LASTEXITCODE -eq 0 -and $o -notmatch 'NOT SCANNED') $o }
    Write-Host "`nNothing is online. Going live is a separate step, after a yes from the owner: push main, then the tag v$v."
}
if ($script:bad) { Write-Host "`n$($script:bad) FAILED" -ForegroundColor Red; exit 1 } else { Write-Host "`nALL GOOD"; exit 0 }
