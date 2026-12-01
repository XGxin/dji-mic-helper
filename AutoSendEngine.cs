using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;

internal enum CommitStepOutcome
{
    KeepWaiting = 0,
    ReadyToSend = 1,
    SkipEmpty = 2
}

// Pure, deterministic state machine for deciding when IME / voice dictation text has settled.
internal sealed class TextCommitTracker
{
    readonly bool afterDictationStop;
    readonly string startText;
    readonly int settleMs;
    readonly int maxWaitMs;
    string lastText;
    uint lastClipSeq;
    bool sawTextChange;
    bool sawClipChange;
    int lastChangeMs;

    internal string Reason { get; private set; }

    internal TextCommitTracker(bool afterDictationStop, string startText, string baselineText,
                               uint baselineClipSeq, int settleMs, int maxWaitMs)
    {
        this.afterDictationStop = afterDictationStop;
        this.startText = startText;
        this.lastText = baselineText;
        this.lastClipSeq = baselineClipSeq;
        this.settleMs = AutoSendConfig.Clamp(settleMs, AutoSendConfig.MinTextSettleMs, AutoSendConfig.MaxTextSettleMs);
        this.maxWaitMs = AutoSendConfig.Clamp(maxWaitMs, AutoSendConfig.MinMaxWaitMs, AutoSendConfig.MaxMaxWaitMs);
        this.lastChangeMs = 0;
        this.Reason = "";
    }

    internal CommitStepOutcome Step(int elapsedMs, string currentText, uint currentClipSeq)
    {
        if (currentClipSeq != lastClipSeq)
        {
            lastClipSeq = currentClipSeq;
            sawClipChange = true;
            lastChangeMs = elapsedMs;
        }

        if (currentText != null)
        {
            if (lastText == null || !String.Equals(currentText, lastText, StringComparison.Ordinal))
            {
                lastText = currentText;
                sawTextChange = true;
                lastChangeMs = elapsedMs;
            }

            bool hasContent = !String.IsNullOrWhiteSpace(currentText);
            if (sawTextChange && elapsedMs - lastChangeMs >= settleMs)
            {
                if (hasContent)
                {
                    Reason = "text-settled";
                    return CommitStepOutcome.ReadyToSend;
                }
            }
            else if (!sawTextChange && afterDictationStop)
            {
                // Voice app may stream text live before the stop press; wait at least max(settleMs, 800ms) for any trailing tail.
                bool changedDuringDictation = startText != null && !String.Equals(currentText, startText, StringComparison.Ordinal);
                int quietWindow = Math.Max(settleMs, 800);
                if (changedDuringDictation && hasContent && elapsedMs - lastChangeMs >= quietWindow)
                {
                    Reason = "live-dictation-settled";
                    return CommitStepOutcome.ReadyToSend;
                }
            }
            else if (!sawTextChange && !afterDictationStop)
            {
                if (hasContent && elapsedMs - lastChangeMs >= settleMs)
                {
                    Reason = "existing-text-settled";
                    return CommitStepOutcome.ReadyToSend;
                }
            }

            if (elapsedMs >= maxWaitMs)
            {
                bool changedDuringDictation = startText != null && !String.Equals(currentText, startText, StringComparison.Ordinal);
                if (hasContent && (sawTextChange || !afterDictationStop || changedDuringDictation || sawClipChange))
                {
                    Reason = "max-wait-with-text";
                    return CommitStepOutcome.ReadyToSend;
                }
                Reason = "no-text-committed";
                return CommitStepOutcome.SkipEmpty;
            }
            return CommitStepOutcome.KeepWaiting;
        }

        // Focused control is not readable via UI Automation or WM_GETTEXT (e.g., custom rendered canvas).
        if (sawClipChange && elapsedMs - lastChangeMs >= settleMs)
        {
            Reason = "clipboard-settled";
            return CommitStepOutcome.ReadyToSend;
        }

        int fallbackWait = afterDictationStop ? Math.Min(maxWaitMs, Math.Max(settleMs + 450, 900)) : settleMs;
        if (!sawClipChange && elapsedMs >= fallbackWait)
        {
            Reason = "fallback-delay";
            return CommitStepOutcome.ReadyToSend;
        }
        if (elapsedMs >= maxWaitMs)
        {
            Reason = "max-wait-unreadable";
            return CommitStepOutcome.ReadyToSend;
        }
        return CommitStepOutcome.KeepWaiting;
    }
}

internal sealed class RunningAppInfo
{
    internal string ProcessName;
    internal string WindowTitle;
    internal string DisplayLabel
    {
        get
        {
            if (String.IsNullOrWhiteSpace(WindowTitle)) return ProcessName;
            string title = WindowTitle.Length > 28 ? WindowTitle.Substring(0, 27) + "…" : WindowTitle;
            return ProcessName + "  (" + title + ")";
        }
    }
}

internal sealed class AutoSendResult
{
    internal bool Sent;
    internal string AppName;
    internal string ShortcutName;
    internal string Reason;
    internal int WaitedMs;
    internal string Error;
}

internal static class ForegroundInspector
{
    const uint ProcessQueryLimitedInformation = 0x1000;
    const uint WmGetTextLength = 0x000E;
    const uint WmGetText = 0x000D;
    const uint SmtoAbortIfHung = 0x0002;

    [StructLayout(LayoutKind.Sequential)]
    struct Rect { public int left, top, right, bottom; }

    [StructLayout(LayoutKind.Sequential)]
    struct GuiThreadInfo
    {
        public uint cbSize;
        public uint flags;
        public IntPtr hwndActive;
        public IntPtr hwndFocus;
        public IntPtr hwndCapture;
        public IntPtr hwndMenuOwner;
        public IntPtr hwndMoveSize;
        public IntPtr hwndCaret;
        public Rect rcCaret;
    }

    delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    internal static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
    [DllImport("user32.dll")]
    internal static extern uint GetClipboardSequenceNumber();
    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint threadId, ref GuiThreadInfo info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, StringBuilder lParam,
                                            uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam,
                                            uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")]
    static extern bool EnumWindows(EnumWindowsProc proc, IntPtr lParam);
    [DllImport("user32.dll")]
    static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextLengthW(IntPtr hwnd);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetWindowTextW(IntPtr hwnd, StringBuilder buffer, int capacity);
    [DllImport("kernel32.dll", SetLastError = true)]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    static extern bool QueryFullProcessImageNameW(IntPtr process, uint flags, StringBuilder path, ref uint size);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);

    internal static string GetProcessName(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return "";
        uint pid;
        GetWindowThreadProcessId(hwnd, out pid);
        if (pid == 0) return "";

        IntPtr handle = OpenProcess(ProcessQueryLimitedInformation, false, pid);
        if (handle != IntPtr.Zero)
        {
            try
            {
                var sb = new StringBuilder(512);
                uint size = (uint)sb.Capacity;
                if (QueryFullProcessImageNameW(handle, 0, sb, ref size) && size > 0)
                    return AutoSendConfig.NormalizeProcessName(sb.ToString());
            }
            finally { CloseHandle(handle); }
        }
        try
        {
            using (var proc = Process.GetProcessById((int)pid))
                return AutoSendConfig.NormalizeProcessName(proc.ProcessName);
        }
        catch { return ""; }
    }

    internal static List<RunningAppInfo> ListVisibleApps(int ownPid)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = new List<RunningAppInfo>();
        EnumWindows(delegate(IntPtr hwnd, IntPtr lParam) {
            if (!IsWindowVisible(hwnd)) return true;
            int len = GetWindowTextLengthW(hwnd);
            if (len <= 0) return true;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || (int)pid == ownPid) return true;
            string proc = GetProcessName(hwnd);
            if (String.IsNullOrEmpty(proc) || String.Equals(proc, "explorer", StringComparison.OrdinalIgnoreCase)
                || String.Equals(proc, "TextInputHost", StringComparison.OrdinalIgnoreCase)
                || String.Equals(proc, "ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
                return true;
            if (!seen.Add(proc)) return true;
            var sb = new StringBuilder(Math.Min(len + 1, 128));
            GetWindowTextW(hwnd, sb, sb.Capacity);
            list.Add(new RunningAppInfo { ProcessName = proc, WindowTitle = sb.ToString().Trim() });
            return true;
        }, IntPtr.Zero);
        list.Sort(delegate(RunningAppInfo a, RunningAppInfo b) {
            return String.Compare(a.ProcessName, b.ProcessName, StringComparison.OrdinalIgnoreCase);
        });
        return list;
    }

    internal static string TryReadFocusedText(IntPtr expectedForegroundHwnd)
    {
        if (expectedForegroundHwnd == IntPtr.Zero || GetForegroundWindow() != expectedForegroundHwnd)
            return null;

        try
        {
            AutomationElement focused = AutomationElement.FocusedElement;
            if (focused != null)
            {
                try
                {
                    if (focused.Current.IsPassword) return null;
                }
                catch { }

                object pattern;
                if (focused.TryGetCurrentPattern(ValuePattern.Pattern, out pattern))
                {
                    var vp = (ValuePattern)pattern;
                    if (!vp.Current.IsReadOnly) return vp.Current.Value ?? "";
                }
                if (focused.TryGetCurrentPattern(TextPattern.Pattern, out pattern))
                {
                    var tp = (TextPattern)pattern;
                    if (tp.DocumentRange != null)
                    {
                        string text = tp.DocumentRange.GetText(4096);
                        if (text != null) return text;
                    }
                }
            }
        }
        catch { }

        // Fallback: Win32 WM_GETTEXT on the focused child control
        try
        {
            uint pid;
            uint tid = GetWindowThreadProcessId(expectedForegroundHwnd, out pid);
            var info = new GuiThreadInfo { cbSize = (uint)Marshal.SizeOf(typeof(GuiThreadInfo)) };
            if (tid != 0 && GetGUIThreadInfo(tid, ref info) && info.hwndFocus != IntPtr.Zero)
            {
                IntPtr lengthPtr;
                if (SendMessageTimeout(info.hwndFocus, WmGetTextLength, IntPtr.Zero, IntPtr.Zero,
                        SmtoAbortIfHung, 120, out lengthPtr) != IntPtr.Zero)
                {
                    int len = lengthPtr.ToInt32();
                    if (len == 0) return "";
                    if (len > 0 && len < 65536)
                    {
                        var sb = new StringBuilder(Math.Min(len + 1, 4096));
                        IntPtr copied;
                        if (SendMessageTimeout(info.hwndFocus, WmGetText, new IntPtr(sb.Capacity), sb,
                                SmtoAbortIfHung, 120, out copied) != IntPtr.Zero)
                            return sb.ToString();
                    }
                }
            }
        }
        catch { }

        return null;
    }
}

internal sealed class AutoSendCoordinator : IDisposable
{
    readonly Action<string> log;
    CancellationTokenSource activeCts;
    readonly object gate = new object();

    internal AutoSendCoordinator(Action<string> logger)
    {
        log = logger;
    }

    internal void CancelPending()
    {
        lock (gate)
        {
            if (activeCts != null)
            {
                try { activeCts.Cancel(); } catch { }
                activeCts.Dispose();
                activeCts = null;
            }
        }
    }

    internal void ScheduleSend(IntPtr targetHwnd, AppSendRule rule, bool afterDictationStop,
                               string dictationStartText, int settleMs, int maxWaitMs,
                               Action<AutoSendResult> onCompleted)
    {
        CancelPending();
        var cts = new CancellationTokenSource();
        lock (gate) { activeCts = cts; }
        CancellationToken token = cts.Token;

        string appName = rule.ProcessName;
        string shortcutText = rule.ShortcutText;
        uint baselineClip = ForegroundInspector.GetClipboardSequenceNumber();

        Task.Run(delegate {
            var sw = Stopwatch.StartNew();
            try
            {
                // Brief initial delay after dictation stop so the voice app receives the stop shortcut first.
                if (afterDictationStop) Thread.Sleep(100);
                if (token.IsCancellationRequested) return;

                string baselineText = ForegroundInspector.TryReadFocusedText(targetHwnd);
                var tracker = new TextCommitTracker(afterDictationStop, dictationStartText, baselineText,
                    baselineClip, settleMs, maxWaitMs);

                log(String.Format("auto-send wait start app={0} shortcut={1} readable={2} mode={3}",
                    appName, shortcutText, baselineText != null, afterDictationStop ? "after-dictation" : "double-tap"));

                while (!token.IsCancellationRequested)
                {
                    if (ForegroundInspector.GetForegroundWindow() != targetHwnd)
                    {
                        onCompleted(new AutoSendResult {
                            Sent = false, AppName = appName, ShortcutName = shortcutText,
                            Reason = "window-changed", WaitedMs = (int)sw.ElapsedMilliseconds
                        });
                        return;
                    }

                    string currentText = ForegroundInspector.TryReadFocusedText(targetHwnd);
                    uint currentClip = ForegroundInspector.GetClipboardSequenceNumber();
                    CommitStepOutcome step = tracker.Step((int)sw.ElapsedMilliseconds, currentText, currentClip);

                    if (step == CommitStepOutcome.ReadyToSend)
                    {
                        if (ForegroundInspector.GetForegroundWindow() != targetHwnd)
                        {
                            onCompleted(new AutoSendResult {
                                Sent = false, AppName = appName, ShortcutName = shortcutText,
                                Reason = "window-changed", WaitedMs = (int)sw.ElapsedMilliseconds
                            });
                            return;
                        }
                        onCompleted(new AutoSendResult {
                            Sent = true, AppName = appName, ShortcutName = shortcutText,
                            Reason = tracker.Reason, WaitedMs = (int)sw.ElapsedMilliseconds
                        });
                        return;
                    }
                    if (step == CommitStepOutcome.SkipEmpty)
                    {
                        onCompleted(new AutoSendResult {
                            Sent = false, AppName = appName, ShortcutName = shortcutText,
                            Reason = tracker.Reason, WaitedMs = (int)sw.ElapsedMilliseconds
                        });
                        return;
                    }
                    Thread.Sleep(80);
                }
            }
            catch (Exception ex)
            {
                onCompleted(new AutoSendResult {
                    Sent = false, AppName = appName, ShortcutName = shortcutText,
                    Reason = "error", WaitedMs = (int)sw.ElapsedMilliseconds, Error = ex.Message
                });
            }
        }, token);
    }

    public void Dispose()
    {
        CancelPending();
    }
}
