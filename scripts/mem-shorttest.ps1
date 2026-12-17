# Short-term memory stress test: drives 120 rounds of theme switch / hover / collapse / context menu / tray menu / drag / add-remove,
# samples WS / private / handles / GDI / USER / managed heap, and checks that nothing keeps growing after GC.
param([int]$Cycles = 120)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$bin = Join-Path $root 'bin'
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
$appExe = Join-Path $bin 'LiteDesk.exe'
if (-not (Test-Path -LiteralPath $appExe)) { throw "build LiteDesk.exe first: $appExe" }
$stressExe = Join-Path $bin 'LiteDesk.MemStress.exe'
& $csc /nologo /codepage:65001 /target:exe /optimize+ "/out:$stressExe" "/r:$appExe" /r:System.Windows.Forms.dll /r:System.Drawing.dll (Join-Path $root 'tests\MemStress.cs')
if ($LASTEXITCODE -ne 0) { throw "compile MemStress failed (exit $LASTEXITCODE)" }
$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$outDir = Join-Path $env:TEMP "litedesk-shorttest-$stamp"
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$env:LITEDESK_DATA_DIR = Join-Path $outDir 'data'
$p = Start-Process -FilePath $stressExe -ArgumentList $Cycles, (Join-Path $outDir 'memstress.csv') -NoNewWindow -Wait -PassThru
$log = Join-Path $env:TEMP 'litedesk-memstress-log.txt'
if (Test-Path $log) { Get-Content $log | ForEach-Object { Write-Host $_ } }
Write-Host "short-test output dir: $outDir  exit=$($p.ExitCode)"
exit $p.ExitCode
