// Adapted from the Voltide DJI receiver implementation and DJI-Mic-Control PROTOCOL.md. See THIRD-PARTY-NOTICES.md.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace MicBattery
{
    internal sealed class DjiMicStatus
    {
        public DjiMicProtocol.Transmitter[] Slots;
        public int?[] AudioLevels;
        public sbyte RxGainDb;
        public sbyte MonitorGainDb;
        public bool RxNoiseCancelEnabled;
        public bool RxStrongNoiseCancel;
        public bool Stereo;
        public bool RxAutoOff;
        public bool ClipLimiter;
        public bool SafetyTrack;
        public bool PlugFreeSpeaker;
        public string RxProductName;
        public string RxFirmware;

        public bool NoiseCancelEnabled
        {
            get
            {
                if (Slots != null)
                {
                    for (int i = 0; i < Slots.Length; i++)
                        if (Slots[i] != null) return Slots[i].NoiseCancelEnabled;
                }
                return RxNoiseCancelEnabled;
            }
        }

        public bool StrongNoiseCancel
        {
            get
            {
                if (Slots != null)
                {
                    for (int i = 0; i < Slots.Length; i++)
                        if (Slots[i] != null) return Slots[i].StrongNoiseCancel;
                }
                return RxStrongNoiseCancel;
            }
        }

        public bool? LowCut
        {
            get
            {
                if (Slots != null)
                    for (int i = 0; i < Slots.Length; i++)
                        if (Slots[i] != null) return Slots[i].LowCut;
                return null;
            }
        }

        public bool? MicLedsOn
        {
            get
            {
                if (Slots != null)
                    for (int i = 0; i < Slots.Length; i++)
                        if (Slots[i] != null) return Slots[i].MicLedsOn;
                return null;
            }
        }

        public bool? TxAutoOff
        {
            get
            {
                if (Slots != null)
                    for (int i = 0; i < Slots.Length; i++)
                        if (Slots[i] != null) return Slots[i].AutoOff;
                return null;
            }
        }

        public int ConnectedTxCount
        {
            get
            {
                int n = 0;
                if (Slots != null)
                    for (int i = 0; i < Slots.Length; i++)
                        if (Slots[i] != null) n++;
                return n;
            }
        }
    }

    // Passive status/identity/level pushes and DUML v2 command framing on MI_06.
    internal sealed class DjiMicProtocol
    {
        public const ushort TargetRx = 0x0000;
        public const ushort TargetTxBroadcast = 0xFFFF;
        public const ushort TargetTx1 = 0x0001;
        public const ushort TargetTx2 = 0x0002;

        public const ushort CmdLowCut = 0x0003;
        public const ushort CmdStereo = 0x0008;
        public const ushort CmdMicLeds = 0x000A;
        public const ushort CmdAutoOff = 0x0010;
        public const ushort CmdClipLimiter = 0x001E;
        public const ushort CmdSafetyTrack = 0x0021;
        public const ushort CmdMonitorGain = 0x0026;
        public const ushort CmdVoiceTone = 0x0029;
        public const ushort CmdNcMode = 0x0037;
        public const ushort CmdNcEnabled = 0x0038;
        public const ushort CmdRxGain = 0x0039;

        internal sealed class Transmitter
        {
            private static readonly int[] Estimates = { 0, 100, 90, 75, 60, 35, 15, 5 };
            public readonly int? EstimatedPercent;
            public readonly bool Charging;
            public readonly bool NoiseCancelEnabled;
            public readonly bool StrongNoiseCancel;
            public readonly bool MicLedsOn;
            public readonly bool AutoOff;
            public readonly bool ClipLimiter;
            public readonly bool LowCut;
            // 0 = Standard, 1 = Rich, 2 = Bright
            public readonly byte VoiceTone;

            public Transmitter(byte slotFlags7)
                : this(0, slotFlags7, 0, 0)
            {
            }

            public Transmitter(byte slotFlags6, byte slotFlags7, byte slotFlags8, byte slotFlags9)
            {
                int gauge = (slotFlags7 >> 2) & 7;
                if (gauge != 0) EstimatedPercent = Estimates[gauge];
                Charging = (slotFlags7 & 2) != 0;
                NoiseCancelEnabled = (slotFlags7 & 1) != 0;
                MicLedsOn = (slotFlags6 & 0x02) == 0;
                AutoOff = (slotFlags6 & 0x10) != 0;
                StrongNoiseCancel = (slotFlags6 & 0x20) != 0;
                ClipLimiter = (slotFlags8 & 0x04) != 0;
                LowCut = (slotFlags9 & 0x20) != 0;
                if ((slotFlags9 & 0x80) != 0) VoiceTone = 2;
                else if ((slotFlags9 & 0x40) != 0) VoiceTone = 1;
                else VoiceTone = 0;
            }
        }

        private readonly List<byte> pending = new List<byte>();
        private readonly int?[] audioLevels = new int?[2];

        public Transmitter[] Slots { get; private set; }
        public DjiMicStatus Latest { get; private set; }
        public string RxProductName { get; private set; }
        public string RxFirmware { get; private set; }
        public int?[] AudioLevels { get { return new int?[] { audioLevels[0], audioLevels[1] }; } }

        public event Action<ushort, byte> AckReceived;
        public event Action<DjiMicStatus> StatusUpdated;
        public event Action<int?[]> LevelsUpdated;

        public static byte[] BuildV2Command(ushort seq, ushort target, ushort cmd, byte value)
        {
            byte[] frame = new byte[22];
            frame[0] = 0x55;
            frame[1] = 22;
            frame[2] = 0x04;
            frame[3] = (byte)ChecksumBytes(frame, 0, 3, 0x77, 0x8C);
            frame[4] = 0x02;
            frame[5] = 0x5A;
            frame[6] = (byte)(seq & 0xFF);
            frame[7] = (byte)(seq >> 8);
            frame[8] = 0x40;
            frame[9] = 0x5B;
            frame[10] = 0x01;
            frame[11] = 0x02;
            frame[12] = (byte)(target & 0xFF);
            frame[13] = (byte)(target >> 8);
            frame[14] = 0x00;
            frame[15] = 0x00;
            frame[16] = (byte)(cmd & 0xFF);
            frame[17] = (byte)(cmd >> 8);
            frame[18] = 0x01;
            frame[19] = value;
            int tail = ChecksumBytes(frame, 0, 20, 0x3692, 0x8408);
            frame[20] = (byte)(tail & 0xFF);
            frame[21] = (byte)(tail >> 8);
            return frame;
        }

        public void Feed(byte[] data, int count)
        {
            for (int i = 0; i < count; i++) pending.Add(data[i]);
            int pos = 0;
            while (pending.Count - pos >= 4)
            {
                int length = pending[pos + 1];
                if (pending[pos] != 0x55 || pending[pos + 2] != 4 || length < 14 ||
                    Checksum(pending, pos, 3, 0x77, 0x8c) != pending[pos + 3])
                {
                    pos++;
                    continue;
                }
                if (pending.Count - pos < length) break;
                if (Checksum(pending, pos, length, 0x3692, 0x8408) != 0)
                {
                    pos++;
                    continue;
                }

                if (length == 14 && pending[pos + 4] == 0x5a && pending[pos + 5] == 2 &&
                    pending[pos + 8] == 0x80 && pending[pos + 9] == 0x5b && pending[pos + 10] == 1)
                {
                    ushort ackSeq = (ushort)(pending[pos + 6] | (pending[pos + 7] << 8));
                    byte ackStatus = pending[pos + 11];
                    if (AckReceived != null) AckReceived(ackSeq, ackStatus);
                }
                else if (length > 16 && pending[pos + 4] == 0x5a && pending[pos + 5] == 2 &&
                    pending[pos + 9] == 0x5b && pending[pos + 10] == 3 && pending[pos + 11] == 3 &&
                    pending[pos + 12] == length - 16 && pending[pos + 13] == 0)
                {
                    int body = pos + 14;
                    int end = pos + length - 2;
                    byte kind = pending[body];
                    if (kind == 3) ReadStatus(pos, body, end);
                    else if (kind == 5) ReadLevels(body, end);
                    else if (kind == 1) ReadIdentity(body, end);
                }
                pos += length;
            }
            if (pos > 0) pending.RemoveRange(0, pos);
        }

        private void ReadStatus(int framePos, int body, int end)
        {
            int size = end - body;
            if ((size != 38 && size != 70 && size != 102) || pending[body + 1] != 0) return;
            int connected = pending[body + 30] & 3;
            Transmitter[] next = new Transmitter[2];
            int seen = 0;
            for (int p = body + 38; p < end; p += 32)
            {
                int unit = pending[p + 1];
                if (pending[p] != 2 || pending[p + 5] != 26 || unit < 1 || unit > 2) return;
                int bit = 1 << (unit - 1);
                if ((connected & bit) == 0) continue;
                if ((seen & bit) != 0) return;
                next[unit - 1] = new Transmitter(pending[p + 6], pending[p + 7], pending[p + 8], pending[p + 9]);
                seen |= bit;
            }
            if (seen != connected) return;
            if ((connected & 1) == 0) audioLevels[0] = null;
            if ((connected & 2) == 0) audioLevels[1] = null;
            Slots = next;

            byte flags1 = pending[framePos + 20];
            byte flags2 = pending[framePos + 21];
            sbyte rxGain = unchecked((sbyte)pending[framePos + 22]);
            sbyte monGain = unchecked((sbyte)pending[framePos + 27]);
            byte flags3 = pending[framePos + 48];

            var snap = new DjiMicStatus {
                Slots = next,
                AudioLevels = new int?[] { audioLevels[0], audioLevels[1] },
                RxGainDb = rxGain,
                MonitorGainDb = monGain,
                RxNoiseCancelEnabled = (flags1 & 0x20) != 0,
                RxStrongNoiseCancel = (flags1 & 0x08) != 0,
                Stereo = (flags2 & 0x04) != 0,
                RxAutoOff = (flags2 & 0x01) != 0,
                PlugFreeSpeaker = (flags3 & 0x02) != 0,
                ClipLimiter = (flags3 & 0x10) != 0,
                SafetyTrack = (flags3 & 0x40) != 0,
                RxProductName = RxProductName,
                RxFirmware = RxFirmware
            };
            Latest = snap;
            if (StatusUpdated != null) StatusUpdated(snap);
        }

        private void ReadLevels(int body, int end)
        {
            bool changed = false;
            int p = body;
            while (p + 6 <= end)
            {
                byte tag = pending[p];
                byte unit = pending[p + 1];
                byte len = pending[p + 5];
                if (p + 6 + len > end) break;
                if (tag == 5 && len == 1 && (unit == 1 || unit == 2))
                {
                    audioLevels[unit - 1] = pending[p + 6];
                    changed = true;
                }
                p += 6 + len;
            }
            if (changed)
            {
                var copy = new int?[] { audioLevels[0], audioLevels[1] };
                if (Latest != null) Latest.AudioLevels = copy;
                if (LevelsUpdated != null) LevelsUpdated(copy);
            }
        }

        private void ReadIdentity(int body, int end)
        {
            int p = body;
            while (p + 6 <= end)
            {
                byte tag = pending[p];
                byte unit = pending[p + 1];
                byte len = pending[p + 5];
                if (p + 6 + len > end) break;
                if (unit == 0 && tag == 1 && len >= 4)
                {
                    RxFirmware = String.Format(CultureInfo.InvariantCulture, "{0:00}.{1:00}.{2:00}.{3:00}",
                        pending[p + 9], pending[p + 8], pending[p + 7], pending[p + 6]);
                }
                else if (unit == 0 && tag == 6 && len > 0)
                {
                    byte[] nameBytes = new byte[len];
                    for (int i = 0; i < len; i++) nameBytes[i] = pending[p + 6 + i];
                    RxProductName = Encoding.ASCII.GetString(nameBytes).TrimEnd('\0').Trim();
                }
                p += 6 + len;
            }
        }

        private static int Checksum(List<byte> bytes, int start, int length, int crc, int polynomial)
        {
            for (int i = start; i < start + length; i++)
            {
                crc ^= bytes[i];
                for (int b = 0; b < 8; b++)
                    crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ polynomial;
            }
            return crc;
        }

        private static int ChecksumBytes(byte[] bytes, int start, int length, int crc, int polynomial)
        {
            for (int i = start; i < start + length; i++)
            {
                crc ^= bytes[i];
                for (int b = 0; b < 8; b++)
                    crc = (crc & 1) == 0 ? crc >> 1 : (crc >> 1) ^ polynomial;
            }
            return crc;
        }
    }
}
