# F1 24 UDP 协议公开依据核对

> 用途：为 PitWall 的 .NET **F1 24 独立 UDP Codec** 提供可逐项核对的公开规范依据。本文不实现 Codec，不修改既有实现，也不构成“已由真实游戏抓包验证”的声明。
>
> 资料核对 / 访问日期：**2026-12-30**（Asia/Shanghai）。
>
> 范围：F1 24 原生 UDP 格式（`m_packetFormat = 2024`、`m_gameYear = 24`）中当前共享模型需要的 6 个包：Session（1）、Lap Data（2）、Event（3）、Car Telemetry（6）、Car Status（7）、Final Classification（8）。其余 F1 24 包只列 ID 与长度，供完整性/拒绝策略核对，不展开字段，也不建议当前链路解码。

## 结论速览

- 每个包都以 **29 字节 `PacketHeader`** 开头；全部数值小端（Little Endian），结构体按字节紧凑排列（packed，无对齐填充）。
- F1 24 原生包应满足 `m_packetFormat == 2024`、`m_gameYear == 24`；本文 6 个包的 `m_packetVersion` 均为 **1**。
- 当前链路的 6 个包长度：Session **753**、Lap Data **1285**、Event **45**、Car Telemetry **1352**、Car Status **1239**、Final Classification **1020** 字节。
- 车辆数组固定容量为 **22**（索引 0..21），但并非全部槽位都有有效数据；不要假设 22 辆车总是满员。
- **F1 24 的 Final Classification 为 1020 字节，22 × 45 字节条目，没有 `m_resultReason`。** F1 25 才在 `m_resultStatus` 后插入 `m_resultReason`，变为 22 × 46 字节条目、整包 1042 字节。不得用 F1 25 的 46 字节步长解析 F1 24。
- F1 24 的真实事件码是 `CHQF`（方格旗）、`TMPT`（队友进站）、`RTMT`（退赛）、`SCAR`（安全车）；没有 `CHGF`、`RTM` 或独立的 `VSC` 事件码。虚拟安全车是 `SCAR` 载荷中的 `safetyCarType = 2` 加 `eventType`。
- **本文没有运行 F1 24、没有接收真实 UDP、没有用录制包做本仓库验收。** 下文的 `SpecifiedByProtocol` 只表示“公开规范有定义”，不表示真实抓包已验证。

---

## 1. 公开来源、版本、日期与访问日期

| 编号 | 来源与准确 URL | 来源标注的版本 / 日期 | 访问日期 | 用途与限制 |
|---|---|---|---|---|
| S1 | EA Forums 官方帖 **F1 24 UDP Specification**：<https://forums.ea.com/discussions/f1-24-general-discussion-en/f1-24-udp-specification/8369125>（旧链接 <https://answers.ea.com/t5/General-Discussion/F1-24-UDP-Specification/td-p/13745220>）。官方附件文件名 `Data Output from F1 24 v27.2x.docx`，直链：<https://forums.ea.com/t5/s/tghpe58374/attachments/tghpe58374/f1-24-general-discussion-en/4624/1/Data%20Output%20from%20F1%2024%20v27.2x.docx> | 附件名标注 **v27.2x**；帖文具体发布日期未能取得（直接访问返回 HTTP 403 / Cloudflare；附件直链亦未能直接取得正文） | 2026-12-30 | 原始权威来源。本文未能直接读取附件正文，字段以社区逐字段转录为准，并用独立镜像交叉核对。 |
| S2 | `vandorst/f1-game-udp-specs`：<https://github.com/vandorst/f1-game-udp-specs>。`2024/` 为 F1 24 官方规范的结构体转录；`diff_2023-2024/`、`diff_2024-2025/` 为官方规范跨版本差分。仓库 README 注明 F1 24 来源即 S1 | `2024/` 结构体提交 `eee15f76ff38b73f735f05d8fdae255554bce69e`（2025-05-19）；差分取自仓库 `main` | 2026-12-30 | 提供逐字段类型/顺序（如 `2024/PacketSessionData.h`、`2024/LapData.h`、`2024/EventDataDetails.h`、`2024/CarTelemetryData.h`、`2024/CarStatusData.h`、`2024/FinalClassificationData.h`）。本文所有字节偏移均由这些 packed 结构按顺序计算。 |
| S3 | `MacManley/f1-24-udp` README：<https://github.com/MacManley/f1-24-udp> | README 最新提交 `89df4068de03e8188e6c086c95c00219696ae0a9`（2025-07-23）；作者注明自己没有 F1 24、无法实测，内容依据 F1 23 解析器与更新后的官方文档 | 2026-12-30 | 提供包长、包 ID 表、事件码表、会话/赛道/配方/表面类型附录、wheel 顺序、FAQ 与 F1 24 变更清单。其包长与 S2 结构体求和、S4 包长表逐项核对一致。 |
| S4 | `racehub-io/f1-telemetry-client`：<https://github.com/racehub-io/f1-telemetry-client> | 0.3.0 提交 `9cd4e4cb498b08dd675d126c07cf27f61635da8b`（2026-09-28）；README 称支持 2018–2025 并用各格式录制包测试 | 2026-12-30 | 独立解析器交叉核对：`src/constants/packetSizes.ts`（各格式包长）、`eventCodes.ts`、`sessionTypes.ts`、`FinalClassificationDataParser.ts`（仅 2025+ 读取 `m_resultReason`）、`README.md`（规范链接、录制覆盖限制）。仅作交叉核对，不替代 S1/S2。 |

**来源限制说明（必须保留）**

1. S1 页面与附件直接读取被阻断（403），因此本文对 S1 的引用来自 S2 的官方结构体转录、S3 的官方文档镜像内容，以及 S4 的独立实现核对；没有从附件原文逐字复核。
2. S3 为社区镜像：作者明确声明自己没有 F1 24、未做实测，README 的 FAQ 与部分说明仍沿用 “F1 23” 字样（属于文档沿用）。本文对包长采用 S2 结构体求和并与 S4 的 F1 24 包长表交叉核对，不单独依赖 S3 的任何单一数值；S3 给出的 F1 24 包长与 S2 求和、S4 包长表未发现数值冲突。
3. S4 的 README 明确说明：其 F1 24/25 录制包**不覆盖** Time Trial、Lap Positions、Lobby Info、Final Classification；这些布局仅按 EA 规范核对。本文的 Final Classification 因此**没有来自 S4 录制包的验证**。
4. 所有 URL 的最后访问日期均为 **2026-12-30**。

**本文实际读取的关键文件直链（均于 2026-12-30 访问）**

- S3（F1 24 镜像 README，包长/ID/事件码/附录）：<https://github.com/MacManley/f1-24-udp/blob/main/README.md>（raw：<https://raw.githubusercontent.com/MacManley/f1-24-udp/main/README.md>）。
- S2（F1 24 官方结构体转录）：
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/PacketHeader.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/PacketSessionData.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/LapData.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/PacketLapData.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/PacketEventData.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/EventDataDetails.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/CarTelemetryData.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/CarStatusData.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/FinalClassificationData.h>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/2024/PacketFinalClassificationData.h>
- S2 版本差分：
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/diff_2023-2024/LapData.h.diff>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/diff_2023-2024/PacketSessionData.h.diff>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/diff_2023-2024/EventDataDetails.h.diff>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/diff_2024-2025/FinalClassificationData.h.diff>
  - <https://github.com/vandorst/f1-game-udp-specs/blob/main/diff_2024-2025/EventDataDetails.h.diff>
- S4（独立解析器交叉核对）：
  - 包长表：<https://github.com/racehub-io/f1-telemetry-client/blob/master/src/constants/packetSizes.ts>
  - 事件码：<https://github.com/racehub-io/f1-telemetry-client/blob/master/src/constants/eventCodes.ts>
  - F1 24 会话类型表：<https://github.com/racehub-io/f1-telemetry-client/blob/master/src/constants/sessionTypes.ts>
  - Final Classification 条目解析（仅 2025+ 读取 resultReason）：<https://github.com/racehub-io/f1-telemetry-client/blob/master/src/parsers/packets/FinalClassificationDataParser.ts>
  - README（规范链接与录制覆盖限制）：<https://github.com/racehub-io/f1-telemetry-client/blob/master/README.md>
- F1 23 对照镜像（仅用于第 10 节差异）：<https://github.com/MacManley/f1-23-udp/blob/master/README.md>（访问日期 2026-12-30）。

**来源一致性示例（可复核）**

- Session：29 + 724 = **753**（S3、S4 一致；S2 结构体求和一致）。
- Lap Data：29 + 22 × 57 + 2 = **1285**（S3、S4 一致；S2 结构体求和一致）。
- Event：29 + 4 + 12 = **45**（S3、S4 一致）。
- Car Telemetry：29 + 22 × 60 + 3 = **1352**（S3、S4 一致）。
- Car Status：29 + 22 × 55 = **1239**（S3、S4 一致）。
- Final Classification：29 + 1 + 22 × 45 = **1020**（S3、S4 均标 1020；S2 的 F1 24 条目求和为 45；S4 的 F1 25 为 1042，且其解析器仅 `packetFormat >= 2025` 读取 `m_resultReason`）。

---

## 2. 通用编码、头部与包级校验

### 2.1 编码约定

- 所有整数、浮点数均为**小端**；`float` 为 32 位 IEEE-754 单精度，`double` 为 64 位 IEEE-754 双精度（规范类型表列有 `float`，Final Classification 使用 `double`）。
- 所有结构体**packed，无填充**；不能按 C# 自然对齐或未加 `Pack = 1` 的 `StructLayout` 假设偏移。
- 本文偏移若无特别说明，均为**相对整个 UDP 包首字节的 0-based 字节偏移**；数组元素表格中的“元素偏移”为相对该元素首字节的偏移。
- `int8` / `sbyte` 的字段按有符号读取，不可按 `byte` 读取后丢弃符号（如温度、赛道 ID、挡位、FIA 旗标）。
- “22 辆车”是结构容量，不是活跃车辆数；活跃判断见 2.5。

### 2.2 PacketHeader（29 字节）

| 包内偏移 | 类型 | 字段 | 说明 / 校验含义 |
|---:|---|---|---|
| 0 | `uint16` | `m_packetFormat` | F1 24 原生格式为 **2024** |
| 2 | `uint8` | `m_gameYear` | 游戏年份后两位；F1 24 为 **24** |
| 3 | `uint8` | `m_gameMajorVersion` | 游戏主版本（说明为 “X.00”）；不是包布局版本，不建议据此拒绝 |
| 4 | `uint8` | `m_gameMinorVersion` | 游戏次版本（说明为 “1.XX”）；不建议据此拒绝 |
| 5 | `uint8` | `m_packetVersion` | 包类型版本；本文 6 个包均为 **1**（规范说明 all start from 1） |
| 6 | `uint8` | `m_packetId` | 包类型 ID，见 2.3 |
| 7 | `uint64` | `m_sessionUID` | 会话唯一标识 |
| 15 | `float` | `m_sessionTime` | 会话时间戳，秒；首帧为 0.000 |
| 19 | `uint32` | `m_frameIdentifier` | 数据所属帧标识 |
| 23 | `uint32` | `m_overallFrameIdentifier` | 总帧标识；flashback 后不回退 |
| 27 | `uint8` | `m_playerCarIndex` | 玩家车辆在 22 车数组中的索引（正常应为 0..21） |
| 28 | `uint8` | `m_secondaryPlayerCarIndex` | 分屏第二名玩家车辆索引；**255 表示无第二名玩家** |

**年份/版本要求（针对 F1 24 独立 Codec）**

- 只接受原生 F1 24：`m_packetFormat == 2024` **且** `m_gameYear == 24`。F1 25 为 `2025` / `25`，F1 23 为 `2023` / `23`。
- 官方 FAQ 说明 F1 24 仍可在 UDP 设置中选旧格式 `2023` 或 `2022`（“只支持前两个旧格式”）。这些旧格式的布局不在本文范围，应按 `m_packetFormat != 2024` 拒绝；旧格式模式下 `m_gameYear` 的取值**未确认**，不要据此推断。
- 6 个目标包的 `m_packetVersion` 必须为 `1`；其他值应作为不支持版本拒绝。
- `m_packetId` 必须是本文支持的 6 个 ID 之一；F1 24 中存在但当前未实现的包（0、4、5、9、10、11、12、13、14）应按“不支持的包类型”处理，不应误解析。
- **F1 24 没有 Packet ID 15（Lap Positions）**；该包自 F1 25 起才存在（S4 README）。把 15 当作 F1 24 包是错误依据。

### 2.3 F1 24 包 ID、总长度与频率

| ID | 包名（规范名） | F1 24 总长度（字节） | 布局算式 | 频率（规范/镜像） | 当前共享模型是否使用 |
|---:|---|---:|---|---|---|
| 0 | Motion | 1349 | 29 + 22 × 60 | 按菜单设置速率 | 否 |
| **1** | **Session** | **753** | 29 + 724 | 每秒 2 次 | **是** |
| **2** | **Lap Data** | **1285** | 29 + 22 × 57 + 2 | 按菜单设置速率 | **是** |
| **3** | **Event** | **45** | 29 + 4 + 12 | 事件发生时 | **是** |
| 4 | Participants | 1350 | 29 + 1 + 22 × 60 | 每 5 秒 | 否（未建模） |
| 5 | Car Setups | 1133 | 29 + 22 × 50 + 4 | 每秒 2 次 | 否 |
| **6** | **Car Telemetry** | **1352** | 29 + 22 × 60 + 3 | 按菜单设置速率 | **是** |
| **7** | **Car Status** | **1239** | 29 + 22 × 55 | 按菜单设置速率 | **是** |
| **8** | **Final Classification** | **1020** | 29 + 1 + 22 × 45 | 结果屏幕每 5 秒（F1 24 起重发） | **是** |
| 9 | Lobby Info | 1306 | 29 + 1 + 22 × 58 | 大厅中每秒 2 次 | 否 |
| 10 | Car Damage | 953 | 29 + 22 × 42 | 每秒 10 次 | 否 |
| 11 | Session History | 1460 | 36 + 100 × 14 + 8 × 3 | 每秒 20 次，轮询车辆 | 否 |
| 12 | Tyre Sets | 231 | 29 + 1 + 20 × 10 + 1 | 每秒 20 次，轮询车辆 | 否 |
| 13 | Motion Ex | 237 | 29 + 208 | 按菜单设置速率 | 否 |
| 14 | Time Trial | 101 | 29 + 3 × 24 | 每秒 1 次，仅 Time Trial 模式 | 否 |

说明：

- 表中 F1 24 包长来自 S3 的包长/结构与 S4 `packetSizes.ts` 的 2024 列，二者一致；非核心包的算式也已用 S2 结构体求和复核。
- F1 24 的包 ID 共 0..14（S3 的 Packet IDs 表）。F1 25 另加 15（Lap Positions）。
- F1 24 的 Final Classification 在比赛结果屏幕**每 5 秒发送一次**，用于弥补首次发送可能因网络延迟丢失（S3 的 F1 24 变更清单与 Final Classification 段；S3 同时给出 S1 的对应变更）。F1 23 为赛末一次（见第 10 节）。

### 2.4 包级校验与拒绝建议（实现策略，不是协议新增字段）

1. 数据报长度 `< 29`：无法读取完整头，按截断头处理。
2. 读取 `m_packetFormat`、`m_gameYear`：不满足 2024/24 时按“非 F1 24 / 错误游戏”拒绝。
3. `m_packetVersion != 1`：按不支持版本拒绝。
4. `m_packetId` 不在 `{1,2,3,6,7,8}`：按不支持的包类型拒绝（保留给未来扩展）。
5. 对每个受支持包，校验总长度**严格等于**上表值；短包或长包均拒绝。不要把额外尾随字节当作可忽略内容。
6. `m_playerCarIndex >= 22` 时，当前链路无法安全索引 22 车数组；应拒绝。规范没有说明该字段的异常值/哨兵，**此处的拒绝策略属于防御性实现，不是规范明文**；越界值的游戏行为**未确认**。
7. `m_sessionTime` 为 NaN/Inf 或负值时的游戏行为规范未说明（**未确认**）；实现可因数据质量拒绝。
8. 浮点字段逐字段读取（小端），不要整体 memcpy 成含对齐的结构体。

### 2.5 车辆数组与“有效车辆”

- 规范 FAQ：结构中的最大车辆数为 **22**，“以适配某些游戏模式，但数据并不总是填满”。
- 规范 FAQ：应检查 Participants 包的 `m_numActiveCars` 得到活跃车辆数；但**当前共享模型不解码 Participants 包**。在只有 6 包链路时，可用 **Lap Data 每个元素的 `m_resultStatus`** 判断该车辆索引是否在提供有效数据：`0 = invalid`、`1 = inactive` 以外的值才表示有效（FAQ 原文：“If it is not ‘Invalid’ or ‘Inactive’ then the corresponding vehicle index has valid data”）。
- `m_resultStatus` 全部取值：`0 invalid`、`1 inactive`、`2 active`、`3 finished`、`4 didnotfinish`、`5 disqualified`、`6 not classified`、`7 retired`（Lap Data 与 Final Classification 共用）。
- 车辆索引在一次会话内保持稳定；所有 22 车数组都以同一个车辆索引对应（FAQ）。

### 2.6 关于“未确认”的写法

- 凡规范/镜像未给出的语义、哨兵、取值范围或实际游戏行为，本文明确写 **“未确认”**，不依据 F1 25、F1 23 或猜测补齐。
- F1 24 与 F1 25 共用同一布局的字段，可以相互核对字节偏移；但**语义新增/变化**只写在差异章节，不混入 F1 24 字段表。

---

## 3. Session Packet（Packet ID 1，总长 753 字节）

**频率**：每秒 2 次。**Version**：1。

### 3.1 共享模型关键字段

以下偏移均为包内绝对偏移。

| 共享模型字段（`SessionPacketData`） | 包内偏移 | 类型 | 单位 / 取值 | 说明 |
|---|---:|---|---|---|
| `Weather` | 29 | `uint8` | 0 = clear，1 = light cloud，2 = overcast，3 = light rain，4 = heavy rain，5 = storm | 当前天气；0..5 以外取值规范未定义（**未确认**） |
| `TrackTemperatureC` | 30 | `int8` | 摄氏度（有符号） | 赛道温度 |
| `AirTemperatureC` | 31 | `int8` | 摄氏度（有符号） | 气温 |
| `TotalLaps` | 32 | `uint8` | 圈数 | 本场比赛总圈数；非正赛场次下该字段语义规范未说明（**未确认**） |
| `TrackLengthMetres` | 33 | `uint16` | 米 | 赛道长度 |
| `SessionType` | 35 | `uint8` | 见 3.4 会话类型表 | F1 24 的会话类型编号与 F1 23 不同，见第 10 节 |
| `TrackId` | 36 | `int8` | -1 = unknown；其余见 3.4 | 赛道 ID（有符号） |
| `Formula` | 37 | `uint8` | 0 F1 Modern，1 F1 Classic，2 F2，3 F1 Generic，4 Beta，6 Esports，8 F1 World，9 F1 Elimination | 原样保留字节；5、7 在 F1 24 规范中未列出（**未确认**，不得沿用 F1 23 的 5=Supercars、7=F2 2021） |
| `SessionTimeLeftSeconds` | 38 | `uint16` | 秒 | 剩余时间 |
| `SessionDurationSeconds` | 40 | `uint16` | 秒 | 场次时长 |
| `SafetyCarStatus` | 153 | `uint8` | 0 = no safety car，1 = full，2 = virtual，3 = formation lap | 安全车状态；>3 未定义（**未确认**） |
| `RuleSetRaw` | 695 | `uint8` | 见 3.4；保留原始值 | 规则集 |
| `TimeOfDayMinutes` | 696 | `uint32` | 自午夜起的本地时间分钟数 | 一天内时间 |
| `SessionLengthRaw` | 700 | `uint8` | 0 None，2 Very Short，3 Short，4 Medium，5 Medium Long，6 Long，7 Full | **1 在规范注释中未定义（未确认）**；保留原始值 |
| `EqualCarPerformanceRaw` | 708 | `uint8` | 0 = Off，1 = On | 保留原始值 |

补充（共享模型未用、但属于当前包布局）：`m_pitSpeedLimit` @42（km/h）、`m_gamePaused` @43、`m_isSpectating` @44、`m_spectatorCarIndex` @45、`m_sliProNativeSupport` @46、`m_networkGame` @154、`m_forecastAccuracy` @668、`m_aiDifficulty` @669、`m_numSafetyCarPeriods` @705、`m_numVirtualSafetyCarPeriods` @706、`m_numRedFlagPeriods` @707、`m_numSessionsInWeekend` @732、`m_weekendStructure[12]` @733..744、`m_sector2LapDistanceStart` @745（float）、`m_sector3LapDistanceStart` @749（float）。

### 3.2 数组与完整布局骨架（用于校验 753）

| 包内偏移 / 范围 | 字段 | 类型 / 步长 | 说明 |
|---|---|---|---|
| 0..28 | `m_header` | 29 字节 | 见 2.2 |
| 29..46 | weather 起至 `m_sliProNativeSupport` | 18 个单字节/两字节字段 | 依次为 weather(29)、trackTemperature(30)、airTemperature(31)、totalLaps(32)、trackLength(33..34)、sessionType(35)、trackId(36)、formula(37)、sessionTimeLeft(38..39)、sessionDuration(40..41)、pitSpeedLimit(42)、gamePaused(43)、isSpectating(44)、spectatorCarIndex(45)、sliProNativeSupport(46) |
| 47 | `m_numMarshalZones` | `uint8` | 后续裁判区数量；规范数组容量 21 |
| 48..152 | `m_marshalZones[21]` | 每项 5 字节，共 105 字节 | 元素内：`m_zoneStart` float +0（0..1 圈比例）；`m_zoneFlag` int8 +4（-1 invalid/unknown，0 none，1 green，2 blue，3 yellow） |
| 153 | `m_safetyCarStatus` | `uint8` | 见 3.1 |
| 154 | `m_networkGame` | `uint8` | 0 offline，1 online |
| 155 | `m_numWeatherForecastSamples` | `uint8` | 后续天气预报样本数量；规范数组容量 64 |
| 156..667 | `m_weatherForecastSamples[64]` | 每项 8 字节，共 512 字节 | 见 3.3 |
| 668 | `m_forecastAccuracy` | `uint8` | 0 Perfect，1 Approximate |
| 669 | `m_aiDifficulty` | `uint8` | 0..110 |
| 670..681 | `m_seasonLinkIdentifier`、`m_weekendLinkIdentifier`、`m_sessionLinkIdentifier` | 3 × `uint32` | 会话/周末/赛季标识 |
| 682..693 | 进站窗口 3 字节 + 驾驶辅助/赛车线 9 字节 | 12 × 单字节 | pitStopWindowIdealLap(682)、pitStopWindowLatestLap(683)、pitStopRejoinPosition(684)、steeringAssist(685)、brakingAssist(686)、gearboxAssist(687)、pitAssist(688)、pitReleaseAssist(689)、ERSAssist(690)、DRSAssist(691)、dynamicRacingLine(692)、dynamicRacingLineType(693) |
| 694 | `m_gameMode` | `uint8` | 游戏模式 |
| 695 | `m_ruleSet` | `uint8` | 见 3.4 |
| 696..699 | `m_timeOfDay` | `uint32` | 分钟 |
| 700 | `m_sessionLength` | `uint8` | 见 3.1 |
| 701..704 | 速度/温度单位（主玩家与第二玩家） | 4 × 单字节 | 0 MPH / 1 KPH；0 Celsius / 1 Fahrenheit |
| 705..708 | `m_numSafetyCarPeriods`、`m_numVirtualSafetyCarPeriods`、`m_numRedFlagPeriods`、`m_equalCarPerformance` | 4 × 单字节 | 计数与对等性能 |
| 709..731 | 模拟/规则选项 | 23 × 单字节 | recoveryMode(709)、flashbackLimit(710)、surfaceType(711)、lowFuelMode(712)、raceStarts(713)、tyreTemperature(714)、pitLaneTyreSim(715)、carDamage(716)、carDamageRate(717)、collisions(718)、collisionsOffForFirstLapOnly(719)、mpUnsafePitRelease(720)、mpOffForGriefing(721)、cornerCuttingStringency(722)、parcFermeRules(723)、pitStopExperience(724)、safetyCar(725)、safetyCarExperience(726)、formationLap(727)、formationLapExperience(728)、redFlags(729)、affectsLicenceLevelSolo(730)、affectsLicenceLevelMP(731) |
| 732 | `m_numSessionsInWeekend` | `uint8` | 周末结构中的场次数 |
| 733..744 | `m_weekendStructure[12]` | 12 × `uint8` | 每项为会话类型，见 3.4 |
| 745..748 | `m_sector2LapDistanceStart` | `float` | 第二段起点距赛道起点的距离（米） |
| 749..752 | `m_sector3LapDistanceStart` | `float` | 第三段起点距离（米） |

合计：`29 + 18 + 1 + 105 + 1 + 1 + 1 + 512 + 1 + 1 + 12 + 12 + 1 + 1 + 4 + 1 + 4 + 4 + 23 + 1 + 12 + 4 + 4 = 753`。数组计数 `m_numMarshalZones`、`m_numWeatherForecastSamples` 只是后续元素数量；它们的合法范围分别不超过 21、64（规范数组容量），越界值的行为**未确认**，实现必须按容量防御。

### 3.3 WeatherForecastSample（每项 8 字节）

元素 `i` 起始偏移 = `156 + 8 × i`，`i = 0..63`：

| 元素内偏移 | 类型 | 字段 | 说明 |
|---:|---|---|---|
| +0 | `uint8` | `m_sessionType` | 会话类型，0..18 见 3.4 |
| +1 | `uint8` | `m_timeOffset` | 预报对应的分钟偏移 |
| +2 | `uint8` | `m_weather` | 0..5 同当前天气 |
| +3 | `int8` | `m_trackTemperature` | 赛道温度（摄氏度） |
| +4 | `int8` | `m_trackTemperatureChange` | 0 = up，1 = down，2 = no change |
| +5 | `int8` | `m_airTemperature` | 气温（摄氏度） |
| +6 | `int8` | `m_airTemperatureChange` | 0 = up，1 = down，2 = no change |
| +7 | `uint8` | `m_rainPercentage` | 0..100 |

当前共享模型不使用预报数组；以上列出是为了核对 Session 包的 64 × 8 数组布局。

### 3.4 附件级枚举

**会话类型（F1 24 附录，亦适用于 `m_weekendStructure` 与预报样本的 `m_sessionType`）**

| ID | 类型 | ID | 类型 |
|---:|---|---:|---|
| 0 | Unknown | 10 | Sprint Shootout 1 |
| 1 | Practice 1 | 11 | Sprint Shootout 2 |
| 2 | Practice 2 | 12 | Sprint Shootout 3 |
| 3 | Practice 3 | 13 | Short Sprint Shootout |
| 4 | Short Practice | 14 | One-Shot Sprint Shootout |
| 5 | Qualifying 1 | 15 | Race |
| 6 | Qualifying 2 | 16 | Race 2 |
| 7 | Qualifying 3 | 17 | Race 3 |
| 8 | Short Qualifying | 18 | Time Trial |
| 9 | One-Shot Qualifying |  |  |

- 19 及以上：规范未定义（**未确认**）。
- **Sprint 正赛与普通 Race 的区分未确认**：F1 24 附录没有单独的 “Sprint Race” 会话类型；Sprint 周末只列出了 Sprint Shootout 类型（10..14）。不能仅凭会话类型 15 自动判断是否为冲刺赛正赛；需要真实冲刺赛抓包确认（未验证）。

**赛道 ID（Track IDs）**

| ID | 赛道 | ID | 赛道 |
|---:|---|---:|---|
| 0 | Melbourne | 17 | Austria |
| 1 | Paul Ricard | 18 | Sochi |
| 2 | Shanghai | 19 | Mexico |
| 3 | Sakhir (Bahrain) | 20 | Baku (Azerbaijan) |
| 4 | Catalunya | 21 | Sakhir Short |
| 5 | Monaco | 22 | Silverstone Short |
| 6 | Montreal | 23 | Texas Short |
| 7 | Silverstone | 24 | Suzuka Short |
| 8 | Hockenheim | 25 | Hanoi |
| 9 | Hungaroring | 26 | Zandvoort |
| 10 | Spa | 27 | Imola |
| 11 | Monza | 28 | Portimão |
| 12 | Singapore | 29 | Jeddah |
| 13 | Suzuka | 30 | Miami |
| 14 | Abu Dhabi | 31 | Las Vegas |
| 15 | Texas | 32 | Losail |
| 16 | Brazil |  |  |

`-1` = unknown（结构体注释）；0..32 以外且非 -1 的 ID 在 F1 24 附录中未列出（**未确认**）。

**规则集（Ruleset IDs）**：0 Practice & Qualifying、1 Race、2 Time Trial、4 Time Attack、6 Checkpoint Challenge、8 Autocross、9 Drift、10 Average Speed Zone、11 Rival Duel；其余值未列出（**未确认**）。

**会话长度（Session Length）**：0 None、2 Very Short、3 Short、4 Medium、5 Medium Long、6 Long、7 Full；**1 未定义（未确认）**。

---

## 4. Lap Data Packet（Packet ID 2，总长 1285 字节）

**频率**：按菜单设置速率。**Version**：1。

### 4.1 布局

- 头部：偏移 0..28（29 字节）。
- `m_lapData[22]`：从偏移 **29** 开始，每项 **57 字节**，车辆 `i`（0..21）的元素首偏移 = `29 + 57 × i`。
- `m_timeTrialPBCarIdx`：偏移 **1283**，`uint8`，Time Trial 个人最佳车辆索引，**255 = invalid**。
- `m_timeTrialRivalCarIdx`：偏移 **1284**，`uint8`，Time Trial 对手车辆索引，**255 = invalid**。
- 合计：`29 + 22 × 57 + 2 = 1285`。

玩家车辆 `LapData` 起始偏移 = `29 + 57 × m_playerCarIndex`（`m_playerCarIndex` 在包头偏移 27）。当前共享模型要求解码 22 辆车；非玩家车辆也按同一索引布局读取。

### 4.2 LapData 元素字段（元素内偏移；车辆 i 的包内偏移 = 29 + 57×i + 元素偏移）

| 元素内偏移 | 类型 | 字段 | 含义 / 取值 | 共享模型映射 |
|---:|---|---|---|---|
| 0 | `uint32` | `m_lastLapTimeInMS` | 上一圈时间，毫秒 | `LastLapTimeMs` |
| 4 | `uint32` | `m_currentLapTimeInMS` | 当前圈已用时间，毫秒 | `CurrentLapTimeMs` |
| 8 | `uint16` | `m_sector1TimeMSPart` | 第一段毫秒部分 | 与 +10 分钟部分合成 `Sector1Ms` |
| 10 | `uint8` | `m_sector1TimeMinutesPart` | 第一段整分钟部分 | 同上 |
| 11 | `uint16` | `m_sector2TimeMSPart` | 第二段毫秒部分 | 与 +13 分钟部分合成 `Sector2Ms` |
| 13 | `uint8` | `m_sector2TimeMinutesPart` | 第二段整分钟部分 | 同上 |
| 14 | `uint16` | `m_deltaToCarInFrontMSPart` | 与前车时间差毫秒部分 | 未建模 |
| 16 | `uint8` | `m_deltaToCarInFrontMinutesPart` | 与前车时间差整分钟部分 | 未建模（F1 24 新增） |
| 17 | `uint16` | `m_deltaToRaceLeaderMSPart` | 与领跑者时间差毫秒部分 | 未建模 |
| 19 | `uint8` | `m_deltaToRaceLeaderMinutesPart` | 与领跑者时间差整分钟部分 | 未建模（F1 24 新增） |
| 20 | `float` | `m_lapDistance` | 当前圈距离，米；未过起跑线前可为负 | `LapDistanceMetres` |
| 24 | `float` | `m_totalDistance` | 本场总行驶距离，米；未过起跑线前可为负 | `TotalDistanceMetres` |
| 28 | `float` | `m_safetyCarDelta` | 安全车差值，秒 | 未建模 |
| 32 | `uint8` | `m_carPosition` | 比赛名次 | `CarPosition` |
| 33 | `uint8` | `m_currentLapNum` | 当前圈号 | `CurrentLapNumber` |
| 34 | `uint8` | `m_pitStatus` | 0 = none，1 = pitting，2 = in pit area | `PitStatus` |
| 35 | `uint8` | `m_numPitStops` | 本场已进站次数 | `NumberOfPitStops` |
| 36 | `uint8` | `m_sector` | 0 = sector1，1 = sector2，2 = sector3 | 未建模 |
| 37 | `uint8` | `m_currentLapInvalid` | 0 = valid，1 = invalid | `CurrentLapInvalid` |
| 38 | `uint8` | `m_penalties` | 累计待加罚时，秒 | `PenaltiesSeconds` |
| 39 | `uint8` | `m_totalWarnings` | 累计警告数 | 未建模 |
| 40 | `uint8` | `m_cornerCuttingWarnings` | 累计切弯警告数 | 未建模 |
| 41 | `uint8` | `m_numUnservedDriveThroughPens` | 未执行的通过维修区处罚数 | 未建模 |
| 42 | `uint8` | `m_numUnservedStopGoPens` | 未执行的停走处罚数 | 未建模 |
| 43 | `uint8` | `m_gridPosition` | 发车格位置 | `GridPosition` |
| 44 | `uint8` | `m_driverStatus` | 0 = in garage，1 = flying lap，2 = in lap，3 = out lap，4 = on track | `DriverStatus` |
| 45 | `uint8` | `m_resultStatus` | 0 invalid，1 inactive，2 active，3 finished，4 didnotfinish，5 disqualified，6 not classified，7 retired | `ResultStatus` |
| 46 | `uint8` | `m_pitLaneTimerActive` | 0 = inactive，1 = active | 未建模 |
| 47 | `uint16` | `m_pitLaneTimeInLaneInMS` | 当前在维修区通道内时间，毫秒 | 未建模 |
| 49 | `uint16` | `m_pitStopTimerInMS` | 实际停站时间，毫秒 | 未建模 |
| 51 | `uint8` | `m_pitStopShouldServePen` | 本次停站是否应执行处罚 | 未建模 |
| 52 | `float` | `m_speedTrapFastestSpeed` | 该车最快测速点速度，km/h | 未建模（F1 24 新增） |
| 56 | `uint8` | `m_speedTrapFastestLap` | 创造最快测速的圈号；**255 = not set** | 未建模（F1 24 新增） |

元素合计 57 字节，与 22 × 57 + 29 + 2 = 1285 一致。

### 4.3 分段/圈速合成与未设置值

- 规范把分段 1 拆为 `m_sector1TimeMSPart`（`uint16`，毫秒部分）+ `m_sector1TimeMinutesPart`（`uint8`，整分钟部分）；分段 2 同理。按字段命名与 S4 README 的“combine separate minute and millisecond fields in the consuming app when needed”说明，共享模型的 `Sector1Ms` / `Sector2Ms` 应组合为：`分钟 × 60000 + 毫秒`。这是对规范字段命名/含义的直接实现，组合本身不是额外的线上字段。
- **未设置哨兵未确认**：F1 24 结构体注释没有说明未完成分段时 `m_sector*TimeMinutesPart` 与 `m_sector*TimeMSPart` 的占位值。社区实现常把分钟 `255` 或毫秒 `65535` 视为“未设置”，但这不是 S1/S2/S3 中 F1 24 规范明文确认的约定；在获得真实抓包证据前，`Sector1Ms` / `Sector2Ms` 输出 `null` 的判定应标为 **Unverified（未确认）**。不要在能力声明中把该哨兵判定标为 `SpecifiedByProtocol`。
- **`m_lastLapTimeInMS` / `m_currentLapTimeInMS` 在无圈速时的值未确认**：规范只写“上一圈/当前圈时间（毫秒）”，没有声明 0 或其他哨兵。共享模型这两个字段是不可空 `uint`，只能按原始值暴露；不要把 0 解释为“未设置”的确定结论。
- **`m_currentLapInvalid` 只表示当前圈是否无效**（0/1），不是无效原因，也不是历史无效圈计数；无效原因在当前包中**未提供**。
- **`m_penalties` 是累计待加处罚秒数**（`uint8`），不是处罚条数。
- **`m_speedTrapFastestSpeed` 无测速成绩时的取值未确认**；`m_speedTrapFastestLap` 的 255 明确表示未设置。
- **`m_timeTrialPBCarIdx` / `m_timeTrialRivalCarIdx` 的 255 明确表示 invalid**，但当前共享模型不消费这两个尾部字段。

---

## 5. Event Packet（Packet ID 3，总长 45 字节）

**频率**：事件发生时。**Version**：1。

### 5.1 布局

- 头部：偏移 0..28（29 字节）。
- `m_eventStringCode[4]`：偏移 **29..32**，4 个 ASCII 字节的事件码。
- `m_eventDetails`：偏移 **33..44**，12 字节的 `EventDataDetails` **union**。
- 合计：`29 + 4 + 12 = 45`。

`EventDataDetails` 是 union：**必须按 `m_eventStringCode` 选择对应结构解释载荷**；规范原文：“Make sure only the correct type is interpreted.” 未使用/更短载荷之后剩余的字节是否清零或保留旧值，规范未说明（**未确认**）；不得把它们当作有意义的字段读取。

### 5.2 事件码、语义与载荷（偏移为包内绝对偏移）

| 事件码 | 语义（S3/S4） | F1 24 载荷字段（偏移相对包首） |
|---|---|---|
| `SSTA` | Session Started：场次开始 | 无规范载荷 |
| `SEND` | Session Ended：场次结束 | 无规范载荷 |
| `FTLP` | Fastest Lap：某车创造最快圈 | `vehicleIdx` uint8 @33；`lapTime` float @34（**秒**） |
| `RTMT` | Retirement：车辆退赛 | `vehicleIdx` uint8 @33。F1 24 没有 reason 字段（reason 为 F1 25 新增） |
| `DRSE` | DRS enabled：赛会启用 DRS | 无规范载荷 |
| `DRSD` | DRS disabled：赛会禁用 DRS | 无规范载荷。F1 24 没有 reason 字段（F1 25 才在 @33 增 reason） |
| `TMPT` | Team mate in pits：队友进入维修区 | `vehicleIdx` uint8 @33（队友车辆索引） |
| `CHQF` | Chequered flag：方格旗挥动 | 无规范载荷 |
| `RCWN` | Race Winner：比赛胜者宣布 | `vehicleIdx` uint8 @33 |
| `PENA` | Penalty Issued：发出处罚 | `penaltyType` uint8 @33；`infringementType` uint8 @34；`vehicleIdx` uint8 @35；`otherVehicleIdx` uint8 @36；`time` uint8 @37（获得的/执行动作花费的秒数）；`lapNum` uint8 @38；`placesGained` uint8 @39 |
| `SPTP` | Speed Trap Triggered：测速点触发 | `vehicleIdx` uint8 @33；`speed` float @34（km/h）；`isOverallFastestInSession` uint8 @38（1 是/0 否）；`isDriverFastestInSession` uint8 @39（1 是/0 否）；`fastestVehicleIdxInSession` uint8 @40；`fastestSpeedInSession` float @41（km/h） |
| `STLG` | Start lights：起步灯显示数量 | `numLights` uint8 @33 |
| `LGOT` | Lights out：起步灯熄灭 | 无规范载荷 |
| `DTSV` | Drive through served：通过维修区处罚已执行 | `vehicleIdx` uint8 @33 |
| `SGSV` | Stop go served：停走处罚已执行 | `vehicleIdx` uint8 @33。F1 24 无 `stopTime`（F1 25 才新增） |
| `FLBK` | Flashback：回放/倒带 | `flashbackFrameIdentifier` uint32 @33；`flashbackSessionTime` float @37（秒） |
| `BUTN` | Button status：按钮状态变化 | `buttonStatus` uint32 @33（位标志） |
| `RDFL` | Red Flag：红旗 | 无规范载荷 |
| `OVTK` | Overtake：发生超车 | `overtakingVehicleIdx` uint8 @33；`beingOvertakenVehicleIdx` uint8 @34 |
| `SCAR` | Safety Car：安全车事件 | `safetyCarType` uint8 @33：0 No Safety Car，1 Full Safety Car，**2 Virtual Safety Car**，3 Formation Lap Safety Car；`eventType` uint8 @34：0 Deployed，1 Returning，2 Returned，3 Resume Race |
| `COLL` | Collision：两车碰撞（F1 24 新增） | `vehicle1Idx` uint8 @33；`vehicle2Idx` uint8 @34 |

**必须澄清的代码名**

- 方格旗是 **`CHQF`**，不是 `CHGF`。
- 队友进站是 **`TMPT`**；F1 24 没有 `CHGF` 事件码。
- 退赛是 **`RTMT`**，不是 `RTM`。
- **不存在独立的 `VSC` 事件码**；虚拟安全车由 `SCAR` 的 `safetyCarType = 2` 及 `eventType` 表达。
- `SCAR` 是新进程（安全车/VSC/编队圈）事件；F1 24 的 Session 包还用 `m_safetyCarStatus`（@153）表示当前状态。两者不是同一个字段，需分别处理。
- `RDFL`（红旗事件）与 Session 的 `m_numRedFlagPeriods`（红旗次数）不同。
- 事件码表来自 S3 的 Event String Codes 与 S2 的 F1 24 `EventDataDetails`；S4 的 `eventCodes.ts` 列出同一 21 个代码集合。

### 5.3 映射到共享 `RaceEventData` 的建议

共享模型 `RaceEventData(string Code, byte? VehicleIndex, byte? SecondaryValue, float? Number)` 不足以为每个事件保留所有载荷。**下表的字段选择是共享模型层面的取舍建议（建模约定），不是 EA 规范的字段命名**；载荷字节与偏移仍以 5.2 为准。未列出的载荷字段当前链路不承载。

| 事件码 | `VehicleIndex` | `SecondaryValue` | `Number` | 说明 |
|---|---:|---:|---:|---|
| `SSTA` / `SEND` / `DRSE` / `DRSD` / `CHQF` / `LGOT` / `RDFL` | null | null | null | 只保留 `Code` |
| `FTLP` | @33（vehicleIdx） | null | @34（lapTime，秒） | 直接映射 |
| `RTMT` | @33（vehicleIdx） | null | null | F1 24 仅此载荷 |
| `TMPT` | @33（team mate vehicleIdx） | null | null | — |
| `RCWN` | @33（winner vehicleIdx） | null | null | — |
| `PENA` | @35（vehicleIdx） | @33（penaltyType） | null | infringementType/otherVehicleIdx/time/lapNum/placesGained 未建模 |
| `SPTP` | @33（triggering vehicleIdx） | @38（isOverallFastestInSession，0/1；可选） | @34（speed，km/h） | 其余三个字段未建模 |
| `STLG` | null | @33（numLights） | null | — |
| `DTSV` / `SGSV` | @33（vehicleIdx） | null | null | — |
| `FLBK` | null | null | @37（flashbackSessionTime，秒；可选） | frame identifier 未建模 |
| `BUTN` | null | null | null | `buttonStatus` 为 uint32，当前模型无法无损表达；只保留 `Code` |
| `OVTK` | @33（overtakingVehicleIdx） | @34（beingOvertakenVehicleIdx） | null | — |
| `SCAR` | @33（**safetyCarType，不是车辆索引**） | @34（eventType） | null | 与既有 F1 25 Codec 的字段位置习惯一致，但消费方必须按 `Code=SCAR` 解释 `VehicleIndex` 为安全车类型枚举 |
| `COLL` | @33（vehicle1Idx） | @34（vehicle2Idx） | null | — |
| 未知 4 字节码 | null | null | null | 保留 `Code`，**不猜测载荷**；未知码语义**未确认** |

`SEND`（场次结束）与 `CHQF`（方格旗）都不保证 Final Classification 包已经到达；Final Classification 在结果屏幕每 5 秒重发（S3）。不要把两个事件码当成“已收到最终排名”的充要条件。

---

## 6. Car Telemetry Packet（Packet ID 6，总长 1352 字节）

**频率**：按菜单设置速率。**Version**：1。

### 6.1 布局

- 头部：偏移 0..28（29 字节）。
- `m_carTelemetryData[22]`：从偏移 **29** 开始，每项 **60 字节**；车辆 `i` 的元素首偏移 = `29 + 60 × i`。
- 尾部 3 字节：`m_mfdPanelIndex` @**1349**（uint8，`255 = MFD closed`；单机比赛中 0 = Car setup，1 = Pits，2 = Damage，3 = Engine，4 = Temperatures，可能随模式变化）；`m_mfdPanelIndexSecondaryPlayer` @**1350**（uint8，含义同上）；`m_suggestedGear` @**1351**（int8，1..8，**0 = 无建议挡位**）。
- 合计：`29 + 22 × 60 + 3 = 1352`。

玩家车辆 `CarTelemetryData` 起始偏移 = `29 + 60 × m_playerCarIndex`。当前共享模型只取玩家车辆。

### 6.2 CarTelemetryData 元素字段（元素内偏移；车辆 i 的包内偏移 = 29 + 60×i + 元素偏移）

| 元素内偏移 | 类型 | 字段 | 含义 / 单位 / 取值 | 共享模型映射（`CarTelemetryData`，玩家） |
|---:|---|---|---|---|
| 0 | `uint16` | `m_speed` | 车速，km/h | `SpeedKph` |
| 2 | `float` | `m_throttle` | 油门，0.0..1.0 | `Throttle` |
| 6 | `float` | `m_steer` | 转向，-1.0（满左）..+1.0（满右） | `Steering` |
| 10 | `float` | `m_brake` | 刹车，0.0..1.0 | `Brake` |
| 14 | `uint8` | `m_clutch` | 离合，0..100 | 未建模 |
| 15 | `int8` | `m_gear` | 挡位：1..8，N = 0，R = -1 | `Gear` |
| 16 | `uint16` | `m_engineRPM` | 发动机转速（RPM） | `EngineRpm` |
| 18 | `uint8` | `m_drs` | 0 = off，1 = on（实际 DRS 状态） | `Drs` |
| 19 | `uint8` | `m_revLightsPercent` | 换挡灯百分比 | 未建模 |
| 20 | `uint16` | `m_revLightsBitValue` | 换挡灯位图（bit0 最左 LED，bit14 最右 LED） | 未建模 |
| 22..29 | `uint16[4]` | `m_brakesTemperature[4]` | 刹车温度，摄氏度；每轮 2 字节 | `BrakesTemperatureC` |
| 30..33 | `uint8[4]` | `m_tyresSurfaceTemperature[4]` | 轮胎表面温度，摄氏度；每轮 1 字节 | `TyresSurfaceTemperatureC` |
| 34..37 | `uint8[4]` | `m_tyresInnerTemperature[4]` | 轮胎内部温度，摄氏度；每轮 1 字节 | `TyresInnerTemperatureC` |
| 38 | `uint16` | `m_engineTemperature` | 发动机温度，摄氏度 | `EngineTemperatureC` |
| 40..55 | `float[4]` | `m_tyresPressure[4]` | 胎压，PSI；每轮 4 字节 | `TyresPressurePsi` |
| 56..59 | `uint8[4]` | `m_surfaceType[4]` | 行驶表面类型，见 6.3；每轮 1 字节 | `SurfaceTypes` |

元素合计 60 字节。

**四轮数组顺序（规范 FAQ）**：索引 `0 = 后左（RL）`、`1 = 后右（RR）`、`2 = 前左（FL）`、`3 = 前右（FR）`。共享模型的四个数组必须保持这一顺序，不能改成常见的前左起序。

**补充**

- 数值范围（油门 0..1、转向 -1..1、刹车 0..1、挡位 -1/0/1..8）是规范注释给出的字段域；游戏发出越界值、NaN/Inf 时的行为规范未说明（**未确认**），实现可做防御性校验/钳制，但不得把钳制规则声称为协议规定。
- `m_gear` 为 `int8`，N=0、R=-1 必须保留符号。
- `m_drs` 是遥测中的实际 DRS 状态（0 off / 1 on），与 Car Status 的 `m_drsAllowed`（规则是否允许）语义不同，不可混用。
- 多人游戏“Your Telemetry = Restricted”只把 **Car Status** 的部分字段（以及 Car Damage、Tyre Sets 数据）对他人清零（S3 的 Restricted data 清单）；Car Telemetry 的 `m_speed`、`m_throttle`、`m_steer`、`m_brake`、`m_gear`、`m_engineRPM`、`m_drs`、温度、胎压、表面类型不在该清零清单内。清零规则的依据见第 7.3 节。

### 6.3 表面类型（Surface types）

| ID | 表面 | ID | 表面 |
|---:|---|---:|---|
| 0 | Tarmac | 6 | Sand |
| 1 | Rumble strip | 7 | Grass |
| 2 | Concrete | 8 | Water |
| 3 | Rock | 9 | Cobblestone |
| 4 | Gravel | 10 | Metal |
| 5 | Mud | 11 | Ridged |

12 及以上规范未定义（**未确认**）。

---

## 7. Car Status Packet（Packet ID 7，总长 1239 字节）

**频率**：按菜单设置速率。**Version**：1。

### 7.1 布局

- 头部：偏移 0..28（29 字节）。
- `m_carStatusData[22]`：从偏移 **29** 开始，每项 **55 字节**；车辆 `i` 的元素首偏移 = `29 + 55 × i`。
- 包尾没有额外字段。合计：`29 + 22 × 55 = 1239`。

玩家车辆 `CarStatusData` 起始偏移 = `29 + 55 × m_playerCarIndex`。当前共享模型只取玩家车辆。

### 7.2 CarStatusData 元素字段（元素内偏移；车辆 i 的包内偏移 = 29 + 55×i + 元素偏移）

| 元素内偏移 | 类型 | 字段 | 含义 / 单位 / 取值 | 共享模型映射（`CarStatusData`，玩家） |
|---:|---|---|---|---|
| 0 | `uint8` | `m_tractionControl` | 牵引力控制：0 off，1 medium，2 full | 未建模 |
| 1 | `uint8` | `m_antiLockBrakes` | 防抱死：0 off，1 on | 未建模 |
| 2 | `uint8` | `m_fuelMix` | 燃油混合：0 lean，1 standard，2 rich，3 max | 未建模（Restricted 时对他人清零） |
| 3 | `uint8` | `m_frontBrakeBias` | 前制动偏置，百分比 | 未建模（Restricted 时对他人清零） |
| 4 | `uint8` | `m_pitLimiterStatus` | 维修区限速器：0 off，1 on | 未建模 |
| 5 | `float` | `m_fuelInTank` | 当前燃油质量（kg） | `FuelInTankKg` |
| 9 | `float` | `m_fuelCapacity` | 燃油容量（kg） | `FuelCapacityKg` |
| 13 | `float` | `m_fuelRemainingLaps` | 剩余燃油对应的圈数（MFD 上的值） | `FuelRemainingLaps` |
| 17 | `uint16` | `m_maxRPM` | 车辆最大转速 / 断油点 | 未建模 |
| 19 | `uint16` | `m_idleRPM` | 怠速转速 | 未建模 |
| 21 | `uint8` | `m_maxGears` | 最大挡位数 | 未建模 |
| 22 | `uint8` | `m_drsAllowed` | DRS 是否被允许：0 not allowed，1 allowed | `DrsAllowed` |
| 23 | `uint16` | `m_drsActivationDistance` | 0 = DRS 不可用；非 0 表示将在该距离（米）内可用 | 未建模 |
| 25 | `uint8` | `m_actualTyreCompound` | 实际轮胎配方，见 7.3 | `ActualTyreCompound` |
| 26 | `uint8` | `m_visualTyreCompound` | 视觉轮胎配方，见 7.3 | `VisualTyreCompound` |
| 27 | `uint8` | `m_tyresAgeLaps` | 当前这套轮胎的年龄（圈） | `TyresAgeLaps` |
| 28 | `int8` | `m_vehicleFiaFlags` | -1 invalid/unknown，0 none，1 green，2 blue，3 yellow | `VehicleFiaFlags` |
| 29 | `float` | `m_enginePowerICE` | 内燃机功率输出，瓦特 | 未建模（Restricted 时对他人清零） |
| 33 | `float` | `m_enginePowerMGUK` | MGU-K 功率输出，瓦特 | 未建模（Restricted 时对他人清零） |
| 37 | `float` | `m_ersStoreEnergy` | ERS 储能，焦耳 | `ErsStoreEnergyJoules` |
| 41 | `uint8` | `m_ersDeployMode` | 0 none，1 medium，2 hotlap，3 overtake | `ErsDeployMode` |
| 42 | `float` | `m_ersHarvestedThisLapMGUK` | 本圈 MGU-K 回收能量（焦耳） | 未建模 |
| 46 | `float` | `m_ersHarvestedThisLapMGUH` | 本圈 MGU-H 回收能量（焦耳） | 未建模 |
| 50 | `float` | `m_ersDeployedThisLap` | 本圈已部署能量（焦耳） | 未建模 |
| 54 | `uint8` | `m_networkPaused` | 网络游戏中该车是否暂停 | `NetworkPaused` |

元素合计 55 字节。S4 的 `CarStatusDataParser` 把 `m_networkPaused` 读作 `int8`，S2 的官方结构体为 `uint8`；两者在 0/1 语义下字节相同。本文以官方结构体 `uint8` 为准。

### 7.3 配方编码与清零规则

**实际配方 `m_actualTyreCompound`**（F1 24 结构体注释）：

- F1 Modern：16 = C5，17 = C4，18 = C3，19 = C2，20 = C1，**21 = C0**，7 = inter，8 = wet。
- F1 Classic：9 = dry，10 = wet。
- F2：11 = super soft，12 = soft，13 = medium，14 = hard，15 = wet。
- 其余编码规范未列出（**未确认**）。

**视觉配方 `m_visualTyreCompound`**：

- 16 = soft，17 = medium，18 = hard，7 = inter，8 = wet。
- F1 Classic：同上。
- F2（规范注明为 ‘19 的配方集）：15 = wet，19 = super soft，20 = soft，21 = medium，22 = hard。
- 其余编码规范未列出（**未确认**）。视觉配方可以与实际配方不同，不能相互替代。

**DRS / ERS / FIA 旗标**

- `m_drsAllowed` 是“是否允许使用 DRS”（0/1）；`m_drsActivationDistance` 为 0 表示 DRS 不可用，非 0 表示将在该米数内可用。二者都不等于 `CarTelemetryData.m_drs` 的实际开关状态。
- `m_ersStoreEnergy` 为 float，单位焦耳；`m_ersDeployMode`：0 none / 1 medium / 2 hotlap / 3 overtake。规范没有给出电池容量或百分比换算，当前共享模型按原始焦耳暴露；若需要“ERS 百分比”，该数值**未由游戏直接提供（NotProvidedByGame）**，除非另行取得容量定义。
- `m_vehicleFiaFlags` 为 `int8`：-1 invalid/unknown、0 none、1 green、2 blue、3 yellow；4 及以上未定义（**未确认**）。
- `m_fuelRemainingLaps` 的无效值/哨兵规范未说明（**未确认**）；`m_fuelInTank` / `m_fuelCapacity` 单位按规范为质量（当前燃油质量 / 容量），共享模型以 kg 暴露。

**多人游戏 “Your Telemetry = Restricted”**（S3 的 Restricted data 清单；S2 为 F1 24 官方文档转录）：

- Car Status 包中以下字段在驾驶该车的玩家设为 Restricted 时会被**置 0**（对观看 UDP 的其他玩家）：`m_fuelInTank`、`m_fuelCapacity`、`m_fuelMix`、`m_fuelRemainingLaps`、`m_frontBrakeBias`、`m_ersDeployMode`、`m_ersStoreEnergy`、`m_ersDeployedThisLap`、`m_ersHarvestedThisLapMGUK`、`m_ersHarvestedThisLapMGUH`、`m_enginePowerICE`、`m_enginePowerMGUK`。
- 玩家自己驾驶的车辆**始终**能看到这些数据（FAQ：“You can always see the data for the car you are driving regardless of the setting”）。
- 因此：当前共享模型只取**玩家车**时，Car Status 这些字段可信；如果未来解码 22 车中的他人车辆，Restricted 下的 0 是“未向你的 UDP 提供”的占位，不是真实 0。该能力应标为 **NotProvidedByGame**（Restricted 场景），而不是把 0 当成实测值。
- Car Damage 包与 Tyre Sets 包同样受 Restricted 清零，但不属于当前 6 包链路。

---

## 8. Final Classification Packet（Packet ID 8，总长 1020 字节）

**频率**：结果屏幕**每 5 秒**发送（F1 24 起；用于防止首次结果包丢失）。**Version**：1。

### 8.1 布局

- 头部：偏移 0..28（29 字节）。
- `m_numCars`：偏移 **29**，`uint8`，最终分类中的车辆数。
- `m_classificationData[22]`：从偏移 **30** 开始，每项 **45 字节**；条目 `i`（0..21）首偏移 = `30 + 45 × i`。
- 合计：`29 + 1 + 22 × 45 = 1020`。

**关键差异：F1 24 条目没有 `m_resultReason`**。F1 25 在 `m_resultStatus` 之后新增 `uint8 m_resultReason`，使条目变为 46 字节、整包 1042 字节，并把 `m_bestLapTimeInMS` 从元素内 +6 移到 +7（S2 `diff_2024-2025/FinalClassificationData.h.diff`；S4 解析器 `if (packetFormat >= 2025) this.uint8('m_resultReason')`；S4 `packetSizes.ts` 2024=1020、2025=1042）。实现必须对 F1 24 使用 **45 字节步长**。

### 8.2 FinalClassificationData 元素字段（元素内偏移；条目 i 的包内偏移 = 30 + 45×i + 元素偏移）

| 元素内偏移 | 类型 | 字段 | 含义 / 取值 | 共享模型映射（`FinalClassificationEntry`） |
|---:|---|---|---|---|
| 0 | `uint8` | `m_position` | 最终名次 | `Position` |
| 1 | `uint8` | `m_numLaps` | 完成圈数 | `NumberOfLaps` |
| 2 | `uint8` | `m_gridPosition` | 发车格位置 | `GridPosition` |
| 3 | `uint8` | `m_points` | 所得积分 | `Points` |
| 4 | `uint8` | `m_numPitStops` | 进站次数 | `NumberOfPitStops` |
| 5 | `uint8` | `m_resultStatus` | 0 invalid，1 inactive，2 active，3 finished，4 didnotfinish，5 disqualified，6 not classified，7 retired | `ResultStatus` |
| — | — | **无 `m_resultReason`** | **F1 24 不提供该字段** | `ResultReason` 应声明为 **NotProvidedByGame**；不得读取元素内 +6 作为它，也不得从 F1 25 偏移填充 |
| 6 | `uint32` | `m_bestLapTimeInMS` | 本场最佳圈速，毫秒 | `BestLapTimeMs` |
| 10 | `double` | `m_totalRaceTime` | 总比赛时间，秒（不含处罚）；8 字节小端 IEEE-754 | 未建模 |
| 18 | `uint8` | `m_penaltiesTime` | 累计处罚时间，秒 | 未建模 |
| 19 | `uint8` | `m_numPenalties` | 被处以处罚的次数 | 未建模 |
| 20 | `uint8` | `m_numTyreStints` | 轮胎 stint 数量（至最大值） | 未建模 |
| 21..28 | `uint8[8]` | `m_tyreStintsActual[8]` | 各 stint 使用的实际轮胎 | 未建模 |
| 29..36 | `uint8[8]` | `m_tyreStintsVisual[8]` | 各 stint 使用的视觉轮胎 | 未建模 |
| 37..44 | `uint8[8]` | `m_tyreStintsEndLaps[8]` | 各 stint 结束的圈号 | 未建模 |

元素合计 45 字节。`m_totalRaceTime` 是 `double`（8 字节），不是 float；元素内偏移 10 不是 4 字节对齐位置，再次说明结构体是 packed。

补充说明：

- `m_resultStatus` 的取值与 Lap Data 相同；F1 24 不提供 `m_resultReason`（F1 25 才有，值域 0..10 也是 F1 25 的规范内容，不能写进 F1 24）。
- `m_tyreStintsActual` / `m_tyreStintsVisual` 的具体编码：Final Classification 段只说明是“实际/视觉轮胎”，未在本段逐值列出；按 Car Status 的配方编码理解属于**推断**（**未确认**）。当前共享模型不使用这些数组。
- `m_numCars` 大于 22 时的行为规范未说明（**未确认**）；按数组容量 22 防御。`m_numCars` 之后的槽位是否有效以 `m_numCars` 为准；对 `i >= m_numCars` 的条目不应作为有效最终分类输出。
- 若 `m_numCars < 22`，数组的其余槽位内容规范未说明（**未确认**）；只输出前 `m_numCars` 条（并核对上限 22）。
- 共享模型的 `ResultReason` 是 `byte` 且不可空；F1 24 没有来源。实现需要为它选择一个占位值（例如 0）时，必须在能力声明中明确标为 **NotProvidedByGame**，不能让消费方把它当作 F1 25 的 result reason 语义使用。

---

## 9. 未设置值、哨兵与取值域汇总

### 9.1 规范明确给出的值（SpecifiedByProtocol）

| 位置 | 字段 | 明确语义 |
|---|---|---|
| _header @28 | `m_secondaryPlayerCarIndex` | 255 = 无第二名玩家 |
| Session @36 | `m_trackId` | -1 = unknown |
| Session marshal zone 元素 +4 | `m_zoneFlag` | -1 invalid/unknown，0 none，1 green，2 blue，3 yellow |
| Session @153 | `m_safetyCarStatus` | 0 no safety car，1 full，2 virtual，3 formation lap |
| Session @37 | `m_formula` | 0/1/2/3/4/6/8/9 见 3.1；5、7 未列出（见 9.2） |
| Session @700 | `m_sessionLength` | 0、2、3、4、5、6、7；1 未定义（见 9.2） |
| LapData +37 | `m_currentLapInvalid` | 0 valid，1 invalid |
| LapData +44 | `m_driverStatus` | 0 in garage，1 flying lap，2 in lap，3 out lap，4 on track |
| LapData +45 | `m_resultStatus` | 0..7 见 4.2 |
| LapData +56 | `m_speedTrapFastestLap` | 255 = not set |
| LapData 包 @1283 / @1284 | `m_timeTrialPBCarIdx` / `m_timeTrialRivalCarIdx` | 255 = invalid |
| Car Telemetry @1349 / @1350 | `m_mfdPanelIndex` / `m_mfdPanelIndexSecondaryPlayer` | 255 = MFD closed |
| Car Telemetry @1351 | `m_suggestedGear` | 0 = 无建议挡位；1..8 为建议挡位 |
| Car Telemetry +15 | `m_gear` | 1..8，N = 0，R = -1 |
| Car Telemetry +18 | `m_drs` | 0 off，1 on |
| Car Status +22 | `m_drsAllowed` | 0 not allowed，1 allowed |
| Car Status +23 | `m_drsActivationDistance` | 0 = DRS 不可用；非 0 = 可用距离（米） |
| Car Status +28 | `m_vehicleFiaFlags` | -1 invalid/unknown，0 none，1 green，2 blue，3 yellow |
| Car Status +41 | `m_ersDeployMode` | 0 none，1 medium，2 hotlap，3 overtake |
| Event `SCAR` @33 / @34 | `safetyCarType` / `eventType` | 0/1/2/3 分别见 5.2 |
| Event `PENA` @33 | `penaltyType` | 取值见 S3 的 Penalty types 附录（0..17） |
| Event `PENA` @34 | `infringementType` | 取值见 S3 的 Infringement types 附录（0..54） |
| SessionHistory 等非当前链路 | — | 不在本文范围，不展开 |

### 9.2 规范未明确、必须标为“未确认”的项

| 项目 | 为什么未确认 | 对当前共享模型的影响 |
|---|---|---|
| Lap Data 分段时间的未设置哨兵（分钟 255 / 毫秒 65535 等） | F1 24 结构体注释未声明 | `Sector1Ms` / `Sector2Ms` 何时为 `null` 的判定应标 **Unverified** |
| `m_lastLapTimeInMS` 无上一圈时的值 | 规范未声明 | 共享模型为不可空 `uint`，只能暴露原始值；不要把 0 断言为“无圈速” |
| `m_speedTrapFastestSpeed` 无测速记录时的值 | 规范只对最高圈号给出 255 哨兵，速度未声明 | 未建模，不影响当前共享模型 |
| `m_fuelRemainingLaps` 无效值/哨兵 | 规范未声明 | 原样 float 暴露；消费方需自行处理异常值（但该处理不属协议保证） |
| `m_playerCarIndex` 的异常/越界值 | 规范未声明哨兵 | 实现应做 0..21 防御；游戏越界行为未确认 |
| `m_numCars > 22` 或 `m_numActiveCars` 异常 | 规范未声明 | 按 22 容量防御；不得读出数组外 |
| 事件未使用字节（union 尾部）以及未知 4 字节事件码 | 规范要求按事件解释，但未声明剩余字节与未知码语义 | 未知码只保留 Code，载荷全空；不得猜测 |
| `m_sessionLength == 1` | 规范注释跳过 1 | 原样保留 `SessionLengthRaw`；不要赋语义 |
| `m_formula` 的 5、7 | F1 24 注释列表没有 5、7（那是 F1 23 的 Supercars、F2 2021） | 原样保留 `Formula`；不要套用 F1 23 映射 |
| `TrackId` 0..32 之外且非 -1 的值 | F1 24 附录未列出 | 原样保留 `TrackId`；不要猜测赛道 |
| 会话类型 19+、天气 6+、表面类型 12+、挡位 -1/0/1..8 之外 | 规范未定义 | 原样保留原始字节；不要断言含义 |
| **Sprint 正赛与普通 Race 的区分** | F1 24 附录没有 Sprint Race 会话类型项；真实冲刺赛抓包未验证 | 能力“冲刺赛与正赛的明确区分”应标 **Unverified** |
| F1 24 以 2023/2022 旧 UDP 格式输出时的 `m_gameYear` | 来源未说明，且旧布局不在本文范围 | 只接受 `m_packetFormat == 2024`；旧格式一律拒绝 |
| 游戏对越界数值、NaN/Inf、负 `m_sessionTime` 等的实际输出 | 规范未说明 | 协议层校验/钳制属实现防御策略，能力声明不应称其为游戏行为保证 |
| 多人小局/F2 等模式下某些字段是否填充 | 规范提醒“数组不总是填满”，具体模式行为未列出 | 只依据 `m_resultStatus` 与布局解析，不假设其他字段有意义 |

---

## 10. F1 24 与 F1 23 / F1 25 的差异

以下对照只用于区分版本，**不得把 F1 23/F1 25 的字段或语义回填到 F1 24**。来源：F1 23 镜像（S3 同作者 `MacManley/f1-23-udp`，访问日期 2026-12-30，包长/结构与 S4 `packetSizes.ts` 的 2023 列一致）、S2 的 `diff_2023-2024/` 与 `diff_2024-2025/`、S4 的 2023/2024/2025 包长表。

| 维度 | F1 23（`m_packetFormat=2023`，`m_gameYear=23`） | F1 24（`2024` / `24`） | F1 25（`2025` / `25`） |
|---|---|---|---|
| 头部长度 | 29 | 29 | 29 |
| Session 包 | 644 字节；天气预报表 `[56]`；无周末结构、无 sector2/3 起点距离、无 F1 24 新增的模拟/规则选项 | **753 字节**；预报表 `[64]`；新增 F1 24 模拟/规则选项（`m_equalCarPerformance` 起至 `m_affectsLicenceLevelMP` 等）、`m_numSessionsInWeekend` + `m_weekendStructure[12]`、`m_sector2LapDistanceStart`/`m_sector3LapDistanceStart`；`m_formula` 列表改变 | 753 字节；与 F1 24 布局相同（S2 差分仅空白/注释差异） |
| Lap Data 包 | 1131 字节；22 × 50 字节 + 29 + 2；分段只有 sector1/2 有分钟部分；`deltaToCarInFront` / `deltaToRaceLeader` 仅为毫秒；无测速点字段 | **1285 字节**；22 × 57 字节 + 29 + 2；新增两个 delta 的分钟部分；新增 `m_speedTrapFastestSpeed` + `m_speedTrapFastestLap`（每车 +7 字节） | 1285 字节；22 × 57 字节；与 F1 24 布局相同（S2 差分仅空白） |
| Event 包 | 45 字节；载荷 union 没有 SafetyCar、Collision 结构；事件码无 `SCAR`、`COLL` | **45 字节**；新增 `SafetyCar`（`SCAR`）与 `Collision`（`COLL`）载荷；`RTMT` 仅 `vehicleIdx`；`DRSD` 无载荷；`SGSV` 仅 `vehicleIdx` | 45 字节；`Retirement` 增 `reason`；`DRSDisabled` 增 `reason`；`StopGoPenaltyServed` 增 `stopTime`（float）。这些字段在 F1 24 中不存在，不能读取 |
| Car Telemetry 包 | 1352 字节；22 × 60 + 3 | **1352 字节**；22 × 60 + 3；结构体/尾部字段与 F1 23 相同 | 1352 字节；与 F1 24 布局相同（S2 差分仅空白） |
| Car Status 包 | 1239 字节；22 × 55 | **1239 字节**；22 × 55；布局与 F1 23 相同 | 1239 字节；布局与 F1 24 相同（S2 差分为 F2 ‘20/‘19 注释差异） |
| Final Classification 包 | 1020 字节；22 × 45；无 `m_resultReason`；**赛末发送一次** | **1020 字节**；22 × 45；无 `m_resultReason`；**结果屏幕每 5 秒重发** | **1042 字节**；22 × 46；在 `m_resultStatus` 后新增 `m_resultReason`，`m_bestLapTimeInMS` 后移 1 字节；其余字段相应后移 |
| 会话类型编号 | 10 Race、11 Race 2、12 Race 3、13 Time Trial | 10–14 为 Sprint Shootout 各变体；**15 Race、16 Race 2、17 Race 3、18 Time Trial** | 使用 2024 及以后的会话类型表（S4 `SESSION_TYPES_2024` 说明适用于 2024 及以后） |
| 包 ID 扩展 | 0..13：12 Tyre Sets、13 Motion Ex | **0..14**：新增 14 Time Trial；无 15 | 0..15：新增 15 Lap Positions（2026 实验格式的 Car Telemetry 2 不在本文范围） |
| 其他包长（仅作差异定位） | Participants 1306；Car Setups 1107；Lobby Info 1218；Car Damage 953；Session History 1460；Tyre Sets 231；Motion Ex 217；Final Classification 1020 | Participants 1350；Car Setups 1133；Lobby Info 1306；Car Damage 953；Session History 1460；Tyre Sets 231；Motion Ex 237；Time Trial 101；Final Classification 1020 | Participants 1284；Car Setups 1133；Lobby Info 954；Car Damage 1041；Session History 1460；Tyre Sets 231；Motion Ex 273；Time Trial 101；Lap Positions 1131；Final Classification 1042 |

**对 F1 24 Codec 的直接含义**

1. 不要把 F1 25 的 46 字节 Final Classification 步长或 `m_resultReason` 用于 F1 24；F1 24 的 `BestLapTimeMs` 在元素内 +6。
2. 不要把 F1 25 的 Event 扩展载荷（Retirement.reason、DRSDisabled.reason、SGSV.stopTime）用于 F1 24；F1 24 这些事件没有该字段。
3. 不要把 F1 23 的会话类型编号（10=Race、13=TT）用于 F1 24；F1 24 的 Race=15、Time Trial=18。
4. 不要把 F1 23 的 `SpeedTrap` 缺失当作 F1 24 行为；F1 24 Lap Data 每车 57 字节，含测速点字段。
5. F1 24 与 F1 25 的 Session、Lap Data、Car Telemetry、Car Status 的字节布局相同是来源差分的结论，不代表 F1 25 新增的包/事件语义可以共用。

---

## 11. 未确认与未验证清单（汇总）

**未确认（规范/来源没有给出，或本文无法从来源直接确认）**

1. 官方 S1 附件正文未能直接读取（HTTP 403）；发布的具体日期未取得，仅确认附件名 `Data Output from F1 24 v27.2x.docx`。
2. Session 结构体中 `m_sessionLength == 1` 的含义。
3. `m_formula` 的 5、7（F1 24 注释未列出）。
4. Track ID 在 0..32 之外且非 -1 的值；会话类型 19+；天气 6+；表面类型 12+；挡位超出 -1/0/1..8 的值；FIA 旗标 4+。
5. 分段时间的“未设置”哨兵（分钟 255 / 毫秒 65535 等）；`m_lastLapTimeInMS`/`m_currentLapTimeInMS` 在无圈速时的值。
6. `m_speedTrapFastestSpeed` 无测速成绩时的值；`m_fuelRemainingLaps` 的无效值。
7. `m_playerCarIndex` 越界/异常值的确切游戏行为；`m_numCars > 22` 的行为；Final Classification/其他 22 车数组中未使用槽位的内容。
8. Event union 未使用字节的内容；未知事件码的语义；`BUTN` 等载荷在共享模型中无法无损表达的部分（只能保留 Code）。
9. Sprint 正赛与普通 Race 的会话类型区分；真实冲刺赛行为。
10. Final Classification 中 `m_tyreStintsActual` / `m_tyreStintsVisual` 的具体编码（Final Classification 段未逐值列出；只能推断与配方编码一致，**未确认**）。
11. F1 24 使用 2023/2022 旧 UDP 格式输出时的 `m_gameYear` 与旧布局（不在本文范围）。
12. 越界数值、NaN/Inf、负 `m_sessionTime` 等的游戏实际输出与处理。
13. 本文未核对任何真实 F1 24 网络抓包；S4 的 F1 24 录制包也不覆盖 Final Classification、Time Trial、Lap Positions、Lobby Info。

**已验证（仅资料层）**

- 本文 6 个包的 F1 24 总长度、数组容量/步长、关键字段偏移：由 S2 的官方结构体转录做 packed 求和，S3/S4 的包长表一致，S4 的解析器字段顺序与 S2 一致。
- F1 24 Final Classification 为 45 字节/条且不含 `m_resultReason`；F1 25 为 46 字节/条且含 `m_resultReason`：S2 官方结构体差分与 S4 的版本条件解析器/包长表一致。
- F1 24 Event 的 `SCAR` 与 `COLL` 为新增载荷；F1 25 的 Retirement/DRSDisabled/StopGoPenaltyServed 扩展字段与 F1 24 的差异：S2 差分文件。

---

## 实现摘要（给实现者快速使用）

### A. 六个包的基本参数

| 包 | ID | 总长（字节） | 数组/布局 | 频率 | 玩家/车辆选择 |
|---|---:|---:|---|---|---|
| Session | 1 | **753** | `29 + 724`；无车辆数组 | 每秒 2 次 | 无 |
| Lap Data | 2 | **1285** | `29 + 22×57 + 2`；尾部 @1283、@1284 为 Time Trial 索引 | 菜单速率 | 数组下标 = 车辆索引；玩家索引 @27 |
| Event | 3 | **45** | `29 + 4 + 12`；code ASCII @29..32，union @33..44 | 事件发生 | `vehicleIdx` 等按事件码解释 |
| Car Telemetry | 6 | **1352** | `29 + 22×60 + 3`；尾部 MFD @1349/@1350、建议挡位 @1351 | 菜单速率 | 玩家车元素首字节 = `29 + 60×playerCarIndex` |
| Car Status | 7 | **1239** | `29 + 22×55`；无尾部 | 菜单速率 | 玩家车元素首字节 = `29 + 55×playerCarIndex` |
| Final Classification | 8 | **1020** | `29 + 1 + 22×45`；`m_numCars` @29；条目 @30 起 | 结果屏幕每 5 秒 | 条目下标 0..m_numCars-1（上限 22） |

**头部硬校验**：`m_packetFormat @0 == 2024`、`m_gameYear @2 == 24`、`m_packetVersion @5 == 1`、`m_packetId @6` 属于 `{1,2,3,6,7,8}`、长度与上表精确相等、`m_playerCarIndex @27 < 22`。

### B. 共享模型字段偏移速查

**SessionPacketData（Session，包内绝对偏移）**

| 字段 | 偏移 | 类型 | 备注 |
|---|---:|---|---|
| Weather | 29 | `uint8` | 当前天气，0..5 |
| TrackTemperatureC | 30 | `int8` | 摄氏度 |
| AirTemperatureC | 31 | `int8` | 摄氏度 |
| TotalLaps | 32 | `uint8` | — |
| TrackLengthMetres | 33 | `uint16` | 米 |
| SessionType | 35 | `uint8` | F1 24 映射：10–14 Sprint Shootout，15 Race，16–17 Race 2/3，18 Time Trial |
| TrackId | 36 | `int8` | -1 unknown |
| Formula | 37 | `uint8` | 原始值；不要套用 F1 23 的 5/7 |
| SessionTimeLeftSeconds | 38 | `uint16` | 秒 |
| SessionDurationSeconds | 40 | `uint16` | 秒 |
| SafetyCarStatus | 153 | `uint8` | 0 none / 1 full / 2 virtual / 3 formation lap |
| RuleSetRaw | 695 | `uint8` | 原始值 |
| TimeOfDayMinutes | 696 | `uint32` | 分钟 |
| SessionLengthRaw | 700 | `uint8` | 原始值；1 未定义 |
| EqualCarPerformanceRaw | 708 | `uint8` | 0 off / 1 on |

**LapData（Per-car 元素内偏移；元素首字节 = `29 + 57×carIndex`）**

| 共享字段 | 元素内偏移 | 类型 | 备注 |
|---|---:|---|---|
| LastLapTimeMs | 0 | `uint32` | 无圈速时取值未确认 |
| CurrentLapTimeMs | 4 | `uint32` | 同上 |
| Sector1Ms | 10（分钟，`uint8`）+ 8（毫秒，`uint16`） | 合成 | `分钟×60000 + 毫秒`；未设置判定未确认 |
| Sector2Ms | 13（分钟，`uint8`）+ 11（毫秒，`uint16`） | 合成 | 同上 |
| LapDistanceMetres | 20 | `float` | 可为负 |
| TotalDistanceMetres | 24 | `float` | 可为负 |
| CarPosition | 32 | `uint8` | 名次 |
| CurrentLapNumber | 33 | `uint8` | 圈号 |
| PitStatus | 34 | `uint8` | 0 none / 1 pitting / 2 in pit area |
| NumberOfPitStops | 35 | `uint8` | 次数 |
| CurrentLapInvalid | 37 | `uint8` | 0 valid / 1 invalid（仅当前圈） |
| PenaltiesSeconds | 38 | `uint8` | 累计待加罚秒数 |
| GridPosition | 43 | `uint8` | — |
| DriverStatus | 44 | `uint8` | 0..4 |
| ResultStatus | 45 | `uint8` | 0..7；判断有效车辆（0/1 无效/不活跃） |

**CarTelemetryData（玩家；元素首字节 = `29 + 60×playerCarIndex`）**

| 共享字段 | 元素内偏移 | 类型 | 备注 |
|---|---:|---|---|
| SpeedKph | 0 | `uint16` | km/h |
| Throttle | 2 | `float` | 0..1 |
| Steering | 6 | `float` | -1..+1 |
| Brake | 10 | `float` | 0..1 |
| Gear | 15 | `int8` | 1..8，N=0，R=-1 |
| EngineRpm | 16 | `uint16` | — |
| Drs | 18 | `uint8` | 0 off / 1 on（实际状态） |
| BrakesTemperatureC[4] | 22, 24, 26, 28 | `uint16[4]` | 摄氏度 |
| TyresSurfaceTemperatureC[4] | 30, 31, 32, 33 | `uint8[4]` | 摄氏度 |
| TyresInnerTemperatureC[4] | 34, 35, 36, 37 | `uint8[4]` | 摄氏度 |
| EngineTemperatureC | 38 | `uint16` | 摄氏度 |
| TyresPressurePsi[4] | 40, 44, 48, 52 | `float[4]` | PSI |
| SurfaceTypes[4] | 56, 57, 58, 59 | `uint8[4]` | 0..11 见 6.3 |

四轮顺序固定为 **RL、RR、FL、FR**（索引 0..3）。

**CarStatusData（玩家；元素首字节 = `29 + 55×playerCarIndex`）**

| 共享字段 | 元素内偏移 | 类型 | 备注 |
|---|---:|---|---|
| FuelInTankKg | 5 | `float` | Restricted 时他人车辆被置 0 |
| FuelCapacityKg | 9 | `float` | 同上 |
| FuelRemainingLaps | 13 | `float` | 同上；无效值未确认 |
| DrsAllowed | 22 | `uint8` | 0 not allowed / 1 allowed |
| ActualTyreCompound | 25 | `uint8` | 见 7.3（F1 Modern 16..21、7、8） |
| VisualTyreCompound | 26 | `uint8` | 见 7.3 |
| TyresAgeLaps | 27 | `uint8` | 圈 |
| VehicleFiaFlags | 28 | `int8` | -1/0/1/2/3 |
| ErsStoreEnergyJoules | 37 | `float` | 焦耳；Restricted 时他人车辆被置 0 |
| ErsDeployMode | 41 | `uint8` | 0..3 |
| NetworkPaused | 54 | `uint8` | — |

**FinalClassificationData / Entry（`m_numCars` @29；条目首字节 = `30 + 45×i`）**

| 共享字段 | 偏移（包内） | 类型 | 备注 |
|---|---:|---|---|
| NumberOfCars | 29（包内） | `uint8` | 上限按 22 防御 |
| Position | 30 + 45×i + 0 | `uint8` | — |
| NumberOfLaps | 30 + 45×i + 1 | `uint8` | — |
| GridPosition | 30 + 45×i + 2 | `uint8` | — |
| Points | 30 + 45×i + 3 | `uint8` | — |
| NumberOfPitStops | 30 + 45×i + 4 | `uint8` | — |
| ResultStatus | 30 + 45×i + 5 | `uint8` | 0..7 |
| **ResultReason** | **无** | — | **F1 24 不提供**；仅在 F1 25 元素内 +6 存在 |
| BestLapTimeMs | 30 + 45×i + 6 | `uint32` | 注意是 +6（不是 F1 25 的 +7） |

**RaceEventData 建议映射**：见 5.3；`Code` 来自 @29..32 的 4 个 ASCII 字节。关键点：`FTLP` 的 `Number` = @34 float 秒；`SCAR` 的 `VehicleIndex` 实际是 @33 的 `safetyCarType`；`PENA` 的 `VehicleIndex` = @35、`SecondaryValue` = @33；未知码只保留 Code。

### C. 能力声明建议（`ProtocolSupport`）

**SpecifiedByProtocol**

- `SessionPacketData` 全部字段：Weather、TrackTemperatureC、AirTemperatureC、TotalLaps、TrackLengthMetres、SessionType、TrackId、Formula、SessionTimeLeftSeconds、SessionDurationSeconds、SafetyCarStatus、EqualCarPerformanceRaw、RuleSetRaw、SessionLengthRaw、TimeOfDayMinutes（各偏移见 B）。
- `LapData` 全部字段的**原始值/合成值**：LastLapTimeMs、CurrentLapTimeMs、Sector1Ms、Sector2Ms、LapDistanceMetres、TotalDistanceMetres、CarPosition、CurrentLapNumber、PitStatus、NumberOfPitStops、CurrentLapInvalid、ResultStatus、DriverStatus、GridPosition、PenaltiesSeconds；以及 22 车数组的固定布局与玩家索引 @27。
- `CarTelemetryData`（玩家）全部字段：SpeedKph、Throttle、Steering、Brake、Gear、EngineRpm、Drs、BrakesTemperatureC、TyresSurfaceTemperatureC、TyresInnerTemperatureC、EngineTemperatureC、TyresPressurePsi、SurfaceTypes（含 RL/RR/FL/FR 顺序）。
- `CarStatusData`（玩家）全部字段：FuelInTankKg、FuelCapacityKg、FuelRemainingLaps、DrsAllowed、ActualTyreCompound、VisualTyreCompound、TyresAgeLaps、VehicleFiaFlags、ErsStoreEnergyJoules、ErsDeployMode、NetworkPaused。
- `RaceEventData.Code` 与 5.2 表列出的已知事件码及其**已列明载荷**（`FTLP`、`RTMT`、`TMPT`、`RCWN`、`PENA`、`SPTP`、`STLG`、`DTSV`、`SGSV`、`FLBK`、`BUTN`、`OVTK`、`SCAR`、`COLL` 等）；`SSTA`/`SEND`/`DRSE`/`DRSD`/`CHQF`/`LGOT`/`RDFL` 的无载荷属性。
- `FinalClassificationData.NumberOfCars` 与前 `m_numCars` 条的 Position、NumberOfLaps、GridPosition、Points、NumberOfPitStops、ResultStatus、BestLapTimeMs（条目内 +6）；22 × 45 的布局。
- “安全车/虚拟安全车状态”：Session 的 `SafetyCarStatus` @153，以及 `SCAR` 的 `safetyCarType`/`eventType`。
- “最终排名与完赛信号”：Final Classification 包（结果屏幕每 5 秒）与 Event 的 `SEND`/`CHQF`；注意 `SEND`/`CHQF` 不保证 Final Classification 已到达。
- “DSR/ERS/配方/燃油状态”：Car Status 玩家车的对应字段；注意 `m_drs`（实际状态，Car Telemetry）与 `m_drsAllowed`（允许状态，Car Status）是两个字段。

**NotProvidedByGame**

- **`FinalClassificationEntry.ResultReason`**：F1 24 结构体不存在该字段，F1 25 才新增；共享模型中若因 `byte` 非空而填占位值，能力声明仍必须是 `NotProvidedByGame`，不得从元素内 +6 或 F1 25 偏移读取。
- “ERS 电量百分比”：F1 24 只直接给出 `m_ersStoreEnergy`（焦耳，float），未给出电池容量/百分比换算定义；若共享模型未来需要百分比，该换算值不是游戏直接提供的字段（`NotProvidedByGame`）。
- 其他车辆在 “Your Telemetry = Restricted” 下的 Car Status 燃油/ERS/能量/功率/制动偏置/燃油混合数据：游戏按规则**置 0**，属于不向你的 UDP 提供（当前共享模型只取玩家车，故不触发；若未来扩展为多车，这些字段应标 `NotProvidedByGame` 并避免把 0 当真实值）。
- “无效圈原因”“处罚原因文本”“轮胎剩余寿命精确圈数”等：当前 6 包链路没有提供；共享模型也未建模（如未来提出这些能力，应标 `NotProvidedByGame`，除非改用其他包并另行核对）。

**Unverified**

- “Sector1Ms / Sector2Ms 的未设置/null 判定（分钟 255、毫秒 65535 等哨兵）”：字段本身是规范给的，但哨兵约定未确认，标 `Unverified`。
- “LastLapTimeMs / CurrentLapTimeMs 无圈速时是否为 0 或其他值”：`Unverified`。
- “冲刺赛与正赛的明确区分”：会话类型表没有 Sprint Race 项，且无真实冲刺赛抓包；标 `Unverified`，不要自动猜测。
- `SessionLengthRaw == 1`、`Formula` 5/7、TrackId 0..32 之外、会话类型 19+ 等未列枚举的语义：`Unverified`（保留原始值，不赋语义）。
- 未知/新增的 4 字节事件码、Event union 未使用字节、`BUTN` 等超出共享模型表达能力的载荷：`Unverified`（只保留 Code，不猜载荷）。
- 所有“真实游戏实际发送行为/真实抓包验证”能力：整体为 `Unverified`；`ProtocolSource.VerifiedByRealCapture` 应设为 **false**（本文无任何本仓库抓包证据）。

### D. 实现注意清单

1. **先校验 format/year/version/length/player index**，再按包 ID 分派；不要仅凭长度判断包类型（多个包的布局/长度不同但需先看 ID）。
2. **packed 小端**：不要直接映射到有默认对齐的结构体；`double` 在元素内 +10（非 8 对齐）尤其容易被错误对齐。
3. **有符号字段**：温度、TrackId、Gear、VehicleFiaFlags 等按有符号读取。
4. **22 车固定数组**：不要假设 `m_numActiveCars == 22`；共享模型 LapData 列表的长度为 22，有效性按 `ResultStatus`（0/1 无效）判断；Final Classification 只输出 `m_numCars`（上限 22）条。
5. **最终分类步长 45**：F1 24 无 `ResultReason`；不要把 F1 25 的 46 字节布局或 `+7` 最佳圈速用于 F1 24。
6. **事件码精确匹配**：`CHQF`/`TMPT`/`RTMT`/`SCAR`；`SCAR` 载荷 ≠ 车辆索引；`VSC` 由 `SCAR.safetyCarType=2` 表达，没有独立 `VSC` 码。
7. **Restricted 清零**：只对玩家车使用 Car Status 的燃油/ERS 等字段的“真实值”语义；他人车辆的 0 是清零占位。
8. **`Session` 的 `m_numMarshalZones`/`m_numWeatherForecastSamples`** 是数组计数，若用于解析数组请按 21/64 容量上限防御；当前共享模型只取固定偏移的标量，不依赖这两个计数。
9. **不读取未列入本表的字段**，也不把 F1 23/F1 25 的语义回填到 F1 24；未确认项在能力声明中标 `Unverified`。

### E. 建议的协议来源元数据（供 Codec 的 `ProtocolSource` 使用）

- `Title`：`EA SPORTS F1 24 UDP Specification（官方帖附件 Data Output from F1 24 v27.2x.docx；社区镜像 vandorst/f1-game-udp-specs 与 racehub-io/f1-telemetry-client 交叉核对）`
- `Url`：`https://forums.ea.com/discussions/f1-24-general-discussion-en/f1-24-udp-specification/8369125`
- `RetrievedOn`：`2026-12-30`
- `VerifiedByRealCapture`：`false`（本仓库未做 F1 24 真实抓包验证）
