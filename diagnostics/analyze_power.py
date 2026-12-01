"""Summarize a power-button diagnostic capture. Raw receiver identifiers stay in the local log."""
import argparse
from collections import Counter
from pathlib import Path


def crc(data, value, polynomial):
    for byte in data:
        value ^= byte
        for _ in range(8):
            value = (value >> 1) ^ (polynomial if value & 1 else 0)
    return value


def analyze(path):
    buf = bytearray()
    counts = Counter()
    hid = Counter()
    previous = {}
    skipped = 0
    for row in path.read_text(encoding="utf-8-sig").splitlines():
        utc, ms, phase, kind, source, data = row.split("\t", 5)
        if kind in ("cue", "confirmed", "discarded", "error", "end"):
            print(f"{ms:>12}  {phase:<13}  {kind} {data}")
        if kind == "hid":
            hid[source, data] += 1
            print(f"{ms:>12}  {phase:<13}  HID {source} {data}")
        if kind != "bulk":
            continue
        buf.extend(bytes.fromhex(data.replace("-", " ")))
        while len(buf) >= 4:
            size = buf[1]
            if buf[0] != 0x55 or buf[2] != 4 or size < 14 or crc(buf[:3], 0x77, 0x8C) != buf[3]:
                del buf[0]
                skipped += 1
                continue
            if len(buf) < size:
                break
            frame = bytes(buf[:size])
            if crc(frame, 0x3692, 0x8408):
                del buf[0]
                skipped += 1
                continue
            del buf[:size]
            push_type = frame[14] if frame[9:12] == bytes.fromhex("5b 03 03") and size > 16 else None
            counts[size, frame[4:6].hex(), frame[9:12].hex(), push_type] += 1
            if push_type != 3 or size not in (54, 86, 118):
                continue
            online = {}
            for offset in range(52, size - 2, 32):
                unit = frame[offset + 1]
                if unit not in (1, 2) or not (frame[44] & (1 << (unit - 1))):
                    continue
                online[unit] = (bool(frame[offset + 6] & 128), bool(frame[offset + 7] & 1), bool(frame[20] & 32))
                if previous.get(unit) != online[unit]:
                    print(f"{ms:>12}  {phase:<13}  TX{unit} (button permission, TX NC, RX NC) = {online[unit]}")
            previous = online
    print("Frame counts (length, endpoints in header, command bytes, push type):", dict(counts))
    print("HID reports:", dict(hid), "Unparsed bytes:", skipped + len(buf))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path)
    analyze(parser.parse_args().capture)
