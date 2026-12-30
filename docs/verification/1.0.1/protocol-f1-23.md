# F1 23（2023）UDP 协议核验

日期：2026-12-30（Asia/Shanghai）。

适用目标：为 `.NET` 版本中独立的 F1 23 UDP Codec 提供可核对的公开规范依据、前身解析器对照和共享模型字段映射。本文不实现 Codec，不修改现有模型、既有验证记录或前身项目，也不把前身实现当作规范结论。

核验性质：**仅完成公开规范、仓库源码和前身解析器的只读文档核对；没有运行游戏、没有进行真实 UDP 抓包、没有将协议工具帧冒充真实证据。** 因而所有“协议已规定”的结论都仍需真实 F1 23 会话验证，`VerifiedByRealCapture` 只能为 `false`。

## 1. 结论口径与来源

### 1.1 证据等级

- **规范明示**：F1 23 v29x3 的包头、结构体、字段类型/注释、包长、事件表和附录直接给出。
- **布局推导**：由“全部小端、结构体紧凑排列、无填充”和字段类型/数组容量求和得到，例如每车步长、条目步长和字段相对偏移。
- **共享模型约束**：当前仓库中 `TelemetryModels.cs`、`F125Codec.cs`、`SessionAssembler.cs` 的字段和消费逻辑，只说明待填字段，不反证 F1 23 协议。
- **前身观察**：只读检查 `D:\Works\AIWorkspace\f1-engineer\server\telemetry\parser.js` 得到的行为；它只是参考，不是结论来源。
- **未确认/未验证**：规范没有定义哨兵、语义或到达保证的项目，以及任何真实行为。

### 1.2 公开来源、版本与访问日期

下列来源均在 **2026-12-30** 访问。官方 F1 23 帖子在检索结果中标注为 **June 2023（最后编辑 June 2023）**，当前规范版本为 **v29x3**；版本历史为 v29x2 更新车队 ID、v29x3 更新 game mode ID。官方帖子及附件在本环境直接抓取遇到 HTTP 403/不支持的文档类型，因此逐字段结论同时核对了标注 v29x3 的正文镜像与按官方类型逐项转写的社区头文件。官方链接保留用于人工复核。

| 编号 | 来源 | 版本/日期 | 用途与边界 |
|---|---|---|---|
| S1 | [EA 官方论坛：F1 23 UDP Specification](https://answers.ea.com/t5/General-Discussion/F1-23-UDP-Specification/td-p/12632888)（新论坛地址：[8390745](https://forums.ea.com/discussions/f1-23-en/f1-23-udp-specification/8390745)） | v29x3；2023-06（最后编辑 2023-06） | 官方规范入口、版本历史；本环境直接抓取返回 403。 |
| S2 | [官方附件：Data Output from F1 23 v29x3.docx](https://forums.ea.com/t5/s/tghpe58374/attachments/tghpe58374/f1-23-en/20144/1/Data%20Output%20from%20F1%2023%20v29x3.docx) | v29x3；文件名与官方帖子一致 | 官方原始规范文档；本环境未能直接解析该附件，保留链接供人工下载核对。 |
| S3 | [hotlaps/f1-game-udp-specs：2023 结构体头文件](https://github.com/hotlaps/f1-game-udp-specs/tree/main/2023) | 2023 文件提交于 2023-06-07；例如 `PacketSessionData.h` 提交 `8faba43`、`EventDataDetails.h` 提交 `ea8b6e4` | 官方结构的社区逐字段转写，用来核对字段顺序、类型和数组边界；仓库 README 指明 F1 23 来源为 S1。 |
| S4 | [raweceek-temeletry/f1-23-udp：README](https://github.com/raweceek-temeletry/f1-23-udp) | 标注“Data Output from F1 23 v29x3”；README 最新提交 `2b369d4`，2023-09-06 | 官方 v29x3 文档正文的社区镜像，包含包长、事件表和附录，用于核对 S1/S2 的正文。 |
| S5 | [MacManley/f1-24-udp：README](https://github.com/MacManley/f1-24-udp)（官方入口为 F1 24 UDP Specification） | F1 24 规范镜像；README 最新提交 `89df406`，2025-07-23 | **只用于核对 F1 23 与 F1 24 的差异**，不作为 F1 23 字段来源。 |
| S6 | [MacManley/f1-25-udp：README](https://github.com/MacManley/f1-25-udp)（官方入口为 EA SPORTS F1 25 UDP Specification） | F1 25（2025 packet version）规范镜像；README 最新提交 `6057707`，2026-07-06 | **只用于核对 F1 23 与 F1 25 的差异**，不作为 F1 23 字段来源。 |
| S7 | [EA 论坛 F1 23 讨论回帖（非规范）](https://answers.ea.com/t5/forums/forumtopicprintpage/board-id/f1-23-general-discussion-en/message-id/13371/print-single-message/false/page/1) | 2023 年帖子中的社区回帖 | 仅作为“冲刺赛与正赛均可能为 `m_sessionType=10`”的线索；不是规范性证据，也未由本仓库实抓验证。 |

结论以 S1、S2 的 v29x3 规范文本为目标，S3/S4 用来交叉核对；S5/S6 只用于差异段落和实现警告。对于“没有 SCAR/没有退赛原因/没有最终分类原因”这类否定结论，再用 F1 24、F1 25 的变更说明反向核对：F1 24 明确写“新增安全车事件详情和碰撞事件”，F1 25 明确写“新增退休原因和最终分类 result reason”。

## 2. 通用线格式与包头

### 2.1 字节序和打包

- 所有整数字段、`float`（32 位 IEEE-754）和最终分类中的 `double`（64 位 IEEE-754）均为**小端**。
- 结构体紧凑排列，**无对齐填充**；字段按声明顺序连续存放。
- 有符号整数（`int8`、`int16` 及最终分类中的有符号语义字段）按二进制补码解释。
- 下文“包内偏移”均从 UDP 数据报第 0 字节起算；数组元素的“相对偏移”从该元素起始字节起算。
- 读取浮点字段时，“保存原始位模式/检查非有限值”属于实现稳健性要求；协议本身没有为 NaN/Infinity 定义业务含义。

### 2.2 29 字节包头

每个 F1 23 包的固定头为 **29 字节**，布局如下：

| 偏移 | 长度 | 类型 | 协议字段 | F1 23 要求/语义 |
|---:|---:|---|---|---|
| 0 | 2 | `uint16` | `m_packetFormat` | **2023**。与年份一起识别 2023 包格式。 |
| 2 | 1 | `uint8` | `m_gameYear` | **23**（游戏年份的后两位）。 |
| 3 | 1 | `uint8` | `m_gameMajorVersion` | 游戏主版本，注释为 “X.00”；随游戏构建变化。 |
| 4 | 1 | `uint8` | `m_gameMinorVersion` | 游戏次版本，注释为 “1.XX”；随游戏构建变化。 |
| 5 | 1 | `uint8` | `m_packetVersion` | **1**；规范说明各包类型版本均从 1 开始，本文涉及的 F1 23 包均为版本 1。 |
| 6 | 1 | `uint8` | `m_packetId` | 包类型 ID，见 §2.3。 |
| 7 | 8 | `uint64` | `m_sessionUID` | 场次唯一标识；跨包识别同一会话。 |
| 15 | 4 | `float` | `m_sessionTime` | 场次时间戳（秒）。 |
| 19 | 4 | `uint32` | `m_frameIdentifier` | 该数据所在帧的标识；回放/闪回时可回退。 |
| 23 | 4 | `uint32` | `m_overallFrameIdentifier` | 整体帧标识；闪回后不倒退。 |
| 27 | 1 | `uint8` | `m_playerCarIndex` | 主车在 22 车数组中的索引。 |
| 28 | 1 | `uint8` | `m_secondaryPlayerCarIndex` | 分屏第二玩家索引；**255 表示无第二玩家**。 |

对 1.0.1 独立 Codec 的直接要求：

- 先验证包头至少 29 字节；识别 F1 23 时应同时要求 `m_packetFormat=2023` 和 `m_gameYear=23`。
- 六个目标包应要求 `m_packetVersion=1` 和**与规范完全相等的 UDP 总长度**；不要让 F1 24/F1 25 的格式、年份或长度进入 F1 23 解码路径。
- `m_gameMajorVersion`、`m_gameMinorVersion` 是运行时版本信息，不应把注释示例当成固定常量。
- `m_secondaryPlayerCarIndex=255` 是规范定义的“无第二玩家”，不是非法值；不能据此否定整包。
- `m_playerCarIndex` 用于索引每包中的 22 车数组。规范没有把“主车索引为 255 时如何选择数组”写成完整容错规则；若出现，应作为拒绝/未知处理策略单独验证，不要伪造车号。

### 2.3 包类型、F1 23 精确总长度与前身覆盖

下表长度来自 F1 23 规范，并与前身 `PACKET_SIZES_2023` 逐项核对一致。所有长度都包含 29 字节包头。

| ID | 包名 | F1 23 总长度 | 前身解析器覆盖情况 |
|---:|---|---:|---|
| 0 | Motion | 1349 | 只登记长度，无解析器 |
| 1 | Session | **644** | 解析玩家场次信息 |
| 2 | Lap Data | **1131** | 只按主车索引解析一辆车 |
| 3 | Event | **45** | 只对 7 种事件码解释详情，其余码只返回码 |
| 4 | Participants | 1306 | 解析活跃数和参赛者条目 |
| 5 | Car Setups | 1107 | 只解析主车设置 |
| 6 | Car Telemetry | **1352** | 只解析主车遥测 |
| 7 | Car Status | **1239** | 只解析主车状态 |
| 8 | Final Classification | **1020** | 只登记长度，**无解析器** |
| 9 | Lobby Info | 1218 | 只登记长度，无解析器 |
| 10 | Car Damage | 953 | 只解析主车损坏 |
| 11 | Session History | 1460 | 解析 22 车中的主车历史；100 圈和 8 段轮胎槽 |
| 12 | Tyre Sets | 231 | 解析主车 20 组轮胎 |
| 13 | Motion Ex | 217 | 只登记长度，无解析器 |

> 六个目标包的规范总长度：Session **644**、Lap Data **1131**、Event **45**、Car Telemetry **1352**、Car Status **1239**、Final Classification **1020**。这些数字与 F1 25 的 Session 753、Lap Data 1285、Final Classification 1042 等不同，不能混用。

## 3. F1 23 映射表和数组约定

### 3.1 场次类型 `m_sessionType`

| 值 | F1 23 v29x3 语义 |
|---:|---|
| 0 | Unknown |
| 1 | P1 |
| 2 | P2 |
| 3 | P3 |
| 4 | Short Practice（短练习） |
| 5 | Q1 |
| 6 | Q2 |
| 7 | Q3 |
| 8 | Short Qualifying（短排位） |
| 9 | One-Shot Qualifying（OSQ） |
| 10 | R（Race） |
| 11 | R2（Race 2） |
| 12 | R3（Race 3） |
| 13 | Time Trial |

**关键差异：**

- F1 23 v29x3 只定义到 13；没有把 14、15 定义为正赛，也没有把 10～14 定义成“冲刺排位”。
- 规范本身没有单独的 Sprint 类型值或“冲刺赛/正赛”布尔标志。R/R2/R3 是 Race 变体；F1 23 的 Sprint 如何落在这些值上没有规范字段可直接判定。S7 的社区回帖称 F1 23 中 Sprint 与 Main Race 的 `m_sessionType` 都为 10，且无法仅凭该字段区分；这只是未实抓的社区观察，不能代替协议。因此“冲刺赛与正赛的明确区分”在 F1 23 应标为 **`NotProvidedByGame`**；若产品仍根据总圈数、赛道和赛程比例猜测，只能标为 **`Unverified` 推断**，不能当成协议事实。
- 前身把 10～15 映射为 `race`（13 为 `timeTrial`），把 14、15 也当成正赛；这不是 F1 23 映射，疑似将后续年份的列表混入。
- 当前共享 `SessionTypeCatalog.Describe` 使用 10～14 为“冲刺排位”、15～17 为“正赛”、18 为“计时赛”；这同样不能直接用于 F1 23。独立 F1 23 Codec 必须使用 F1 23 自己的语义。

### 3.2 其他 Session 枚举

| 字段 | F1 23 取值 |
|---|---|
| `m_weather` | 0 Clear；1 Light Cloud；2 Overcast；3 Light Rain；4 Heavy Rain；5 Storm |
| `m_safetyCarStatus` | 0 No Safety Car；1 Full Safety Car；2 Virtual Safety Car；3 Formation Lap Safety Car |
| `m_formula` | 0 F1 Modern；1 F1 Classic；2 F2；3 F1 Generic；4 Beta；5 Supercars；6 Esports；7 F2 2021 |
| `m_sessionLength` | 0 None；2 Very Short；3 Short；4 Medium；5 Medium Long；6 Long；7 Full。**1 未定义，8 及以上未在 F1 23 定义。** |
| `m_ruleSet` | 0 Practice & Qualifying；1 Race；2 Time Trial；4 Time Attack；6 Checkpoint Challenge；8 Autocross；9 Drift；10 Average Speed Zone；11 Rival Duel。其余值不在此表。 |
| `m_trackId` | -1 为未知；已知赛道见 §3.3。 |

`m_sessionLength` 的官方文字是 Very Short/Short/Medium/Medium Long/Long/Full 等类别；规范没有把它们直接等同于“5 圈/25%/50%/100%”。当前共享 `SessionTypeCatalog.DescribeLength` 的“5 圈、25%、50%、100%”标签不能作为 F1 23 协议结论，应由产品另行确认，或至少标为 `Unverified`。

### 3.3 赛道 ID 表

F1 23 v29x3 附录只列 0～32。下表“官方赛道”按规范附录；“前身 key”是 `parser.js` 的 `TRACK_IDS`；“当前共享目录”是当前 `TrackNameCatalog` 的返回结果。

| ID | F1 23 官方赛道 | 前身 key | 当前共享目录 | 对照结论 |
|---:|---|---|---|---|
| 0 | Melbourne | australia | 墨尔本 | 一致 |
| 1 | Paul Ricard | france | 上海国际赛车场 | **当前目录错位** |
| 2 | Shanghai | china | 巴林国际赛道 | **当前目录错位** |
| 3 | Sakhir (Bahrain) | bahrain | 巴塞罗那-加泰罗尼亚 | **当前目录错位** |
| 4 | Catalunya | spain | 摩纳哥 | **当前目录错位** |
| 5 | Monaco | monaco | 蒙特利尔 | **当前目录错位** |
| 6 | Montreal | canada | 保罗·里卡德 | **当前目录错位** |
| 7 | Silverstone | silverstone | 银石 | 一致 |
| 8 | Hockenheim | germany | 霍根海姆 | 一致 |
| 9 | Hungaroring | hungary | 亨格罗宁 | 一致 |
| 10 | Spa | spa | 斯帕-弗朗科尔尚 | 一致 |
| 11 | Monza | monza | 蒙扎 | 一致 |
| 12 | Singapore | singapore | 新加坡滨海湾 | 一致 |
| 13 | Suzuka | japan | 铃鹿 | 一致 |
| 14 | Abu Dhabi | abudhabi | 亚斯码头 | 一致 |
| 15 | Texas | usa | 美洲赛道 | 一致 |
| 16 | Brazil | brazil | 因特拉戈斯 | 一致 |
| 17 | Austria | austria | 红牛环 | 一致 |
| 18 | Sochi | russia | 索契 | 一致 |
| 19 | Mexico | mexico | 墨西哥城 | 一致 |
| 20 | Baku (Azerbaijan) | azerbaijan | 巴库城市赛道 | 一致 |
| 21 | Sakhir Short | bahrain_short | 未识别 | 当前目录缺失 |
| 22 | Silverstone Short | silverstone_short | 未识别 | 当前目录缺失 |
| 23 | Texas Short | usa_short | 未识别 | 当前目录缺失 |
| 24 | Suzuka Short | japan_short | 未识别 | 当前目录缺失 |
| 25 | Hanoi | hanoi | 河内 | 一致 |
| 26 | Zandvoort | netherlands | 赞德沃特 | 一致 |
| 27 | Imola | imola | 伊莫拉 | 一致 |
| 28 | Portimão | portugal | 卢赛尔 | **当前目录错位** |
| 29 | Jeddah | saudi_arabia | 吉达滨海赛道 | 一致 |
| 30 | Miami | miami | 迈阿密 | 一致 |
| 31 | Las Vegas | las_vegas | 拉斯维加斯 | 一致 |
| 32 | Losail | qatar | 未识别 | 当前目录缺失 |

补充：

- 前身的 0～32 key 与 F1 23 附录的 33 个赛道在编号上对应；名称是内部短键，不是官方英文名。
- 前身额外定义的 **39、40、41**（`silverstone_reverse`、`austria_reverse`、`netherlands_reverse`）**不在 F1 23 附录**；这是不能带入 F1 23 的后续年份内容。当前共享目录也没有把它们作为 F1 23 支持项。
- 当前共享 `TrackNameCatalog` 实际更像是后续版本或其他目录的映射：ID 1～6 和 28 已明确错位，21～24 和 32 缺失。为 F1 23 独立 Codec 不能直接复用该目录，必须使用 F1 23 的 0～32 表；若需要支持后续年份的 39～41，应是另一个游戏分支。

### 3.4 轮胎配方码

F1 23 规范注释给出的 F1 Modern 值：

| `m_actualTyreCompound` | 实际配方 |
|---:|---|
| 16 | C5 |
| 17 | C4 |
| 18 | C3 |
| 19 | C2 |
| 20 | C1 |
| 21 | C0 |
| 7 | Inter（半雨） |
| 8 | Wet（全雨） |

| `m_visualTyreCompound` | 视觉配方 |
|---:|---|
| 16 | Soft |
| 17 | Medium |
| 18 | Hard |
| 7 | Inter |
| 8 | Wet |

其他 F1 23 注释中的非 F1 Modern 值：F1 Classic 实际 9=Dry、10=Wet；F2 实际 11=Super Soft、12=Soft、13=Medium、14=Hard、15=Wet。视觉 F2 另有 15=Wet（旧）、19=Super Soft、20=Soft、21=Medium、22=Hard 等。不要把这些值在没有 `m_formula`/上下文时误当成 F1 Modern C1～C5。

前身 `COMPOUNDS` 对 C5/C4/C3/C2/C1/C0 额外赋了 `soft`/`medium`/`hard` 角色，并把 `VISUAL_COMPOUNDS` 限定为 16、17、18、7、8。**F1 23 规范只给实际配方的 C 编号和视觉配方的 Soft/Medium/Hard/Inter/Wet，并未规定“C4 永远是 soft、C3 永远是 medium、C2/C1/C0 永远是 hard”这种固定角色。** 实际配方与当日软/中/硬角色的对应关系属于补充知识，未由该规范给出，不能作为协议字段。F1 23 没有 C6；C6 只出现在 F1 25 的变更说明中。

### 3.5 表面类型

F1 23 的表面类型：0 Tarmac、1 Rumble strip、2 Concrete、3 Rock、4 Gravel、5 Mud、6 Sand、7 Grass、8 Water、9 Cobblestone、10 Metal、11 Ridged。

## 4. 六个目标包的精确布局

> 说明：F1 23 的所有车数组容量都是 **22**，即使实际只有更少的活跃车辆也保留完整槽位；参赛人数由 Participants 的 `m_numActiveCars` 表示，车辆是否真正提供有效数据还要结合 Lap Data 的 `m_resultStatus` 判断。规范 FAQ 提醒：若结果状态为 Invalid/Inactive，则该车索引不应被当作有效车辆数据。

### 4.1 Session（ID 1）

**总长度 644 字节 = 29 字节头 + 615 字节负载。** 请求共享模型所需的大部分字段位于负载前部；后续的 `m_ruleSet`、`m_timeOfDay`、`m_sessionLength` 在 F1 23 中明显早于 F1 25，不能沿用 F1 25 的尾部偏移。

| 包内偏移 | 类型 | 规范字段 | 共享模型/备注 |
|---:|---|---|---|
| 0～28 | — | PacketHeader | 见 §2.2 |
| 29 | `uint8` | `m_weather` | `Weather` |
| 30 | `int8` | `m_trackTemperature` | `TrackTemperatureC`，摄氏度 |
| 31 | `int8` | `m_airTemperature` | `AirTemperatureC`，摄氏度 |
| 32 | `uint8` | `m_totalLaps` | `TotalLaps` |
| 33～34 | `uint16` | `m_trackLength` | `TrackLengthMetres`，米 |
| 35 | `uint8` | `m_sessionType` | `SessionType`，映射见 §3.1 |
| 36 | `int8` | `m_trackId` | `TrackId`；-1 未知 |
| 37 | `uint8` | `m_formula` | `Formula` |
| 38～39 | `uint16` | `m_sessionTimeLeft` | `SessionTimeLeftSeconds`，秒 |
| 40～41 | `uint16` | `m_sessionDuration` | `SessionDurationSeconds`，秒 |
| 42 | `uint8` | `m_pitSpeedLimit` | 公里/小时 |
| 43 | `uint8` | `m_gamePaused` | 仅网络游戏相关 |
| 44 | `uint8` | `m_isSpectating` | 是否观战 |
| 45 | `uint8` | `m_spectatorCarIndex` | 观战车辆索引 |
| 46 | `uint8` | `m_sliProNativeSupport` | SLI Pro 支持标志 |
| 47 | `uint8` | `m_numMarshalZones` | 后接 21 个槽位 |
| 48～152 | 数组 | `m_marshalZones[21]` | 每项 5 字节，见下 |
| 153 | `uint8` | `m_safetyCarStatus` | `SafetyCarStatus`；0/1/2/3 见 §3.2 |
| 154 | `uint8` | `m_networkGame` | 0 离线，1 在线 |
| 155 | `uint8` | `m_numWeatherForecastSamples` | 后接 56 个槽位 |
| 156～603 | 数组 | `m_weatherForecastSamples[56]` | 每项 8 字节，见下 |
| 604 | `uint8` | `m_forecastAccuracy` | 0 Perfect，1 Approximate |
| 605 | `uint8` | `m_aiDifficulty` | 0～110 |
| 606～609 | `uint32` | `m_seasonLinkIdentifier` | 赛季持久标识 |
| 610～613 | `uint32` | `m_weekendLinkIdentifier` | 周末持久标识 |
| 614～617 | `uint32` | `m_sessionLinkIdentifier` | 场次持久标识 |
| 618 | `uint8` | `m_pitStopWindowIdealLap` | 玩家当前策略的理想进站圈 |
| 619 | `uint8` | `m_pitStopWindowLatestLap` | 最晚进站圈 |
| 620 | `uint8` | `m_pitStopRejoinPosition` | 预计回到的位置 |
| 621 | `uint8` | `m_steeringAssist` | 0 关，1 开 |
| 622 | `uint8` | `m_brakingAssist` | 0 关，1 Low，2 Medium，3 High |
| 623 | `uint8` | `m_gearboxAssist` | 1 Manual，2 Manual & suggested gear，3 Auto |
| 624 | `uint8` | `m_pitAssist` | 0 关，1 开 |
| 625 | `uint8` | `m_pitReleaseAssist` | 0 关，1 开 |
| 626 | `uint8` | `m_ERSAssist` | 0 关，1 开 |
| 627 | `uint8` | `m_DRSAssist` | 0 关，1 开 |
| 628 | `uint8` | `m_dynamicRacingLine` | 0 Off，1 Corners only，2 Full |
| 629 | `uint8` | `m_dynamicRacingLineType` | 0 2D，1 3D |
| 630 | `uint8` | `m_gameMode` | 游戏模式 ID，见附录 |
| 631 | `uint8` | `m_ruleSet` | `RuleSetRaw`（F1 23 偏移是 631，不是 695） |
| 632～635 | `uint32` | `m_timeOfDay` | `TimeOfDayMinutes`，自午夜起分钟（不是 696） |
| 636 | `uint8` | `m_sessionLength` | `SessionLengthRaw`（不是 700） |
| 637 | `uint8` | `m_speedUnitsLeadPlayer` | 0 MPH，1 KPH |
| 638 | `uint8` | `m_temperatureUnitsLeadPlayer` | 0 Celsius，1 Fahrenheit |
| 639 | `uint8` | `m_speedUnitsSecondaryPlayer` | 0 MPH，1 KPH |
| 640 | `uint8` | `m_temperatureUnitsSecondaryPlayer` | 0 Celsius，1 Fahrenheit |
| 641 | `uint8` | `m_numSafetyCarPeriods` | 场次安全车次数 |
| 642 | `uint8` | `m_numVirtualSafetyCarPeriods` | VSC 次数 |
| 643 | `uint8` | `m_numRedFlagPeriods` | 红旗次数 |

**Session 内嵌数组布局：**

- 21 个 `MarshalZone` 从包内偏移 **48** 开始，步长 **5**：相对偏移 0～3 为 `m_zoneStart`（`float`，赛段起点占一圈比例 0～1），相对偏移 4 为 `m_zoneFlag`（`int8`：-1 invalid/unknown，0 none，1 green，2 blue，3 yellow）。共 105 字节，结束于 152。
- 56 个 `WeatherForecastSample` 从包内偏移 **156** 开始，步长 **8**，字段依次是：相对 +0 `m_sessionType`（`uint8`）、+1 `m_timeOffset`（`uint8`，分钟）、+2 `m_weather`（`uint8`）、+3 `m_trackTemperature`（`int8`）、+4 `m_trackTemperatureChange`（`int8`，0 up/1 down/2 no change）、+5 `m_airTemperature`（`int8`）、+6 `m_airTemperatureChange`（`int8`，0/1/2）、+7 `m_rainPercentage`（`uint8`，0～100）。共 448 字节，结束于 603。
- `m_numMarshalZones` 和 `m_numWeatherForecastSamples` 是计数；结构体数组容量分别为 21、56。计数大于容量或包长不为 644 都不能按有效 F1 23 Session 解码。
- Session 共 644 字节的推导：29 字节头 + 从 29 到 643 的连续负载总和正好 644；没有 F1 24/F1 25 才有的 `m_equalCarPerformance` 或额外尾部字段。**当前共享 `SessionPacketData.EqualCarPerformanceRaw` 在 F1 23 中没有对应字节，属于 `NotProvidedByGame`，不能从偏移 708 读取（F1 23 包在 643 已结束）。**

### 4.2 Lap Data（ID 2）

**总长度 1131 字节 = 29 字节头 + 22×50 字节的车辆数组 + 末尾 2 字节。**

- 车辆数组起始偏移 **29**；车辆 `i` 的基址是 `29 + i × 50`，`i=0..21`，最后一项结束于 1128。
- 包内偏移 1129 为 `m_timeTrialPBCarIdx`（`uint8`，个人最佳车辆索引，255 表示 invalid）；1130 为 `m_timeTrialRivalCarIdx`（`uint8`，255 表示 invalid）。
- 每个 `LapData` 元素 **50 字节**。下表相对偏移均相对该车基址。

| 相对偏移 | 类型 | 规范字段 | 共享模型/备注 |
|---:|---|---|---|
| +0～3 | `uint32` | `m_lastLapTimeInMS` | `LastLapTimeMs` |
| +4～7 | `uint32` | `m_currentLapTimeInMS` | `CurrentLapTimeMs` |
| +8～9 | `uint16` | `m_sector1TimeInMS` | `Sector1Ms` 的毫秒部分 |
| +10 | `uint8` | `m_sector1TimeMinutes` | `Sector1Ms` 的整分钟部分 |
| +11～12 | `uint16` | `m_sector2TimeInMS` | `Sector2Ms` 的毫秒部分 |
| +13 | `uint8` | `m_sector2TimeMinutes` | `Sector2Ms` 的整分钟部分 |
| +14～15 | `uint16` | `m_deltaToCarInFrontInMS` | F1 23 只有毫秒，无分钟部分 |
| +16～17 | `uint16` | `m_deltaToRaceLeaderInMS` | F1 23 只有毫秒，无分钟部分 |
| +18～21 | `float` | `m_lapDistance` | `LapDistanceMetres`，当前圈距离（米，可为负） |
| +22～25 | `float` | `m_totalDistance` | `TotalDistanceMetres`，总距离（米，可为负） |
| +26～29 | `float` | `m_safetyCarDelta` | 安全车差值（秒），非共享模型字段 |
| +30 | `uint8` | `m_carPosition` | `CarPosition`，名次 |
| +31 | `uint8` | `m_currentLapNum` | `CurrentLapNumber`，当前圈号 |
| +32 | `uint8` | `m_pitStatus` | `PitStatus`：0 none，1 pitting，2 in pit area |
| +33 | `uint8` | `m_numPitStops` | `NumberOfPitStops` |
| +34 | `uint8` | `m_sector` | 当前赛段：0 sector1，1 sector2，2 sector3 |
| +35 | `uint8` | `m_currentLapInvalid` | `CurrentLapInvalid`：0 valid，1 invalid |
| +36 | `uint8` | `m_penalties` | `PenaltiesSeconds`，累计待加罚秒数 |
| +37 | `uint8` | `m_totalWarnings` | 累计警告数 |
| +38 | `uint8` | `m_cornerCuttingWarnings` | 累计切弯警告数 |
| +39 | `uint8` | `m_numUnservedDriveThroughPens` | 未执行的通过维修区处罚数 |
| +40 | `uint8` | `m_numUnservedStopGoPens` | 未执行的停走处罚数 |
| +41 | `uint8` | `m_gridPosition` | `GridPosition`，发车格位置 |
| +42 | `uint8` | `m_driverStatus` | `DriverStatus`：0 garage，1 flying lap，2 in lap，3 out lap，4 on track |
| +43 | `uint8` | `m_resultStatus` | `ResultStatus`：0 invalid，1 inactive，2 active，3 finished，4 DNF，5 DSQ，6 not classified，7 retired |
| +44 | `uint8` | `m_pitLaneTimerActive` | 维修区计时是否激活，0/1 |
| +45～46 | `uint16` | `m_pitLaneTimeInLaneInMS` | 若激活，当前维修区通道时间（毫秒） |
| +47～48 | `uint16` | `m_pitStopTimerInMS` | 实际停站时间（毫秒） |
| +49 | `uint8` | `m_pitStopShouldServePen` | 本站是否应执行处罚 |

关键点：

- F1 23 的 `m_deltaToCarInFrontInMS` 和 `m_deltaToRaceLeaderInMS` 都是 **`uint16`，只有毫秒**；F1 24/F1 25 才在它们后面各加整分钟字段，才使每车变为 57 字节。
- 当前共享模型需要对 **22 辆车全部解码**（对手进站和逐圈状态依赖此数组），但当前 F1 25 Codec 的 `57` 步长、`+20/+24/+32/...` 偏移不能用于 F1 23；F1 23 必须用 `50` 步长和上表的 `+18/+22/+30/...` 偏移。
- `Sector1Ms`/`Sector2Ms` 可由“分钟部分 × 60000 + 毫秒部分”组合；规范只命名了毫秒部分和整分钟部分，**未规定缺失/未设置时用 0、255 还是 65535**，不能把当前 F1 25 共享实现中的 255/65535 判空规则直接当成 F1 23 协议。
- `m_pitStatus` 是状态值，不是“进入/离开维修区”事件；`m_numPitStops` 是计数。当前链路的 `PlayerPitEntry/PlayerPitExit` 或对手进站触发是状态跳变推断，不是协议事件，需另行实抓验证。

### 4.3 Event（ID 3）

**总长度 45 字节 = 29 字节头 + 4 字节事件码 + 12 字节 `m_eventDetails` 联合区。**

- 事件码位于包内偏移 **29～32**，是 4 个原始 ASCII 字节，**不是以 0 结尾的字符串**。
- `m_eventDetails` 位于包内偏移 **33～44**，按事件码解释；不同事件只使用其中前若干字节，其余字节没有独立语义，不能把它们当成默认字段。
- 事件发生时才发送，频率不是固定轮询。

F1 23 v29x3 Event String Codes 与载荷如下。载荷中的偏移均为**包内绝对偏移**。

| 码 | 事件 | F1 23 载荷（偏移/类型） | 共享模型/链路含义 |
|---|---|---|---|
| `SSTA` | Session Started | 无 | 场次开始信号；无载荷。 |
| `SEND` | Session Ended | 无 | **明确的场次结束信号**；无载荷。 |
| `FTLP` | Fastest Lap | +33 `vehicleIdx` `uint8`；+34～37 `lapTime` `float`（秒） | `VehicleIndex` + `Number`。 |
| `RTMT` | Retirement | +33 `vehicleIdx` `uint8` | 只有车辆索引，**没有原因码**。`VehicleIndex` 可填，`SecondaryValue` 无值。 |
| `DRSE` | DRS enabled | 无 | 赛会允许 DRS；无载荷。 |
| `DRSD` | DRS disabled | 无 | 赛会禁用 DRS；F1 23 无禁用原因字段。 |
| `TMPT` | Team mate in pits | +33 `vehicleIdx` `uint8` | 队友进站。 |
| `CHQF` | Chequered flag | 无 | 方格旗已挥动；**不等同于 SEND**，不能据此直接封存场次。 |
| `RCWN` | Race Winner | +33 `vehicleIdx` `uint8` | 宣布胜者。 |
| `PENA` | Penalty Issued | +33 `penaltyType` `uint8`；+34 `infringementType` `uint8`；+35 `vehicleIdx` `uint8`；+36 `otherVehicleIdx` `uint8`；+37 `time` `uint8`（秒）；+38 `lapNum` `uint8`；+39 `placesGained` `uint8` | 被罚车辆在 **+35**，不是 +33；`time` 是 `uint8` 秒，不是浮点。完整载荷超出当前共享泛化事件记录。 |
| `SPTP` | Speed Trap Triggered | +33 `vehicleIdx` `uint8`；+34～37 `speed` `float`（km/h）；+38 `isOverallFastestInSession` `uint8`；+39 `isDriverFastestInSession` `uint8`；+40 `fastestVehicleIdxInSession` `uint8`；+41～44 `fastestSpeedInSession` `float`（km/h） | 恰好占满 12 字节详情区。 |
| `STLG` | Start lights | +33 `numLights` `uint8` | 当前亮灯数。 |
| `LGOT` | Lights out | 无 | 发车灯灭。 |
| `DTSV` | Drive through served | +33 `vehicleIdx` `uint8` | 通过维修区处罚已执行。 |
| `SGSV` | Stop go served | +33 `vehicleIdx` `uint8` | 停走处罚已执行。 |
| `FLBK` | Flashback | +33～36 `flashbackFrameIdentifier` `uint32`；+37～40 `flashbackSessionTime` `float`（秒） | 闪回目标。 |
| `BUTN` | Button status | +33～36 `buttonStatus` `uint32`，位标志 | 按钮状态。 |
| `RDFL` | Red flag | **v29x3 未定义详情字段** | 只能可靠使用“发生了红旗”；不能把 +33 的任意字节解释为 reason。 |
| `OVTK` | Overtake | +33 `overtakingVehicleIdx` `uint8`；+34 `beingOvertakenVehicleIdx` `uint8` | 超车双方。 |

**F1 23 不存在的事件：**

- **没有 `SCAR`（Safety Car）事件码及 `safetyCarType`/`eventType` 载荷。** F1 23 的安全车/VSC 状态只能从 Session 的 `m_safetyCarStatus`（偏移 153）及三个周期计数（641～643）读取。`SCAR` 及 `eventType` 是 F1 24 才在规范变更说明中新增的内容，F1 25 延续；不能把 F1 25 的 `SCAR` 解析器或当前 `SessionAssembler.ApplyEvent` 的 `SCAR` 分支用于 F1 23。
- 没有 `COLL` 碰撞事件（F1 24 新增）。
- `RTMT` 的载荷只有 1 字节 `vehicleIdx`；F1 25 才新增第二字节 `reason`（0 invalid、1 retired、2 finished、3 terminal damage、……）。在 F1 23 中从 +34 读到原因会是越出该事件有效载荷的误读。
- `RDFL` 没有原因字节；F1 23 前身解析器把它当作 `reason` 读取，是前身实现问题，不是规范。

**当前链路特别需要注意：**

- 结束：`SEND` 的语义明确且无载荷。F1 23 的 Final Classification 也发送于比赛结束，但规范说频率为“Once at the end of a race”；把“收到 Final Classification”本身当作封存触发是当前 `SessionAssembler` 的集成策略，不是规范另行定义的第二条结束包，也没有声明它与 `SEND` 的固定先后/必达关系。UDP 还可能丢包，F1 23 不像 F1 24 那样每隔 5 秒重发最终分类。
- 安全车：读取 Session 状态，不要期待 `SCAR`；`m_safetyCarStatus=3` 是 Formation Lap Safety Car，不能擅自当成 0 no safety car。
- 退赛：收到 `RTMT` 时可从 +33 取得 `vehicleIdx`；没有原因。可在内部用“未提供”的表示，但不要伪造 0 是协议原因；0 在未来年份的 reason 枚举中可能另有含义。`m_resultStatus=7` 等状态字段可独立表明退赛结果，但不是 `RTMT` 的 reason 载荷。

### 4.4 Car Telemetry（ID 6）

**总长度 1352 字节 = 29 字节头 + 22×60 字节的车辆数组 + 末尾 3 字节。**

- 车辆 `i` 的基址是 `29 + i × 60`，`i=0..21`，最后一项结束于 1348。
- 末尾：偏移 1349 `m_mfdPanelIndex`（`uint8`，255 表示 MFD 关闭）、1350 `m_mfdPanelIndexSecondaryPlayer`（`uint8`）、1351 `m_suggestedGear`（`int8`，0 表示无建议挡位）。
- 每个 `CarTelemetryData` 元素 **60 字节**；下表相对偏移相对该车基址。

| 相对偏移 | 类型 | 规范字段 | 共享模型/备注 |
|---:|---|---|---|
| +0～1 | `uint16` | `m_speed` | `SpeedKph`，km/h |
| +2～5 | `float` | `m_throttle` | `Throttle`，0.0～1.0 |
| +6～9 | `float` | `m_steer` | `Steering`，-1.0 满左～+1.0 满右 |
| +10～13 | `float` | `m_brake` | `Brake`，0.0～1.0 |
| +14 | `uint8` | `m_clutch` | 0～100 |
| +15 | `int8` | `m_gear` | `Gear`，1～8、N=0、R=-1 |
| +16～17 | `uint16` | `m_engineRPM` | `EngineRpm` |
| +18 | `uint8` | `m_drs` | `Drs`，0 off，1 on |
| +19 | `uint8` | `m_revLightsPercent` | 转速灯百分比 |
| +20～21 | `uint16` | `m_revLightsBitValue` | 转速灯位图 |
| +22～29 | 4×`uint16` | `m_brakesTemperature[4]` | `BrakesTemperatureC`，摄氏度 |
| +30～33 | 4×`uint8` | `m_tyresSurfaceTemperature[4]` | `TyresSurfaceTemperatureC`，摄氏度 |
| +34～37 | 4×`uint8` | `m_tyresInnerTemperature[4]` | `TyresInnerTemperatureC`，摄氏度 |
| +38～39 | `uint16` | `m_engineTemperature` | `EngineTemperatureC`，摄氏度 |
| +40～55 | 4×`float` | `m_tyresPressure[4]` | `TyresPressurePsi`，PSI |
| +56～59 | 4×`uint8` | `m_surfaceType[4]` | `SurfaceTypes`，枚举见 §3.5 |

轮位数组顺序是规范 FAQ 明确规定的 **0=RL（左后）、1=RR（右后）、2=FL（左前）、3=FR（右前）**。不要把共享模型的四元数组按 FL/FR/RL/RR 解释；若 UI 需要别的顺序，应在显示层转换，不能在原始解码层隐式重排。

### 4.5 Car Status（ID 7）

**总长度 1239 字节 = 29 字节头 + 22×55 字节的车辆数组，无包尾附加字段。**

- 车辆 `i` 的基址是 `29 + i × 55`，`i=0..21`，最后一项结束于 1238。
- 每个 `CarStatusData` 元素 **55 字节**；下表相对偏移相对该车基址。

| 相对偏移 | 类型 | 规范字段 | 共享模型/备注 |
|---:|---|---|---|
| +0 | `uint8` | `m_tractionControl` | 0 off，1 medium，2 full |
| +1 | `uint8` | `m_antiLockBrakes` | 0 off，1 on |
| +2 | `uint8` | `m_fuelMix` | 0 lean，1 standard，2 rich，3 max |
| +3 | `uint8` | `m_frontBrakeBias` | 前制动偏置百分比 |
| +4 | `uint8` | `m_pitLimiterStatus` | 0 off，1 on |
| +5～8 | `float` | `m_fuelInTank` | `FuelInTankKg`，当前燃油质量 |
| +9～12 | `float` | `m_fuelCapacity` | `FuelCapacityKg`，燃油容量 |
| +13～16 | `float` | `m_fuelRemainingLaps` | `FuelRemainingLaps`，MFD 剩余圈数 |
| +17～18 | `uint16` | `m_maxRPM` | 最高转速 |
| +19～20 | `uint16` | `m_idleRPM` | 怠速转速 |
| +21 | `uint8` | `m_maxGears` | 最大挡数 |
| +22 | `uint8` | `m_drsAllowed` | `DrsAllowed`，0 not allowed，1 allowed |
| +23～24 | `uint16` | `m_drsActivationDistance` | 0 表示 DRS 不可用，非 0 表示将在 X 米内可用 |
| +25 | `uint8` | `m_actualTyreCompound` | `ActualTyreCompound`，原始配方码，见 §3.4 |
| +26 | `uint8` | `m_visualTyreCompound` | `VisualTyreCompound`，原始视觉配方码 |
| +27 | `uint8` | `m_tyresAgeLaps` | `TyresAgeLaps`，当前轮胎使用圈数 |
| +28 | `int8` | `m_vehicleFiaFlags` | `VehicleFiaFlags`：-1 invalid/unknown，0 none，1 green，2 blue，3 yellow |
| +29～32 | `float` | `m_enginePowerICE` | 内燃机功率（W） |
| +33～36 | `float` | `m_enginePowerMGUK` | MGU-K 功率（W） |
| +37～40 | `float` | `m_ersStoreEnergy` | `ErsStoreEnergyJoules`，ERS 储能（J） |
| +41 | `uint8` | `m_ersDeployMode` | `ErsDeployMode`：0 none，1 medium，2 hotlap，3 overtake |
| +42～45 | `float` | `m_ersHarvestedThisLapMGUK` | 本圈 MGU-K 回收（J） |
| +46～49 | `float` | `m_ersHarvestedThisLapMGUH` | 本圈 MGU-H 回收（J） |
| +50～53 | `float` | `m_ersDeployedThisLap` | 本圈部署（J） |
| +54 | `uint8` | `m_networkPaused` | `NetworkPaused`，网络暂停标志 |

关键点：

- `m_drsAllowed` 在 Car Status 的 +22；Car Telemetry 的 `m_drs` 在 +18，表示 DRS 当前是否开启（0/1）。两者不是同一状态。
- ERS 规范只给 Joules 能量和部署模式，没有“满电百分比”字段。前身用 `energy / 4,000,000 × 100%` 计算 `ersPercent` 是一个未由 F1 23 规范支持的假设（见 §7.3 的 `Unverified`）；当前共享模型只保留 `ErsStoreEnergyJoules` 与 `ErsDeployMode`，没有百分比字段。
- 在多人限制策略下，若某辆车由其他玩家驾驶且其 “Your Telemetry” 为 Restricted，规范明确把这些 Car Status 项置零：`m_fuelInTank`、`m_fuelCapacity`、`m_fuelMix`、`m_fuelRemainingLaps`、`m_frontBrakeBias`、`m_ersDeployMode`、`m_ersStoreEnergy`、`m_ersDeployedThisLap`、`m_ersHarvestedThisLapMGUK`、`m_ersHarvestedThisLapMGUH`、`m_enginePowerICE`、`m_enginePowerMGUK`。因此其他车的 0 不能当作真实为零；玩家自己的车始终可见。该限制也适用于 Car Damage 和 Tyre Sets 的其他车辆字段，但本链路主要使用 Lap Data 的逐车状态。

### 4.6 Final Classification（ID 8）

**总长度 1020 字节 = 29 字节头 + 1 字节车辆数 + 22×45 字节条目。**

- 包内偏移 **29**：`m_numCars`（`uint8`，分类中的车辆数）。
- 条目数组起始 **30**；条目 `i` 基址为 `30 + i × 45`，`i=0..21`，最后一项结束于 1019。
- 每个 `FinalClassificationData` 条目 **45 字节**；下表相对偏移相对条目基址。

| 相对偏移 | 类型 | 规范字段 | 共享模型/备注 |
|---:|---|---|---|
| +0 | `uint8` | `m_position` | `Position`，最终名次 |
| +1 | `uint8` | `m_numLaps` | `NumberOfLaps`，完成圈数 |
| +2 | `uint8` | `m_gridPosition` | `GridPosition`，发车格位置 |
| +3 | `uint8` | `m_points` | `Points` |
| +4 | `uint8` | `m_numPitStops` | `NumberOfPitStops` |
| +5 | `uint8` | `m_resultStatus` | `ResultStatus`，0～7 同 §4.2 |
| +6～9 | `uint32` | `m_bestLapTimeInMS` | `BestLapTimeMs`，毫秒 |
| +10～17 | `double` | `m_totalRaceTime` | 总比赛时间（秒，不含处罚），8 字节小端 IEEE-754 |
| +18 | `uint8` | `m_penaltiesTime` | 累计处罚秒数 |
| +19 | `uint8` | `m_numPenalties` | 处罚次数 |
| +20 | `uint8` | `m_numTyreStints` | 轮胎 stint 数（最大 8） |
| +21～28 | 8×`uint8` | `m_tyreStintsActual[8]` | 每段实际配方 |
| +29～36 | 8×`uint8` | `m_tyreStintsVisual[8]` | 每段视觉配方 |
| +37～44 | 8×`uint8` | `m_tyreStintsEndLaps[8]` | 每段结束圈 |

**F1 23 最终分类没有 `m_resultReason`。** 共享模型 `FinalClassificationEntry.ResultReason` 在 F1 23 中应视为 `NotProvidedByGame`；不要按 F1 25 把 +6 读成它，也不要把最佳圈移到 +7。F1 23/24 的条目是 45 字节、最佳圈在 +6；F1 25 才在结果状态与最佳圈之间插入 result reason，条目变 46 字节、包变 1042 字节。

## 5. 未设置值、哨兵与不能确认项

### 5.1 规范明确给出的特殊值

| 项目 | 规范含义 |
|---|---|
| `m_secondaryPlayerCarIndex` | 255 表示没有第二玩家。 |
| `m_trackId` | -1 表示未知。 |
| `m_sessionType` | 0 表示 unknown；F1 23 只定义到 13。 |
| `m_numActiveCars`（Participants，非共享模型） | 表示活跃车辆数；即使少于 22，固定数组仍有 22 个槽位。 |
| `m_resultStatus` 为 Invalid/Inactive | 该车索引不应按有效车辆数据使用；需要结合活跃数和结果状态判断。 |
| `m_timeTrialPBCarIdx` / `m_timeTrialRivalCarIdx` | 255 表示 invalid；它们位于 Lap Data 包尾，不进入共享 `LapData` 的 22 个条目。 |
| `m_driverId`（Participants） | 255 表示网络玩家；`m_platform` 255 表示 unknown；`m_teamId`（Lobby Info）255 表示尚未选队。 |
| `m_mfdPanelIndex` | 255 表示 MFD 关闭。 |
| `m_vehicleFiaFlags` | -1 表示 invalid/unknown，0 none，1 green，2 blue，3 yellow。 |
| `m_drsActivationDistance` | 0 表示 DRS 当前不可用，非 0 表示以米计的可用距离。 |
| `m_safetyCarStatus=3` | Formation Lap Safety Car；不是 0 no safety car。 |
| `m_lapDistance` / `m_totalDistance` | 规范明确允许在尚未过线时为负值。 |

### 5.2 不能从 F1 23 v29x3 直接确认的值

以下项目在 v29x3 的字段注释或正文中没有给出完整规则，不能凭 F1 25 共享 Codec 或前身假定“已知”：

| 项目 | 未确认内容 | 当前结论 |
|---|---|---|
| Lap Data 的 `m_lastLapTimeInMS`、`m_currentLapTimeInMS`、sector 分钟/毫秒、delta | 规范只说明单位和数据结构，没有说明 0、255、65535 哪些是“未设置/无效”哨兵。 | 不能把 F1 25 的 `minutes==255` 或 `ms==65535 -> null` 规则当作 F1 23 规范；对缺失圈的判定应为 `Unverified`，需实抓或额外明确资料。 |
| `m_sector1TimeMinutes`/`m_sector2TimeMinutes` 的组合 | 规范给出“毫秒部分”和“整分钟部分”，但没有写出完整的缺失值规范；直接以分钟×60000+毫秒组合是自然推导。 | 对正常值可做该算术换算；缺失值语义 `Unverified`。 |
| Session History 的 Sector 2 分钟字段重复命名 | 官方镜像/前身注释指出该字段仍被标为 `m_sector1TimeMinutes`（排版/命名瑕疵）；14 字节布局本身仍由类型序列确定。 | 属于文档命名瑕疵；不影响六个目标包的布局。 |
| `m_safetyCarStatus`、`SCAR` 的事件式推进 | F1 23 只给 Session 状态字段；没有 SCAR 事件，不能确认状态在某一圈/某一帧的切换时序。 | 安全车状态存在是 `SpecifiedByProtocol`；事件式 SCAR 在 F1 23 为 `NotProvidedByGame`；时序 `Unverified`。 |
| `RTMT` 原因、最终分类 `ResultReason` | F1 23 的 RTMT 只有 `vehicleIdx`，Final Classification 条目到 45 字节；均无原因字节。 | 原因/原因码为 `NotProvidedByGame`；不得读 F1 25 偏移。 |
| `m_equalCarPerformance` | F1 23 Session 到 643 结束，没有该字段；它是 F1 24 才增加的 Session 选项。 | 共享字段 `EqualCarPerformanceRaw` 在 F1 23 应为 `NotProvidedByGame`，无 F1 23 偏移。 |
| 实际配方的固定软/中/硬角色 | 规范给实际配方 C 编号和视觉 Soft/Medium/Hard；没有给出“所有赛道/所有周 C4 永远 soft”的固定角色表。 | 原始码是 `SpecifiedByProtocol`；角色推断 `Unverified`。 |
| ERS 百分比 | 仅给能量（J）和部署模式；没有 4,000,000 J 满电或百分比公式。 | 原始能量/模式 `SpecifiedByProtocol`；百分比计算 `Unverified`。 |
| 赛程类别的精确圈数/百分比 | 只给 None/Very Short/Short/Medium/Medium Long/Long/Full 文字类别。 | 原始 `m_sessionLength` 为 `SpecifiedByProtocol`；“5 圈/25%/50%/100%”映射 `Unverified`。 |
| Sprint 与 Main Race 的区分 | 规范没有 Sprint 专用类型码或标志；社区帖称两者都为 10。 | `NotProvidedByGame`；任何按圈数/赛程比例的推断只能是 `Unverified`。 |
| SEND、RTMT、CHQF 的重复与到达顺序 | 规范说明了事件语义，但 UDP 不保证必达；F1 23 Final Classification 频率为一次；没有规定 SEND 与最终分类的固定先后。 | 事件本身 `SpecifiedByProtocol`；重复去重、丢包恢复、最终分类是否到达以及“收到即封存”的集成策略 `Unverified`。 |
| 已列 19 个码之外的未知事件码 | 规范列出的事件码之外，未定义如何解释未知 4 字节码；详情联合区剩余字节也没有默认语义。 | 不应为未知码编造载荷；可原样保留/拒绝，需由实现策略决定。 |
| `m_playerCarIndex=255` 的数组选择 | 规范明确定义 `secondaryPlayerCarIndex=255` 无第二玩家，但对主车索引 255/观战场景的数组索引容错没有完整规则。 | 不能把 255 当作合法数组下标，也不能默默以 0 代替；应作为边界情况验证。 |

## 6. 前身 `parser.js` 只读对照

只读对象：`D:\Works\AIWorkspace\f1-engineer\server\telemetry\parser.js`。未运行 Node，未修改前身项目。该文件共 546 行；以下仅记录其观察到的布局、映射、行为和缺口。

### 6.1 前身实际做到的部分

- 声明 29 字节头、最大 22 车；`PACKET_SIZES_2023` 的 14 个长度与 F1 23 规范逐项一致（见 §2.3）。
- `parseHeader` 的字段顺序和偏移与 §2.2 一致：格式 u16@0、年份 u8@2、主/次版本 u8@3/4、包版本 u8@5、包 ID u8@6、会话 UID u64@7、会话时间 f32@15、帧 ID u32@19、整体帧 ID u32@23、主车索引 u8@27、第二玩家 u8@28。
- `parseSession` 按 F1 23 布局读取 21 个 marshal zone（跳过内容但保留数量）、56 个 8 字节天气预报槽、安全车状态@153、尾部的 `m_numSafetyCarPeriods`/VSC/红旗计数@641～643；其偏移与 F1 23 一致。
- `parseLapData` 使用 `29 + playerCarIndex × 50`，字段相对偏移 0～49 与 §4.2 一致；`m_sector1TimeMinutes`、`m_sector2TimeMinutes` 等宽字段也按 1 字节读取。
- `parseCarTelemetry` 使用 `29 + playerCarIndex × 60`，字段偏移和四轮数组与 §4.4 一致；`parseCarStatus` 使用 `29 + playerCarIndex × 55`，字段偏移与 §4.5 一致。
- 它确实把 `SEND` 等 4 字节码返回为 `{ code, details }`（没有专门分支时 details 为空对象），因此调用方可以仅凭码识别 SEND；不能把“没有 SEND 分支”误写成“看不到 SEND”。
- 它观察到了 F1 23 Session History 的 14 字节 lap/history 槽和 8 个 3 字节 stint 槽，并注意到规范复制粘贴造成的 sector2 分钟字段命名问题；这不是六个目标包的核心，但说明其部分结构来自 F1 23 文档。

### 6.2 前身的差异、错误假设和未覆盖项

| 项目 | 前身做法 | F1 23 v29x3 规范/当前需要 | 结论 |
|---|---|---|---|
| `SESSION_TYPES` | 0 unknown，1～4 practice，5～9 qualifying，10 race，11 race，12 race，13 timeTrial，14 race，15 race | F1 23 只有 0 unknown，1 P1，2 P2，3 P3，4 Short P，5～9 排位相关，10 R，11 R2，12 R3，13 Time Trial；没有 14/15。 | **映射错误/混入后续年份**。不能把 14/15 当 F1 23 正赛。 |
| Sprint 识别 | 10 统一为 `race`，无 Sprint 标记 | F1 23 无 Sprint 专用码/标志；社区报告 Sprint 和 Main 都可能为 10。 | 不能声称前身能明确区分 Sprint；应标 `NotProvidedByGame`，推断标 `Unverified`。 |
| `TRACK_IDS` | 0～32 与附录对应，另加 39/40/41 反向赛道 | F1 23 附录只列 0～32；39～41 非 F1 23 附录 | 0～32 的编号本身可用；39～41 是 F1 23 的额外/错误覆盖，不能带入 F1 23 支持声明。 |
| Session | 按 644 布局读取标量，跳过 105 字节 marshal zone，循环 56 个 forecast | 644，56 个 forecast，安全车状态@153 | 标量与数组步长基本正确；但前身只做玩家/展示导向键，不能作为规范替代。 |
| Lap Data | 只读 `playerCarIndex` 那 50 字节 | 包内有 22×50 全部车辆，并对所有车有 `PitStatus`、`NumPitStops`、名次等 | **未覆盖对手逐车数据**；当前共享链路需要 22 辆全解。 |
| Car Telemetry | 只读主车 60 字节 | 22×60 全数组 + 3 字节包尾 | 只覆盖主车；对当前共享模型主车字段布局正确，不能用于对手遥测。 |
| Car Status | 只读主车 55 字节 | 22×55 全数组 | 只覆盖主车；隐私限制下的对手零值语义也未体现。 |
| Final Classification | 只登记 1020 长度，`PARSERS` 没有 ID 8 分支 | 1020 = 29 + 1 + 22×45；条目内有 resultStatus、bestLap、double totalRaceTime 等 | **完全未覆盖**；当前链路若要最终排名/完赛封存，必须另写，不能从前身抄。 |
| Event 详情 | 明确解析 FTLP、PENA、SPTP、RCWN、RDFL、OVTK、STLG；其他码仅返回空 details | F1 23 列出 19 个码；RTMT 有 `vehicleIdx@33`；SEND 无载荷；RDFL 无定义载荷；无 SCAR | 部分覆盖。RTMT 的车辆索引未提取，SEND 可由码表面但无专用字段；RDFL 的 `reason=r.u8()` 是无规范依据的误读。 |
| Event 错误数据 | `RDFL` 读取 +33 为 `reason`；`RTMT` 被当作无详情 | F1 23 `RDFL` 未定义详情；`RTMT` 有 `vehicleIdx@33`，无原因 | 前身对红旗原因的读取是错误假设；RTMT 漏读车辆索引；两者都不能作为合规实现。 |
| 长度/版本校验 | 只按 `packetFormat` 找 adapter；不检查 `gameYear`、`packetVersion` 或精确总长度；Reader 只保证读取不越界 | 独立 Codec 应校验 2023/23/version 1 和完整长度，拒绝 F1 24/F1 25 布局 | **前身校验不足**；额外尾字节或错年份/错版本包不能因此变合法。 |
| 数组容量 | Session 的 marshal zone 跳过固定 105 字节，forecast 固定循环 56；不拒绝计数超容量 | 固定容量 21/56；超容量不是有效 F1 23 结构 | 前身缺少计数上限验证。 |
| 轮胎角色 | `COMPOUNDS` 给实际配方赋 `soft/medium/hard`；`VISUAL_COMPOUNDS` 只列 16/17/18/7/8 | 实际码是 C5…C0、Inter、Wet；视觉码有 Soft/Medium/Hard/Inter/Wet；实际配方的固定角色不在协议中 | 原始码表基本可用；固定角色映射是额外假设，需标 `Unverified`。 |
| ERS 百分比 | 以能量除以 4,000,000 得百分比并 clamp 0～100 | 规范只有 Joules 与 deploy mode，无百分比和 4 MJ 的约定 | 前身 `ersPercent` 不是规范字段；只能作为未经验证的后处理。 |
| 其他包 | 解析 Participants、Car Setups、Car Damage、Session History、Tyre Sets；Motion/Lobby/Final Classification/Motion Ex 未解析 | 仅其中部分进入当前共享模型 | 前身的包表可参考，但未覆盖 Final Classification 是当前链路的关键缺口。 |

### 6.3 前身对当前 `.NET` 共享模型的直接风险

1. **不能复制场次类型映射**：前身 10～15 的映射与 F1 23 不符；当前 `SessionTypeCatalog` 的 10～18 映射也不适用于 F1 23。
2. **不能复制赛道目录**：前身 39～41 不是 F1 23 附录；当前共享 `TrackNameCatalog` 还在 1～6、28 等位置错位并缺失 21～24、32。
3. **不能只解主车 Lap Data**：共享 `LapPacketData.Cars` 要 22 条，才能在当前装配器中检测对手进站；前身只返回主车。
4. **不能用前身红旗原因/后续年份事件**：F1 23 没有 `SCAR`，`RDFL` 无详情，`RTMT` 无 reason；前身和后继年份实现均不能代填。
5. **必须补 Final Classification 和结束边界**：前身只登记长度；F1 23 的最终分类是 1020 字节/45 字节条目，且只发一次；`SEND` 是明确的结束事件，收到最终分类是否/何时能安全封存属于当前链路的集成假设。
6. **不能沿用现有 F1 25 Codec 的 Session/Lap/Final 偏移**：它的 Session 尾部、Lap 57 步长和 Final 46 步长都是后续年份结构。

## 7. 实现摘要（供独立 F1 23 Codec 设计核对，不构成实现）

### 7.1 固定判别值与包结构常量

- 头长：**29**；最大车辆槽位：**22**。
- 识别：`m_packetFormat=2023`、`m_gameYear=23`、`m_packetVersion=1`。
- 六个目标包总长度：Session **644**、Lap Data **1131**、Event **45**、Car Telemetry **1352**、Car Status **1239**、Final Classification **1020**。
- 数组步长：Lap Data 每车 **50**；Car Telemetry 每车 **60**；Car Status 每车 **55**；Final Classification 每条目 **45**；Session MarshalZone 每项 **5**（21 项）；Session WeatherForecastSample 每项 **8**（56 项）。
- 包尾：Lap Data 2 字节（time trial 两个索引）；Car Telemetry 3 字节（两个 MFD 索引 + 建议挡）；Car Status 无包尾；Final Classification 的条目数组前有 1 字节 `m_numCars`。
- 事件详情固定区 12 字节（+33～+44）；不同码按各自载荷解释，剩余字节无语义。四字节码无 NUL，`SEND`/`CHQF`/`SSTA`/`RDFL` 等无载荷。

### 7.2 当前共享模型字段的 F1 23 偏移

> 下表的偏移为主车数组基址相对偏移或包内偏移；每辆车的基址按 §4 对应步长计算。`—` 表示 F1 23 没有该字段，不存在合法偏移。

| 共享记录 | 共享字段 | F1 23 位置 | 类型 | 说明 |
|---|---|---|---|---|
| `PacketHeader` | `PacketFormat` / `GameYear` / `GameMajorVersion` / `GameMinorVersion` / `PacketVersion` / `PacketId` | 0 / 2 / 3 / 4 / 5 / 6 | u16 / u8 / u8 / u8 / u8 / u8 | 2023 / 23 / 运行时版本信息 / 运行时版本信息 / 1 / ID |
| `PacketHeader` | `SessionUid` / `SessionTimeSeconds` / `FrameIdentifier` / `OverallFrameIdentifier` | 7 / 15 / 19 / 23 | u64 / f32 / u32 / u32 | 小端 |
| `PacketHeader` | `PlayerCarIndex` / `SecondaryPlayerCarIndex` | 27 / 28 | u8 / u8 | 第二玩家 255 表示无 |
| `SessionPacketData` | `Weather` | 29 | u8 | 当前天气 |
| `SessionPacketData` | `TrackTemperatureC` | 30 | i8 | 摄氏度 |
| `SessionPacketData` | `AirTemperatureC` | 31 | i8 | 摄氏度 |
| `SessionPacketData` | `TotalLaps` | 32 | u8 | 总圈 |
| `SessionPacketData` | `TrackLengthMetres` | 33 | u16 | 米 |
| `SessionPacketData` | `SessionType` | 35 | u8 | 见 §3.1；不能套 F1 25 映射 |
| `SessionPacketData` | `TrackId` | 36 | i8 | -1 未知；见 §3.3 |
| `SessionPacketData` | `Formula` | 37 | u8 | F1 23 取值见表 §3.2 |
| `SessionPacketData` | `SessionTimeLeftSeconds` / `SessionDurationSeconds` | 38 / 40 | u16 / u16 | 秒 |
| `SessionPacketData` | `SafetyCarStatus` | 153 | u8 | 0/1/2/3；不是 SCAR 事件 |
| `SessionPacketData` | `EqualCarPerformanceRaw` | — | — | **F1 23 不提供**，F1 24 起才新增；不能读 708 |
| `SessionPacketData` | `RuleSetRaw` | 631 | u8 | 不是 F1 25 的 695 |
| `SessionPacketData` | `TimeOfDayMinutes` | 632 | u32 | 不是 F1 25 的 696 |
| `SessionPacketData` | `SessionLengthRaw` | 636 | u8 | 不是 F1 25 的 700；映射见 §3.2 |
| `LapData`（每车） | `LastLapTimeMs` / `CurrentLapTimeMs` | +0 / +4 | u32 / u32 | 毫秒 |
| `LapData`（每车） | `Sector1Ms` | +8 的 u16 毫秒部分 + +10 的 u8 分钟部分 | — | 见 §5.2 缺失值未确认 |
| `LapData`（每车） | `Sector2Ms` | +11 的 u16 毫秒部分 + +13 的 u8 分钟部分 | — | 同上 |
| `LapData`（每车） | `LapDistanceMetres` / `TotalDistanceMetres` | +18 / +22 | f32 / f32 | 可为负 |
| `LapData`（每车） | `CarPosition` | +30 | u8 | 名次 |
| `LapData`（每车） | `CurrentLapNumber` | +31 | u8 | 当前圈号 |
| `LapData`（每车） | `PitStatus` | +32 | u8 | 0/1/2 |
| `LapData`（每车） | `NumberOfPitStops` | +33 | u8 | 停站次数 |
| `LapData`（每车） | `CurrentLapInvalid` | +35 | u8 | 0/1 |
| `LapData`（每车） | `PenaltiesSeconds` | +36 | u8 | 待加罚秒数 |
| `LapData`（每车） | `GridPosition` | +41 | u8 | 发车格 |
| `LapData`（每车） | `DriverStatus` | +42 | u8 | 0～4 |
| `LapData`（每车） | `ResultStatus` | +43 | u8 | 0～7 |
| `LapPacketData` | `PlayerCarIndex` | 包头 27 | u8 | 指向 `Cars` |
| `LapPacketData` | `Cars` | 29 起，22 项，步长 50 | 数组 | 必须全解 22 辆 |
| `CarTelemetryData`（主车） | `SpeedKph` / `Throttle` / `Steering` / `Brake` | +0 / +2 / +6 / +10 | u16 / f32 / f32 / f32 | 轮距/量程见 §4.4 |
| `CarTelemetryData`（主车） | `Gear` / `EngineRpm` / `Drs` | +15 / +16 / +18 | i8 / u16 / u8 | DRS 当前开关 |
| `CarTelemetryData`（主车） | `BrakesTemperatureC` | +22 起 4×u16 | 数组 | 顺序 RL、RR、FL、FR |
| `CarTelemetryData`（主车） | `TyresSurfaceTemperatureC` | +30 起 4×u8 | 数组 | 同上 |
| `CarTelemetryData`（主车） | `TyresInnerTemperatureC` | +34 起 4×u8 | 数组 | 同上 |
| `CarTelemetryData`（主车） | `EngineTemperatureC` | +38 | u16 | 摄氏度 |
| `CarTelemetryData`（主车） | `TyresPressurePsi` | +40 起 4×f32 | 数组 | PSI；顺序同上 |
| `CarTelemetryData`（主车） | `SurfaceTypes` | +56 起 4×u8 | 数组 | 0～11；顺序同上 |
| `CarStatusData`（主车） | `FuelInTankKg` / `FuelCapacityKg` / `FuelRemainingLaps` | +5 / +9 / +13 | f32 / f32 / f32 | 其他玩家受限时可能被置零 |
| `CarStatusData`（主车） | `DrsAllowed` | +22 | u8 | 0/1；不等于 Telemetry 的 DRS 已开 |
| `CarStatusData`（主车） | `ActualTyreCompound` / `VisualTyreCompound` / `TyresAgeLaps` | +25 / +26 / +27 | u8 / u8 / u8 | 原始码；不要套 F1 25 C6 |
| `CarStatusData`（主车） | `VehicleFiaFlags` | +28 | i8 | -1/0/1/2/3 |
| `CarStatusData`（主车） | `ErsStoreEnergyJoules` / `ErsDeployMode` | +37 / +41 | f32 / u8 | 只有 J 和模式，无百分比字段 |
| `CarStatusData`（主车） | `NetworkPaused` | +54 | u8 | 网络暂停标志 |
| `RaceEventData` | `Code` | 29～32 | 4×字节 | ASCII，无 NUL |
| `RaceEventData` | `VehicleIndex` / `SecondaryValue` / `Number` | 按码查 §4.3 | `byte?`/`byte?`/`float?` | 通用记录无法表示 PENA/SPTP 全部字段；RTMT 只有 VehicleIndex，原因无值 |
| `FinalClassificationEntry` | `Position` / `NumberOfLaps` / `GridPosition` / `Points` / `NumberOfPitStops` / `ResultStatus` | +0 / +1 / +2 / +3 / +4 / +5 | 6×u8 | 条目步长 45 |
| `FinalClassificationEntry` | `BestLapTimeMs` | +6 | u32 | 不是 F1 25 的 +7 |
| `FinalClassificationEntry` | `ResultReason` | — | — | **F1 23 不提供**，F1 25 才有 |
| `FinalClassificationData` | `NumberOfCars` | 29 | u8 | 后面固定 22 个槽，只有前 `NumberOfCars` 分类条目有效 |
| `FinalClassificationData` | `Entries` | 30 起，步长 45 | 数组 | 最多 22；总计 1020 字节 |

### 7.3 F1 23 能力声明建议

下表按当前 `.NET` 共享 `CapabilityEntry` 的字段语义拆分，枚举值只能使用 `SpecifiedByProtocol`、`NotProvidedByGame`、`Unverified`。**所有条目即使标为 `SpecifiedByProtocol` 也只表示协议有定义，不代表真实 F1 23 抓包已验证。**

| 能力字段（按当前语义拆分后） | F1 23 建议声明 | 依据/备注 |
|---|---|---|
| 场次、赛道、当前/总圈、比赛状态 | `SpecifiedByProtocol` | Session 的场次/赛道/圈数和 Lap Data 的圈号、结果状态；没有独立“已结束”布尔字段，结束由事件/最终分类判定。 |
| 当前与预报天气、气温/赛道温度 | `SpecifiedByProtocol` | Session 当前字段与 56 个 8 字节 WeatherForecastSample 均在 F1 23 规范中；当前共享记录只保留当前天气/气温/赛道温度，若能力声明声称输出完整预报数组，需另核对模型是否实际承载。 |
| 玩家圈速、名次、无效圈、进站状态 | `SpecifiedByProtocol` | Lap Data 主车条目全部有定义；进站原始 `PitStatus` 有定义，但“进入/离开”事件是推断。 |
| 速度、油门、刹车、挡位、轮胎温度/压力 | `SpecifiedByProtocol` | Car Telemetry 22×60 数组；转向、RPM、DRS、表面类型亦在结构内。 |
| 燃油、轮胎配方/年龄、ERS、DRS 允许状态 | `SpecifiedByProtocol` | Car Status 提供燃油、原始配方码/年龄、ERS 能量/模式和 `DrsAllowed`；只应声称协议字段，不应声称 ERS 百分比。 |
| 对手逐圈状态与进站 | `SpecifiedByProtocol` | Lap Data 固定 22 槽包含全部车辆；结合 `m_numActiveCars` 与 `m_resultStatus` 判断有效数据。Car Status/Telemetry 的对手数据受多人 “Your Telemetry” 限制，Lap Data 的逐圈/进站字段仍有定义。 |
| 安全车/虚拟安全车 | `SpecifiedByProtocol` | Session `m_safetyCarStatus@153` 与周期计数；**F1 23 无 SCAR 事件**，能力说明中不能写“Session 状态与 SCAR 事件”作为 F1 23 依据。 |
| 最终排名与完赛信号 | `SpecifiedByProtocol` | Final Classification（1020）与 SEND（45，无载荷）；收到最终分类即封存是集成策略，另见 `Unverified`。 |
| 冲刺赛与正赛的明确区分 | `NotProvidedByGame` | F1 23 没有 Sprint 专用类型/标志；10 同时可能承载 Sprint/Main，不能把后续年份 15～17 的 Race 变体映射套到 F1 23。 |
| 参与者展示名 | `SpecifiedByProtocol` | Participants 每项 58 字节，`m_name[48]` 从每项基址 +7 开始，UTF-8、NUL 终止、超长以省略号截断；在线 `m_showOnlineNames`/“Show online ID”语义和实际匿名化表现未实抓。 |
| 车队官方徽标/素材 | `NotProvidedByGame` | 协议提供数字 `m_teamId`（Participants 每项 +3）和字符串名，不提供官方徽标/图片素材；若“车队标识”指数字 ID，则该字段本身是 `SpecifiedByProtocol`，但需明确区分。 |
| 基于总圈数/赛程比例猜测 Sprint 或 Main | `Unverified` | 非协议事实；不能声明为明确识别。 |
| 实际配方的固定软/中/硬角色 | `Unverified` | 规范给实际 C 号码和视觉配方，不给长期固定角色表。 |
| ERS 满电百分比（例如除以 4,000,000 J） | `Unverified` | 规范只有 Joules 和模式；百分比与 4 MJ 约定未在 F1 23 规范出现。 |
| 赛程类别到“5 圈/25%/50%/100%”等精确标签 | `Unverified` | 规范只给 Very Short/Short/Medium/Medium Long/Long/Full 类别。 |
| 收到 Final Classification 即封存场次 | `Unverified` | 规范仅说明其发送于比赛结束且 F1 23 频率为一次；未定义与 SEND 的先后、是否必达或重发；F1 24 才改为每 5 秒重发。 |
| Lap Data 圈速/扇区的 0/255/65535 缺失哨兵 | `Unverified` | 规范没有给出这些值的缺失语义。 |
| RTMT 原因码、最终分类 ResultReason | `NotProvidedByGame` | 两者均无 F1 23 字段；F1 25 才新增。 |
| SCAR 安全车事件及其 safetyCarType/eventType | `NotProvidedByGame` | F1 24 才新增；F1 23 只能读 Session 状态。 |

建议的 `ProtocolSource` 元数据为：标题指向“Data Output from F1 23 v29x3（EA 官方规范，社区镜像核对）”，URL 使用 S1/S2 或一个明确的镜像 URL，`RetrievedOn="2026-12-30"`，`VerifiedByRealCapture=false`。不要因为使用了镜像就把 `VerifiedByRealCapture` 设为真。

### 7.4 F1 23 与 F1 24/F1 25 的关键差异

下表 F1 24/F1 25 内容来自 S5/S6 的规范镜像和变更说明，仅用于隔离年份；不得用来补 F1 23 的任何字段。

| 项目 | F1 23（2023） | F1 24（2024） | F1 25（2025） | 对 F1 23 实现的约束 |
|---|---|---|---|---|
| 包头格式/年份 | 29 字节；format 2023，year 23 | 29 字节；format 2024，year 24 | 29 字节；format 2025，year 25 | 头偏移可共用，但格式/年份必须按 F1 23 校验。 |
| Session 总长度 | **644**；forecast 56 | **753**；forecast 64，并增加模拟/规则选项、weekend structure 等 | **753**；forecast 64，延续后续字段 | 不可复用 F1 25 Session 的 753 长度和尾部字段；F1 23 的 `RuleSet@631`、`TimeOfDay@632`、`SessionLength@636` 必须按 644 布局。 |
| Session 的 `m_equalCarPerformance` 等后续选项 | 不存在 | 从 2024 起新增（Session 尾部仿真/规则选项之一） | 存在 | 共享 `EqualCarPerformanceRaw` 对 F1 23 为 `NotProvidedByGame`；不能读 708。 |
| Lap Data 总长度/每车步长 | **1131 / 50** | **1285 / 57**；在 delta 后增加分钟部分，并增加 speed trap 字段 | **1285 / 57** | F1 23 只能使用 50 步长和本表偏移；不能用共享 F1 25 Codec 的 57 步长。 |
| Event 的总长度 | **45** | 45 | 45 | 长度相同，但载荷语义不同，不能按长度判定兼容。 |
| Safety Car 事件 | **没有 SCAR**；只有 Session 状态/计数 | 新增 `SCAR`，载荷为 `safetyCarType`（u8，0～3）与 `eventType`（u8，0 Deployed/1 Returning/2 Returned/3 Resume Race） | 延续 `SCAR` | F1 23 不得解析或等待 SCAR；当前 `SessionAssembler` 的 SCAR 分支不是 F1 23 依据。 |
| Collision 事件 | 无 `COLL` | 新增 `COLL`，两个车辆索引 | 延续 | F1 23 不得读 COLL 载荷。 |
| RTMT 载荷 | 仅 `vehicleIdx`（u8） | 仅 `vehicleIdx`（u8） | 增加 `reason`（u8）：0 invalid、1 retired、2 finished、3 terminal damage、4 inactive、5 not enough laps、6 black flagged、7 red flagged、8 mechanical failure、9 session skipped、10 session simulated | F1 23 没有原因字节；`ReasonCode` 不能读取 F1 25 的 +34。 |
| Final Classification 总长度/条目 | **1020 / 45**；最佳圈 +6；一次 | **1020 / 45**；改为比赛结果画面每 5 秒重发以防漏包 | **1042 / 46**；新增 `resultReason` 于 +6，最佳圈移到 +7；每 5 秒重发 | F1 23 不得使用 46 步长、1042 长度或 resultReason；也不能指望 F1 24 的重发机制。 |
| Car Telemetry | 1352，22×60，3 字节包尾 | 1352，22×60，3 字节包尾 | 1352，22×60，3 字节包尾 | 布局/长度在这三年保持一致，但仍应作为 F1 23 独立分支校验。 |
| Car Status | 1239，22×55，无包尾 | 1239，22×55，无包尾 | 1239，22×55，无包尾；变更说明称补充 C6 文档 | F1 23 无 C6；ERS/燃油/配方字段的偏移可对照，但隐私限制和业务语义仍按 F1 23。 |
| Session Type 表 | 0～13；10 R、11 R2、12 R3、13 Time Trial；无 Sprint 专用码 | 扩展为 0～18；含 Sprint Shootout、Race、Race 2、Race 3、Time Trial | 0～18；同一套扩展类型 | 当前共享 `SessionTypeCatalog`/前身 14/15 正赛映射不能用于 F1 23；F1 23 必须用 0～13 表。 |
| Track ID 表 | 附录只列 0～32 | 仍以 0～32 为主（镜像表） | 增加 39 Silverstone Reverse、40 Austria Reverse、41 Zandvoort Reverse 等 | 39～41 不是 F1 23；前身额外映射应删除于 F1 23 分支。 |
| 当前共享最终分类字段 | 没有 `ResultReason`，最佳圈 +6 | 没有 `ResultReason`，最佳圈 +6 | 有 `ResultReason`，最佳圈 +7 | 共享 `FinalClassificationEntry` 的 `ResultReason` 在 F1 23 必须标 `NotProvidedByGame`；不要用 F1 25 的偏移填充。 |

### 7.5 实现与验收边界

- 实现时应有独立的 F1 23 长度、步长、偏移、枚举和事件分支；不能因为 Car Telemetry/Car Status 恰好与 F1 25 长度相同就共用未按年份分派的解码逻辑。
- 对坏包至少核对：少于 29 字节、格式不是 2023、年份不是 23、包版本不是 1、六个包长度不等于规范值、未知包 ID、数组计数超过 21/56、非有限浮点、主车索引不能安全索引 22 车数组等。具体错误分类属于实现设计，本文只给出协议边界。
- `SEND` 是明确的结束事件；`CHQF` 不是结束事件；Final Classification 的到达可以作为当前装配器的结束候选，但必须在能力说明和验收记录中明确“这是集成策略，规范未规定 F1 23 的到达/重发/与 SEND 顺序”，并标为未实抓验证。
- 安全车/VSC：从 Session `m_safetyCarStatus` 和周期计数读取，不能等待 F1 23 不存在的 SCAR；对 `3` 要保留原义。
- 退赛：RTMT 的车辆索引来自 +33；原因不可用，建议共享层以“未提供/未知”表示，而不是伪造 F1 25 reason 0。实际重复 RTMT、晚到、缺包行为未验证。
- 圈速/进站：保留规范原始字段；缺失哨兵、`PitStatus` 跳变去抖、进站事件序列和最终分类封存都要在后续实抓记录中验证，不能借本文或前身代码直接标为已验证。

## 8. 结语

F1 23 v29x3 的六个目标包在结构上足够支持当前共享模型的大部分字段，但 **F1 23 不是 F1 24/F1 25 的子集**：Session 尾部偏移、Lap Data 步长/偏移、Final Classification 条目大小，以及 SCAR/RTMT 语义均有关键差异。前身的包头、六包长度、主车 Session/Lap/Telemetry/Status 偏移大体符合 F1 23，但场次映射、反向赛道、事件载荷、22 车全量、最终分类和校验规则存在不能直接继承的问题。本文只确认规范与源码对照关系；任何真实 F1 23 抓包、真实比赛中的冲刺/正赛识别、安全车/退赛/结束到达行为仍未验证。
