using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Forms.Integration;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using MicBattery;

[assembly: AssemblyTitle("DJI Mic Helper / DJI 麦克风助手")]
[assembly: AssemblyProduct("DJI Mic Helper / DJI 麦克风助手")]
[assembly: AssemblyDescription("DJI Mic transmitter battery, dictation shortcuts, and auto-send / 发射器电量、语音快捷键与自动发送")]

internal sealed class SettingsPanel : Window
{
    static readonly Dictionary<string,string> LightPalette = new Dictionary<string,string> {
        {"FrameBorder","#D7D3C8"}, {"Canvas","#F3F1EC"}, {"TopStrip","#FAF9F6"},
        {"Card","#FFFFFF"}, {"CardBorder","#E1DDD4"}, {"SubSurface","#F7F5F0"},
        {"PillTrack","#EAE7DF"}, {"Ink","#141413"}, {"Muted","#747066"},
        {"Line","#ECEAE3"}, {"PrimaryBg","#141413"}, {"PrimaryHover","#2C2B29"},
        {"PrimaryDown","#000000"}, {"PrimaryFg","#FFFFFF"}, {"Accent","#FF4D00"},
        {"AccentSoft","#FFF4EE"}, {"AccentBorder","#FF4D00"}, {"KeyFace","#FFFFFF"},
        {"KeyBorder","#141413"}, {"Hover","#EAE7DF"}, {"Offline","#B8B3A7"},
        {"ScrollThumb","#CCC7BC"}, {"ScrollThumbHover","#A6A094"}
    };

    static readonly Dictionary<string,string> DarkPalette = new Dictionary<string,string> {
        {"FrameBorder","#2C3038"}, {"Canvas","#101114"}, {"TopStrip","#16181D"},
        {"Card","#1A1D23"}, {"CardBorder","#2A2E37"}, {"SubSurface","#13151A"},
        {"PillTrack","#22262F"}, {"Ink","#F3F2EE"}, {"Muted","#8E94A0"},
        {"Line","#262A33"}, {"PrimaryBg","#F3F2EE"}, {"PrimaryHover","#FFFFFF"},
        {"PrimaryDown","#D8D6CE"}, {"PrimaryFg","#101114"}, {"Accent","#FF5A1F"},
        {"AccentSoft","#2B1B15"}, {"AccentBorder","#FF5A1F"}, {"KeyFace","#242832"},
        {"KeyBorder","#434957"}, {"Hover","#262A34"}, {"Offline","#4C525F"},
        {"ScrollThumb","#383E4A"}, {"ScrollThumbHover","#525969"}
    };

    readonly Border root;
    readonly WrapPanel caps;
    readonly TextBlock values, connection, counter, feedback, battery, autoSendBadge, themeToggleGlyph;
    readonly FrameworkElement feedbackPill;
    readonly Ellipse dot;
    readonly ListBox navigation;
    readonly FrameworkElement shortcutPage, autoSendPage, devicePage, generalPage, timingPanel, deviceControlsGrid;
    readonly RadioButton modeOffRadio, modeAfterRadio;
    readonly TextBox settleBox, maxWaitBox;
    readonly ComboBox appInputBox, newRuleShortcutBox;
    readonly StackPanel rulesHost;
    readonly TextBlock deviceIdentityText, deviceNoticeText, tx1Label, tx2Label, tx1VuText, tx2VuText;
    readonly TextBlock rxGainReadout, monGainReadout, ncReadout, plugFreeReadout;
    readonly FrameworkElement tx1MeterRow, tx2MeterRow, gainHintText, ncHintBanner, voiceToneCard;
    readonly ProgressBar tx1VuBar, tx2VuBar;
    readonly Ellipse ncLedDot;
    readonly RadioButton gainM12Radio, gainM6Radio, gain0Radio, gainP6Radio, gainP12Radio;
    readonly RadioButton ncOffRadio, ncBasicRadio, ncStrongRadio;
    readonly RadioButton toneStdRadio, toneRichRadio, toneBrightRadio;
    readonly RadioButton channelMonoRadio, channelStereoRadio;
    readonly CheckBox lowCutBox, clipLimiterBox, safetyTrackBox, micLedsBox, txAutoOffBox;
    readonly List<RunningAppInfo> cachedRunningApps = new List<RunningAppInfo>();
    internal readonly Button RecordButton, LogButton;
    internal readonly CheckBox StartupBox;
    internal readonly ComboBox LanguageBox, ThemeBox;
    internal event Action LeavingShortcutPage;
    internal event Action<AutoSendConfig> AutoSendConfigChanged;
    internal event Func<List<RunningAppInfo>> RequestRunningApps;
    internal event Action ThemeChanged;
    internal event Action<bool> DevicePageActiveChanged;
    internal event Action<string, ushort, ushort, byte> DeviceCommandRequested;
    AutoSendConfig currentConfig = new AutoSendConfig();
    DjiMicStatus lastDeviceStatus;
    bool exiting, syncingConfig, syncingTheme, syncingDevice, devicePageActive;

    internal SettingsPanel()
    {
        Width=720; Height=584; MinWidth=660; MinHeight=520;
        ResizeMode=ResizeMode.CanMinimize;
        WindowStartupLocation=WindowStartupLocation.CenterScreen;
        WindowChrome.SetWindowChrome(this,new WindowChrome {
            CaptionHeight=54, GlassFrameThickness=new Thickness(0), ResizeBorderThickness=new Thickness(0),
            CornerRadius=new CornerRadius(0), UseAeroCaptionButtons=false
        });
        var assembly=typeof(SettingsPanel).Assembly;
        using(var stream=assembly.GetManifestResourceStream("SettingsPanel.xaml"))
            root=(Border)XamlReader.Load(stream);
        Content=root;

        LanguageBox=(ComboBox)root.FindName("LanguageBox");
        LanguageBox.SelectedValuePath="Tag";
        LanguageBox.SelectedValue=UiLanguage.Preference;

        ThemeBox=(ComboBox)root.FindName("ThemeBox");
        ThemeBox.SelectedValuePath="Tag";
        syncingTheme=true;
        ThemeBox.SelectedValue=UiTheme.Preference;
        syncingTheme=false;

        caps=(WrapPanel)root.FindName("KeyCaps");
        values=(TextBlock)root.FindName("KeyValues");
        connection=(TextBlock)root.FindName("Connection");
        battery=(TextBlock)root.FindName("Battery");
        autoSendBadge=(TextBlock)root.FindName("AutoSendBadge");
        themeToggleGlyph=(TextBlock)root.FindName("ThemeToggleGlyph");
        counter=(TextBlock)root.FindName("Counter");
        feedback=(TextBlock)root.FindName("Feedback");
        feedbackPill=(FrameworkElement)root.FindName("FeedbackPill");
        dot=(Ellipse)root.FindName("StateDot");
        RecordButton=(Button)root.FindName("RecordButton");
        LogButton=(Button)root.FindName("LogButton");
        StartupBox=(CheckBox)root.FindName("StartupBox");
        navigation=(ListBox)root.FindName("Navigation");
        shortcutPage=(FrameworkElement)root.FindName("ShortcutPage");
        autoSendPage=(FrameworkElement)root.FindName("AutoSendPage");
        devicePage=(FrameworkElement)root.FindName("DevicePage");
        generalPage=(FrameworkElement)root.FindName("GeneralPage");
        timingPanel=(FrameworkElement)root.FindName("TimingPanel");
        deviceControlsGrid=(FrameworkElement)root.FindName("DeviceControlsGrid");

        deviceIdentityText=(TextBlock)root.FindName("DeviceIdentityText");
        deviceNoticeText=(TextBlock)root.FindName("DeviceNoticeText");
        tx1MeterRow=(FrameworkElement)root.FindName("Tx1MeterRow");
        tx2MeterRow=(FrameworkElement)root.FindName("Tx2MeterRow");
        tx1Label=(TextBlock)root.FindName("Tx1Label");
        tx2Label=(TextBlock)root.FindName("Tx2Label");
        tx1VuBar=(ProgressBar)root.FindName("Tx1VuBar");
        tx2VuBar=(ProgressBar)root.FindName("Tx2VuBar");
        tx1VuText=(TextBlock)root.FindName("Tx1VuText");
        tx2VuText=(TextBlock)root.FindName("Tx2VuText");

        rxGainReadout=(TextBlock)root.FindName("RxGainReadout");
        monGainReadout=(TextBlock)root.FindName("MonGainReadout");
        ncReadout=(TextBlock)root.FindName("NcReadout");
        plugFreeReadout=(TextBlock)root.FindName("PlugFreeReadout");
        gainHintText=(FrameworkElement)root.FindName("GainHintText");
        ncHintBanner=(FrameworkElement)root.FindName("NcHintBanner");
        voiceToneCard=(FrameworkElement)root.FindName("VoiceToneCard");
        ncLedDot=(Ellipse)root.FindName("NcLedDot");

        gainM12Radio=(RadioButton)root.FindName("GainM12Radio");
        gainM6Radio=(RadioButton)root.FindName("GainM6Radio");
        gain0Radio=(RadioButton)root.FindName("Gain0Radio");
        gainP6Radio=(RadioButton)root.FindName("GainP6Radio");
        gainP12Radio=(RadioButton)root.FindName("GainP12Radio");
        ncOffRadio=(RadioButton)root.FindName("NcOffRadio");
        ncBasicRadio=(RadioButton)root.FindName("NcBasicRadio");
        ncStrongRadio=(RadioButton)root.FindName("NcStrongRadio");
        toneStdRadio=(RadioButton)root.FindName("ToneStdRadio");
        toneRichRadio=(RadioButton)root.FindName("ToneRichRadio");
        toneBrightRadio=(RadioButton)root.FindName("ToneBrightRadio");
        channelMonoRadio=(RadioButton)root.FindName("ChannelMonoRadio");
        channelStereoRadio=(RadioButton)root.FindName("ChannelStereoRadio");
        lowCutBox=(CheckBox)root.FindName("LowCutBox");
        clipLimiterBox=(CheckBox)root.FindName("ClipLimiterBox");
        safetyTrackBox=(CheckBox)root.FindName("SafetyTrackBox");
        micLedsBox=(CheckBox)root.FindName("MicLedsBox");
        txAutoOffBox=(CheckBox)root.FindName("TxAutoOffBox");

        modeOffRadio=(RadioButton)root.FindName("ModeOffRadio");
        modeAfterRadio=(RadioButton)root.FindName("ModeAfterRadio");
        settleBox=(TextBox)root.FindName("SettleBox");
        maxWaitBox=(TextBox)root.FindName("MaxWaitBox");
        appInputBox=(ComboBox)root.FindName("AppInputBox");
        newRuleShortcutBox=(ComboBox)root.FindName("NewRuleShortcutBox");
        rulesHost=(StackPanel)root.FindName("RulesHost");

        foreach(string preset in AutoSendConfig.ShortcutPresets)
            newRuleShortcutBox.Items.Add(preset);
        newRuleShortcutBox.Text="Enter";

        ApplyLanguage();

        navigation.SelectionChanged+=delegate {
            int idx=navigation.SelectedIndex;
            if(idx!=0 && LeavingShortcutPage!=null) LeavingShortcutPage();
            shortcutPage.Visibility=idx==0 ? Visibility.Visible : Visibility.Collapsed;
            autoSendPage.Visibility=idx==1 ? Visibility.Visible : Visibility.Collapsed;
            devicePage.Visibility=idx==2 ? Visibility.Visible : Visibility.Collapsed;
            generalPage.Visibility=idx==3 ? Visibility.Visible : Visibility.Collapsed;
            if(idx==1) RefreshRunningApps();
            UpdateDeviceStreamState();
        };

        IsVisibleChanged+=delegate { UpdateDeviceStreamState(); };

        // Device control handlers
        gainM12Radio.Checked+=delegate { SendDeviceCmd("rx-gain", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdRxGain, unchecked((byte)(sbyte)-12)); };
        gainM6Radio.Checked+=delegate { SendDeviceCmd("rx-gain", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdRxGain, unchecked((byte)(sbyte)-6)); };
        gain0Radio.Checked+=delegate { SendDeviceCmd("rx-gain", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdRxGain, 0); };
        gainP6Radio.Checked+=delegate { SendDeviceCmd("rx-gain", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdRxGain, 6); };
        gainP12Radio.Checked+=delegate { SendDeviceCmd("rx-gain", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdRxGain, 12); };

        ((Button)root.FindName("MonDownButton")).Click+=delegate { StepMonitorGain(-1); };
        ((Button)root.FindName("MonUpButton")).Click+=delegate { StepMonitorGain(1); };
        ((Button)root.FindName("MonZeroButton")).Click+=delegate {
            SendDeviceCmd("mon-gain", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdMonitorGain, 0);
        };

        ncOffRadio.Checked+=delegate { SendDeviceCmd("nc-power", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdNcEnabled, 0x00); };
        ncBasicRadio.Checked+=delegate {
            SendDeviceCmd("nc-mode", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdNcMode, 0x00);
            SendDeviceCmd("nc-power", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdNcEnabled, 0x01);
        };
        ncStrongRadio.Checked+=delegate {
            SendDeviceCmd("nc-mode", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdNcMode, 0x01);
            SendDeviceCmd("nc-power", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdNcEnabled, 0x01);
        };

        toneStdRadio.Checked+=delegate { SendDeviceCmd("voice-tone", DjiMicProtocol.TargetTx1, DjiMicProtocol.CmdVoiceTone, 0x00); };
        toneRichRadio.Checked+=delegate { SendDeviceCmd("voice-tone", DjiMicProtocol.TargetTx1, DjiMicProtocol.CmdVoiceTone, 0x01); };
        toneBrightRadio.Checked+=delegate { SendDeviceCmd("voice-tone", DjiMicProtocol.TargetTx1, DjiMicProtocol.CmdVoiceTone, 0x02); };

        lowCutBox.Click+=delegate { SendDeviceCmd("low-cut", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdLowCut, lowCutBox.IsChecked==true ? (byte)1 : (byte)0); };
        clipLimiterBox.Click+=delegate { SendDeviceCmd("clip-limiter", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdClipLimiter, clipLimiterBox.IsChecked==true ? (byte)1 : (byte)0); };
        channelMonoRadio.Checked+=delegate { SendDeviceCmd("stereo", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdStereo, 0x00); };
        channelStereoRadio.Checked+=delegate { SendDeviceCmd("stereo", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdStereo, 0x02); };
        safetyTrackBox.Click+=delegate { SendDeviceCmd("safety-track", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdSafetyTrack, safetyTrackBox.IsChecked==true ? (byte)1 : (byte)0); };
        micLedsBox.Click+=delegate { SendDeviceCmd("mic-leds", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdMicLeds, micLedsBox.IsChecked==true ? (byte)0x00 : (byte)0x02); };
        txAutoOffBox.Click+=delegate { SendDeviceCmd("tx-auto-off", DjiMicProtocol.TargetTxBroadcast, DjiMicProtocol.CmdAutoOff, txAutoOffBox.IsChecked==true ? (byte)1 : (byte)0); };

        ((Button)root.FindName("ThemeToggleButton")).Click+=delegate {
            try { UiTheme.ToggleLightDark(); } catch { }
            SyncThemeSelection();
            ApplyColors();
            if(ThemeChanged!=null) ThemeChanged();
        };

        ThemeBox.SelectionChanged+=delegate(object sender, SelectionChangedEventArgs args) {
            if(syncingTheme || args.AddedItems.Count==0) return;
            var item=(ComboBoxItem)args.AddedItems[0];
            var choice=item.Tag as string;
            if(choice==null || choice==UiTheme.Preference) return;
            try { UiTheme.Save(choice); } catch { }
            ApplyColors();
            if(ThemeChanged!=null) ThemeChanged();
        };

        modeOffRadio.Checked+=delegate { OnModeSelected(AutoSendMode.Off); };
        modeAfterRadio.Checked+=delegate { OnModeSelected(AutoSendMode.AfterDictation); };

        ((Button)root.FindName("ApplyTimingButton")).Click+=delegate { ApplyTimingInputs(); };
        ((Button)root.FindName("RefreshAppsButton")).Click+=delegate { RefreshRunningApps(); };
        ((Button)root.FindName("AddRuleButton")).Click+=delegate { AddRuleFromInput(); };
        ((Button)root.FindName("ResetRulesButton")).Click+=delegate {
            currentConfig.Rules=AutoSendConfig.DefaultRules();
            RebuildRulesList();
            NotifyConfigChanged();
        };

        ((Button)root.FindName("CloseButton")).Click+=delegate { Close(); };
        ((Button)root.FindName("MinimizeButton")).Click+=delegate { WindowState=WindowState.Minimized; };

        using(var stream=assembly.GetManifestResourceStream("MicHelper.png"))
            Icon=BitmapFrame.Create(stream,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);

        ApplyColors();
        SystemParameters.StaticPropertyChanged+=SystemChanged;
        ElementHost.EnableModelessKeyboardInterop(this);
    }

    void SyncThemeSelection()
    {
        syncingTheme=true;
        try { ThemeBox.SelectedValue=UiTheme.Preference; }
        finally { syncingTheme=false; }
    }

    internal void ApplyLanguage()
    {
        Title=UiLanguage.Get("WindowTitle");
        foreach(string key in UiLanguage.Keys)
            root.Resources["L."+key]=UiLanguage.Get(key);
        UpdateAutoSendBadge();
        RebuildRulesList();
        if(lastDeviceStatus!=null) UpdateDeviceStatus(lastDeviceStatus);
    }

    void UpdateDeviceStreamState()
    {
        bool shouldStream=IsVisible && navigation.SelectedIndex==2 && !exiting;
        if(shouldStream==devicePageActive) return;
        devicePageActive=shouldStream;
        if(DevicePageActiveChanged!=null) DevicePageActiveChanged(shouldStream);
    }

    void SendDeviceCmd(string key, ushort target, ushort cmd, byte value)
    {
        if(syncingDevice) return;
        if(DeviceCommandRequested!=null) DeviceCommandRequested(key, target, cmd, value);
    }

    void StepMonitorGain(int delta)
    {
        if(lastDeviceStatus==null) return;
        int next=AutoSendConfig.Clamp(lastDeviceStatus.MonitorGainDb+delta, -12, 12);
        if(next==lastDeviceStatus.MonitorGainDb) return;
        SendDeviceCmd("mon-gain", DjiMicProtocol.TargetRx, DjiMicProtocol.CmdMonitorGain, unchecked((byte)(sbyte)next));
    }

    static string FormatDb(int db)
    {
        return (db>0 ? "+" : "") + db.ToString(CultureInfo.InvariantCulture) + " dB";
    }

    internal void SetDeviceStreamNotice(string message)
    {
        deviceNoticeText.Text=message ?? "";
        deviceNoticeText.Visibility=String.IsNullOrEmpty(message) ? Visibility.Collapsed : Visibility.Visible;
        if(lastDeviceStatus==null) deviceControlsGrid.IsEnabled=false;
    }

    internal void MarkDeviceCommandRejected(string settingKey)
    {
        if(settingKey=="nc-power" || settingKey=="nc-mode")
            ncHintBanner.Visibility=Visibility.Visible;
        else if(settingKey=="rx-gain")
            gainHintText.Visibility=Visibility.Visible;
        if(lastDeviceStatus!=null) UpdateDeviceStatus(lastDeviceStatus);
    }

    internal void UpdateDeviceLevels(int?[] levels)
    {
        if(levels==null || levels.Length<2) return;
        if(levels[0].HasValue)
        {
            int v=AutoSendConfig.Clamp(levels[0].Value, 0, 100);
            tx1VuBar.Value=v;
            tx1VuText.Text=v.ToString(CultureInfo.InvariantCulture);
        }
        if(levels[1].HasValue)
        {
            int v=AutoSendConfig.Clamp(levels[1].Value, 0, 100);
            tx2VuBar.Value=v;
            tx2VuText.Text=v.ToString(CultureInfo.InvariantCulture);
        }
    }

    internal void UpdateDeviceStatus(DjiMicStatus status)
    {
        lastDeviceStatus=status;
        if(status==null)
        {
            deviceControlsGrid.IsEnabled=false;
            tx1MeterRow.Visibility=Visibility.Collapsed;
            tx2MeterRow.Visibility=Visibility.Collapsed;
            deviceNoticeText.Text=UiLanguage.Get("DeviceOffline");
            deviceNoticeText.Visibility=Visibility.Visible;
            return;
        }

        syncingDevice=true;
        try
        {
            deviceControlsGrid.IsEnabled=true;
            deviceNoticeText.Visibility=status.ConnectedTxCount==0 ? Visibility.Visible : Visibility.Collapsed;
            if(status.ConnectedTxCount==0) deviceNoticeText.Text=UiLanguage.Get("WaitingTx");

            string idLine=String.IsNullOrEmpty(status.RxProductName) ? "DJI Mic" : status.RxProductName;
            if(!String.IsNullOrEmpty(status.RxFirmware)) idLine+=" · FW "+status.RxFirmware;
            deviceIdentityText.Text=idLine;

            // Mobile receiver variant ("DJI Mic Mini 2" RX name) has physical O/L/H NC switch.
            if(String.Equals(status.RxProductName, "DJI Mic Mini 2", StringComparison.OrdinalIgnoreCase))
                ncHintBanner.Visibility=Visibility.Visible;

            var tx1=status.Slots!=null && status.Slots.Length>0 ? status.Slots[0] : null;
            var tx2=status.Slots!=null && status.Slots.Length>1 ? status.Slots[1] : null;

            tx1MeterRow.Visibility=tx1!=null ? Visibility.Visible : Visibility.Collapsed;
            if(tx1!=null)
            {
                string pct=tx1.EstimatedPercent.HasValue ? UiLanguage.Format("Estimate", 1, tx1.EstimatedPercent.Value) : UiLanguage.Format("UnknownBattery", 1);
                if(tx1.Charging) pct+=UiLanguage.Get("Charging");
                tx1Label.Text=pct;
            }
            tx2MeterRow.Visibility=tx2!=null ? Visibility.Visible : Visibility.Collapsed;
            if(tx2!=null)
            {
                string pct=tx2.EstimatedPercent.HasValue ? UiLanguage.Format("Estimate", 2, tx2.EstimatedPercent.Value) : UiLanguage.Format("UnknownBattery", 2);
                if(tx2.Charging) pct+=UiLanguage.Get("Charging");
                tx2Label.Text=pct;
            }
            if(status.AudioLevels!=null) UpdateDeviceLevels(status.AudioLevels);

            rxGainReadout.Text=FormatDb(status.RxGainDb);
            gainM12Radio.IsChecked=status.RxGainDb<=-12;
            gainM6Radio.IsChecked=status.RxGainDb>-12 && status.RxGainDb<=-3;
            gain0Radio.IsChecked=status.RxGainDb>-3 && status.RxGainDb<3;
            gainP6Radio.IsChecked=status.RxGainDb>=3 && status.RxGainDb<9;
            gainP12Radio.IsChecked=status.RxGainDb>=9;

            monGainReadout.Text=FormatDb(status.MonitorGainDb);

            bool ncOn=status.NoiseCancelEnabled;
            bool ncStrong=status.StrongNoiseCancel;
            ncOffRadio.IsChecked=!ncOn;
            ncBasicRadio.IsChecked=ncOn && !ncStrong;
            ncStrongRadio.IsChecked=ncOn && ncStrong;
            ncLedDot.SetResourceReference(Shape.FillProperty, ncOn ? "Accent" : "Offline");
            ncReadout.Text=!ncOn ? UiLanguage.Get("NcShortOff")
                : (ncStrong ? UiLanguage.Get("NcShortStrong") : UiLanguage.Get("NcShortBasic"));

            voiceToneCard.IsEnabled=tx1!=null;
            if(tx1!=null)
            {
                toneStdRadio.IsChecked=tx1.VoiceTone==0;
                toneRichRadio.IsChecked=tx1.VoiceTone==1;
                toneBrightRadio.IsChecked=tx1.VoiceTone==2;
            }

            bool hasTx=status.ConnectedTxCount>0;
            lowCutBox.IsEnabled=hasTx;
            if(status.LowCut.HasValue) lowCutBox.IsChecked=status.LowCut.Value;
            clipLimiterBox.IsChecked=status.ClipLimiter;
            channelMonoRadio.IsChecked=!status.Stereo;
            channelStereoRadio.IsChecked=status.Stereo;
            safetyTrackBox.IsChecked=status.SafetyTrack;
            micLedsBox.IsEnabled=hasTx;
            if(status.MicLedsOn.HasValue) micLedsBox.IsChecked=status.MicLedsOn.Value;
            txAutoOffBox.IsEnabled=hasTx;
            if(status.TxAutoOff.HasValue) txAutoOffBox.IsChecked=status.TxAutoOff.Value;
            plugFreeReadout.Text=status.PlugFreeSpeaker ? UiLanguage.Get("StateOn") : UiLanguage.Get("StateOff");
        }
        finally { syncingDevice=false; }
    }

    internal void LoadAutoSendConfig(AutoSendConfig config)
    {
        currentConfig=config;
        syncingConfig=true;
        try
        {
            modeOffRadio.IsChecked=config.Mode==AutoSendMode.Off;
            modeAfterRadio.IsChecked=config.Mode==AutoSendMode.AfterDictation;
            timingPanel.Visibility=config.Mode==AutoSendMode.Off ? Visibility.Collapsed : Visibility.Visible;
            settleBox.Text=config.TextSettleMs.ToString(CultureInfo.InvariantCulture);
            maxWaitBox.Text=config.MaxWaitMs.ToString(CultureInfo.InvariantCulture);
            UpdateAutoSendBadge();
            RebuildRulesList();
        }
        finally { syncingConfig=false; }
    }

    void UpdateAutoSendBadge()
    {
        if(autoSendBadge==null) return;
        autoSendBadge.Text=currentConfig.Mode==AutoSendMode.Off
            ? UiLanguage.Get("AutoSendBadgeOff")
            : UiLanguage.Get("AutoSendBadgeAfter");
    }

    void OnModeSelected(AutoSendMode mode)
    {
        if(syncingConfig) return;
        currentConfig.Mode=mode;
        timingPanel.Visibility=mode==AutoSendMode.Off ? Visibility.Collapsed : Visibility.Visible;
        UpdateAutoSendBadge();
        NotifyConfigChanged();
    }

    void ApplyTimingInputs()
    {
        int settle, maxWait;
        if(!Int32.TryParse(settleBox.Text.Trim(), out settle) ||
           !Int32.TryParse(maxWaitBox.Text.Trim(), out maxWait))
        {
            SetFeedback(UiLanguage.Get("TimingInvalid"));
            return;
        }
        currentConfig.TextSettleMs=AutoSendConfig.Clamp(settle, AutoSendConfig.MinTextSettleMs, AutoSendConfig.MaxTextSettleMs);
        currentConfig.MaxWaitMs=AutoSendConfig.Clamp(maxWait, AutoSendConfig.MinMaxWaitMs, AutoSendConfig.MaxMaxWaitMs);
        settleBox.Text=currentConfig.TextSettleMs.ToString(CultureInfo.InvariantCulture);
        maxWaitBox.Text=currentConfig.MaxWaitMs.ToString(CultureInfo.InvariantCulture);
        NotifyConfigChanged();
        SetFeedback(UiLanguage.Get("TimingSaved"));
    }

    void RefreshRunningApps()
    {
        if(RequestRunningApps==null) return;
        string existingText=appInputBox.Text;
        cachedRunningApps.Clear();
        appInputBox.Items.Clear();
        try
        {
            var apps=RequestRunningApps();
            if(apps!=null)
            {
                for(int i=0;i<apps.Count;i++)
                {
                    cachedRunningApps.Add(apps[i]);
                    appInputBox.Items.Add(apps[i].DisplayLabel);
                }
            }
        }
        catch { }
        appInputBox.Text=existingText;
    }

    void AddRuleFromInput()
    {
        string rawApp=(appInputBox.Text ?? "").Trim();
        int paren=rawApp.IndexOf("  (", StringComparison.Ordinal);
        if(paren>0) rawApp=rawApp.Substring(0, paren).Trim();

        string proc=AutoSendConfig.NormalizeProcessName(rawApp);
        string shortcutText=(newRuleShortcutBox.Text ?? "").Trim();
        if(proc.Length==0 || shortcutText.Length==0)
        {
            SetFeedback(UiLanguage.Get("RuleInvalid"));
            return;
        }
        try { Shortcut.Parse(shortcutText); }
        catch(FormatException)
        {
            SetFeedback(UiLanguage.Get("RuleInvalid"));
            return;
        }

        currentConfig.UpsertRule(proc, shortcutText, true);
        appInputBox.Text="";
        RebuildRulesList();
        NotifyConfigChanged();
        SetFeedback(UiLanguage.Format("RuleAdded", proc, shortcutText));
    }

    void RebuildRulesList()
    {
        if(rulesHost==null) return;
        rulesHost.Children.Clear();
        if(currentConfig.Rules.Count==0)
        {
            var empty=new TextBlock {
                Text=UiLanguage.Get("NoRules"),
                FontSize=12,
                Margin=new Thickness(8,10,8,10),
                TextWrapping=TextWrapping.Wrap
            };
            empty.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
            rulesHost.Children.Add(empty);
            return;
        }

        var squareStyle=(Style)root.Resources["SquareCheck"];
        for(int i=0;i<currentConfig.Rules.Count;i++)
        {
            AppSendRule rule=currentConfig.Rules[i];
            var rowBorder=new Border {
                Padding=new Thickness(7,5,4,5),
                BorderThickness=i==0 ? new Thickness(0) : new Thickness(0,1,0,0)
            };
            rowBorder.SetResourceReference(Border.BorderBrushProperty,"Line");

            var grid=new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=new GridLength(136) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width=GridLength.Auto });

            var cb=new CheckBox {
                IsChecked=rule.Enabled,
                Style=squareStyle,
                Margin=new Thickness(1,0,9,0)
            };
            var procLabel=new TextBlock {
                Text=rule.ProcessName,
                VerticalAlignment=VerticalAlignment.Center,
                FontWeight=FontWeights.SemiBold,
                FontSize=12.5,
                TextTrimming=TextTrimming.CharacterEllipsis,
                Opacity=rule.Enabled ? 1.0 : 0.45
            };
            cb.Checked+=delegate { rule.Enabled=true; procLabel.Opacity=1.0; NotifyConfigChanged(); };
            cb.Unchecked+=delegate { rule.Enabled=false; procLabel.Opacity=0.45; NotifyConfigChanged(); };
            Grid.SetColumn(cb, 0);
            grid.Children.Add(cb);

            Grid.SetColumn(procLabel, 1);
            grid.Children.Add(procLabel);

            var keyBox=new ComboBox {
                IsEditable=true,
                Height=26,
                FontFamily=new FontFamily("Consolas, Segoe UI"),
                FontSize=11.5,
                Margin=new Thickness(6,0,4,0),
                VerticalAlignment=VerticalAlignment.Center
            };
            foreach(string preset in AutoSendConfig.ShortcutPresets)
                keyBox.Items.Add(preset);
            keyBox.Text=rule.ShortcutText;
            keyBox.SelectionChanged+=delegate {
                if(keyBox.SelectedItem==null) return;
                string selected=Convert.ToString(keyBox.SelectedItem);
                if(selected!=rule.ShortcutText)
                {
                    rule.ShortcutText=selected;
                    NotifyConfigChanged();
                }
            };
            keyBox.LostFocus+=delegate {
                string edited=(keyBox.Text ?? "").Trim();
                if(edited==rule.ShortcutText) return;
                try
                {
                    Shortcut.Parse(edited);
                    rule.ShortcutText=edited;
                    NotifyConfigChanged();
                }
                catch(FormatException)
                {
                    keyBox.Text=rule.ShortcutText;
                    SetFeedback(UiLanguage.Get("RuleInvalid"));
                }
            };
            Grid.SetColumn(keyBox, 2);
            grid.Children.Add(keyBox);

            var del=new Button {
                Content="×",
                Width=24, Height=24,
                FontSize=14,
                Padding=new Thickness(0),
                Background=Brushes.Transparent,
                BorderThickness=new Thickness(0),
                Cursor=System.Windows.Input.Cursors.Hand,
                VerticalAlignment=VerticalAlignment.Center
            };
            del.SetResourceReference(Button.ForegroundProperty,"Muted");
            del.Click+=delegate {
                string removed=rule.ProcessName;
                currentConfig.RemoveRule(removed);
                RebuildRulesList();
                NotifyConfigChanged();
                SetFeedback(UiLanguage.Format("RuleRemoved", removed));
            };
            Grid.SetColumn(del, 3);
            grid.Children.Add(del);

            rowBorder.Child=grid;
            rulesHost.Children.Add(rowBorder);
        }
    }

    void NotifyConfigChanged()
    {
        if(AutoSendConfigChanged!=null) AutoSendConfigChanged(currentConfig);
    }

    void SystemChanged(object sender,PropertyChangedEventArgs e)
    {
        if(e.PropertyName=="HighContrast")
            Dispatcher.BeginInvoke(new Action(delegate { if(!exiting) ApplyColors(); }));
    }

    static SolidColorBrush BrushFromHex(string hex)
    {
        var b=(SolidColorBrush)new BrushConverter().ConvertFromString(hex);
        b.Freeze();
        return b;
    }

    internal void ApplyColors()
    {
        var source=UiTheme.IsDark ? DarkPalette : LightPalette;
        foreach(var entry in source)
        {
            object brush=BrushFromHex(entry.Value);
            if(SystemParameters.HighContrast)
            {
                switch(entry.Key)
                {
                    case "Canvas": case "TopStrip": case "Card": case "SubSurface": case "KeyFace": case "AccentSoft":
                        brush=SystemColors.WindowBrush; break;
                    case "PrimaryFg":
                        brush=SystemColors.HighlightTextBrush; break;
                    case "PrimaryBg": case "PrimaryHover": case "PrimaryDown": case "Accent": case "AccentBorder":
                        brush=SystemColors.HighlightBrush; break;
                    case "Hover": case "PillTrack":
                        brush=SystemColors.ControlBrush; break;
                    default:
                        brush=SystemColors.WindowTextBrush; break;
                }
            }
            root.Resources[entry.Key]=brush;
        }
        Background=(Brush)root.Resources["Canvas"];
        if(themeToggleGlyph!=null)
            themeToggleGlyph.Text=UiTheme.IsDark ? "☀" : "☾";
    }

    internal IntPtr WindowHandle { get { return new WindowInteropHelper(this).Handle; } }

    internal void Open()
    {
        if(!IsVisible) Show();
        if(WindowState==WindowState.Minimized) WindowState=WindowState.Normal;
        Activate();
    }

    internal void OpenShortcuts()
    {
        navigation.SelectedIndex=0;
        Open();
    }

    internal void OpenAutoSend()
    {
        navigation.SelectedIndex=1;
        Open();
    }

    internal void OpenDevice()
    {
        navigation.SelectedIndex=2;
        Open();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if(!exiting) { e.Cancel=true; Hide(); }
        base.OnClosing(e);
    }

    internal void Shutdown()
    {
        exiting=true;
        SystemParameters.StaticPropertyChanged-=SystemChanged;
        Close();
    }

    internal void SetFeedback(string text)
    {
        feedback.Text=text ?? "";
        feedbackPill.Visibility=String.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    internal void SetStatus(string state,bool online,int taps,int autoSent)
    {
        connection.Text=state;
        dot.SetResourceReference(Shape.FillProperty,online ? "Accent" : "Offline");
        counter.Text=autoSent>0
            ? UiLanguage.Format("AutoSendCount",taps,autoSent)
            : UiLanguage.Format("SentCount",taps);
    }

    internal void SetBattery(string text)
    {
        string compact=String.IsNullOrEmpty(text) ? "" : text.Replace(Environment.NewLine," · ");
        battery.Text=compact;
        battery.Visibility=String.IsNullOrEmpty(compact) ? Visibility.Collapsed : Visibility.Visible;
    }

    static string KeyLabel(string key)
    {
        switch(key) {
            case "LCtrl": case "LShift": case "LAlt": case "LWin":
                return UiLanguage.Format("LeftKey",key.Substring(1));
            case "RCtrl": case "RShift": case "RAlt": case "RWin":
                return UiLanguage.Format("RightKey",key.Substring(1));
            default: return key;
        }
    }

    internal void SetKeys(string name,string keyValues)
    {
        caps.Children.Clear();
        foreach(string key in name.Split(new string[]{" + "},StringSplitOptions.None))
        {
            if(caps.Children.Count!=0)
            {
                var plus=new TextBlock {Text="+",Margin=new Thickness(4,0,8,0),VerticalAlignment=VerticalAlignment.Center,FontFamily=new FontFamily("Consolas"),FontWeight=FontWeights.Bold};
                plus.SetResourceReference(TextBlock.ForegroundProperty,"Muted");
                caps.Children.Add(plus);
            }
            var label=new TextBlock {Text=KeyLabel(key),FontSize=14,FontWeight=FontWeights.Bold,TextWrapping=TextWrapping.Wrap};
            var cap=new Border {
                Child=label,
                CornerRadius=new CornerRadius(7),
                BorderThickness=new Thickness(1.2,1.2,1.2,3),
                Margin=new Thickness(0,2,4,2),
                Padding=new Thickness(13,6,13,6)
            };
            cap.SetResourceReference(Border.BackgroundProperty,"KeyFace");
            cap.SetResourceReference(Border.BorderBrushProperty,"KeyBorder");
            caps.Children.Add(cap);
        }
        values.Text=String.IsNullOrEmpty(keyValues) ? "" : UiLanguage.Format("KeyValues",keyValues);
        values.Visibility=values.Text.Length==0 ? Visibility.Collapsed : Visibility.Visible;
    }
}
