using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

internal sealed class Probe : Form
{
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly StreamWriter log;
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    readonly Dictionary<IntPtr,RawHid.Device> devices = new Dictionary<IntPtr,RawHid.Device>();
    readonly HashSet<uint> subscribed = new HashSet<uint>();
    readonly ComboBox gesture = new ComboBox();
    readonly Label status = new Label();
    readonly Label last = new Label();
    readonly Label pad = new Label();
    readonly NotifyIcon tray = new NotifyIcon();
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();
    readonly EventWaitHandle show;
    int tick, reports, trial, reference;
    bool held;
    double down;
    // Keep JSONL trial labels stable across UI languages and existing captures.
    static readonly string[] CaptureGestures = {"短按", "双击", "长按 0.5 秒", "长按 1 秒", "长按 2 秒", "长按 5 秒"};

    [STAThread]
    static void Main(string[] args)
    {
        bool owner;
        using (var mutex = new Mutex(true, @"Local\DjiMicProbe.Capture", out owner))
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\DjiMicProbe.Show"))
        {
            if (!owner) { signal.Set(); return; }
            UiLanguage.Load();
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var form = new Probe(signal))
            {
                // A hidden window can receive Raw Input outside the foreground application.
                IntPtr hwnd = form.Handle;
                form.Inventory();
                if (Array.IndexOf(args, "--background") < 0) form.Show();
                Application.Run(form.context);
            }
        }
    }
    readonly ApplicationContext context = new ApplicationContext();
    Probe(EventWaitHandle signal)
    {
        show = signal;
        string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "captures");
        Directory.CreateDirectory(dir);
        string file = Path.Combine(dir, DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + "-" + Process.GetCurrentProcess().Id + ".jsonl");
        log = new StreamWriter(new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.ReadWrite), new UTF8Encoding(false));
        log.AutoFlush = true;
        Record("session_start", new { target="2CA3:4011", source="Windows Raw Input", pid=Process.GetCurrentProcess().Id });
        Text = UiLanguage.Get("ProbeTitle");
        Font = new Font("Microsoft YaHei UI", 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(640, 420);
        MinimumSize = SizeFromClientSize(new Size(640, 420));
        StartPosition = FormStartPosition.CenterScreen;
        status.SetBounds(20, 16, 600, 28);
        var help = new Label { Text=UiLanguage.Get("ProbeHelp") };
        help.SetBounds(20, 50, 610, 80);
        gesture.DropDownStyle = ComboBoxStyle.DropDownList;
        gesture.Items.Add(UiLanguage.Get("ShortPress"));
        gesture.Items.Add(UiLanguage.Get("DoubleClick"));
        foreach(string seconds in new string[]{"0.5","1","2","5"})
            gesture.Items.Add(UiLanguage.Format("HoldSeconds",seconds));
        gesture.SetBounds(20, 137, 180, 32);
        gesture.SelectedIndexChanged += delegate {
            trial++; reference = 0;
            Record("select_trial", new { trial, gesture=CaptureGestures[gesture.SelectedIndex] });
        };
        gesture.SelectedIndex = 0;
        var next = new Button { Text=UiLanguage.Get("Next") };
        next.SetBounds(212, 135, 100, 34);
        next.Click += delegate {
            if (gesture.SelectedIndex < CaptureGestures.Length-1) gesture.SelectedIndex++;
            else MessageBox.Show(this, UiLanguage.Get("FinishHint"));
        };
        var finish = new Button { Text=UiLanguage.Get("Finish") };
        finish.SetBounds(478, 135, 140, 34);
        finish.Click += delegate { Close(); };
        pad.TextAlign = ContentAlignment.MiddleCenter;
        pad.Text = UiLanguage.Get("Pad");
        pad.BackColor = Color.FromArgb(217, 237, 249);
        pad.SetBounds(20, 183, 598, 103);
        pad.MouseDown += delegate(object sender, MouseEventArgs e) {
            if (held || e.Button != MouseButtons.Left) return;
            reference++; held = true; pad.Capture = true;
            down = clock.Elapsed.TotalMilliseconds;
            Record("reference_down", new { trial, reference, gesture=CaptureGestures[gesture.SelectedIndex], message_tick=RawHid.GetMessageTime() });
            pad.BackColor = Color.LightGreen;
        };
        pad.MouseUp += delegate(object sender, MouseEventArgs e) {
            if (e.Button == MouseButtons.Left && held) EndMark("reference_up");
        };
        pad.MouseCaptureChanged += delegate { if (held && !pad.Capture) EndMark("reference_cancel"); };
        last.SetBounds(20, 300, 608, 45);
        var path = new TextBox { Text=file, ReadOnly=true };
        path.SetBounds(20, 364, 598, 32);
        Controls.AddRange(new Control[]{status, help, gesture, next, finish, pad, last, path});
        tray.Icon = SystemIcons.Information;
        tray.Text = UiLanguage.Get("ProbeTitle");
        tray.Visible = true;
        tray.Click += delegate(object sender, EventArgs e) { OpenPanel(); };
        timer.Interval = 250;
        timer.Tick += delegate {
            if (show.WaitOne(0)) OpenPanel();
            if (++tick % 20 == 0) Inventory();
        };
        timer.Start();
        FormClosed += delegate {
            if (held) EndMark("reference_cancel");
            timer.Stop(); tray.Visible = false; tray.Dispose();
            Record("session_end", new { reports }); log.Dispose(); context.ExitThread();
        };
    }
    void OpenPanel() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    void EndMark(string kind)
    {
        held = false; pad.Capture = false;
        double duration = Math.Round(clock.Elapsed.TotalMilliseconds - down, 3);
        Record(kind, new { trial, reference, gesture=CaptureGestures[gesture.SelectedIndex], duration_ms=duration, message_tick=RawHid.GetMessageTime() });
        pad.BackColor = Color.FromArgb(217, 237, 249);
        pad.Text = UiLanguage.Format("Mark", gesture.Text, reference, duration);
    }
    void Record(string kind, object data)
    {
        log.WriteLine(json.Serialize(new { utc=DateTime.UtcNow.ToString("O"),
            ms=Math.Round(clock.Elapsed.TotalMilliseconds, 3), kind, data }));
    }
    void Error(string message) { Record("error", new { message }); }
    void Inventory()
    {
        try
        {
            var present = new HashSet<IntPtr>();
            foreach (RawHid.Device dev in RawHid.Enumerate(Error))
            {
                present.Add(dev.handle);
                RawHid.Device old;
                if (devices.TryGetValue(dev.handle, out old) && old.path == dev.path) continue;
                uint key = ((uint)dev.page << 16) | dev.usage;
                if (!subscribed.Contains(key)) { RawHid.Subscribe(Handle, dev); subscribed.Add(key); }
                devices[dev.handle] = dev;
                Record("collection", new { dev.path, dev.collection, page=dev.page.ToString("X4"),
                    usage=dev.usage.ToString("X4"), input_bytes=dev.inputLength, dev.buttons });
            }
            foreach (var h in new List<IntPtr>(devices.Keys))
                if (!present.Contains(h))
                {
                    Record("removed", new { devices[h].path }); devices.Remove(h);
                }
            UpdateStatus();
        }
        catch (Exception ex) { Error(ex.Message); }
    }
    void UpdateStatus()
    {
        status.Text = UiLanguage.Format("Inventory", devices.Count, reports);
    }
    void Report(RawHid.Device dev, byte[] report)
    {
        string raw = BitConverter.ToString(report);
        var active = dev.Decode(report);
        Record("hid", new { trial, dev.collection, dev.path, raw, active,
            message_tick=RawHid.GetMessageTime() });
        reports++; UpdateStatus();
        last.Text = dev.collection + "　" + raw + "\n" + UiLanguage.Get("ActiveUsage") + "  " + active;
    }
    protected override void WndProc(ref Message m)
    {
        if (log != null)
        {
            if (m.Msg == 0x00ff)
            {
                try { RawHid.Receive(m.LParam, devices, Report); }
                catch (Exception ex) { Error(ex.Message); }
            }
            if (m.Msg == 0x00fe) Inventory();
        }
        base.WndProc(ref m);
    }
}
