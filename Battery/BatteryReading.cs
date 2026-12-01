using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace MicBattery
{
    internal sealed class BatteryReading
    {
        public readonly string Detail;
        public readonly int? Lowest;

        internal BatteryReading(string detail, int? lowest = null)
        {
            Detail = detail;
            Lowest = lowest;
        }

        internal static BatteryReading Read()
        {
            var receivers = DjiReceiver.Present();
            if (receivers.Count == 0) return new BatteryReading("等待电量接口");
            receivers.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id));
            var lines = new List<string>();
            int? lowest = null;
            for (int rx = 0; rx < receivers.Count; rx++)
            {
                var receiver = receivers[rx];
                string prefix = receivers.Count > 1 ? "RX" + (rx + 1) + " " : "";
                if (receiver.Path == null)
                {
                    lines.Add(prefix + "MI_06 需要 WinUSB");
                    continue;
                }
                try
                {
                    var slots = receiver.ReadStatus().Slots;
                    if (slots == null) lines.Add(prefix + "等待电量上报");
                    else AddTransmitters(slots, prefix, lines, ref lowest);
                }
                catch (Win32Exception ex)
                {
                    lines.Add(prefix + (ex.NativeErrorCode == 32 || ex.NativeErrorCode == 5 ?
                        "电量接口无法访问 (" : "电量读取失败 (") + ex.NativeErrorCode + ")");
                }
            }
            return new BatteryReading(String.Join(Environment.NewLine, lines), lowest);
        }

        internal static void AddTransmitters(DjiMicProtocol.Transmitter[] slots, string prefix,
                                            List<string> lines, ref int? lowest)
        {
            int before = lines.Count;
            for (int i = 0; i < slots.Length; i++)
            {
                var tx = slots[i];
                if (tx == null) continue;
                int? value = tx.EstimatedPercent;
                if (value.HasValue && (!lowest.HasValue || value.Value < lowest.Value)) lowest = value;
                lines.Add(prefix + "TX" + (i + 1) + (value.HasValue ? " 约 " + value + "%" : " 电量未知") +
                          (tx.Charging ? " · 充电中" : ""));
            }
            if (lines.Count == before) lines.Add(prefix + "等待发射器连接");
        }
    }
}
