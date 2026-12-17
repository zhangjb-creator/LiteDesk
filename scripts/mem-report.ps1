# Print a summary of the long-term memory monitor samples (%APPDATA%\LiteDesk\memory\samples.csv).
param([int]$Tail = 10)
$dir = Join-Path $env:APPDATA 'LiteDesk\memory'
if ($env:LITEDESK_MEM_DIR) { $dir = $env:LITEDESK_MEM_DIR }
$csv = Join-Path $dir 'samples.csv'
$status = Join-Path $dir 'status.txt'
$alertLog = Join-Path $dir 'alerts.log'
$alertTxt = Join-Path $dir 'alert.txt'

Write-Host "=== LiteDesk memory monitor ==="
if (Test-Path $status) { Write-Host '-- status.txt --'; Get-Content $status | ForEach-Object { Write-Host $_ } } else { Write-Host "no status file yet: $status" }
if (Test-Path $alertTxt) { Write-Host '-- ACTIVE ALERT (alert.txt) --'; Get-Content $alertTxt | ForEach-Object { Write-Host $_ } }
if (-not (Test-Path $csv)) { Write-Host "no samples yet: $csv"; exit 0 }

$rows = @(Import-Csv -LiteralPath $csv)
$run = @($rows | Where-Object { $_.ws_mb -ne '' -and $_.state -ne 'notrunning' })
Write-Host ("-- samples: total={0} running={1} --" -f $rows.Count, $run.Count)
if ($run.Count -eq 0) { exit 0 }
function Stats([string]$col) {
    $vals = @($run | ForEach-Object { [double]$_.$col })
    $m = $vals | Measure-Object -Minimum -Maximum -Average
    return @{ min = [double]$m.Minimum; max = [double]$m.Maximum; avg = [double]$m.Average; last = $vals[$vals.Count - 1]; first = $vals[0] }
}
$ws = Stats 'ws_mb'; $pr = Stats 'priv_mb'
Write-Host ("first sample: {0}   last sample: {1}" -f $run[0].time, $run[$run.Count - 1].time)
Write-Host ("WS   MB: first={0:F1} min={1:F1} avg={2:F1} max={3:F1} last={4:F1}  drift(first->last)={5:+0.0;-0.0}" -f $ws.first, $ws.min, $ws.avg, $ws.max, $ws.last, ($ws.last - $ws.first))
Write-Host ("Priv MB: first={0:F1} min={1:F1} avg={2:F1} max={3:F1} last={4:F1}  drift(first->last)={5:+0.0;-0.0}" -f $pr.first, $pr.min, $pr.avg, $pr.max, $pr.last, ($pr.last - $pr.first))
$last = $run[$run.Count - 1]
Write-Host ("last: pid={0} uptime={1}h handles={2} gdi={3} user={4} threads={5} cpu={6}s peak_ws={7}MB flag={8}" -f $last.pid, $last.uptime_h, $last.handles, $last.gdi, $last.user, $last.threads, $last.cpu_s, $last.peak_ws_mb, $last.state)
if (Test-Path $alertLog) {
    $al = @(Get-Content $alertLog)
    Write-Host ("-- alerts.log ({0} lines, last {1}) --" -f $al.Count, [Math]::Min($Tail, $al.Count))
    $al | Select-Object -Last $Tail | ForEach-Object { Write-Host $_ }
} else { Write-Host '-- alerts.log: none --' }
Write-Host '-- recent samples --'
$run | Select-Object -Last ([Math]::Min($Tail, $run.Count)) | Format-Table time, pid, uptime_h, ws_mb, priv_mb, gdi, user, handles, threads, state -AutoSize | Out-String | Write-Host
