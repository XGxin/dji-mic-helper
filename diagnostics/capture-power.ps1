param([switch]$Baseline, [switch]$PairControl)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$session = Join-Path $root ('captures\power-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
$null = New-Item -ItemType Directory -Path $session -Force
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$exe = Join-Path $session 'PowerButtonCapture.exe'
Push-Location $root
try {
    & $compiler /nologo /codepage:65001 /platform:x64 /target:winexe "/out:$exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll RawHid.cs Battery\DjiReceiver.cs Battery\DjiMicProtocol.cs diagnostics\PowerButtonCapture.cs
    if ($LASTEXITCODE) { throw 'Capture tool compilation failed' }
    $trace = Join-Path $session 'capture.tsv'
    $argsList = @('"' + $trace + '"')
    if ($Baseline) { $argsList += '--baseline' }
    if ($PairControl) { $argsList += '--pair-control' }
    $child = Start-Process -FilePath $exe -ArgumentList $argsList -PassThru -Wait
    Write-Output $trace
    if ($child.ExitCode) { throw 'Incomplete capture; check the trace for details' }
} finally {
    Pop-Location
}
