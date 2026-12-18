# Builds every plugin in plugins\<id>\ into <id>.qln (a zip with plugin.json and plugin.dll), against Quillion.exe.
# With the signing key (env QLN_PLUGIN_KEY, the private key as XML; a GitHub secret) they are signed: official.
# Without it they are not signed, so they only work as "your own plugin". Also writes index.json for the website.
#   .\app\build.ps1; .\plugins\build.ps1 [-Out site\plugins]
param([string]$Out = "$PSScriptRoot\..\dist-plugins")
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = Join-Path $root 'Quillion.exe'
if (-not (Test-Path $exe)) { throw 'Build Quillion.exe first: .\app\build.ps1' }
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$refs = @($exe, "$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$fw\System.Xaml.dll",
          "$fw\System.dll", "$fw\System.Core.dll", "$fw\System.Xml.dll", "$fw\System.Net.Http.dll", "$fw\System.Web.Extensions.dll",
          "$fw\System.IO.Compression.dll", "$fw\System.Security.dll", "$fw\System.Drawing.dll", "$fw\System.Windows.Forms.dll", "$fw\Microsoft.CSharp.dll",
          "$fw\System.Runtime.dll", "$env:WINDIR\System32\WinMetadata\Windows.Media.winmd", "$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd") | ForEach-Object { "/reference:`"$_`"" }
Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem
New-Item -ItemType Directory -Force $Out | Out-Null
$Out = (Resolve-Path $Out).Path
$key = $null
if ($env:QLN_PLUGIN_KEY) { $key = Join-Path $env:TEMP ('qlnkey-' + [guid]::NewGuid() + '.xml'); [IO.File]::WriteAllText($key, $env:QLN_PLUGIN_KEY) }
$index = @()
try {
foreach ($dir in Get-ChildItem $PSScriptRoot -Directory) {
    $json = Join-Path $dir.FullName 'plugin.json'
    if (-not (Test-Path $json)) { continue }
    $m = Get-Content $json -Raw | ConvertFrom-Json
    $tmp = Join-Path $env:TEMP ('qln-' + $m.id); Remove-Item -Recurse -Force $tmp -ErrorAction SilentlyContinue; New-Item -ItemType Directory $tmp | Out-Null
    # its own code, the shared helpers, and its .xaml pages as resources. The assembly is named Quillion.Plugin.<id>.
    $cs = @(Get-ChildItem $dir.FullName -Filter *.cs) + @(Get-ChildItem "$PSScriptRoot\shared" -Filter *.cs) | ForEach-Object { "`"$($_.FullName)`"" }
    $res = Get-ChildItem $dir.FullName -Filter *.xaml | ForEach-Object { "/resource:`"$($_.FullName)`",$($_.Name)" }
    $asm = "$tmp\Quillion.Plugin.$($m.id).dll"
    & "$fw\csc.exe" /nologo /target:library /optimize+ /langversion:5 /nowarn:618 "/out:$asm" $refs $res $cs
    if ($LASTEXITCODE -ne 0) { throw "Plugin $($m.id) did not build." }
    Move-Item -Force $asm "$tmp\plugin.dll"
    Copy-Item $json "$tmp\plugin.json"
    $qln = Join-Path $Out ($m.id + '.qln'); Remove-Item $qln -ErrorAction SilentlyContinue
    $z = [IO.Compression.ZipFile]::Open($qln, 'Create')
    foreach ($f in 'plugin.json', 'plugin.dll') { [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z, "$tmp\$f", $f) }
    $z.Dispose()
    if ($key) {
        $p = Start-Process $exe -ArgumentList "--signplugin `"$qln`" `"$key`" `"$qln.signed`"" -Wait -PassThru
        if ($p.ExitCode -ne 0) { throw "Could not sign $($m.id)." }
        Move-Item -Force "$qln.signed" $qln
    }
    $index += [ordered]@{ id = $m.id; name = $m.name; version = $m.version; about = $m.about; group = $m.group; by = $m.by; wasBuiltIn = [bool]$m.wasBuiltIn; maker = $m.maker; size = (Get-Item $qln).Length }
    Write-Host ("{0}.qln {1} {2}" -f $m.id, (Get-Item $qln).Length, $(if ($key) { 'signed' } else { 'NOT signed' }))
}
} finally { if ($key) { Remove-Item $key -ErrorAction SilentlyContinue } }
[IO.File]::WriteAllText((Join-Path $Out 'index.json'), (@{ v = 1; plugins = $index } | ConvertTo-Json -Depth 4), (New-Object Text.UTF8Encoding $false))
