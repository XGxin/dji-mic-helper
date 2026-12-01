"""Show reference marks and actual HID changes on the capture's monotonic clock."""

import argparse
import json
from collections import Counter, defaultdict
from pathlib import Path


def load(path):
    events = []
    with path.open("rb") as stream:
        for number, line in enumerate(stream, start=1):
            if not line.endswith(b"\n"):
                print(f"第 {number} 行尚未写完，跳过末行。")
                break
            events.append(json.loads(line))
    return events


def summarize(events):
    inventory = {}
    trials = defaultdict(list)
    for event in events:
        data = event["data"]
        if event["kind"] == "collection":
            inventory[data["path"]] = data
        if "trial" in data:
            trials[data["trial"]].append(event)
        if event["kind"] in ("error", "removed"):
            print(f'{event["ms"]:.1f} ms  {event["kind"]}  {data}')
    print(f"已登记 {len(inventory)} 个 HID 集合")
    for device in sorted(inventory.values(), key=lambda d: d["path"]):
        print(f'  {device["collection"]}  Page {device["page"]}  '
              f'Usage {device["usage"]}  输入报告 {device["input_bytes"]} B')

    for trial, rows in trials.items():
        label = next((r["data"]["gesture"] for r in rows if r["kind"] == "select_trial"), "未知")
        counts = Counter(r["data"]["collection"] for r in rows if r["kind"] == "hid")
        first = next((r["ms"] for r in rows if r["kind"] == "reference_down"), None)
        origin = first if first is not None else rows[0]["ms"]
        print(f"\n第 {trial} 组　{label}　报告 {dict(counts)}")
        if first is None:
            print("  缺少同步鼠标按下标记。相对时间以本组首条记录为准。")
        else:
            print("  相对时间以本组第一次鼠标按下为准。")
        # Retain the report ID and full device path when comparing states.
        previous = {}
        for row in rows:
            kind, d = row["kind"], row["data"]
            if kind == "hid":
                key = (d["path"], d["raw"].split("-", 1)[0])
                if previous.get(key) == d["raw"]:
                    continue
                previous[key] = d["raw"]
                active = d["active"]
                decoded = "未解析" if active is None else (active or "无活动按钮")
                detail = f'{d["collection"]}  {d["raw"]}  {decoded}'
            elif kind.startswith("reference_"):
                duration = d.get("duration_ms")
                detail = f'鼠标 #{d["reference"]}  {kind}'
                if duration is not None:
                    detail += f"  {duration:.1f} ms"
            else:
                continue
            print(f'  {row["ms"] - origin:+10.1f} ms  {detail}')


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path, nargs="?")
    path = parser.parse_args().capture
    if path is None:
        candidates = list((Path(__file__).parent / "captures").glob("*.jsonl"))
        if not candidates:
            parser.exit(1, "没有抓包日志。\n")
        path = max(candidates, key=lambda p: p.stat().st_mtime)
    print(path)
    summarize(load(path))
