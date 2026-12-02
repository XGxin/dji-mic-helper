# DJI 麦克风助手 · DJI Mic Helper

**简体中文** · [English](README.en.md)

一款专为 **DJI Mic Mini 2** 打造的轻量级 Windows 桌面伴侣软件（单文件 EXE，零后台冗余框架，不修改麦克风固件）。

它把 **电脑端硬件实时监控与参数调节**、**发射器按键控制语音输入法**、**听写完成后自动上屏发送消息** 以及 **系统托盘动态电量显示** 整合在一个极简工业风界面里，同时完整保留 USB 接收器的 **48 kHz 高音质音频采集** 与麦克风原厂长按开关机功能。

> 本项目为社区开源工具，与 DJI（大疆创新）无隶属关系。

---

## 界面预览

| 暗黑碳纤维 · 设备实时监控与调节 | 浅色工业 · 一键实时切换深浅主题 |
| :---: | :---: |
| ![设备控制暗黑主题](assets/screenshots/device-dark.png) | ![设备控制浅色主题](assets/screenshots/device-light.png) |

| 自动发送消息与应用白名单 | 语音听写快捷键与使用指引 |
| :---: | :---: |
| ![自动发送与白名单](assets/screenshots/autosend-dark.png) | ![语音听写快捷键](assets/screenshots/dictation-dark.png) |

![系统托盘动态电量图标依次显示未知、约 5%、15%、35%、60%、100%](assets/tray-battery.png)

---

## 核心功能一览

### 1. 电脑端实时监控与硬件参数调节（无需打开手机 App）
通过接收器 `MI_06` 厂商私有接口（DUML v2 协议，WinUSB）实时读取状态并发送控制命令，所有修改均校验设备 ACK 与硬件回读：

- **实时音频输入电平（VU 音量条）**：打开「设备控制」页时以约 10 Hz 持续刷新发射器实时电平（支持 TX1 / TX2 双麦），收起到托盘自动切回低功耗 15 秒轮询。
- **增益调节**：
  - **接收器增益（RX Gain）**：5 档一键切换（`-12 / -6 / 0 / +6 / +12 dB`）；若为带物理拨轮的相机版接收器，自动提示并同步只读显示。
  - **监听增益（Monitor Gain）**：`-12 ~ +12 dB` 按 1 dB 精细步进调节，支持一键归零。
- **主动降噪监控与控制**：实时显示当前处于 `关闭 / 基础降噪 / 强力降噪`。
  - 无物理降噪开关的接收器支持电脑端直接切换；
  - 带机身物理 `O / L / H` 降噪拨动开关的手机版接收器（固件会拒绝软件覆盖写入），助手会自动识别并实时同步物理开关状态。
- **音频与发射器设置**：
  - **人声音色**（DJI Mic Mini 2 专属）：标准 / 醇厚 / 明亮
  - **低切滤波（Low Cut）**、**防爆音限幅（Clip Limiter）**
  - **音频声道**（单声道 / 立体声）与 **安全音轨（-6 dB）**
  - **发射器指示灯开关（Mic LEDs）**、**发射器 15 分钟自动关机**
  - **免插拔外放**状态只读展示（避免误触触发接收器重启）与 **固件版本读取**

### 2. 发射器配对键控制语音听写
- **免按说话快捷键映射**：将发射器配对键短按映射为任意全局组合键（默认 `右 Ctrl + /`），支持可视化按键录制，精确区分左右 Ctrl / Alt / Shift / Win，也支持单键（如 `F9`）。
- **完整保留 48 kHz 音频**：按键监听使用独立的 `MI_00` HID 接口，音频采集继续走原生 `MI_01 / MI_03` USB 声卡驱动，互不干扰。
- **Windows 音量保护与浮窗防打扰**：DJI 接收器短按配对键时会发出系统消费控制音量加信号（`06-01-00`），助手会自动比对时间窗口，在约 `0.15 s` 内精准恢复按前音量与静音状态，并临时隐藏 Windows 11 系统音量条；普通键盘调音量不受影响。

### 3. 听写结束后自动上屏发送 & 应用白名单
- **两步极速发消息**：在「自动发送」页启用 **结束听写后自动发送** 后：
  1. 光标点进聊天框，**第 1 次短按**配对键开始语音听写；
  2. 说完后**第 2 次短按**配对键结束听写，助手自动在后台等待文字上屏完成并发送。
- **智能等待语音识别上屏**：后台异步通过 **Windows UI Automation**（`ValuePattern` / `TextPattern`）、`WM_GETTEXT` 及系统剪贴板序列号变化综合判断文字是否上屏稳定（默认稳定 `450 ms`、最长等待 `4000 ms`，均可自定义），不会阻塞界面或按键响应。
- **应用白名单防误发**：
  - **仅白名单内已勾选的应用**才会触发自动发送，其他软件中绝不误发。
  - 默认预置微信（`WeChat` / `Weixin`）、飞书（`Feishu` / `Lark`）、钉钉（`DingTalk`）、`QQ`、`Telegram`、`Slack`、`Discord`，支持**一键刷新并从当前运行窗口中直接添加**。
  - **按应用独立配置发送快捷键**：内置 `Enter`、`Ctrl + Enter`、`Shift + Enter`、`Alt + S`，也支持自定义键位。
- **多重安全保护**：等待期间切走前台窗口立即取消；听写超时（120 秒）自动重置；可读输入框为空时自动跳过发送；物理键盘正按着修饰键时跳过触发。

### 4. 系统托盘实时电量与快捷状态
- **动态电量图标**：根据设备上报的 7 档电量（约 100% / 90% / 75% / 60% / 35% / 15% / 5%）实时绘制百分比与电量条；双麦同时在线时显示较低电量，悬停或打开设置可分别查看 TX1、TX2 及充电状态。
- **托盘联动遥测**：托盘悬停提示与托盘右键菜单顶部同步显示 **电量 · 增益 dB · 降噪状态**（例如 `TX1 约 90% · 0 dB · 降噪关`），右键菜单可一键直达「语音快捷键 / 自动发送 / 设备控制」、快速开关自动发送、设置开机自启或查看调试日志。

### 5. 极简工业硬件风 UI · 双主题 & 双语言
- **深浅双主题即时切换**：支持 **暗黑碳纤维**、**浅色工业（暖纸白）** 与 **跟随 Windows 系统主题**，点右上角 `☾` / `☀` 一键切换，系统托盘菜单同步换肤，并适配 Windows 高对比度模式。
- **中英双语即时切换**：支持 **跟随系统 / 简体中文 / English**，所有设置按当前 Windows 用户自动保存在注册表 `HKCU\Software\DjiMicVoiceToggle`。

---

## 快速开始

1. 前往 [Releases 最新正式版](https://github.com/XGxin/dji-mic-helper/releases/latest) 下载 **DjiMicVoice.exe**（如需附带的独立 HID 诊断工具 `DjiMicProbe.exe`，可下载同页的 Windows x64 ZIP 压缩包）。运行环境要求：**Windows x64** 与 **.NET Framework 4.8**（Windows 10/11 默认自带）。
2. 将 DJI 接收器通过 USB 接入电脑并打开发射器，直接运行 **DjiMicVoice.exe**。
3. **配置语音输入**：在「语音快捷键」页点击「录制快捷键」，录制与您语音输入法「免按说话」一致的组合键；在「自动发送」页勾选需要自动发消息的应用并核对每个应用的发送快捷键（如微信用 `Enter`、飞书可设为 `Ctrl + Enter`）。
4. **调节麦克风参数**：切到顶部「设备控制」页即可实时查看电平、增益、降噪、音色并直接调节。

### 关于 `MI_06` WinUSB 驱动说明
- **音频采集**（`MI_01` / `MI_03`）与 **配对键监听**（`MI_00` HID）均使用 Windows 原生驱动，**切勿替换**。
- **电量读取与设备参数控制**使用独立的厂商接口 **`MI_06`**（`FF/F0/00`）。若界面提示「MI_06 需要 WinUSB」，只需用 Zadig 等工具**仅对 `VID_2CA3&PID_4011&MI_06`** 安装 WinUSB 驱动即可。本工具本身不安装驱动，也不修改任何设备固件。

---

## 硬件实测与兼容性说明

- **实测硬件**：DJI Mic Mini 2（接收器 `Wireless Mic Rx`，`VID 2CA3 / PID 4011`，固件 `02.03.17.00`，Windows 11 x64）。
- **关于发射器电源键与双击配对键**：
  - 经本机两轮 USBPcap 1.5.4.0 总线级抓包实测（完整记录见 [diagnostics/POWER-BUTTON.md](diagnostics/POWER-BUTTON.md)），发射器在连接接收器时，**电源键单击/双击不会在 USB HID 或 `MI_06` 厂商协议中产生独立事件**；带物理 `O / L / H` 开关的手机版接收器还会锁定电源键降噪切换。
  - 发射器固件将**快速双击配对键**硬编码为「切换蓝牙 / 接收器模式」，因此本工具不采用双击配对键手势，而是通过「开始听写 / 结束听写正常间隔单次短按」触发自动发送，彻底避免误切蓝牙导致断连。
- **已知输入法兼容性**：在已测试的豆包输入法 **1.1.1.12** 中，「免按说话」设为单击右 Ctrl 时其全局热键会忽略带 Windows 模拟输入标记的事件，建议搭配支持模拟全局热键的语音输入法或改用其兼容快捷键。
- **调试日志**：运行日志位于 `%LOCALAPPDATA%\DjiMicVoiceToggle\voice.log`，记录按键边沿、音量恢复、自动发送等待耗时及 `MI_06` 控制命令 ACK 结果。

---

## 独立诊断工具与本地编译

项目附带以下本地工具与脚本：
- **按键探针（`DjiMicProbe.exe`）** 与 [analyze.py](analyze.py)：用于采集和分析 `MI_00` 四个 HID 集合的原始报告。
- **USB 协议诊断脚本（[diagnostics/](diagnostics/)）**：含 USB 接口描述符枚举（`usb-interfaces.ps1`）、`MI_06` + HID 联合采集（`capture-power.ps1`）及 USBPcap 分析脚本（`analyze_bus.py`）。

### 本地编译与测试

本机使用 Windows 自带的 64 位 .NET Framework C# 编译器（无需安装 Visual Studio）：

~~~powershell
.\build.ps1
.\tests\test.ps1
~~~

- `build.ps1` 生成 `DjiMicVoice.exe` 和 `DjiMicProbe.exe`。
- `tests\test.ps1` 运行无硬件依赖的合成单元测试，覆盖 DUML v2 协议帧/CRC/命令构建/ACK/电平/全字段状态解码、电量估算，以及白名单规范化、快捷键解析、听写手势状态机、窗口切换防误发与上屏稳定判定。

---

## 许可与致谢

本项目采用 [MIT 许可证](LICENSE)。协议解析与相关设计参考了以下开源项目（详见 [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md)）：
- [ShadowBitBasher/DJI-Mic-Control](https://github.com/ShadowBitBasher/DJI-Mic-Control) & [L228-bit/Dji-mic-mini-2-control](https://github.com/L228-bit/Dji-mic-mini-2-control)（DUML v2 协议参考）
- [Voltide DJI adapter](THIRD-PARTY-NOTICES.md)（MI_06 WinUSB 读取移植）
- [caezium/dji-mic-wispr-flow](https://github.com/caezium/dji-mic-wispr-flow) & [josh-vincent/dji-mic-mini](https://github.com/josh-vincent/dji-mic-mini)（macOS 听写映射参考）
