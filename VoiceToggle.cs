using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;
using MicBattery;

internal sealed class VoiceToggle : Form
{
    const string DefaultKeys = "RCtrl + /";
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "DjiMicVoiceToggle";
    static readonly string logFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                                                 "DjiMicVoiceToggle", "voice.log");
    readonly Dictionary<IntPtr,RawHid.Device> devices = new Dictionary<IntPtr,RawHid.Device>();
    readonly Dictionary<IntPtr,ClickDetector> edges = new Dictionary<IntPtr,ClickDetector>();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly TrayMenu menu = new TrayMenu();
    readonly SettingsPanel panel=new SettingsPanel();
    readonly Icon trayIcon;
    Icon batteryIcon;
    BatteryReading battery=new BatteryReading("WaitingBattery");
    Task<BatteryReading> batteryTask;
    DateTime nextBatteryRead;
    int deviceGeneration, batteryGeneration;
    int? iconPercent;
    ShortcutRecorder recorder;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly ApplicationContext context = new ApplicationContext();
    readonly EventWaitHandle show;
    readonly DjiVolumeGuard volumeGuard=new DjiVolumeGuard(Log);
    readonly VolumeFlyout flyout;
    readonly GestureRouter gestureRouter = new GestureRouter();
    readonly AutoSendCoordinator autoSend = new AutoSendCoordinator(Log);
    readonly DjiDeviceController deviceController = new DjiDeviceController(Log);
    readonly int ownPid = Process.GetCurrentProcess().Id;
    AutoSendConfig autoSendConfig;
    AutoSendMode lastActiveAutoSendMode = AutoSendMode.AfterDictation;
    string keys;
    Shortcut shortcut;
    Shortcut pendingSendShortcut;
    bool listening, quitting, devicePageWanted;
    int ticks, taps, autoSentCount;

    [STAThread]
    static void Main(string[] args)
    {
        int parent;
        if(args.Length==2 && args[0]=="--flyout-guard" && Int32.TryParse(args[1],out parent) && parent>0)
        {
            VolumeFlyout.GuardParent(parent); return;
        }
        bool owner;
        using (var mutex = new Mutex(true, @"Local\DjiMicVoiceToggle", out owner))
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DjiMicVoiceToggle.Show"))
        {
            if (!owner) { signal.Set(); return; }
            UiLanguage.Load();
            UiTheme.Load();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var app = new VoiceToggle(signal))
            {
                app.Connect();
                if (Array.IndexOf(args,"--tray") < 0) app.OpenPanel();
                try { Application.Run(app.context); }
                finally { app.Cleanup(); }
            }
        }
    }

    VoiceToggle(EventWaitHandle signal)
    {
        flyout=new VolumeFlyout(Log,volumeGuard.OtherChangeAfter);
        show=signal;
        Text=UiLanguage.Get("AppName");
        ShowInTaskbar=false;

        using (var opt=Registry.CurrentUser.OpenSubKey(UiLanguage.Options))
            keys=opt==null ? DefaultKeys : Convert.ToString(opt.GetValue("Shortcut",DefaultKeys));
        try { shortcut=Shortcut.Parse(keys); }
        catch (FormatException ex) { panel.SetFeedback(ex.Message); }
        ShowShortcut(shortcut);

        autoSendConfig=AutoSendConfig.Load();
        if(autoSendConfig.Mode!=AutoSendMode.Off) lastActiveAutoSendMode=autoSendConfig.Mode;
        panel.RequestRunningApps+=delegate { return ForegroundInspector.ListVisibleApps(ownPid); };
        panel.LoadAutoSendConfig(autoSendConfig);
        panel.AutoSendConfigChanged+=delegate(AutoSendConfig updated) {
            autoSendConfig=updated;
            if(autoSendConfig.Mode!=AutoSendMode.Off) lastActiveAutoSendMode=autoSendConfig.Mode;
            gestureRouter.Reset();
            autoSend.CancelPending();
            try { autoSendConfig.Save(); }
            catch(Exception ex) { Alert(ex.Message); }
            SyncAutoSendTrayState();
            Log("auto-send config mode="+AutoSendConfig.FormatMode(autoSendConfig.Mode)+" rules="+autoSendConfig.Rules.Count);
        };

        panel.RecordButton.Click+=delegate {
            if (recorder!=null) { EndRecording(); return; }
            gestureRouter.Reset();
            autoSend.CancelPending();
            try {
                recorder=new ShortcutRecorder(this,panel.WindowHandle,Recorded);
                panel.RecordButton.Content=UiLanguage.Get("CancelRecord");
                panel.SetKeys(UiLanguage.Get("WaitingKeys"),"");
                panel.SetFeedback(UiLanguage.Get("RecordHelp"));
            } catch(Exception ex) { panel.SetFeedback(ex.Message); }
        };
        panel.Deactivated+=delegate { EndRecording(); };
        panel.IsVisibleChanged+=delegate { if (!panel.IsVisible) EndRecording(); };
        panel.LeavingShortcutPage+=EndRecording;
        panel.LanguageBox.SelectionChanged+=delegate(object sender,System.Windows.Controls.SelectionChangedEventArgs args) {
            if(args.AddedItems.Count==0) return;
            var item=(System.Windows.Controls.ComboBoxItem)args.AddedItems[0];
            var choice=item.Tag as string;
            if(choice==null || choice==UiLanguage.Preference) return;
            try { UiLanguage.Save(choice); }
            catch(Exception ex) {
                panel.LanguageBox.SelectedValue=UiLanguage.Preference;
                Alert(ex.Message);
                return;
            }
            panel.ApplyLanguage();
            menu.ApplyLanguage();
            Text=UiLanguage.Get("AppName");
            panel.SetFeedback("");
            if(shortcut==null) {
                try { shortcut=Shortcut.Parse(keys); }
                catch(FormatException ex) { panel.SetFeedback(ex.Message); }
            }
            ShowShortcut(shortcut);
            UpdateStatus();
        };

        menu.Settings.Click+=delegate { panel.OpenShortcuts(); };
        menu.AutoSendPage.Click+=delegate { panel.OpenAutoSend(); };
        menu.DevicePage.Click+=delegate { panel.OpenDevice(); };
        menu.AutoSendToggle.Click+=delegate { ToggleAutoSendFromTray(); };

        deviceController.StatusReceived+=delegate(DjiMicStatus st) {
            if(quitting || IsDisposed) return;
            try { BeginInvoke(new Action(delegate {
                if(quitting || IsDisposed) return;
                battery=BatteryReading.FromStatus(st);
                panel.UpdateDeviceStatus(st);
                UpdateStatus();
            })); } catch {}
        };
        deviceController.LevelsReceived+=delegate(int?[] lv) {
            if(quitting || IsDisposed) return;
            try { BeginInvoke(new Action(delegate {
                if(quitting || IsDisposed) return;
                panel.UpdateDeviceLevels(lv);
            })); } catch {}
        };
        deviceController.StreamError+=delegate(string err) {
            if(quitting || IsDisposed) return;
            try { BeginInvoke(new Action(delegate {
                if(quitting || IsDisposed) return;
                panel.SetDeviceStreamNotice(err);
            })); } catch {}
        };
        panel.DevicePageActiveChanged+=delegate(bool active) {
            devicePageWanted=active;
            if(active)
            {
                if(battery.Status!=null) panel.UpdateDeviceStatus(battery.Status);
                var inflightPoll=batteryTask;
                Task.Run(delegate {
                    if(inflightPoll!=null && !inflightPoll.IsCompleted)
                        try { inflightPoll.Wait(1800); } catch {}
                    if(!quitting && devicePageWanted) deviceController.StartLive();
                });
            }
            else
            {
                deviceController.StopLive();
                nextBatteryRead=DateTime.UtcNow.AddSeconds(10);
            }
        };
        panel.DeviceCommandRequested+=delegate(string key, ushort target, ushort cmd, byte val) {
            deviceController.SendSetting(key, target, cmd, val, delegate(CommandResult res) {
                if(quitting || IsDisposed) return;
                try { BeginInvoke(new Action(delegate {
                    if(quitting || IsDisposed) return;
                    string now=DateTime.Now.ToString("HH:mm:ss");
                    string label=SettingDisplayName(res.SettingKey);
                    if(res.Outcome==CommandOutcome.Accepted)
                        panel.SetFeedback(UiLanguage.Format("CmdApplied", now, label));
                    else if(res.Outcome==CommandOutcome.Rejected)
                    {
                        panel.MarkDeviceCommandRejected(res.SettingKey);
                        panel.SetFeedback(UiLanguage.Format("CmdRejected", now, label));
                    }
                    else
                    {
                        if(battery.Status!=null) panel.UpdateDeviceStatus(battery.Status);
                        panel.SetFeedback(UiLanguage.Format("CmdFailed", now, label, res.Detail ?? ""));
                    }
                })); } catch {}
            });
        };
        using (var run=Registry.CurrentUser.OpenSubKey(RunKey))
            SetStartupState(run!=null && String.Equals(Convert.ToString(run.GetValue(RunName)),StartupCommand(),StringComparison.OrdinalIgnoreCase));
        menu.Startup.Click+=delegate { ChangeStartup(); };
        panel.StartupBox.Click+=delegate { ChangeStartup(); };
        menu.Logs.Click+=delegate { OpenLog(); };
        panel.LogButton.Click+=delegate { OpenLog(); };
        menu.Quit.Click+=delegate { quitting=true; Close(); context.ExitThread(); };

        SyncAutoSendTrayState();

        using(var stream=typeof(VoiceToggle).Assembly.GetManifestResourceStream("MicHelper.ico"))
        using(var icon=new Icon(stream,SystemInformation.SmallIconSize))
            trayIcon=(Icon)icon.Clone();
        tray.Icon=trayIcon; tray.ContextMenuStrip=menu; tray.Text=Text;
        tray.DoubleClick+=delegate { OpenPanel(); }; tray.Visible=true;
        FormClosing+=delegate(object sender, FormClosingEventArgs e) {
            if (e.CloseReason==CloseReason.UserClosing && !quitting)
            {
                e.Cancel=true; Hide();
            }
            else { quitting=true; ReleaseAllShortcuts(); context.ExitThread(); }
        };

        timer.Interval=500;
        timer.Tick+=delegate {
            if (show.WaitOne(0)) OpenPanel();
            ReleaseAllShortcuts();
            if (++ticks%10==0 && (!listening || devices.Count==0)) Connect();
            else if(ticks%4==0) volumeGuard.Follow(devices.Count!=0);
            PollBattery();
        };
        Log("start shortcut=" + keys + " autosend=" + AutoSendConfig.FormatMode(autoSendConfig.Mode));
        timer.Start();
    }

    void SyncAutoSendTrayState()
    {
        menu.AutoSendToggle.Checked=autoSendConfig.Mode!=AutoSendMode.Off;
    }

    void ToggleAutoSendFromTray()
    {
        autoSendConfig.Mode=autoSendConfig.Mode==AutoSendMode.Off ? lastActiveAutoSendMode : AutoSendMode.Off;
        gestureRouter.Reset();
        autoSend.CancelPending();
        try { autoSendConfig.Save(); }
        catch(Exception ex) { Alert(ex.Message); }
        panel.LoadAutoSendConfig(autoSendConfig);
        SyncAutoSendTrayState();
        UpdateStatus();
        Log("tray toggle autosend="+AutoSendConfig.FormatMode(autoSendConfig.Mode));
    }

    void ReleaseAllShortcuts()
    {
        if(shortcut!=null) shortcut.Release();
        if(pendingSendShortcut!=null && pendingSendShortcut.Release()) pendingSendShortcut=null;
    }

    static string StartupCommand() { return "\"" + Application.ExecutablePath + "\" --tray"; }
    void SetStartupState(bool enabled)
    {
        menu.Startup.Checked=enabled;
        panel.StartupBox.IsChecked=enabled;
    }
    void ChangeStartup()
    {
        bool wasEnabled=menu.Startup.Checked;
        try
        {
            using(var run=Registry.CurrentUser.CreateSubKey(RunKey))
            {
                if(wasEnabled) run.DeleteValue(RunName,false);
                else run.SetValue(RunName,StartupCommand());
            }
            SetStartupState(!wasEnabled);
        }
        catch(Exception ex) { SetStartupState(wasEnabled); Alert(ex.Message); }
    }
    void OpenLog()
    {
        try { Process.Start("notepad.exe","\"" + logFile + "\""); }
        catch(Exception ex) { Alert(ex.Message); }
    }
    void ShowShortcut(Shortcut selected)
    {
        panel.SetKeys(selected==null ? keys : selected.Name,selected==null ? "" : selected.KeyValues);
    }
    void EndRecording()
    {
        if (recorder==null) return;
        recorder.Dispose(); recorder=null;
        panel.RecordButton.SetResourceReference(System.Windows.Controls.ContentControl.ContentProperty,"L.Record"); ShowShortcut(shortcut); panel.SetFeedback(UiLanguage.Get("Cancelled"));
    }
    void Recorded(Shortcut captured, bool complete)
    {
        if (!complete) { ShowShortcut(captured); return; }
        EndRecording();
        try
        {
            if (shortcut!=null && !shortcut.Release()) throw new InvalidOperationException(UiLanguage.Get("Rerecord"));
            string name=captured.Name;
            using (var opt=Registry.CurrentUser.CreateSubKey(UiLanguage.Options)) opt.SetValue("Shortcut",name);
            keys=name; shortcut=captured; ShowShortcut(shortcut);
            panel.SetFeedback(UiLanguage.Get("Saved")); Log("shortcut "+name);
        }
        catch(Exception ex) { panel.SetFeedback(ex.Message); }
    }
    void Cleanup()
    {
        quitting=true; devicePageWanted=false; EndRecording();
        timer.Stop(); timer.Dispose();
        deviceController.Dispose();
        autoSend.Dispose(); flyout.Dispose(); volumeGuard.Dispose();
        ReleaseAllShortcuts();
        tray.Visible=false; tray.Dispose(); trayIcon.Dispose();
        if(batteryIcon!=null) batteryIcon.Dispose();
        menu.Dispose(); panel.Shutdown(); Log("exit");
    }
    void OpenPanel() { panel.Open(); }
    void Alert(string message)
    {
        panel.SetFeedback(message); Log("warning " + message);
        tray.ShowBalloonTip(2500,Text,message,ToolTipIcon.Warning);
    }
    static void Log(string entry)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(logFile));
            if (File.Exists(logFile) && new FileInfo(logFile).Length > 1024*1024)
                File.Copy(logFile,logFile+".previous",true);
            using (var stream = new FileStream(logFile,FileMode.OpenOrCreate,FileAccess.Write,FileShare.ReadWrite))
            {
                if(stream.Length>1024*1024) stream.SetLength(0);
                stream.Position=stream.Length;
                using(var writer=new StreamWriter(stream,new UTF8Encoding(false)))
                    writer.WriteLine(DateTimeOffset.Now.ToString("O")+" "+entry);
            }
        }
        catch (IOException) {} catch (UnauthorizedAccessException) {}
    }
    void Connect()
    {
        try
        {
            if(!listening) { RawHid.Subscribe(Handle,0x0C,1); listening=true; }
            var alive=new HashSet<IntPtr>();
            foreach (var dev in RawHid.Enumerate(Log))
            {
                if(dev.page!=0x0C || dev.usage!=1 || dev.collection!="COL01" || dev.inputLength!=3) continue;
                alive.Add(dev.handle);
                RawHid.Device prior;
                if(devices.TryGetValue(dev.handle,out prior) && prior.path==dev.path) continue;
                devices[dev.handle]=dev; edges[dev.handle]=new ClickDetector(); ResetBattery(); Log("connected "+dev.path);
            }
            foreach(var h in new List<IntPtr>(devices.Keys)) if(!alive.Contains(h)) Remove(h);
            volumeGuard.Follow(devices.Count!=0);
            if(devices.Count!=0) flyout.Prepare();
            UpdateStatus();
        }
        catch(Exception ex) { Log("enumeration: "+ex.Message); panel.SetStatus(UiLanguage.Get("Retry"),false,taps,autoSentCount); listening=false; }
    }
    void Remove(IntPtr h)
    {
        if(!devices.Remove(h)) return;
        edges.Remove(h); ResetBattery(); gestureRouter.Reset(); autoSend.CancelPending();
        ReleaseAllShortcuts(); Log("disconnected"); UpdateStatus();
        if(devices.Count==0) { flyout.Stop(); volumeGuard.Follow(false); }
    }
    void UpdateStatus()
    {
        bool connected=devices.Count>0;
        string state=connected ? UiLanguage.Get("Connected") : UiLanguage.Get("WaitingReceiver");
        panel.SetStatus(state,connected,taps,autoSentCount);
        panel.SetBattery(connected ? battery.Detail : "");
        if(connected && (batteryIcon==null || iconPercent!=battery.Lowest))
        {
            Icon previous=batteryIcon;
            batteryIcon=BatteryIcon.Create(battery.Lowest,SystemInformation.SmallIconSize);
            tray.Icon=batteryIcon; iconPercent=battery.Lowest;
            if(previous!=null) previous.Dispose();
        }
        else if(!connected && batteryIcon!=null)
        {
            tray.Icon=trayIcon; batteryIcon.Dispose(); batteryIcon=null; iconPercent=null;
        }
        string summary=connected ? FormatTelemetrySummary(battery) : state;
        menu.SetHeaderStatus(summary);
        string tip=Text+" · "+summary;
        tray.Text=tip.Length>63 ? tip.Substring(0,62)+"…" : tip;
    }
    static string FormatTelemetrySummary(BatteryReading reading)
    {
        string baseText=reading.Detail.Replace(Environment.NewLine," · ");
        if(reading.Status==null) return baseText;
        string gain=(reading.Status.RxGainDb>0 ? "+" : "")+reading.Status.RxGainDb+" dB";
        string nc=!reading.Status.NoiseCancelEnabled ? UiLanguage.Get("NcShortOff")
            : (reading.Status.StrongNoiseCancel ? UiLanguage.Get("NcShortStrong") : UiLanguage.Get("NcShortBasic"));
        return baseText+" · "+gain+" · "+nc;
    }
    static string SettingDisplayName(string key)
    {
        switch(key)
        {
            case "rx-gain": return UiLanguage.Get("RxGainLabel");
            case "mon-gain": return UiLanguage.Get("MonitorGainLabel");
            case "nc-power": case "nc-mode": return UiLanguage.Get("NcLabel");
            case "voice-tone": return UiLanguage.Get("VoiceToneLabel");
            case "low-cut": return UiLanguage.Get("LowCutLabel");
            case "clip-limiter": return UiLanguage.Get("ClipLimiterLabel");
            case "stereo": return UiLanguage.Get("ChannelLabel");
            case "safety-track": return UiLanguage.Get("SafetyTrackLabel");
            case "mic-leds": return UiLanguage.Get("MicLedsLabel");
            case "tx-auto-off": return UiLanguage.Get("TxAutoOffLabel");
            default: return key;
        }
    }
    void ResetBattery()
    {
        deviceGeneration++;
        battery=new BatteryReading("WaitingBattery");
        nextBatteryRead=DateTime.MinValue;
    }
    void PollBattery()
    {
        if(batteryTask!=null && batteryTask.IsCompleted)
        {
            BatteryReading result;
            try { result=batteryTask.Result; }
            catch(AggregateException ex)
            {
                result=new BatteryReading("BatteryUnavailable");
                Log("battery error "+ex.GetBaseException().Message);
            }
            batteryTask=null;
            if(batteryGeneration==deviceGeneration && devices.Count!=0)
            {
                if(battery.Detail!=result.Detail) Log("battery "+result.Detail.Replace(Environment.NewLine," / "));
                battery=result;
                if(result.Status!=null) panel.UpdateDeviceStatus(result.Status);
                nextBatteryRead=DateTime.UtcNow.AddSeconds(result.Lowest.HasValue ? 15 : 5);
                UpdateStatus();
            }
        }
        if(!quitting && !devicePageWanted && !deviceController.IsStreaming && devices.Count!=0 && batteryTask==null && DateTime.UtcNow>=nextBatteryRead)
        {
            batteryGeneration=deviceGeneration;
            batteryTask=Task.Run(new Func<BatteryReading>(BatteryReading.Read));
        }
    }

    bool ExecuteDictationTap()
    {
        if(shortcut==null) { Alert(UiLanguage.Get("SetShortcut")); return false; }
        try
        {
            shortcut.Tap(); taps++; Log("tap "+taps+" "+keys);
            panel.SetFeedback(UiLanguage.Format("Sent",DateTime.Now.ToString("HH:mm:ss"),keys));
            UpdateStatus();
            return true;
        }
        catch(Exception ex) { Alert(ex.Message); return false; }
    }

    void ScheduleAutoSend(IntPtr fgHwnd, AppSendRule rule, bool afterDictationStop, string dictationStartText)
    {
        AppSendRule copy=rule.Clone();
        panel.SetFeedback(UiLanguage.Format("AutoSendWaiting", DateTime.Now.ToString("HH:mm:ss"), copy.ProcessName));
        autoSend.ScheduleSend(fgHwnd, copy, afterDictationStop, dictationStartText,
            autoSendConfig.TextSettleMs, autoSendConfig.MaxWaitMs,
            delegate(AutoSendResult result) {
                if(quitting || IsDisposed) return;
                try
                {
                    BeginInvoke(new Action(delegate { CompleteAutoSend(fgHwnd, result); }));
                }
                catch(ObjectDisposedException) {} catch(InvalidOperationException) {}
            });
    }

    void CompleteAutoSend(IntPtr expectedHwnd, AutoSendResult result)
    {
        if(quitting || IsDisposed) return;
        string now=DateTime.Now.ToString("HH:mm:ss");
        if(!result.Sent)
        {
            Log(String.Format("auto-send skipped app={0} reason={1} wait={2}ms err={3}",
                result.AppName, result.Reason, result.WaitedMs, result.Error ?? ""));
            if(!String.IsNullOrEmpty(result.Error))
                Alert(result.Error);
            else if(result.Reason=="window-changed")
                panel.SetFeedback(UiLanguage.Format("AutoSendSkippedWindow", now));
            else if(result.Reason=="no-text-committed")
                panel.SetFeedback(UiLanguage.Format("AutoSendSkippedEmpty", now, result.AppName));
            return;
        }

        // Final foreground verification on the UI thread immediately before SendInput.
        IntPtr currentHwnd=ForegroundInspector.GetForegroundWindow();
        if(currentHwnd!=expectedHwnd || currentHwnd==panel.WindowHandle)
        {
            Log("auto-send aborted on UI thread: foreground changed");
            panel.SetFeedback(UiLanguage.Format("AutoSendSkippedWindow", now));
            return;
        }

        string currentProc=ForegroundInspector.GetProcessName(currentHwnd);
        AppSendRule activeRule=autoSendConfig.FindEnabledRule(currentProc);
        if(activeRule==null)
        {
            Log("auto-send aborted on UI thread: not whitelisted proc="+currentProc);
            panel.SetFeedback(UiLanguage.Format("AutoSendSkippedWhitelist", now, currentProc));
            return;
        }

        try
        {
            Shortcut sendKey=Shortcut.Parse(activeRule.ShortcutText);
            pendingSendShortcut=sendKey;
            sendKey.Tap();
            pendingSendShortcut=null;
            autoSentCount++;
            Log(String.Format("auto-send sent app={0} shortcut={1} wait={2}ms reason={3}",
                activeRule.ProcessName, sendKey.Name, result.WaitedMs, result.Reason));
            panel.SetFeedback(UiLanguage.Format("AutoSendDone", now, activeRule.ProcessName, sendKey.Name, result.WaitedMs));
            UpdateStatus();
        }
        catch(Exception ex) { Alert(ex.Message); }
    }

    void Report(RawHid.Device dev, byte[] report)
    {
        bool click=edges[dev.handle].Accept(report);
        int tick=RawHid.GetMessageTime();
        if(click) flyout.Press(tick);
        Log("hid "+dev.collection+" "+BitConverter.ToString(report));
        if(!click) return;
        volumeGuard.Press(tick);
        if(recorder!=null) return;

        autoSend.CancelPending();

        IntPtr fgHwnd=ForegroundInspector.GetForegroundWindow();
        bool isOwnPanel=fgHwnd==panel.WindowHandle;
        string procName=isOwnPanel ? "" : ForegroundInspector.GetProcessName(fgHwnd);
        AppSendRule rule=isOwnPanel ? null : autoSendConfig.FindEnabledRule(procName);
        bool whitelisted=rule!=null;

        GestureDecision decision=gestureRouter.OnClick(autoSendConfig.Mode, tick, fgHwnd, whitelisted, null);

        if(decision.Kind==GestureActionKind.TriggerDictation)
        {
            if(ExecuteDictationTap() && autoSendConfig.Mode==AutoSendMode.AfterDictation && gestureRouter.IsDictating)
            {
                if(whitelisted)
                {
                    panel.SetFeedback(UiLanguage.Format("AutoSendDictating", DateTime.Now.ToString("HH:mm:ss")));
                    IntPtr capturedHwnd=fgHwnd;
                    Task.Run(delegate {
                        string snapshot=ForegroundInspector.TryReadFocusedText(capturedHwnd);
                        if(snapshot!=null) gestureRouter.UpdateDictationStartText(capturedHwnd, snapshot);
                    });
                }
            }
            return;
        }

        if(decision.Kind==GestureActionKind.TriggerDictationAndAutoSend)
        {
            if(ExecuteDictationTap() && rule!=null)
                ScheduleAutoSend(fgHwnd, rule, true, decision.DictationStartText);
        }
    }

    protected override void WndProc(ref Message m)
    {
        if(listening && !quitting)
        {
            if(m.Msg==0xFF)
            {
                try { RawHid.Receive(m.LParam,devices,Report,delegate {
                    int tick=RawHid.GetMessageTime();
                    flyout.OtherConsumer(tick); volumeGuard.OtherConsumerInput(tick);
                }); }
                catch(Exception ex) { Log("raw input: "+ex.Message); }
            }
            else if(m.Msg==0xFE)
            {
                if(m.WParam.ToInt32()==2) Remove(m.LParam);
                else Connect();
            }
        }
        base.WndProc(ref m);
    }
}
