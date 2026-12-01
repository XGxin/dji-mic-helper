# DJI Mic Mini 2 电源键实测 / Power button verification

2026-12-01，Windows x64，Wireless Mic Rx，VID/PID `2CA3:4011`，一个在线发射器 TX1。

**结论**：在本机两轮完整实测中，无论「允许电源键切换降噪」开启还是关闭，电源键单击和双击均未在应用能看到的输入中产生可区分的事件。未启用自动发送。此结果限于本机组合和所采集的数据范围。

**English** — With TX1 online, three single presses and three double presses were tested with the transmitter’s noise-cancellation button setting off, then again with it on. After restarting Windows, device-filtered USBPcap traces reproduced this result on the bus for both settings. Neither HID nor the vendor protocol exposed a distinct signal for the power button. Both designated pairing-button control presses produced the expected HID reports. The original settings were restored and verified.

## 枚举范围

从接收器所在的父 USB 集线器读取整个配置描述符，共 162 字节，报告四个接口编号。MI_06 的 WinUSB 句柄返回的是该功能自己的描述符。两者范围不同。

| 接口 | 备用设置 | 类/子类/协议 | 端点 |
| --- | --- | --- | --- |
| 0 | 0 | 03/00/00，HID | 中断 IN 0x82、OUT 0x03 |
| 1 | 0 | 01/01/00，音频控制 | 无非控制端点 |
| 3 | 0、1 | 01/02/00，音频流 | alt 0 无端点，alt 1 等时 IN 0x81 |
| 6 | 0 | FF/F0/00，厂商接口 | Bulk IN 0x86、OUT 0x06 |

HID 四个顶层集合依次是 COL01 (000C/0001)、COL02 (000B/0001)、COL03 (FF90/0001)、COL04 (FF82/0001)。采集器仅注册匹配接收器的集合，并记录 MI_06 的 Bulk IN 字节。它不打开音频端点。日志附带 UTC 与单调毫秒时间；到达用户态的时间可能受缓冲影响。

## 已完成的样本

| TX 电源键切换降噪 | 已确认操作 | 应用收到的 Bulk IN 传输 | 校验通过的 DUML v2 帧 | 其中状态帧 | HID 报告 | TX1 降噪变化 |
| --- | --- | ---: | ---: | ---: | ---: | ---: |
| 关闭（原值） | 单击 3 次、双击 3 次 | 479 | 509 | 39 | 0 | 0 |
| 开启（临时） | 单击 3 次、双击 3 次，逐项手动确认 | 715 | 736 | 56 | 0 | 0 |

两组的帧边界、CRC-8 和 CRC-16 均通过检查。完整的状态帧各自在本组内保持一致。类型 0x05 的电平帧持续变化，与静置样本一致；14 字节帧的序号也在变化。将这些值当作按键会产生误触发。1 秒左右的状态采样不能排除两次采样之间的短暂状态变化。

临时设置对应的 TX1 slot +6 字节由 `38` 变为 `B8`。TX1 slot +7 bit 0 及接收器 offset 20 bit 5 在两组中均为 0。操作者在最后一轮观察到两种手势均未引起指示灯变色。中途关闭或漏按的试次未计入表格，其中一次出现了与现有配对键完全相同的 `06-01-00 / 06-00-00`，不能用它区分电源键。

测试结束后再次读取硬件，确认按键切换许可、TX1 降噪和接收器降噪指示均已恢复为关闭。按键手势采集期间没有写设置，没有发送 Enter 或 Ctrl+Enter。

## 重现实机采集

在项目目录运行。第二条打开手动测试窗口，逐次确认操作。编译产物和原始记录位于本机的 `captures` 目录，原始记录可能含设备标识。

```powershell
.\diagnostics\usb-interfaces.ps1
.\diagnostics\capture-power.ps1
# 也可以只采集约 4 秒静置基线
.\diagnostics\capture-power.ps1 -Baseline
python .\diagnostics\analyze_power.py <capture.tsv>
```

## 重启后的 USB 总线实测

USBPcap 1.5.4.0 已加载。通过 USBPcap 的设备树定位到 USBPcap1 上的设备地址 12，再用捕获文件中的设备描述符确认 VID/PID 为 2CA3:4011。两份文件各自只包含这一个设备地址。保存时排除了等时传输的音频数据。总线地址可能在重新连接后变化。

| 电源键切换降噪 | 电源键已确认操作 | 电源键窗口的 HID IN 报告 | 电源键窗口的降噪变化 | 同一文件中的对照 |
| --- | --- | ---: | ---: | --- |
| 关闭（原值） | 3 次单击、3 次双击 | 0 | 0 | 两个配对键窗口各有完整的按下、释放报告 |
| 临时开启 | 3 次单击、3 次双击 | 0 | 0 | 能看到电脑开启和恢复许可的两条命令、应答及状态位变化 |

第一份抓包中，配对键对照在 0x82 各产生 `06-01-00` 和 `06-00-00`。配对键休息段及测试结束后另有同样的报告，均排除在电源键样本外。12 个电源键测试窗口都没有 HID 输入或其他新增的非空传输类型。两份文件的 0x86 分别解析出 936 和 873 个有效协议帧，未解析字节均为 0。音频输入电平和周期序号随时间变化，静置时也会变化。第二轮状态帧中唯一变化的字段是电脑主动设置的许可位；TX1 降噪状态全程为关闭。

此次结果适用于这台接收器、当前固件及 Windows USB 连接方式。电源键单击没有经过实测可用的独立事件或降噪变化，因此未将它绑定到发送动作。原有配对键听写保留。硬件许可及降噪设置已恢复为测试前的关闭状态，并经读回确认。

复核时用 `capture-power.ps1 -PairControl` 生成带配对键对照的操作标记；USBPcap 需另行限定到本次枚举的接收器地址并包含设备描述符。可以用以下命令按 UTC 对齐捕获和操作标记：

```powershell
python .\diagnostics\analyze_bus.py <receiver.pcap> <gestures.tsv>
```

[协议参考一](https://github.com/L228-bit/Dji-mic-mini-2-control/blob/main/PROTOCOL.md) · [协议参考二](https://github.com/ShadowBitBasher/DJI-Mic-Control/blob/main/PROTOCOL.md) · [USBPcap 安装说明](https://desowin.org/usbpcap/)
