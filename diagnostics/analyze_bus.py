"""Compare a device-filtered USBPcap trace with the power-button probe's UTC cues."""
import argparse
from bisect import bisect_right
from collections import Counter, defaultdict
from datetime import datetime, timezone
from pathlib import Path
import struct

from analyze_power import crc


def records(path):
    with path.open("rb") as f:
        h = f.read(24)
        if len(h) != 24 or h[:4] != bytes.fromhex("d4c3b2a1") or struct.unpack_from("<I", h, 20)[0] != 249:
            raise ValueError("Expected little-endian USBPcap with microsecond timestamps")
        while header := f.read(16):
            sec, us, size, original = struct.unpack("<4I", header)
            data = f.read(size)
            if len(data) != size or size < 27 or size != original:
                raise ValueError("Truncated capture record")
            offset, irp, status, fn, info, bus, addr, ep, transfer, n = struct.unpack_from("<HQIHBHHBBI", data)
            if offset < 27 or offset + n != size:
                raise ValueError("Incomplete USB payload")
            yield sec + us / 1e6, bus, addr, ep, transfer, info & 1, status, data[offset:]


def analyze(pcap, trace):
    cues, names, confirmed = [], [], []
    for line in trace.read_text(encoding="utf-8-sig").splitlines():
        utc, _, phase, kind, _, _ = line.split("\t", 5)
        if kind == "cue":
            cues.append(datetime.fromisoformat(utc.replace("Z", "+00:00")).timestamp())
            names.append(phase)
        if kind == "confirmed":
            confirmed.append(phase)
    counts, extra, families, errors = Counter(), Counter(), Counter(), Counter()
    hid, bus_devices, pending = [], set(), bytearray()
    variants, frames, edges = defaultdict(list), defaultdict(Counter), []
    identity = False
    skipped = 0
    state = {}
    for time, bus, addr, ep, transfer, incoming, status, payload in records(pcap):
        bus_devices.add((bus, addr))
        i = bisect_right(cues, time) - 1
        phase = names[i] if i >= 0 else "pre-test"
        if status:
            errors[phase, hex(ep), hex(status)] += 1
        counts[hex(ep), transfer, incoming] += 1
        if (transfer == 2 and incoming and len(payload) == 18 and payload[:2] == b"\x12\x01"
                and payload[8:12] == bytes.fromhex("a32c1140")):
            identity = True
        if not payload or status:
            continue
        if ep == 0x82 and incoming:
            hid.append((phase, datetime.fromtimestamp(time, timezone.utc).isoformat(), payload.hex("-")))
        elif ep == 0x86 and incoming:
            pending.extend(payload)
            while len(pending) >= 4:
                n = pending[1]
                if pending[0] != 0x55 or pending[2] != 4 or n < 14 or crc(pending[:3], 0x77, 0x8c) != pending[3]:
                    del pending[0]
                    skipped += 1
                    continue
                if len(pending) < n:
                    break
                f = bytes(pending[:n])
                if crc(f, 0x3692, 0x8408):
                    del pending[0]
                    skipped += 1
                    continue
                del pending[:n]
                subtype = f[14] if n > 16 and f[9:12] == bytes.fromhex("5b0303") else None
                key = n, f[4:6].hex(), f[9:12].hex(), subtype
                families[key] += 1
                frames[phase][key] += 1
                if not variants[key]:
                    variants[key] = [set() for _ in range(n - 2)]
                for pos, byte in enumerate(f[:-2]):
                    variants[key][pos].add(byte)
                if subtype == 3 and n in (54, 86, 118):
                    online = {}
                    for slot in range(52, n - 2, 32):
                        tx = f[slot + 1]
                        if tx in (1, 2) and f[44] & (1 << (tx - 1)):
                            online[tx] = (bool(f[slot+6] & 128), bool(f[slot+7] & 1), bool(f[20] & 32))
                    if online != state:
                        edges.append((phase, online))
                    state = online
        elif phase not in ("pre-test", "complete"):
            extra[phase, hex(ep), transfer, incoming, len(payload)] += 1
    print("Bus devices:", sorted(bus_devices), "2CA3:4011 descriptor:", identity)
    print("Confirmed:", confirmed)
    print("Endpoint, transfer, completion:", dict(counts), "USB errors:", dict(errors))
    print("HID input:", hid)
    print("Other nonempty transfers during tests:", dict(extra))
    print("Bulk frame families:", dict(families), "Unparsed bytes:", skipped + len(pending))
    print("Changing offsets excluding CRC:", {k: [i for i, s in enumerate(v) if len(s)>1] for k,v in variants.items()})
    print("State changes (permission, TX NC, RX NC):", edges)
    for phase in confirmed:
        print(phase, sum(frames[phase].values()), "bulk frames;", sum(1 for p, _, _ in hid if p == phase), "HID reports")
    if len(bus_devices) != 1 or not identity:
        raise ValueError("Expected one verified DJI receiver with injected descriptors")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pcap", type=Path)
    parser.add_argument("cues", type=Path)
    args = parser.parse_args()
    analyze(args.pcap, args.cues)
