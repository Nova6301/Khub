# Builds Khub.exe and Khub-Setup.exe.
# Needs .NET Framework 4.8 (ships with Windows) and, for the installer, Inno Setup 6.
param([switch]$NoSetup)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
New-Item -ItemType Directory -Force build, dist | Out-Null

# Icon: writes an .ico made of PNG frames
Add-Type -AssemblyName System.Drawing
$frames = foreach ($s in 16, 24, 32, 48, 64, 128, 256) {
    $b = New-Object Drawing.Bitmap $s, $s
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.PixelOffsetMode = 'Half'; $g.ScaleTransform($s / 64, $s / 64)
    $e = if ($s -le 24) { 0 } else { 1 }; $p = New-Object Drawing.Drawing2D.GraphicsPath
    foreach ($a in @($e, $e, 180), @((36 - $e), $e, 270), @((36 - $e), (36 - $e), 0), @($e, (36 - $e), 90)) { $p.AddArc($a[0], $a[1], 28, 28, $a[2], 90) }
    $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(11, 111, 184))), $p)
    # The K: a bar and an arrow, a little wider in the smallest sizes so that it stays sharp
    $l = if ($s -le 24) { 16 } else { 17 }; $r = if ($s -le 24) { 28 } else { 27 }; $u = if ($s -le 16) { 12 } else { 14 }; $k = if ($s -le 24) { 32 } else { 30 }
    $pt = { param($v) , [Drawing.PointF[]]@($v | ForEach-Object { New-Object Drawing.PointF $_[0], $_[1] }) }
    $g.FillPolygon([Drawing.Brushes]::White, (& $pt @(@($l, $u), @($r, $u), @($r, (64 - $u)), @($l, (64 - $u))))); $g.FillPolygon([Drawing.Brushes]::White, (& $pt @(@($k, 32), @(44, $u), @(56, $u), @(($k + 12), 32), @(56, (64 - $u)), @(44, (64 - $u)))))
    $m = New-Object IO.MemoryStream; $b.Save($m, 'Png'); $g.Dispose(); $b.Dispose()
    , @($s, $m.ToArray())
}
$w = New-Object IO.BinaryWriter ([IO.File]::Create("$PSScriptRoot\build\khub.ico"))
$w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]$frames.Count); $off = 6 + 16 * $frames.Count
foreach ($f in $frames) {
    $w.Write([byte]($f[0] % 256)); $w.Write([byte]($f[0] % 256)); $w.Write([uint16]0); $w.Write([uint16]1); $w.Write([uint16]32)
    $w.Write([uint32]$f[1].Length); $w.Write([uint32]$off); $off += $f[1].Length
}
foreach ($f in $frames) { $w.Write([byte[]]$f[1]) }
$w.Close()

$net = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$refs = "$net\WPF\PresentationFramework.dll", "$net\WPF\PresentationCore.dll", "$net\WPF\WindowsBase.dll",
    "$net\System.Xaml.dll", "$net\System.Management.dll", "$net\System.Windows.Forms.dll", "$net\System.Drawing.dll", "$net\System.Web.Extensions.dll", "$net\Microsoft.CSharp.dll", "$net\System.Core.dll", "$net\System.IO.Compression.dll", "$net\System.IO.Compression.FileSystem.dll" | ForEach-Object { "/r:$_" }
# Signed PawnIO driver setup and modules (see THIRD-PARTY.md), embedded so that Khub never has to download them
$v = "$PSScriptRoot\build\vendor"; New-Item -ItemType Directory -Force $v | Out-Null; [Net.ServicePointManager]::SecurityProtocol = 'Tls12'
foreach ($p in @('PawnIO_setup.exe', 'PawnIO.Setup/releases/download/2.2.0/PawnIO_setup.exe', '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032'), @('modules.zip', 'PawnIO.Modules/releases/download/0.2.12/release_0_2_12.zip', '09698897CE19B92F1043A2E322CFCF0B1FE823E0B576971B178A65244FB0AF9D')) {
    if (-not (Test-Path "$v\$($p[0])")) { (New-Object Net.WebClient).DownloadFile("https://github.com/namazso/$($p[1])", "$v\$($p[0])") }
    if ((Get-FileHash "$v\$($p[0])").Hash -ne $p[2]) { Remove-Item "$v\$($p[0])"; throw "Wrong file: $($p[0])" }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem; $z = [IO.Compression.ZipFile]::OpenRead("$v\modules.zip")
try { foreach ($n in 'IntelMSR.bin', 'AMDFamily17.bin') { [IO.Compression.ZipFileExtensions]::ExtractToFile(($z.Entries | Where-Object { $_.Name -eq $n } | Select-Object -First 1), "$v\$n", $true) } } finally { $z.Dispose() }
$vendor = 'PawnIO_setup.exe', 'IntelMSR.bin', 'AMDFamily17.bin' | ForEach-Object { "/res:build\vendor\$_,$_" }
$common = @('/nologo', '/optimize+', '/unsafe', '/codepage:65001', '/platform:x64', '/res:src\strings.txt,strings.txt', '/res:src\MainWindow.xaml,MainWindow.xaml', '/res:src\phone.html,phone.html', '/res:CHANGELOG.md,notes-en.md', '/res:CHANGELOG.tr.md,notes-tr.md', '/res:assets\mouse-base.png,mouse-base.png', '/res:assets\mouse-lit.png,mouse-lit.png', '/res:assets\mouse-wheel.png,mouse-wheel.png', '/win32manifest:src\app.manifest') + $vendor + $refs
& "$net\csc.exe" $common /target:winexe /win32icon:build\khub.ico /out:dist\Khub.exe 'src\*.cs'
if ($LASTEXITCODE) { throw 'Build failed' }
if (Test-Path tests\Tests.cs) {
    & "$net\csc.exe" $common /target:exe /main:Khub.Tests /out:build\KhubTests.exe 'src\*.cs' 'tests\*.cs'
    if ($LASTEXITCODE) { throw 'Test build failed' }
}
if (-not $NoSetup) {
    $iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
    if (-not $iscc) { throw 'Inno Setup 6 not found' }
    & $iscc /Qp setup.iss
    if ($LASTEXITCODE) { throw 'Installer build failed' }
}
# Checksums for the in-app updater; upload this file with every release
$sums = foreach ($f in 'Khub-Setup.exe', 'Khub.exe') { if (Test-Path "dist\$f") { (Get-FileHash "dist\$f").Hash.ToLower() + "  $f" } }
[IO.File]::WriteAllText("$PSScriptRoot\dist\SHA256SUMS.txt", ($sums -join "`n") + "`n")
Get-ChildItem dist | Select-Object Name, Length
