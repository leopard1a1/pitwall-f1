# PitWall 1.0.1 验证记录：F1 24 / F1 23 独立遥测解码

日期：2026-12-30

## 结论

- **开发完成（自动化范围）**：F1 24、F1 23 各有独立 Codec、协议/语义映射、独立合成帧构建器与测试；支持状态目录、生产注册表门禁、运行时拒绝、桌面/Web 同源标签、共享轮胎/事件语义、测试宿主晋升/退回与跨游戏归属均已实现。
- **F1 23 已按用户直接决定有限签收**：2026-12-30 抓到真实上海站短程帧（692 有效帧，Session/Lap/Telemetry/Status/Event，`simulated=false`）。用户明确要求“直接签收，并改为实时遥测”；据此 F1 23 进入正式支持目录。签收仅覆盖实际收到的基础遥测字段，未覆盖完整圈、进站、最终分类、练习/排位、冲刺和湿地等场景，限制见 [f1-23.md](f1-23.md)。
- **F1 24 仍为本地方案**：只有合成验证，没有真实 PC 游戏抓包；正式运行不注册其实时 Codec。F1 25 保留 1.0.0 基线“实时遥测”，其真实抓包缺口继续存在。
- **1.0.1 总体未签收**：AC-08 的完整场景矩阵、AC-32 及 F1 24 真实抓包/晋升部分不签通过；不得把本记录、F1 23 有限签收或自动化结果表述为三款真实游戏完整验证。

## 文档与实现索引

| 内容 | 入口 |
|---|---|
| F1 24 公开规范对照、包表、偏移、能力边界 | [protocol-f1-24.md](protocol-f1-24.md) |
| F1 23 前身对照、公开规范、包表、差异 | [protocol-f1-23.md](protocol-f1-23.md) |
| F1 24 合成验证与真实抓包签收状态 | [f1-24.md](f1-24.md) |
| F1 23 合成验证与真实抓包签收状态 | [f1-23.md](f1-23.md) |
| 支持目录、真值表与运行时 | `src/PitWall.Core/TelemetrySupportCatalog.cs`、`src/PitWall.Telemetry/IGameCodec.cs`、`src/PitWall.Server/Telemetry/TelemetryRuntime.cs` |
| 共享语义与事件/轮胎归一化 | `src/PitWall.Telemetry/GameSemantics.cs`、`src/PitWall.Telemetry/SessionAssembler.cs` |
| 独立 Codec | `src/PitWall.Telemetry/F124Codec.cs`、`src/PitWall.Telemetry/F123Codec.cs` |
| 独立测试夹具 | `tests/PitWall.Telemetry.Tests/F124PacketBuilder.cs`、`tests/PitWall.Telemetry.Tests/F123PacketBuilder.cs` |

## 关键实现结论

- 支持目录为编译期不可变事实；F1 23/24 只有合成通过、真实抓包签收和证据引用同时成立才是实时遥测。`IsBaselineException` 只允许 F1 25；当前目录没有运行时修改入口。
- `GameCodecRegistry.CreateFromSupport` 只注册实时条目；生产默认注册 F1 25 和已签收的 F1 23，F1 24 不注册。测试宿主可注入替代目录，正式程序没有对应开关。
- `TelemetryRuntime` 在解码前拒绝本地方案：增加拒绝帧、记录本游戏专门错误、不调用任何 Codec、不更新有效时间、不建立场次。
- F1 24：Session 753、Lap Data 1285、Event 45、Car Telemetry 1352、Car Status 1239、Final Classification 1020 字节；分类条目 45 字节、无 `resultReason`，事件族与 F1 25 的年份/载荷判定分离。
- F1 23：Session 644、Lap Data 1131、Event 45、Car Telemetry 1352、Car Status 1239、Final Classification 1020 字节；Lap Data 步长 50；无 SCAR、无退赛原因、无 `resultReason`、无独立 Sprint 类型。10/11/12 场次只显示“未确认场次”，不自动当作正赛或冲刺赛。
- F1 25 协议分支未加入新游戏；共享语义适配器用快照测试锁定既有场次、赛道、轮胎与事件结果。
- 新 Codec 共享的只有通用读取/校验写法；生产偏移和映射均归各自文件，测试构建器不调用生产常量或 F1 25 夹具。

## 自动化结果

完整门禁命令：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\test.ps1
```

2026-12-30 最后一次完整运行退出码 0：

| 层 | 结果 |
|---|---|
| .NET | **258 通过**：Core 63、Server 80、Telemetry/Storage 56、Engine 58、Desktop Runtime 1 |
| 前端组件 | **70 通过**（20 个测试文件） |
| Chromium E2E | **20 通过** |
| 合计 | **348 通过，0 失败，0 跳过** |

相对 1.0.0 的 315 项基线新增 33 项。VS/Vite 构建仅有无功能影响的 Rollup 注释/包体积警告，不构成失败。

重点新增覆盖：

- Core 12 项：默认目录、四组“合成 × 真实”真值表、证据为空、非法组合、基线例外唯一性、DTO 同源与索引。
- Telemetry 12 项：F1 24 5 项、F1 23 5 项、F1 25 语义冻结 1 项、能力真实签收标志与支持目录一致性守卫 1 项；覆盖正常/语义/坏包/错游戏/独立注册、非有限值和越界、独立晋升/退回。
- Server 5 项：F1 24 正式目录拒绝（含 F1 25 数据不得串解析）、已签收 F1 23 与 F1 24 测试晋升后的回环 UDP → 快照 → 归档 → 历史归属、双游戏隔离、退回后仍失败关闭。
- 前端组件 2 项：本地方案在顶栏/通道/驾驶台/设置同源且不显示正常连接；测试晋升后随同一列表改变。
- Chromium E2E 2 项：正式测试宿主下 F1 24 本地方案标签/驾驶台/拒绝提示并核对 F1 23 实时选项；`--support-live F1_24` 测试宿主下显示实时遥测并接收 F1 24 场次。

## 候选、冒烟与副本验收

- 候选：`dist/candidate/PitWall-1.0.1-win-x64-framework-dependent/`（47 文件，清单 45 文件）。
- Zip：`PitWall-1.0.1-win-x64-framework-dependent.zip`，1,160,529 字节，SHA-256 `2a96890af778b6df52d0e43e4d74beae27ab70afa82382388df20cbb8760a313`。
- `scripts/package.ps1` 清单/大小/哈希自检通过；`scripts/smoke-candidate.ps1` 隔离副本真实启动通过：首页/引导 200、版本 1.0.1、F1 25 与 F1 23 实时、F1 24 本地方案、构建 JS 可取、候选目录 47 文件未变、端口释放。
- 最终运行副本：`D:\Works\PitWall-1.0.1`，程序文件从候选完整复制，`PitWall.dll` SHA-256 与候选一致（`49DEF5A7A388875C656FDC2056E93F50F37F36514AD46074DB0CAFD87B427EFB`）。未从工作区 `dist` 直接运行。
- 更新副本后实际启动 `PitWall.exe` 核对：`appVersion=1.0.1`、F1 25 实时、F1 24 本地方案、F1 23 实时；副本 47 个程序/清单文件完整。此次更新保留了副本既有数据；其中只有旧运行留下的锁文件，核对后已清理测试数据，副本保持 47 个程序/清单文件。
- F1 23 真实抓包使用独立 `PitWall.TestHost --support-live F1_23` 在隔离目录接收并落盘；测试宿主不进入候选包。F1 24 的晋升/归属只通过测试宿主注入目录和回环合成帧验证；没有把合成帧冒充真实抓包。完整副本验收后未向运行副本注入新的合成场次。

## 未签收与剩余工作

- F1 24：真实 PC 游戏抓包未执行；[f1-24.md](f1-24.md) 的签收表保持未填写/未签收。
- F1 23：已按用户直接决定有限签收并启用实时遥测；完整圈、进站/换胎、最终分类、练习/排位、冲刺、湿地/安全车等真实场景未覆盖，795 个拒绝帧未按包类型逐项落盘，F1 23 冲刺/正赛区分仍保持未确认。后续完整 AC-08 仍需补齐这些证据。
- F1 25：真实抓包缺口不由本版关闭；仍只有 1.0.0 既有入口和合成基线。
- 真实干净机、真实硬件/手机、安装器/签名、迁移/恢复升级演练等 1.0 遗留门禁不在本版关闭范围。
