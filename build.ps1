$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$wpf = Join-Path (Split-Path $compiler) 'WPF'
Push-Location $PSScriptRoot
try {
    $desktop = @('WindowsBase.dll','PresentationCore.dll','PresentationFramework.dll','WindowsFormsIntegration.dll','UIAutomationClient.dll','UIAutomationTypes.dll') |
        ForEach-Object { '/r:' + (Join-Path $wpf $_) }
    & $compiler /nologo /optimize+ /platform:x64 /target:winexe /codepage:65001 /out:DjiMicVoice.exe /win32icon:assets\mic-helper.ico /resource:assets\mic-helper.ico,MicHelper.ico /resource:assets\mic-helper.png,MicHelper.png /resource:SettingsPanel.xaml,SettingsPanel.xaml /resource:LICENSE,LICENSE /resource:THIRD-PARTY-NOTICES.md,THIRD-PARTY-NOTICES.md /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll @desktop /resource:Strings.xml,Strings.xml UiLanguage.cs UiTheme.cs VersionInfo.cs Battery\DjiReceiver.cs Battery\DjiMicProtocol.cs Battery\BatteryReading.cs Battery\BatteryIcon.cs Battery\DjiDeviceController.cs RawHid.cs Shortcut.cs ShortcutRecorder.cs AudioEndpoint.cs DjiVolumeGuard.cs VolumeFlyout.cs AutoSendConfig.cs GestureRouter.cs AutoSendEngine.cs SettingsPanel.cs TrayMenu.cs VoiceToggle.cs
    if ($LASTEXITCODE) { throw "Voice tool compiler exit code $LASTEXITCODE" }
    & $compiler /nologo /optimize+ /platform:x64 /target:winexe /codepage:65001 /out:DjiMicProbe.exe /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll /resource:Strings.xml,Strings.xml UiLanguage.cs VersionInfo.cs RawHid.cs Probe.cs
    if ($LASTEXITCODE) { throw "C# compiler exit code $LASTEXITCODE" }
} finally {
    Pop-Location
}
