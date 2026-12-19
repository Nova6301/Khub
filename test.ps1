# Arka plan testleri: fareye, klavyeye ve ses cikisina dokunmaz, dusuk oncelikle calisir.
# -Full: fare/klavye ve ses testlerini de calistirir; bu sirada bilgisayari kullanmayin.
param([string]$Shots = "$PSScriptRoot\build\shots", [switch]$Full)
$exe = "$PSScriptRoot\build\KhubTests.exe"; $o = "$PSScriptRoot\build"
function Run($name, $arg) {
    $p = Start-Process $exe $arg -NoNewWindow -PassThru -RedirectStandardOutput "$o\$name.txt" -RedirectStandardError "$o\$name.err"
    $null = $p.Handle; try { $p.PriorityClass = 'BelowNormal' } catch {}; $p
}
$names = @('unit', 'shots', 'guard', 'multi'); $ps = @((Run 'unit' 'unit'), (Run 'shots' "shots `"$Shots`""), (Run 'guard' "guard `"$PSScriptRoot\dist\Khub.exe`""), (Run 'multi' 'multi'))
$ps | Wait-Process -Timeout 100
if ($Full) { foreach ($n in 'input', 'sound') { $p = Run $n $n; $p | Wait-Process -Timeout 60; $names += $n; $ps += $p } }
foreach ($n in $names) { "== $n"; Get-Content "$o\$n.txt", "$o\$n.err" -Encoding UTF8 }
$sum = ($ps | ForEach-Object { [Math]::Abs($_.ExitCode) } | Measure-Object -Sum).Sum
"Basarisiz: $sum"; exit $(if ($sum) { 1 } else { 0 })
