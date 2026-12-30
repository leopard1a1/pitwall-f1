# F1 23 真实抓包证据（2026-12-30）

本目录是临时验证宿主从真实 F1 23 UDP 遥测落盘的只读副本，不是合成帧。

- `manifest.json`、`raw/seg-*.jsonl.gz`、`events/`、`snapshots/`：真实接收入口产生的完整有效帧证据。
- 692 个有效帧：Session 16、Lap Data 157、Event 205、Car Telemetry 157、Car Status 157。
- 会话：上海国际赛车场、sessionType 10、5 圈短赛程（Short）、1/5 圈、第 18 位、C4、轮胎年龄 0、燃油约 11.4 kg、阴天、18℃/赛道 26℃；未完成，`simulated=false`。
- 见 [验证记录](../f1-23.md) 第 4 节的范围、未覆盖项与用户有限签收决定。

原始清单 SHA-256：`c31f5d6a00f74d09b8a5319d4b0b8c354415364f9535b2da94896883721ca4d7`。
