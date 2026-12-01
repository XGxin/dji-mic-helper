// Adapted from the Voltide DJI receiver implementation. See THIRD-PARTY-NOTICES.md.
using System;
using System.Collections.Generic;

namespace MicBattery
{
    // Passive status pushes on the receiver's MI_06 bulk IN endpoint.
    internal sealed class DjiMicProtocol
    {
        internal sealed class Transmitter
        {
            private static readonly int[] Estimates = { 0, 100, 90, 75, 60, 35, 15, 5 };
            public readonly int? EstimatedPercent;
            public readonly bool Charging;

            public Transmitter(byte flags)
            {
                int gauge = (flags >> 2) & 7;
                if (gauge != 0) EstimatedPercent = Estimates[gauge];
                Charging = (flags & 2) != 0;
            }
        }

        private readonly List<byte> pending = new List<byte>();

        public Transmitter[] Slots { get; private set; }

        public void Feed(byte[] data, int count)
        {
            for (int i = 0; i < count; i++) pending.Add(data[i]);
            int pos = 0;
            while (pending.Count - pos >= 4)
            {
                int length = pending[pos + 1];
                if (pending[pos] != 0x55 || pending[pos + 2] != 4 || length < 16 ||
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
                if (pending[pos + 4] == 0x5a && pending[pos + 5] == 2 &&
                    pending[pos + 9] == 0x5b && pending[pos + 10] == 3 && pending[pos + 11] == 3 &&
                    pending[pos + 12] == length - 16 && pending[pos + 13] == 0 && length > 16)
                {
                    int body = pos + 14;
                    int end = pos + length - 2;
                    if (pending[body] == 3) ReadStatus(body, end);

                }
                pos += length;
            }
            if (pos > 0) pending.RemoveRange(0, pos);
        }

        private void ReadStatus(int body, int end)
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
                next[unit - 1] = new Transmitter(pending[p + 7]);
                seen |= bit;
            }
            if (seen != connected) return;
            Slots = next;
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
    }
}
