# Background tests: they leave the mouse, keyboard and default sound output alone and run at low priority.
# -Full also runs the mouse/keyboard and sound tests; do not use the PC meanwhile.
param([string]$Shots = "$PSScriptRoot\build\shots", [switch]$Full)
$exe = "$PSScriptRoot\build\KhubTests.exe"; $o = "$PSScriptRoot\build"
function Run($name, $arg) {
    $p = Start-Process $exe $arg -NoNewWindow -PassThru -RedirectStandardOutput "$o\$name.txt" -RedirectStandardError "$o\$name.err"
    $null = $p.Handle; try { $p.PriorityClass = 'BelowNormal' } catch {}; $p
}
$names = @('unit', 'shots', 'guard', 'multi', 'load'); $ps = @((Run 'unit' 'unit'), (Run 'shots' "shots `"$Shots`""), (Run 'guard' "guard `"$PSScriptRoot\dist\Khub.exe`""), (Run 'multi' 'multi'), (Run 'load' 'load'))
$ps | Wait-Process -Timeout 160 -ErrorAction SilentlyContinue
if ($Full) { foreach ($n in 'input', 'sound') { $p = Run $n $n; $p | Wait-Process -Timeout 60; $names += $n; $ps += $p } }
foreach ($n in $names) { "== $n"; Get-Content "$o\$n.txt", "$o\$n.err" -Encoding UTF8 }
$sum = ($ps | ForEach-Object { if ($_.HasExited) { [Math]::Abs($_.ExitCode) } else { "Not finished: $($_.Id)" | Out-Host; $_.Kill(); 1 } } | Measure-Object -Sum).Sum
"Failed:$sum"; exit $(if ($sum) { 1 } else { 0 })
