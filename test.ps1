# Birim testleri ve ekran goruntuleri ayni anda; fare/klavye testi zamanlamaya duyarli oldugu icin sonra tek basina
param([string]$Shots = "$PSScriptRoot\build\shots")
$exe = "$PSScriptRoot\build\KhubTests.exe"
$o = "$PSScriptRoot\build"
$a = Start-Process $exe 'unit' -NoNewWindow -PassThru -RedirectStandardOutput "$o\unit.txt" -RedirectStandardError "$o\unit.err"
$b = Start-Process $exe "shots `"$Shots`"" -NoNewWindow -PassThru -RedirectStandardOutput "$o\shots.txt" -RedirectStandardError "$o\shots.err"
$null = $a.Handle, $b.Handle
$a, $b | Wait-Process -Timeout 150
$c = Start-Process $exe 'input' -NoNewWindow -PassThru -RedirectStandardOutput "$o\input.txt" -RedirectStandardError "$o\input.err"
$null = $c.Handle
$c | Wait-Process -Timeout 60
foreach ($n in 'unit', 'shots', 'input') { "== $n"; Get-Content "$o\$n.txt", "$o\$n.err" -Encoding UTF8 }
$sum = [Math]::Abs($a.ExitCode) + [Math]::Abs($b.ExitCode) + [Math]::Abs($c.ExitCode)
"Basarisiz: $sum"
exit $(if ($sum) { 1 } else { 0 })
