using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using MicBattery;

// Records receiver input and cues for a human operator. No output reports or simulated keys.
internal sealed class PowerButtonCapture : Form
{
    readonly Dictionary<IntPtr,RawHid.Device> devices = new Dictionary<IntPtr,RawHid.Device>();
    readonly Label cue = new Label { Dock=DockStyle.Fill, TextAlign=ContentAlignment.MiddleCenter };
    readonly Button start = new Button { Dock=DockStyle.Bottom, Height=50 };
    readonly Button retry = new Button { Dock=DockStyle.Bottom, Height=32, Visible=false, Text="重做这一次 / Retry" };
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer { Interval=80 };
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Stopwatch trial = new Stopwatch();
    readonly object gate = new object();
    readonly StreamWriter log;
    readonly bool baseline;
    Task worker;
    volatile bool reading, ready;
    string phase = "idle", error;
    int packetCount;
    int index, attempt=1;
    bool finished;
    readonly string[] gestures;

    [STAThread] static int Main(string[] args)
    {
        if (args.Length < 1) return 2;
        Application.EnableVisualStyles();
        using (var form=new PowerButtonCapture(args[0], Array.IndexOf(args,"--baseline")>=0, Array.IndexOf(args,"--pair-control")>=0))
        {
            Application.Run(form);
            return form.phase=="complete" && form.error==null && form.packetCount>0 ? 0 : 1;
        }
    }
    PowerButtonCapture(string path,bool baselineOnly,bool pairControl)
    {
        log=new StreamWriter(new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.Read),new UTF8Encoding(false));
        log.AutoFlush=true;
        baseline=baselineOnly;
        gestures=pairControl ? new[]{"single","single","single","double","double","double","pair","pair"}
            : new[]{"single","single","single","double","double","double"};
        Text="DJI Mic Mini 2 · 电源键实测 / Power button test";
        Font=new Font("Microsoft YaHei UI",12);
        ClientSize=new Size(590,195);
        StartPosition=FormStartPosition.CenterScreen;
        Controls.Add(cue); Controls.Add(retry); Controls.Add(start);
        start.Text="开始测试 / Start";
        cue.Text="准备好发射器后点开始，按屏幕提示操作电源键。\nHave the transmitter ready, then select Start.";
        start.Click+=delegate {
            if(finished) Close();
            else if(worker==null) Begin();
            else EndAction(true);
        };
        retry.Click+=delegate { EndAction(false); };
        Shown+=delegate { if(baseline) Begin(); };
        timer.Tick+=delegate { TickCapture(); };
        FormClosing+=delegate {
            timer.Stop(); reading=false;
            if(worker!=null) worker.Wait();
            Write("end","",packetCount.ToString());
            log.Dispose(); timer.Dispose();
        };
    }
    void Write(string kind,string source,string data)
    {
        lock(gate)
            log.WriteLine("{0}\t{1}\t{2}\t{3}\t{4}\t{5}",DateTime.UtcNow.ToString("O"),
                clock.Elapsed.TotalMilliseconds.ToString("F3",CultureInfo.InvariantCulture),phase,kind,source,data);
    }
    void SetPhase(string next,string instruction)
    {
        if(phase==next) return;
        lock(gate) { phase=next; Write("cue","",next); }
        cue.Text=instruction;
    }
    void Begin()
    {
        start.Enabled=false;
        try {
            var receivers=DjiReceiver.Present();
            if(receivers.Count!=1 || receivers[0].Path==null) throw new IOException("Expected one receiver with MI_06 WinUSB");
            foreach(var device in RawHid.Enumerate(e=>Write("error","hid",e))) {
                devices.Add(device.handle,device);
                RawHid.Subscribe(Handle,device);
                Write("collection",device.collection,String.Format("{0:X4}/{1:X4} {2}",device.page,device.usage,device.inputLength));
            }
            if(devices.Count==0) throw new IOException("No DJI HID collections");
            reading=true;
            SetPhase("startup","请稍候 / Opening receiver…");
            worker=Task.Run(delegate {
                try {
                    receivers[0].ReadPackets(()=>reading,(data,n)=>{
                        Write("bulk","86",BitConverter.ToString(data,0,n));
                        System.Threading.Interlocked.Increment(ref packetCount);
                        ready=true;
                    }, bytes=>Write("configuration","",BitConverter.ToString(bytes)));
                } catch(Exception ex) { error=ex.Message; Write("error","86",error); }
            });
            trial.Restart(); timer.Start();
        } catch(Exception ex) { error=ex.Message; Write("error","startup",error); Finish(); }
    }
    void TickCapture()
    {
        if(worker.IsCompleted || (!ready && trial.ElapsedMilliseconds>5000)) {
            if(error==null) error="No incoming data from endpoint 0x86";
            Finish(); return;
        }
        if(!ready) return;
        if(phase=="startup") { trial.Restart(); SetPhase("baseline","不要按键 / Leave the transmitter idle"); }
        long elapsed=trial.ElapsedMilliseconds;
        if(phase=="baseline" && elapsed<4000) return;
        if(phase.StartsWith("rest-")) {
            if(elapsed<2500) return;
        } else if(phase!="baseline") {
            if(elapsed>=1200) start.Enabled=true;
            return;
        }
        if(baseline || index>=gestures.Length) { Finish(); return; }
        string gesture=gestures[index];
        string instruction=gesture=="pair" ? "单击配对键一次（对照） / Press pairing once" :
            gesture=="single" ? "单击发射器电源键一次 / Single-press power once" : "快速双击发射器电源键 / Double-press power once";
        SetPhase(gesture+"-"+(index+1)+"."+attempt,String.Format("第 {0} / {1} 次\n{2}",index+1,gestures.Length,instruction));
        start.Text="已按完，完成这一次 / Done"; start.Enabled=false;
        retry.Visible=true; retry.Enabled=true; trial.Restart();
    }
    void EndAction(bool valid)
    {
        if(!reading || phase=="baseline" || phase.StartsWith("rest-")) return;
        Write(valid ? "confirmed":"discarded","operator",phase);
        SetPhase("rest-"+(index+1)+"."+attempt,"请暂时不要按键 / Wait for the next cue");
        if(valid) { index++; attempt=1; } else { attempt++; }
        start.Enabled=false; retry.Enabled=false; trial.Restart();
    }
    void Finish()
    {
        finished=true; reading=false; timer.Stop();
        if(worker!=null) worker.Wait();
        SetPhase(error==null ? "complete":"failed",error==null ?
            "采集完成 / Capture complete" : "采集失败 / Capture failed\n"+error);
        if(baseline) { Close(); return; }
        retry.Visible=false; start.Text="关闭 / Close"; start.Enabled=true;
    }
    protected override void WndProc(ref Message m)
    {
        if(reading && m.Msg==0xFF)
            try { RawHid.Receive(m.LParam,devices,(d,bytes)=>Write("hid",d.collection,BitConverter.ToString(bytes))); }
            catch(Exception ex) { Write("error","hid",ex.Message); }
        if(reading && m.Msg==0xFE && devices.ContainsKey(m.LParam) && m.WParam.ToInt32()==2) {
            error="DJI receiver disconnected"; Write("error","device",error); reading=false;
        }
        base.WndProc(ref m);
    }
}
