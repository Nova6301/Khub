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
    $g = [Drawing.Graphics]::FromImage($b); $g.SmoothingMode = 'AntiAlias'; $g.ScaleTransform($s / 64, $s / 64)
    $p = New-Object Drawing.Drawing2D.GraphicsPath
    foreach ($a in @(2, 2, 180), @(34, 2, 270), @(34, 34, 0), @(2, 34, 90)) { $p.AddArc($a[0], $a[1], 28, 28, $a[2], 90) }
    $p.CloseFigure()
    $g.FillPath((New-Object Drawing.SolidBrush ([Drawing.Color]::FromArgb(110, 92, 240))), $p)
    $pen = New-Object Drawing.Pen ([Drawing.Color]::FromArgb(255, 255, 255)), 8
    $pen.StartCap = 'Round'; $pen.EndCap = 'Round'
    $g.DrawLine($pen, 21, 16, 21, 48); $g.DrawLine($pen, 44, 16, 24, 33); $g.DrawLine($pen, 29, 31, 44, 48)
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
$common = @('/nologo', '/optimize+', '/unsafe', '/codepage:65001', '/platform:x64', '/res:src\strings.txt,strings.txt', '/res:src\MainWindow.xaml,MainWindow.xaml', '/win32manifest:src\app.manifest') + $refs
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
