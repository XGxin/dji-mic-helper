$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path (Split-Path $compiler) 'WPF'
$batteryOut = Join-Path ([IO.Path]::GetTempPath()) ('DjiMicBatteryTests-' + [guid]::NewGuid().ToString('N') + '.exe')
$autoSendOut = Join-Path ([IO.Path]::GetTempPath()) ('DjiMicAutoSendTests-' + [guid]::NewGuid().ToString('N') + '.exe')
Push-Location (Split-Path $PSScriptRoot)
try {
    & $compiler /nologo /platform:x64 /codepage:65001 "/out:$batteryOut" /resource:Strings.xml,Strings.xml UiLanguage.cs Battery\DjiMicProtocol.cs Battery\DjiReceiver.cs Battery\BatteryReading.cs tests\BatteryTests.cs
    if ($LASTEXITCODE) { throw 'Failed to compile battery tests' }
    & $batteryOut
    if ($LASTEXITCODE) { throw 'Battery tests failed' }

    & $compiler /nologo /platform:x64 /codepage:65001 "/out:$autoSendOut" /r:System.Windows.Forms.dll ("/r:" + (Join-Path $wpf 'UIAutomationClient.dll')) ("/r:" + (Join-Path $wpf 'UIAutomationTypes.dll')) /resource:Strings.xml,Strings.xml UiLanguage.cs Shortcut.cs AutoSendConfig.cs GestureRouter.cs AutoSendEngine.cs tests\AutoSendTests.cs
    if ($LASTEXITCODE) { throw 'Failed to compile auto-send tests' }
    & $autoSendOut
    if ($LASTEXITCODE) { throw 'Auto-send tests failed' }
} finally {
    Pop-Location
    if (Test-Path -LiteralPath $batteryOut) { Remove-Item -LiteralPath $batteryOut }
    if (Test-Path -LiteralPath $autoSendOut) { Remove-Item -LiteralPath $autoSendOut }
}
