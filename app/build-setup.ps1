# Builds "Quillion Setup.exe": the installer with Quillion.exe packed inside.
# Run build.ps1 first (it makes Quillion.exe and pulse.ico).
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$out = Split-Path $src -Parent
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
if (-not (Test-Path "$out\Quillion.exe")) { throw "Build Quillion.exe first (build.ps1)" }

$refs = @("$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$fw\System.Xaml.dll",
          "$fw\System.dll", "$fw\System.Core.dll") | ForEach-Object { "/reference:`"$_`"" }
$cscArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/langversion:5', "/out:`"$out\Quillion Setup.exe`"",
             "/win32icon:`"$src\pulse.ico`"", "/win32manifest:`"$src\setup.manifest`"",
             "/resource:`"$out\Quillion.exe`",payload.exe", "/resource:`"$src\pulse.ico`",pulse.ico") + $refs + @("`"$src\Setup.cs`"")
& "$fw\csc.exe" $cscArgs
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
Get-Item "$out\Quillion Setup.exe" | Select-Object Name, Length
