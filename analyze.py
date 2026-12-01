"""Show reference marks and actual HID changes on the capture's monotonic clock."""

import argparse
import json
import locale
import sys
from collections import Counter, defaultdict
from pathlib import Path


def prefer_english():
    if sys.platform == "win32":
        import ctypes
        import winreg

        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\DjiMicVoiceToggle") as key:
                choice = winreg.QueryValueEx(key, "Language")[0]
                if choice in ("zh-CN", "en"):
                    return choice == "en"
        except OSError:
            pass
        return ctypes.windll.kernel32.GetUserDefaultUILanguage() & 0x3FF != 0x04
    return not (locale.getlocale()[0] or "").lower().startswith("zh")


def label(zh, en):
    return en if english else zh


english = prefer_english()


def load(path):
    events = []
    with path.open("rb") as stream:
        for number, line in enumerate(stream, start=1):
            if not line.endswith(b"\n"):
                print(label(f"第 {number} 行尚未写完，跳过末行。", f"Skipping incomplete final line {number}."))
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
    print(label(f"已登记 {len(inventory)} 个 HID 集合", f"HID collections: {len(inventory)}"))
    report_label = label("输入报告", "Input report")
    for device in sorted(inventory.values(), key=lambda d: d["path"]):
        print(f'  {device["collection"]}  Page {device["page"]}  '
              f'Usage {device["usage"]}  {report_label} {device["input_bytes"]} B')

    for trial, rows in trials.items():
        gesture = next((r["data"]["gesture"] for r in rows if r["kind"] == "select_trial"), label("未知", "Unknown"))
        if english:
            gesture = {"短按": "Short press", "双击": "Double-click"}.get(gesture, gesture)
            if gesture.startswith("长按 ") and gesture.endswith(" 秒"):
                gesture = f"Hold for {gesture[3:-2]} s"
        counts = Counter(r["data"]["collection"] for r in rows if r["kind"] == "hid")
        first = next((r["ms"] for r in rows if r["kind"] == "reference_down"), None)
        origin = first if first is not None else rows[0]["ms"]
        print(label(f"\n第 {trial} 组　{gesture}　报告 {dict(counts)}", f"\nTrial {trial}  {gesture}  Reports {dict(counts)}"))
        if first is None:
            print(label("  缺少同步鼠标按下标记。相对时间以本组首条记录为准。", "  No reference press. Times are relative to the first event in this trial."))
        else:
            print(label("  相对时间以本组第一次鼠标按下为准。", "  Times are relative to the first reference press."))
        # Retain the report ID and full device path when comparing states.
        previous = {}
        for row in rows:
            kind, d = row["kind"], row["data"]
            if kind == "hid":
                key = (d["path"], d["raw"].split("-", 1)[0])
                if previous.get(key) == d["raw"]:
                    continue
                previous[key] = d["raw"]
                active = d.get("active")
                decoded = label("未解析", "Not decoded") if active is None else (active or label("无活动按钮", "No active buttons"))
                detail = f'{d["collection"]}  {d["raw"]}  {decoded}'
            elif kind.startswith("reference_"):
                duration = d.get("duration_ms")
                detail = f'{label("鼠标", "Mouse")} #{d["reference"]}  {kind}'
                if duration is not None:
                    detail += f"  {duration:.1f} ms"
            else:
                continue
            print(f'  {row["ms"] - origin:+10.1f} ms  {detail}')


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("capture", type=Path, nargs="?")
    parser.add_argument("--language", choices=["en", "zh-CN"], help="Display language / 显示语言")
    args = parser.parse_args()
    if args.language:
        english = args.language == "en"
    path = args.capture
    if path is None:
        candidates = list((Path(__file__).parent / "captures").glob("*.jsonl"))
        if not candidates:
            parser.exit(1, label("没有抓包日志。\n", "No capture logs found.\n"))
        path = max(candidates, key=lambda p: p.stat().st_mtime)
    print(path)
    summarize(load(path))
