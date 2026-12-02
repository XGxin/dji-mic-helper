using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace MicBattery
{
    internal sealed class BatteryReading
    {
        // Store readings independently of the display language, including results from background polls.
        sealed class Line
        {
            internal string Prefix, Key;
            internal object[] Values;
            internal bool Charging;

            public override string ToString()
            {
                return Prefix + UiLanguage.Format(Key, Values) + (Charging ? UiLanguage.Get("Charging") : "");
            }
        }
        readonly List<Line> lines = new List<Line>();
        internal string Detail { get { return String.Join(Environment.NewLine, lines); } }
        internal int? Lowest { get; private set; }
        internal DjiMicStatus Status { get; set; }

        internal BatteryReading() {}
        internal BatteryReading(string statusKey) { Add("", statusKey); }

        internal static BatteryReading FromStatus(DjiMicStatus status)
        {
            var reading = new BatteryReading { Status = status };
            if (status == null || status.Slots == null) reading.Add("", "WaitingBattery");
            else reading.AddTransmitters(status.Slots, "");
            return reading;
        }

        Line Add(string prefix, string key, params object[] values)
        {
            var line = new Line { Prefix=prefix, Key=key, Values=values };
            lines.Add(line);
            return line;
        }

        internal static BatteryReading Read()
        {
            var receivers = DjiReceiver.Present();
            if (receivers.Count == 0) return new BatteryReading("WaitingInterface");
            receivers.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id));
            var result = new BatteryReading();
            for (int rx = 0; rx < receivers.Count; rx++)
            {
                var receiver = receivers[rx];
                string prefix = receivers.Count > 1 ? "RX" + (rx + 1) + " " : "";
                if (receiver.Path == null)
                {
                    result.Add(prefix, "NeedDriver");
                    continue;
                }
                try
                {
                    var protocol = receiver.ReadStatus();
                    var slots = protocol.Slots;
                    if (result.Status == null && protocol.Latest != null) result.Status = protocol.Latest;
                    if (slots == null) result.Add(prefix, "WaitingBattery");
                    else result.AddTransmitters(slots, prefix);
                }
                catch (Win32Exception ex)
                {
                    result.Add(prefix, ex.NativeErrorCode == 32 || ex.NativeErrorCode == 5 ?
                        "InterfaceError" : "BatteryError", ex.NativeErrorCode);
                }
            }
            return result;
        }

        internal void AddTransmitters(DjiMicProtocol.Transmitter[] slots, string prefix)
        {
            int before = lines.Count;
            for (int i = 0; i < slots.Length; i++)
            {
                var tx = slots[i];
                if (tx == null) continue;
                var value = tx.EstimatedPercent;
                if (value.HasValue && (!Lowest.HasValue || value.Value < Lowest.Value)) Lowest = value;
                var line = value.HasValue ? Add(prefix, "Estimate", i+1, value.Value) : Add(prefix, "UnknownBattery", i+1);
                line.Charging = tx.Charging;
            }
            if (lines.Count == before) Add(prefix, "WaitingTx");
        }
    }
}
