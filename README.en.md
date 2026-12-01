# DJI Mic Helper

[简体中文](README.md) · **English**

DJI Mic Helper is a Windows tray app for the DJI Mic Mini 2. It shows the transmitter’s estimated battery level and lets you use its pairing button to trigger your dictation app’s keyboard shortcut. This is an independent community project with no affiliation with DJI.

## Quick start

1. Download **DjiMicVoice.exe** from the [latest release](https://github.com/XGxin/dji-mic-helper/releases/latest). To get the optional diagnostic tool as well, download and extract the Windows x64 ZIP. Both programs require 64-bit Windows and .NET Framework 4.8.
2. Connect the receiver to your PC over USB and run **DjiMicVoice.exe**. Once a paired transmitter is online, check its battery in the notification area.
3. For dictation, choose **Record shortcut** in the helper and press the desired keys. Set the same shortcut for hands-free dictation in a voice input app that accepts simulated keystrokes. Click in a text field. Press the transmitter’s pairing button once to start dictating and again to stop.

Under **General**, you can switch both the theme (**System**, **Light**, or **Dark**, or click the top-right `☾` / `☀` button) and display language (**System**, **简体中文**, or **English**). Changes apply immediately to both the settings window and the tray menu and are saved for the current Windows user. The optional diagnostic tool reads the same language preference at startup.

## Auto-send & app whitelist

When **After dictation stops** is enabled under **Auto-send**, your first short press of the pairing button starts dictation and your second short press after speaking stops it. If the foreground app is checked in the whitelist, the helper waits asynchronously for the voice IME to commit and settle the text (default `450 ms` settle, `4000 ms` max wait), verifies the foreground window has not changed, and sends that app’s configured shortcut (`Enter`, `Ctrl + Enter`, `Shift + Enter`, `Alt + S`, or custom).

- Only checked apps in the whitelist ever receive simulated send keys. Starter entries include `WeChat`, `Weixin`, `Feishu`, `Lark`, `DingTalk`, `QQ`, `Telegram`, `Slack`, and `Discord`, and you can pick any currently open app in one click.
- **Hardware notes**: USBPcap bus captures on the tested receiver (see [diagnostics/POWER-BUTTON.md](diagnostics/POWER-BUTTON.md)) showed no distinct USB event for the transmitter’s power button, and rapid double-pressing the pairing button switches the transmitter between RX and Bluetooth modes in DJI firmware. Triggering auto-send on dictation stop keeps 48 kHz USB receiver audio and native power-button behavior intact.

## Transmitter battery

![Tray icons showing unknown and estimated battery levels of 5%, 15%, 35%, 60% and 100%](assets/tray-battery.png)

- The tray icon shows an estimated percentage and a bar. With two transmitters online, it shows the lower **known** reading. Hover over the icon or open Settings to see each transmitter and its charging status.
- The device reports seven levels, displayed as approximately 100%, 90%, 75%, 60%, 35%, 15%, and 5%. A dash means the receiver has not reported a valid level. Unplugging the receiver restores the app icon.
- The helper reads status updates from **MI_06 (WinUSB)**. It refreshes about every 15 seconds when a reading is available and retries about every 5 seconds while waiting. Button events use the separate MI_00 HID interface. Audio uses MI_01. If you see “MI_06 requires WinUSB,” check that interface in Device Manager. The helper does not install drivers or change firmware.
- Tested receiver: **Wireless Mic Rx**, USB VID **2CA3**, PID **4011**. Other models and firmware versions require separate verification.

## Dictation shortcut

Each short press sends one complete key-down and key-up sequence. The dictation app starts or stops listening. The default is **Right Ctrl + /**. The counter shows how many complete shortcuts the helper sent. If you unplug the receiver during dictation, use the keyboard or the dictation app to end the session.

In **Shortcuts**, click **Record shortcut** and press the keys together. A single key such as F9 also works. The helper displays key names and virtual-key codes and distinguishes left and right modifiers. Release all keys to save, or choose **Cancel recording** or switch windows to discard the recording. The helper skips a trigger if a physical modifier or a key in the shortcut is already held.

The tested **Doubao IME 1.1.1.12** accepted a physical right Ctrl tap for hands-free dictation, but ignored both the helper’s simulated tap and a mouse side button mapped to the same key. Its global shortcut handler filters Windows events marked as injected. Recording the same shortcut again does not resolve this limitation.

Closing Settings hides it in the tray. Open the EXE again to show the running instance. Right-click the tray icon to configure the shortcut, start at sign-in, view the debug log, or quit. Start at sign-in is off by default.

### Windows volume behavior

The helper monitors COL01 on the tested 2CA3:4011 receiver and recognizes it again after reconnection. When it detects a DJI click, it checks the default playback device for a matching small volume increase. A single matching change is usually restored after about 0.15 seconds, including the previous mute state. Keyboard volume changes alone do not trigger this adjustment. The helper skips restoration after other consumer-control input, an output device switch, or several volume changes in the same window. Windows volume notifications lack a physical device ID, so a coincident small change from another app can also match.

On the tested Windows 11 25H2 system, the helper temporarily hides the volume overlay for a DJI click. It releases the overlay when Windows dismisses it, another consumer-control input arrives, or a later volume change is detected. Keyboard volume controls normally still show the overlay. It may appear the first time Explorer creates the window after a restart or if a Windows update changes its structure. Other notifications sharing that window can also be briefly hidden. A second DjiMicVoice.exe process restores the overlay if the main app exits unexpectedly.

The debug log is at `%LOCALAPPDATA%\DjiMicVoiceToggle\voice.log`. A successful correction records `volume guard restored` and the volume read back from Windows. An unmatched click records `volume guard skipped`. Your dictation app handles audio capture and transcription.

## Button reports and device interfaces

Three recorded COL01 sequences on the test receiver each contained `06-01-00` (usage 0xE9 active), followed by `06-00-00` (cleared). Replaying the six reports produced three triggers. The helper tracks 0xE9 separately for each receiver and sends the shortcut only on the inactive-to-active transition. Repeated active reports and the clear report do not trigger another shortcut. The samples establish click behavior only.

Windows enumerated **Wireless Mic Rx, 2CA3:4011**, on November 30, 2026. MI_00 used HidUsb, MI_01 used usbaudio, and MI_06 used WinUSB. Device Manager also listed the microphone recording endpoint.

| MI_00 collection | Usage page / usage | Windows input report | Capabilities reported by Windows |
| --- | --- | ---: | --- |
| COL01 | 000C / 0001 | 3 bytes | Consumer Control, report ID 06. Includes Volume Increment (00E9) and Volume Decrement (00EA). |
| COL02 | 000B / 0001 | 3 bytes | Telephony, report ID 07. |
| COL03 | FF90 / 0001 | 64 bytes | Vendor-defined. |
| COL04 | FF82 / 0001 | 64 bytes | Vendor-defined. |

Report lengths come from the Windows HID parser. Compare actual gestures with the reports to determine which usages activate and what happens during a hold. MI_06 is a separate vendor interface with class/subclass/protocol FF/F0/00. The helper reads battery status there. The probe covers the four HID collections in the table. Monitoring MI_06 USB traffic requires a separate capture.

## Optional button diagnostics

Run **DjiMicProbe.exe** to capture reports from the receiver. Opening it again brings back the same session. The probe filters by Windows Raw Input device handle and saves only matching HID reports. Capture begins at startup and continues when the window loses focus.

1. Connect the paired transmitter and receiver. Leave them idle for a few seconds to establish a baseline.
2. Select **Short press**. With one hand, press and release the transmitter’s pairing button. With the other, press and release the left mouse button in the blue reference pad at the same time. For a double-click, repeat twice.
3. Choose **Next** to test a short press, a double-click, and holds of 0.5, 1, 2, and 5 seconds. Leave a second or two between trials. If a long hold starts pairing, note the trial and reconnect before continuing. You can repeat any trial.
4. Choose **Finish and save** or close the window. Logs are written to the captures directory alongside the probe. The mouse only marks events in the blue pad. Hand timing is approximate and cannot establish millisecond-level physical latency.

### Read a capture

From the project directory, run the following command to summarize the latest capture. To select a file, append its JSONL path.

~~~powershell
python -X utf8 .\analyze.py
~~~

The analysis script uses the helper’s language preference on Windows. Pass `--language en` or `--language zh-CN` to override it for one run.

Each record contains UTC time and monotonic milliseconds since capture began. HID records include the device path, collection, raw bytes, Windows message time, and active buttons on the primary usage page. An empty string means the parser returned zero active buttons. A null value means there was no parsable button list on that page. Compare vendor-defined reports by their raw bytes. Multiple reports in one Raw Input message share its Windows message time. These timestamps reflect host-side receipt or processing.

The script shows mouse edges and report changes relative to the first reference press in each trial. Counts include repeated identical reports, and all repeats remain in the raw log. Compare changes in vendor collections with the idle baseline, the physical gestures, and pairing state. For everyday use, only DjiMicVoice.exe is needed.

## Build, test, and license

Build on Windows with the 64-bit .NET Framework C# compiler. Settings uses WPF, and the tray and device handling use Windows Forms.

~~~powershell
.\build.ps1
.\tests\test.ps1
~~~

The build produces **DjiMicVoice.exe** and **DjiMicProbe.exe**. The test suite uses synthetic inputs to verify both the battery protocol (TX1/TX2, fragmented reports, charging, offline slots, unknown levels, CRC validation, lowest reading) and auto-send logic (whitelist normalization/round-trip, shortcut parsing, gesture state machine, window-change cancellation, text-commit settling, and empty-box skipping). No hardware is required. Raw captures may contain device instance identifiers and are ignored by Git.

The project is available under the [MIT license](LICENSE). Battery access and protocol parsing were ported from the DJI adapter in the Voltide workspace. See the [third-party notices](THIRD-PARTY-NOTICES.md). Two macOS projects provided additional reference material: [Karabiner mapping](https://github.com/caezium/dji-mic-wispr-flow) and [MicTrigger](https://github.com/josh-vincent/dji-mic-mini).
