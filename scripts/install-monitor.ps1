# Build LiteDesk.MemMonitor.exe and register the long-term memory monitor scheduled task (every 5 minutes, current user, logged-on only).
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null
$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) { $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path -LiteralPath $csc)) { throw 'csc.exe ( .NET Framework 4 ) not found' }

$exe = Join-Path $bin 'LiteDesk.MemMonitor.exe'
$src = Join-Path $root 'tools\MemMonitor.cs'
& $csc /nologo /codepage:65001 /target:winexe /optimize+ "/out:$exe" $src
if ($LASTEXITCODE -ne 0) { throw "compile MemMonitor failed (exit $LASTEXITCODE)" }
if (-not (Test-Path -LiteralPath $exe)) { throw "monitor exe not found: $exe" }

# run one sample right now
& $exe
Start-Sleep -Milliseconds 1200

$task = 'LiteDeskMemMonitor'
$tr = '"' + $exe + '"'
schtasks /Create /F /TN $task /SC MINUTE /MO 5 /TR $tr /RL LIMITED | Out-Null
if ($LASTEXITCODE -ne 0) { throw "schtasks /Create failed (exit $LASTEXITCODE)" }
Write-Host "Task $task registered: every 5 minutes, action = $exe"
schtasks /Query /TN $task /FO LIST | Select-String 'TaskName|Status|Schedule Type|Repeat|Next Run|Task To Run|Logon Mode'
$memDir = Join-Path $env:APPDATA 'LiteDesk\memory'
Write-Host "Samples: $(Join-Path $memDir 'samples.csv')"
if (Test-Path (Join-Path $memDir 'status.txt')) { Get-Content (Join-Path $memDir 'status.txt') }
