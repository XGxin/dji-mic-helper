# DJI Mic Helper

[简体中文](README.md) · **English**

A lightweight, single-executable Windows desktop companion for the **DJI Mic Mini 2** (native .NET x64, no heavy runtime, no firmware modifications).

It combines **live hardware telemetry & direct PC audio controls**, **transmitter pairing-button dictation shortcuts**, **post-dictation auto-send with an app whitelist**, and **dynamic system tray battery icons** inside an industrial Light/Dark UI—while fully preserving **48 kHz USB receiver audio** and native transmitter power-button behavior.

> Independent community project with no affiliation with DJI.

---

## Screenshots

| Matte Carbon Dark · Live Device Control | Industrial Light · One-Click Theme Switch |
| :---: | :---: |
| ![Device control dark theme](assets/screenshots/device-dark.png) | ![Device control light theme](assets/screenshots/device-light.png) |

| Auto-Send & App Whitelist | Dictation Shortcut & Quick Guide |
| :---: | :---: |
| ![Auto-send and whitelist](assets/screenshots/autosend-dark.png) | ![Dictation shortcut](assets/screenshots/dictation-dark.png) |

![Tray icons showing unknown and estimated battery levels of 5%, 15%, 35%, 60%, and 100%](assets/tray-battery.png)

---

## Features

### 1. Live Device Monitoring & Direct PC Controls (No Mobile App Required)
Communicates over the receiver’s vendor-specific `MI_06` interface (DUML v2 over WinUSB), verifying every command against device ACKs and hardware readback:

- **Live Audio Input Level (VU Meter)**: Streams ~10 Hz live audio input levels for TX1 / TX2 while the **Device** tab is open, automatically dropping back to low-power 15-second background polling when hidden to the tray.
- **Gain Controls**:
  - **Receiver Gain (RX Gain)**: 5-step selector (`-12 / -6 / 0 / +6 / +12 dB`); automatically indicates read-only on receivers controlled by a physical gain dial.
  - **Monitor Gain**: `-12` to `+12 dB` in 1 dB steps with a quick `0 dB` reset.
- **Active Noise Cancellation**: Live readout of `Off / Basic / Strong`. Software-controllable on receivers that accept `0x0037`/`0x0038`; on mobile receivers with a physical `O / L / H` hardware switch (which reject software writes with `0xFF`), the helper automatically displays live read-only switch status.
- **Audio & Transmitter Settings**:
  - **Voice Tone** (DJI Mic Mini 2): Standard / Rich / Bright
  - **Low Cut**, **Clip Limiter**, **Audio Channel** (Mono / Stereo), **Safety Track (-6 dB)**
  - **Transmitter LEDs**, **TX 15-min Auto-Off**
  - Read-only **Plug-Free Speaker** status (prevents accidental receiver reboots) and **Firmware Version** display

### 2. Transmitter Pairing-Button Dictation Shortcut
- **Hands-Free Dictation Mapping**: Maps short presses of the transmitter’s pairing button to any global shortcut (default `Right Ctrl + /`) with an interactive recorder that distinguishes left and right modifiers and supports single keys such as `F9`.
- **Full 48 kHz USB Audio Preserved**: Button monitoring uses `MI_00` HID independently from `MI_01 / MI_03` USB Audio.
- **Windows Volume Guard & Overlay Suppression**: Because a pairing-button click emits HID Consumer Volume Increment (`06-01-00`), the helper correlates the timestamp and restores the previous playback volume and mute state within ~0.15 s while temporarily hiding the Windows 11 volume flyout—without interfering with normal keyboard volume keys.

### 3. Auto-Send After Dictation & App Whitelist
- **Two-Press Dictate & Send**: When **After dictation stops** is enabled:
  1. Focus a chat box and **short-press once** to start dictating;
  2. **Short-press once more** after speaking to stop dictation—the helper waits for voice text to finish committing and automatically sends the message.
- **Smart Voice IME Text-Commit Wait**: Polls asynchronously off the UI thread using **Windows UI Automation** (`ValuePattern` / `TextPattern`), `WM_GETTEXT`, and clipboard sequence changes until text settles (default `450 ms` settle, `4000 ms` max wait—both configurable).
- **Per-App Whitelist & Custom Send Keys**:
  - **Only checked apps in the whitelist** ever receive simulated send keys.
  - Pre-populated with `WeChat`, `Weixin`, `Feishu`, `Lark`, `DingTalk`, `QQ`, `Telegram`, `Slack`, and `Discord`, plus one-click refresh to add any currently running window.
  - Configure `Enter`, `Ctrl + Enter`, `Shift + Enter`, `Alt + S`, or any custom shortcut per app.
- **Safety Guards**: Cancels immediately if the foreground window changes while waiting, resets stale sessions after 120 s, skips sending when a readable input field remains empty, and skips when physical modifiers are held.

### 4. Dynamic Tray Battery & Live Telemetry Summary
- Displays 7-step estimated battery icons (~100%, 90%, 75%, 60%, 35%, 15%, 5%) in the notification area (showing the lower known reading when two transmitters are online), with TX1/TX2 charging status and **Battery · RX Gain · NC status** shown in the tray tooltip and menu header.

### 5. Industrial Hardware UI · Light/Dark Themes & Bilingual Support
- **Instant Light / Dark Switching**: Switch between **Matte Carbon Dark**, **Industrial Light**, and **System** themes via the top-right `☾` / `☀` button or **General → Appearance**. Both the settings window and tray context menu adapt together, with full Windows High Contrast support.
- **Instant Language Switching**: Choose **System**, **简体中文**, or **English**. Preferences persist per Windows user under `HKCU\Software\DjiMicVoiceToggle`.

---

## Quick Start

1. Download **DjiMicVoice.exe** from the [latest release](https://github.com/XGxin/dji-mic-helper/releases/latest) (or grab the Windows x64 ZIP to include the optional `DjiMicProbe.exe` diagnostic utility). Requires **64-bit Windows** and **.NET Framework 4.8**.
2. Plug your DJI receiver into USB, power on a paired transmitter, and launch **DjiMicVoice.exe**.
3. Open **Dictation** to record the hands-free shortcut used by your voice input app, **Auto-send** to configure your whitelisted apps and send keys, and **Device** to monitor and adjust receiver/transmitter parameters live.

### Note on the `MI_06` WinUSB Driver
- Audio (`MI_01` / `MI_03`) and pairing-button HID (`MI_00`) use native Windows class drivers—**never replace them**.
- Battery monitoring and device controls use the separate vendor interface **`MI_06`** (`FF/F0/00`). If the app reports “MI_06 requires WinUSB,” bind WinUSB **only to `VID_2CA3&PID_4011&MI_06`** (e.g., via Zadig). This app never installs drivers or modifies firmware.

---

## Hardware Verification & Compatibility

- **Tested hardware**: DJI Mic Mini 2 (`Wireless Mic Rx`, USB `2CA3:4011`, firmware `02.03.17.00`, Windows 11 x64).
- **Power button & pairing button behavior**:
  - Device-filtered USBPcap 1.5.4.0 bus captures (see [diagnostics/POWER-BUTTON.md](diagnostics/POWER-BUTTON.md)) confirmed that single/double presses of the transmitter power button emit no distinct HID or `MI_06` USB events when paired to the tested receiver, and mobile receivers with a physical `O / L / H` switch lock out transmitter-button noise cancellation toggles.
  - Rapid double-pressing the pairing button is hardwired in DJI firmware to switch the transmitter between RX and Bluetooth modes, so auto-send deliberately uses normal-spaced single short presses (start/stop dictation) to avoid accidental disconnects.
- **Known IME caveat**: Tested **Doubao IME 1.1.1.12** ignores Windows injected keystrokes for its global right-Ctrl hands-free shortcut. Use a dictation app or shortcut that accepts simulated input.
- **Debug log**: `%LOCALAPPDATA%\DjiMicVoiceToggle\voice.log`.

---

## Build, Test & License

Build on Windows with the built-in 64-bit .NET Framework compiler (no Visual Studio needed):

~~~powershell
.\build.ps1
.\tests\test.ps1
~~~

- `build.ps1` compiles `DjiMicVoice.exe` and `DjiMicProbe.exe`.
- `tests\test.ps1` runs hardware-free synthetic tests covering DUML v2 framing, CRC-8/CRC-16, command encoding, ACK accept/reject, signed gain & full status decoding, VU level decoding, battery estimates, whitelist normalization/round-trip, shortcut parsing, gesture routing, window-switch guards, and text-commit settling.

Licensed under the [MIT License](LICENSE). See [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md) for attributions and upstream references including [ShadowBitBasher/DJI-Mic-Control](https://github.com/ShadowBitBasher/DJI-Mic-Control), [L228-bit/Dji-mic-mini-2-control](https://github.com/L228-bit/Dji-mic-mini-2-control), [caezium/dji-mic-wispr-flow](https://github.com/caezium/dji-mic-wispr-flow), and [josh-vincent/dji-mic-mini](https://github.com/josh-vincent/dji-mic-mini).
