using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Threading;
using System.Threading.Tasks;

namespace MicBattery
{
    internal enum CommandOutcome
    {
        Accepted = 0,
        Rejected = 1,
        Timeout = 2,
        Error = 3
    }

    internal sealed class CommandResult
    {
        internal string SettingKey;
        internal CommandOutcome Outcome;
        internal string Detail;
    }

    // Owns live bidirectional MI_06 streaming while the Device Control page is visible.
    internal sealed class DjiDeviceController : IDisposable
    {
        sealed class PendingCommand
        {
            internal ushort Seq;
            internal string SettingKey;
            internal byte[] Frame;
            internal int SentTick;
            internal Action<CommandResult> Callback;
        }

        readonly Action<string> log;
        readonly ConcurrentQueue<PendingCommand> outgoing = new ConcurrentQueue<PendingCommand>();
        readonly Dictionary<ushort, PendingCommand> inflight = new Dictionary<ushort, PendingCommand>();
        readonly object gate = new object();
        int nextSeq = 1;
        volatile bool streaming;
        Task worker;

        internal bool IsStreaming { get { return streaming; } }

        internal event Action<DjiMicStatus> StatusReceived;
        internal event Action<int?[]> LevelsReceived;
        internal event Action<string> StreamError;

        internal DjiDeviceController(Action<string> logger)
        {
            log = logger;
        }

        internal void StartLive()
        {
            lock (gate)
            {
                if (streaming) return;
                streaming = true;
                worker = Task.Run(new Action(RunLoop));
            }
        }

        internal void StopLive()
        {
            Task toWait = null;
            lock (gate)
            {
                if (!streaming) return;
                streaming = false;
                toWait = worker;
                worker = null;
            }
            if (toWait != null)
            {
                try { toWait.Wait(600); } catch { }
            }
            FailAllPending(CommandOutcome.Error, "stopped");
        }

        internal void SendSetting(string settingKey, ushort target, ushort cmd, byte value, Action<CommandResult> callback)
        {
            if (!streaming)
            {
                if (callback != null)
                    callback(new CommandResult { SettingKey = settingKey, Outcome = CommandOutcome.Error, Detail = "Not connected" });
                return;
            }
            ushort seq = (ushort)(Interlocked.Increment(ref nextSeq) & 0xFFFF);
            if (seq == 0) seq = (ushort)(Interlocked.Increment(ref nextSeq) & 0xFFFF);
            byte[] frame = DjiMicProtocol.BuildV2Command(seq, target, cmd, value);
            outgoing.Enqueue(new PendingCommand {
                Seq = seq,
                SettingKey = settingKey,
                Frame = frame,
                Callback = callback
            });
            log(String.Format("device cmd enqueue key={0} target=0x{1:X4} cmd=0x{2:X4} val=0x{3:X2} seq=0x{4:X4}",
                settingKey, target, cmd, value, seq));
        }

        void FailAllPending(CommandOutcome outcome, string detail)
        {
            PendingCommand q;
            while (outgoing.TryDequeue(out q))
            {
                if (q.Callback != null)
                    q.Callback(new CommandResult { SettingKey = q.SettingKey, Outcome = outcome, Detail = detail });
            }
            List<PendingCommand> copy;
            lock (gate)
            {
                copy = new List<PendingCommand>(inflight.Values);
                inflight.Clear();
            }
            for (int i = 0; i < copy.Count; i++)
            {
                if (copy[i].Callback != null)
                    copy[i].Callback(new CommandResult { SettingKey = copy[i].SettingKey, Outcome = outcome, Detail = detail });
            }
        }

        void ExpireTimeouts()
        {
            List<PendingCommand> expired = null;
            int now = Environment.TickCount;
            lock (gate)
            {
                if (inflight.Count == 0) return;
                var keys = new List<ushort>(inflight.Keys);
                for (int i = 0; i < keys.Count; i++)
                {
                    PendingCommand pc = inflight[keys[i]];
                    if (unchecked(now - pc.SentTick) > 900)
                    {
                        if (expired == null) expired = new List<PendingCommand>();
                        expired.Add(pc);
                        inflight.Remove(keys[i]);
                    }
                }
            }
            if (expired != null)
            {
                for (int i = 0; i < expired.Count; i++)
                {
                    log("device cmd timeout key=" + expired[i].SettingKey);
                    if (expired[i].Callback != null)
                        expired[i].Callback(new CommandResult { SettingKey = expired[i].SettingKey, Outcome = CommandOutcome.Timeout, Detail = "timeout" });
                }
            }
        }

        void RunLoop()
        {
            while (streaming)
            {
                try
                {
                    var receivers = DjiReceiver.Present();
                    DjiReceiver target = null;
                    for (int i = 0; i < receivers.Count; i++)
                    {
                        if (receivers[i].Path != null) { target = receivers[i]; break; }
                    }
                    if (target == null)
                    {
                        if (StreamError != null)
                            StreamError(receivers.Count == 0 ? UiLanguage.Get("WaitingInterface") : UiLanguage.Get("NeedDriver"));
                        Thread.Sleep(800);
                        continue;
                    }

                    var protocol = new DjiMicProtocol();
                    protocol.StatusUpdated += delegate(DjiMicStatus st) {
                        ExpireTimeouts();
                        if (StatusReceived != null) StatusReceived(st);
                    };
                    protocol.LevelsUpdated += delegate(int?[] lv) {
                        ExpireTimeouts();
                        if (LevelsReceived != null) LevelsReceived(lv);
                    };
                    protocol.AckReceived += delegate(ushort seq, byte status) {
                        PendingCommand pc = null;
                        lock (gate)
                        {
                            if (inflight.TryGetValue(seq, out pc)) inflight.Remove(seq);
                        }
                        if (pc != null)
                        {
                            CommandOutcome outcome = status == 0x00 ? CommandOutcome.Accepted : CommandOutcome.Rejected;
                            log(String.Format("device cmd ack key={0} seq=0x{1:X4} status=0x{2:X2}", pc.SettingKey, seq, status));
                            if (pc.Callback != null)
                                pc.Callback(new CommandResult {
                                    SettingKey = pc.SettingKey,
                                    Outcome = outcome,
                                    Detail = "0x" + status.ToString("X2")
                                });
                        }
                    };

                    PendingCommand lastDequeued = null;
                    target.RunSession(
                        () => streaming,
                        delegate {
                            ExpireTimeouts();
                            PendingCommand next;
                            if (!outgoing.TryDequeue(out next)) return null;
                            next.SentTick = Environment.TickCount;
                            lastDequeued = next;
                            lock (gate) { inflight[next.Seq] = next; }
                            return next.Frame;
                        },
                        protocol.Feed,
                        delegate(string err) {
                            log("device write failed: " + err);
                            if (lastDequeued != null)
                            {
                                PendingCommand failed = null;
                                lock (gate)
                                {
                                    if (inflight.TryGetValue(lastDequeued.Seq, out failed))
                                        inflight.Remove(lastDequeued.Seq);
                                }
                                if (failed != null && failed.Callback != null)
                                    failed.Callback(new CommandResult { SettingKey = failed.SettingKey, Outcome = CommandOutcome.Error, Detail = err });
                            }
                        });
                }
                catch (Win32Exception ex)
                {
                    string msg = ex.NativeErrorCode == 32 || ex.NativeErrorCode == 5
                        ? UiLanguage.Format("InterfaceError", ex.NativeErrorCode)
                        : UiLanguage.Format("BatteryError", ex.NativeErrorCode);
                    log("device stream error: " + msg);
                    if (StreamError != null) StreamError(msg);
                    FailAllPending(CommandOutcome.Error, msg);
                    for (int i = 0; i < 10 && streaming; i++) Thread.Sleep(100);
                }
                catch (Exception ex)
                {
                    log("device stream exception: " + ex.Message);
                    if (StreamError != null) StreamError(ex.Message);
                    FailAllPending(CommandOutcome.Error, ex.Message);
                    for (int i = 0; i < 10 && streaming; i++) Thread.Sleep(100);
                }
            }
        }

        public void Dispose()
        {
            StopLive();
        }
    }
}
