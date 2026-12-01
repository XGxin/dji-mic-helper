$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$output = Join-Path ([IO.Path]::GetTempPath()) ('DjiMicBatteryTests-' + [guid]::NewGuid().ToString('N') + '.exe')
Push-Location (Split-Path $PSScriptRoot)
try {
    & $compiler /nologo /platform:x64 /codepage:65001 "/out:$output" /resource:Strings.xml,Strings.xml UiLanguage.cs Battery\DjiMicProtocol.cs Battery\DjiReceiver.cs Battery\BatteryReading.cs tests\BatteryTests.cs
    if ($LASTEXITCODE) { throw 'Failed to compile battery tests' }
    & $output
    if ($LASTEXITCODE) { throw 'Battery tests failed' }
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $output) { Remove-Item -LiteralPath $output }
}
