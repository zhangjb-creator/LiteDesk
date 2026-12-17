# Build LiteDesk.exe (C# 5 + WinForms, uses the built-in .NET Framework 4 csc.exe, no external deps)
param(
    [switch]$Run
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $root 'src'
$bin = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $bin | Out-Null

$csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $csc)) {
    $csc = Join-Path $env:SystemRoot 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $csc)) { throw "csc.exe of .NET Framework 4 not found" }

$files = Get-ChildItem -LiteralPath $src -Filter *.cs | ForEach-Object { $_.FullName }
$out = Join-Path $bin 'LiteDesk.exe'
& $csc /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 "/out:$out" `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll /r:System.Core.dll `
    $files
if ($LASTEXITCODE -ne 0) { throw "compile failed (exit $LASTEXITCODE)" }
Write-Host "OK -> $out"
if ($Run) { Start-Process -FilePath $out }
