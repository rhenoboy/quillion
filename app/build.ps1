# Builds Quillion.exe with the C# compiler that ships with Windows (.NET Framework 4.8).
$ErrorActionPreference = 'Stop'
$src = $PSScriptRoot
$out = Split-Path $src -Parent
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"

# ---- icon: gradient rounded square with a lightning bolt, rendered with WPF at several sizes
# (only when pulse.ico is missing - it needs the Windows 11 'Segoe Fluent Icons' font)
if (-not (Test-Path "$src\pulse.ico")) {
Add-Type -AssemblyName PresentationFramework, PresentationCore, WindowsBase
$sizes = 16, 24, 32, 48, 64, 128, 256
$pngs = @()
foreach ($s in $sizes) {
    $dv = New-Object System.Windows.Media.DrawingVisual
    $dc = $dv.RenderOpen()
    $grad = New-Object System.Windows.Media.LinearGradientBrush ([System.Windows.Media.Color]::FromRgb(0x9B,0x8C,0xFF)), ([System.Windows.Media.Color]::FromRgb(0x3F,0xA9,0xFF)), 45
    $r = $s * 0.22
    $dc.DrawRoundedRectangle($grad, $null, (New-Object System.Windows.Rect 0, 0, $s, $s), $r, $r)
    $tf = New-Object System.Windows.Media.Typeface 'Segoe Fluent Icons'
    $ft = New-Object System.Windows.Media.FormattedText ([string][char]0xE945), ([Globalization.CultureInfo]::InvariantCulture), 'LeftToRight', $tf, ($s * 0.58), ([System.Windows.Media.Brushes]::White), 1.0
    $dc.DrawText($ft, (New-Object System.Windows.Point (($s - $ft.Width) / 2), (($s - $ft.Height) / 2)))
    $dc.Close()
    $bmp = New-Object System.Windows.Media.Imaging.RenderTargetBitmap $s, $s, 96, 96, ([System.Windows.Media.PixelFormats]::Pbgra32)
    $bmp.Render($dv)
    $enc = New-Object System.Windows.Media.Imaging.PngBitmapEncoder
    $enc.Frames.Add([System.Windows.Media.Imaging.BitmapFrame]::Create($bmp))
    $ms = New-Object System.IO.MemoryStream
    $enc.Save($ms)
    $pngs += , $ms.ToArray()
}
$ico = New-Object System.IO.MemoryStream
$bw = New-Object System.IO.BinaryWriter $ico
$bw.Write([uint16]0); $bw.Write([uint16]1); $bw.Write([uint16]$sizes.Count)
$offset = 6 + 16 * $sizes.Count
for ($i = 0; $i -lt $sizes.Count; $i++) {
    $s = $sizes[$i]; $len = $pngs[$i].Length
    $dim = if ($s -ge 256) { 0 } else { $s }
    $bw.Write([byte]$dim); $bw.Write([byte]$dim); $bw.Write([byte]0); $bw.Write([byte]0)
    $bw.Write([uint16]1); $bw.Write([uint16]32); $bw.Write([uint32]$len); $bw.Write([uint32]$offset)
    $offset += $len
}
foreach ($p in $pngs) { $bw.Write($p) }
$bw.Flush()
[IO.File]::WriteAllBytes("$src\pulse.ico", $ico.ToArray())
}

# ---- compile
$refs = @("$wpf\PresentationFramework.dll", "$wpf\PresentationCore.dll", "$wpf\WindowsBase.dll", "$fw\System.Xaml.dll",
          "$fw\System.dll", "$fw\System.Core.dll", "$fw\System.Xml.dll", "$fw\System.ServiceProcess.dll",
          # team panel: JSON and the encryption of Windows, only loaded when the team uses it
          "$fw\System.Security.dll", "$fw\System.IO.Compression.dll", "$fw\System.Web.Extensions.dll",
          # Windows media controls (Spotify info) - metadata that ships with Windows 10/11
          "$fw\System.Runtime.dll", "$env:WINDIR\System32\WinMetadata\Windows.Media.winmd",
          "$env:WINDIR\System32\WinMetadata\Windows.Foundation.winmd", "$env:WINDIR\System32\WinMetadata\Windows.Storage.winmd") | ForEach-Object { "/reference:`"$_`"" }
$res = 'main.xaml', 'row_tweak.xaml', 'row_clean.xaml', 'row_startup.xaml', 'card_tool.xaml', 'row_reco.xaml', 'row_proc.xaml', 'pulse.ico', 'key_news.png', 'key_giveaway.png', 'key_partner.png', 'key_tiktok.png', 'stickers.png', 'stickers.jpg' | ForEach-Object { "/resource:`"$src\$_`",$_" }
$cscArgs = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/langversion:5', "/out:`"$out\Quillion.exe`"",
          "/win32icon:`"$src\pulse.ico`"", "/win32manifest:`"$src\app.manifest`"") + $refs + $res + @("`"$src\Core.cs`"", "`"$src\Tweaks.cs`"", "`"$src\Fps.cs`"", "`"$src\Theme.cs`"", "`"$src\GameBoost.cs`"", "`"$src\App.cs`"", "`"$src\AppLook.cs`"", "`"$src\AppGame.cs`"", "`"$src\Music.cs`"", "`"$src\AppMusic.cs`"", "`"$src\AppMusicExtra.cs`"", "`"$src\Discord.cs`"", "`"$src\Awake.cs`"", "`"$src\Nav.cs`"", "`"$src\Support.cs`"", "`"$src\Update.cs`"", "`"$src\AppScanner.cs`"", "`"$src\Upscale.cs`"", "`"$src\FrameGen.cs`"", "`"$src\Motion.cs`"", "`"$src\Budget.cs`"", "`"$src\MediaHelper.cs`"", "`"$src\Zoom.cs`"", "`"$src\Wallpaper.cs`"", "`"$src\TeamApi.cs`"", "`"$src\Team.cs`"", "`"$src\TeamPosts.cs`"", "`"$src\TeamTickets.cs`"", "`"$src\Profile.cs`"", "`"$src\Presence.cs`"", "`"$src\ChatLine.cs`"", "`"$src\Chat.cs`"", "`"$src\ChatMore.cs`"", "`"$src\ChatPop.cs`"", "`"$src\ChatTest.cs`"", "`"$src\OverlayParts.cs`"", "`"$src\ProfileStyle.cs`"", "`"$src\GifPlayer.cs`"", "`"$src\HomeYou.cs`"", "`"$src\ServerTag.cs`"", "`"$src\Stickers.cs`"", "`"$src\LaptopKeeper.cs`"", "`"$src\GetApps.cs`"", "`"$src\PluginApi.cs`"", "`"$src\Plugins.cs`"", "`"$src\Christmas.cs`"", "`"$src\ChristmasLook.cs`"", "`"$src\Intro.cs`"", "`"$src\FirstRunLook.cs`"", "`"$src\FirstRun.cs`"", "`"$src\HomeBlocks.cs`"", "`"$src\HomeTest.cs`"", "`"$src\LayoutTest.cs`"")
& "$fw\csc.exe" $cscArgs
if ($LASTEXITCODE -ne 0) { throw "Compilation failed" }
Get-Item "$out\Quillion.exe" | Select-Object Name, Length
