# D0-02 影响面与 ADR：1.1.0 领域边界、旧读取点与后续接入

- 任务与门禁：D0-02（G0 范围冻结与基线盘点），对应 G0-02。
- 对应 ADR：[ADR-0002：1.1.0 领域边界与门禁边界](../../adr/0002-110-domain-and-gate-boundaries.md)。
- 依赖基线：[D0-01 基线清单](D0-01-baseline.md)（并行产出，供交叉评审；本文的代码定位以本次自行核对为准，最终基线口径以用户确认的 G0 包为准）。
- 依据：1.1.0 PRD（第二版）第 2、3、4.2–4.9、5、6、7.2–7.7 章及附录 C；第二版开发计划与分册总则、G0、G1–G6 任务表。
- 方法：只读核对当前 `PitWall · F1/` 工作树并逐项定位源码、测试和现有验证文档；**未构建、未运行测试、未调用 AI**，本记录不替代 D0-04 的实际测试基线。
- 说明：下文行号均指本次核对时的工作树；测试路径清单用于定位受影响用例，不表示这些用例当前通过。

## 1. 结论摘要

1. 旧 11 项不是单个枚举：它是 `GameCatalog.Baseline` 广播给三款游戏的共享目录，并被服务端校验、存储数量检查、测试快照、内嵌历史、手动复制和前端硬编码共同依赖。G4 必须按服务端单一目录逐层替换，不能只改前端或只加新枚举。
2. 当前赛道能力分成三种互不等同的事实：引擎的 5 条未核对 F1 25 `TrackProfile`、Web 各页重复写死的 6 个赛道名称、遥测层三套原始赛道 ID 映射。F1 23／24 的原始映射还包含短布局和 26 条主赛道之外的历史名称，G3 不得用产品目录反向改写它们。
3. 自动首推目前没有专用服务、契约、端点、应用级状态或页面入口。现有聊天端点只要进入就会写对话轮次，策略提案会写提案和决策；这些写入路径和调校保存路径都不能作为自动首推的落点。
4. G1 必须先按 1.0.1 实际能力完成七页壳层、旧地址和全局聊天；但当前 `DashboardPage` 的实际内容与计划文字中“曲线、手动轮胎／燃油、立即重规划”等提法并不完全对应，应作为基线差异交评审，不能用 G1 顺手补做未完成功能。
5. F1 23 已解码 CarTelemetry／CarStatus 的不少字段，但共享实时快照只消费了其中轮胎配方、年龄和燃油；CarTelemetry 未进入快照，Car Damage 包当前直接被 Codec 拒绝。车辆面板所需的数据模型、契约、SignalR 内容和页面承载全部属于 G2 预留。

## 2. (a) 旧 11 项 `SetupParameter`／`Baseline` 及读取点

### 2.1 权威定义与 Core

| 位置 | 当前事实 | 受影响面 / 后续动作 |
|---|---|---|
| `src/PitWall.Engine/GameCatalog.cs:5-18` | `SetupParameter` 恰为 11 项：前翼、尾翼、油门／收油差速、前后防倾杆、前后离地高度、刹车偏置、前后轮胎压。 | G4 目录必须替换旧枚举式真值；旧键只作旧数据识别，不能继续作为新 F1 23 的正式字段集。 |
| `src/PitWall.Engine/GameCatalog.cs:42-59` | 单一 `Baseline` 11 条，经 `All` 包装为三款游戏共用；版本为 `<game>-setup-baseline/1`，`VerifiedByGameUi=false`。 | 这正是 ADR 决策 2 要拆掉的共享基线；G4 D4-02 建游戏专属版本化目录。 |
| `src/PitWall.Core/` | 未发现 `SetupParameter`、`GameCatalog`、`SetupVersion` 读取点；Core 只提供 `AiModelConfig` 等其它域。`TelemetrySupportCatalog.IsBaselineException`（`src/PitWall.Core/TelemetrySupportCatalog.cs:19,64,157,165`）是游戏支持状态的基线例外，与调校 `Baseline` 无关。 | 不得把“Core 无读取”当作无需兼容；Core 的 `GameTitle`（`src/PitWall.Contracts/Enums.cs:3`）继续是所有游戏归属键。 |

### 2.2 Engine

| 位置／符号 | 当前读取方式 | 影响 |
|---|---|---|
| `src/PitWall.Engine/SetupEngine.cs:26-39,86-114` `SetupInput`／`Generate` | 锁定值和当前值均以 `SetupParameter` 字典传入；当前值要求覆盖目录全部参数，逐项检查最小／最大和步进。 | 21 项、四轮独立胎压和合法档位不能靠旧“范围和步进”推导；G4 D4-03 改模型适配，旧系数不得改名复用。 |
| `src/PitWall.Engine/SetupEngine.cs:128-204,238,291-317` | 按当前目录生成建议、置信区间、来源文本；设置 `CatalogVersion`；校准样本只匹配相同目录／模型版本。 | 新目录版本要贯穿建议来源和校准筛选；旧目录测试不能误纳入新目录校准。 |
| `src/PitWall.Engine/SetupEngine.cs:206-225` | 分析文本明确写着“未包含前后倾角、束角、悬挂弹簧或四轮独立胎压”。 | G4 不能继续把旧模型说成已覆盖新目录；D4-03 需重做适配并同步说明，G5 算法手推另行建立。 |
| `src/PitWall.Engine/SetupEngine.cs:320-349` | `Fingerprint` 把 `SetupParameter` 当前值、锁定值、症状、目标、赛道等拼成输入指纹。 | 指纹结构和目录版本必须随新目录变化，旧指纹不能当作新方案等价依据。 |
| `src/PitWall.Engine/SetupModelEngine.cs:5-23,89-103,154-200` | `SetupModelInput`／结果都用枚举字典；`Effects` 和 `SymptomBiases` 逐项列出旧 11 项的影响。 | 这些是旧模型系数与症状方向，G4 只能按新目录适配或明确未覆盖，不能把旧系数直接贴到新字段。 |
| `src/PitWall.Engine/SetupModelEngine.cs:373-413,540-546,677-686` | 平衡／牵引／天气偏置、制动和胎压锚点、干湿种子值都读取旧字段。 | 新目录的胎压四轮、载油量和悬挂字段需重新设计输入与规则；G4 D4-03、G5 D5-01 分别负责手动模型和自动算法。 |
| `src/PitWall.Engine/GameCatalog.cs:65-71,73-84` `TrackProfile`／`TrackCatalog` | 只有 5 条 F1 25 条目，以赛道显示名为键且均未核对。 | 不是产品赛道目录；G3 另建按游戏／版本化的 26 条 F1 23 目录，保留它是独立受影响域，见第 3 节。 |

### 2.3 Contracts

| 位置 | 当前事实 | 影响 |
|---|---|---|
| `src/PitWall.Contracts/SetupContracts.cs:32-50` `GenerateSetupRequest` | 锁定值和当前值以 `Dictionary<string, decimal>` 传参；游戏、赛道、目标、当前值、症状在请求中。 | 新目录需稳定键与版本／游戏校验；G4 D4-02／D4-05 增补契约，G4 D4-06 改界面。 |
| `src/PitWall.Contracts/SetupContracts.cs:52-63` `SetupSuggestionDto` | 只有参数、名称、值、低／高、置信、锁定、原本值、理由、取舍、来源；无分组、单位、精度、合法离散档位、方向、核对状态。 | 现有 DTO 不足以承载完整 21 项目录；G4 必须由目录派生契约，而非继续让前端猜显示。 |
| `src/PitWall.Contracts/SetupContracts.cs:65-84` `SetupVersionDto` | 保存 `CatalogVersion` 和建议列表；建议仍以旧参数键标识。 | G4 D4-07 要改总览、调教库、历史、计划就绪、AI 事实等读取点；旧版本要能按旧目录只读展示。 |
| `src/PitWall.Contracts/SetupContracts.cs:146-173` `SetupTestSetupSnapshotDto`／`SetupTestRecordDto` | 测试记录用 `Dictionary<string, decimal>` 固化当时值，带目录／模型版本和 schema。 | 旧测试记录可读，但不能被当作完整新目录；G4 D4-04 处理 schema／迁移与只读兼容。 |
| `src/PitWall.Contracts/PreparationContracts.cs:4-41` | 就绪方案只存调校版本 ID、链 ID、版本号，不存字段值；引用用途依赖目录版本语义。 | G4 D4-05 要保持就绪检查、最新版本与条件一致规则，不因新字段改变策略或历史业务。 |
| `src/PitWall.Contracts/HistoryContracts.cs:58-74` | 历史内嵌 `SessionEmbeddedSnapshotDto.Setup` 直接嵌入完整 `SetupVersionDto`。 | G4 D4-04／D4-07 要能让新旧内嵌快照按各自目录读取，不能重算旧快照或覆盖其原值。 |

### 2.4 Storage 与 Server

| 位置／符号 | 当前读取／写入 | 影响与相关门禁 |
|---|---|---|
| `src/PitWall.Storage/SetupStore.cs:15-28` `Save` | 以 `GameCatalog.For(version.Game)` 检查建议数量和参数成员，不符合即拒绝；使用原始字段写版本文件。 | 新目录必须让服务端保存校验同源；G4 D4-04／D4-05。 |
| `src/PitWall.Storage/SetupStore.cs:59-86,151-159` `List`／`ValidateStored` | 读取每个 `SetupVersion` 后再次按当前 `GameCatalog` 数量校验，损坏则隔离。 | 旧目录文件在新版本下可能数量不同；G4 必须设计旧目录识别，不能把旧文件当损坏丢弃或静默升级。 |
| `src/PitWall.Storage/SetupStore.cs:99-110` `CopyToNewSetup` | 保留源方案全部建议、值、理由、目录版本和指纹，仅换 ID／链与版本号。 | 与 PRD 要求的“旧方案复制只带入同义且合法字段、汇总胎压不自动拆分”不同；G4 D4-04 要改复制规则且保留来源。 |
| `src/PitWall.Storage/SetupTestRecordStore.cs:91-117` `Validate` | 只检查版本／目录非空、值数量大于零、枚举和基本数值范围，不逐字段按目录校验。 | G4 D4-04 要保证新测试快照按新目录保存；旧记录保持可读，不重算。 |
| `src/PitWall.Storage/PreparedPlanStore.cs:60` | 只检查 `SetupVersionId` 非空等引用完整性，不读取 11 项值。 | 这是按 ID 的引用链路；G4 不能让就绪逻辑绕过新目录与版本身份。 |
| `src/PitWall.Storage/DataDirectoryLayout.cs:12-18` | 调校方案、测试、备战、对话和汇报记录各有本机目录，均不进入浏览器存储。 | G4/G5 只新增必要数据，不改用户已知位置或改为浏览器存储。 |
| `src/PitWall.Server/Endpoints/SetupEndpoints.cs:158-230,277,293-316` | 请求先按枚举解析锁定／当前项，再按 `GameCatalog.For` 校验数量和范围，最后调用 `SetupEngine.Generate`；当前值解析失败给出明确 400。 | G4 D4-05 必须由目录驱动完整校验（含合法档位、四轮、错目录／错游戏），不能只在前端拦截或静默截断。 |
| `src/PitWall.Server/Endpoints/SetupEndpoints.cs:23-43,79-155,318-349` | 保存／复制／删除写入 `SetupStore`；删除检查就绪方案引用；DTO 把建议参数转成字符串键。 | G4 要保留追加版本、引用保护和主机权限；新建议 DTO 需携带目录元数据或由目录统一解析。 |
| `src/PitWall.Server/Endpoints/SetupTestEndpoints.cs:44-55,130-150` | 创建测试时以服务端版本建议值建 `values` 字典并固化目录／模型版本；请求本身不校验逐项调校值。 | G4 D4-05/D4-06 要让测试、校准和展示认新目录；旧测试不伪造 21 项。 |
| `src/PitWall.Server/Endpoints/PreparationEndpoints.cs:72-167` | 读取调校版本链、检查最新版本并比较游戏、赛道、干湿、赛制、圈数、同性能和性能引用。 | G4 D4-05／D4-07 要保证新目录不破坏原就绪含义；不要把新目录校验塞进策略规则。 |
| `src/PitWall.Server/History/SessionSnapshotService.cs:53-63,110-122` | 关闭场次时读取并内嵌当前调校版本 DTO；旧场次不可内嵌时写真实说明。 | G4 D4-04／D4-07 要保留“关闭时固化、后续编辑／删除不改变”的语义；不能重写旧内嵌副本。 |
| `src/PitWall.Server/History/SessionReviewService.cs:230` | 赛后事实只读取内嵌调校的版本号等摘要，不读取 11 项具体值。 | G4 若扩展 AI 事实引用，需要新增/适配读取与测试；当前不能声称已有完整调校值事实。 |
| `src/PitWall.Server/Endpoints/AiEndpoints.cs:258-318` | 当前聊天事实包只有连接、场次摘要、页面和策略试算事实，没有调校建议值。 | “AI 事实引用旧 11 项”在当前代码中不是既有读写点；G4 AC-SET-07 若要满足“AI 事实引用认新目录”，必须明确新接入并写证据，不能改旧聊天规则。 |

### 2.5 Web、测试与文档

| 位置 | 当前事实／读取点 | 影响 |
|---|---|---|
| `src/PitWall.Web/src/api/contracts.ts:180-240` | `GenerateSetupRequest` 用字符串字典；`SetupSuggestionDto`／`SetupVersionDto` 与旧契约同形。 | G1 只能搬现有类型；G4 D4-02 从目录派生新契约，G4 D4-06 改页面。 |
| `src/PitWall.Web/src/api/contracts.ts:309-321` | 测试快照前端类型以 `values: Record<string, number>` 表达。 | 仍不能区分旧汇总胎压与四轮独立胎压；G4 D4-07 适配。 |
| `src/PitWall.Web/src/api/client.ts:194-215` | 调教生成、保存、历史、复制、删除端点固定按当前接口传递。 | G4 D4-05 改前后端契约；G1 不改行为与路径语义。 |
| `src/PitWall.Web/src/pages/SetupWorkbench.tsx:21-34` | 另一份旧 11 项清单 `lockParameters`，同时用于当前值网格和锁定下拉；还有 6 条硬编码赛道。 | G4 D4-06 必须改为目录驱动；G1 D1-04 只能搬此现状，不能提前扩 21 项。 |
| `src/PitWall.Web/src/pages/SetupWorkbench.tsx:80-120,150-151` | 默认 `F1_25`、默认巴林；所有查询与请求固定 `F1_25`；测试记录也按 `F1_25`。 | 是当前真实行为；G1 不能顺手改成多游戏，否则破坏“G1 只搬现有行为”。G4 D4-06 再按当前游戏驱动。 |
| `src/PitWall.Web/src/pages/SetupWorkbench.tsx:420-447` | 当前值表单和提示明确写“11 项完整填写后才会比较变化”。 | G4 D4-06 要改为完整新目录/四轮展示；G1 需保留此真实文案，不能假装已是 21 项。 |
| `src/PitWall.Web/src/pages/SetupWorkbench.tsx:520-644` | 预览、指标、症状诊断和建议表直接遍历/读取 `suggestions` 与 `parameter`。 | 建议 DTO 变更会影响结果区、模型分析与敏感性/诊断；G4 D4-07 同步适配。 |
| `src/PitWall.Web/src/pages/SetupWorkbench.tsx:665-835` | 测试记录显示固化快照、目录版本、模型版本，提供创建/删除。 | G4 D4-07 要兼容旧测试展示并显示新字段，不能丢删除确认与权限。 |
| `src/PitWall.Web/src/pages/GaragePanels.tsx:166-245,280-289` | 调教库固定 `F1_25` 和 6 条赛道，按链取最新版本并展示 `catalogVersion`，复制/删除。 | G1 中这是车库功能；G3 要同步赛道选择，G4 要兼容旧目录并改复制规则；删除保护不变。 |
| `src/PitWall.Web/src/pages/HistoryPage.tsx:376-396` | 复盘直接遍历内嵌 `snapshot.setup.suggestions` 展示旧 11 项的值、锁定和引擎原本值。 | G4 D4-07 必须让旧快照按旧目录读、新快照按新目录读；不能丢掉 A/C 中已有历史展示。 |
| `src/PitWall.Web/src/pages/ReadinessPanel.tsx:45-50,96-116` | 就绪检查读取调校保存状态、版本号、赛道与干湿；不读取具体 11 项值。 | 若新目录改变保存状态或版本身份，G4 D4-07 要防止就绪误判；原校验顺序与阻断语义保留。 |
| `src/PitWall.Web/src/state/preparationStore.ts:5-17` | 只保留调校就绪元数据（赛道、干湿、保存版本、性能引用等），不保存 11 项值。 | G4 可沿用此承载，不要把建议值复制进全局表单状态。 |
| `tests/PitWall.Engine.Tests/SetupEngineTests.cs:25-69,259-272` | 以 `GameCatalog.For(F1_25).Parameters` 和 11 项 `SetupParameter` 字典断言生成、锁定、越界和当前值。 | G4 D4-08 要新增档位／四轮／游戏隔离，同时保留旧回归；旧用例需能明确覆盖旧目录还是迁到新测试。 |
| `tests/PitWall.Telemetry.Tests/SetupStoreTests.cs:82-91` 与 `SetupTestRecordStoreTests.cs:20-30,88-100` | 夹具构造 11 项字典和 `f1_25-setup-baseline/1`（`SetupTestRecordStoreTests.cs:24,93,98` 断言快照键与目录版本），测试保存、隔离和快照。 | G4 D4-04/D4-08 需补旧文件读取、新 schema、四轮与复制；旧夹具不能静默删除。 |
| `tests/PitWall.Server.Tests/S3SetupApiTests.cs:11-56,70-83`、`S3SetupLibraryApiTests.cs:13-53`、`S3SetupTestRecordsApiTests.cs:17-39,241-242` | API 断言旧键 `FrontWing`、范围 51、未知键 `Tyres`、复制保留值、测试快照值。 | G4 D4-05/D4-07/D4-08 必须让新契约错误码、四轮键和旧复制规则均有覆盖，不能只放宽断言。 |
| `tests/PitWall.Server.Tests/PreparationPlanApiTests.cs`、`HistorySnapshotApiTests.cs`、`HistoryDeletionApiTests.cs` | 通过保存调校版本构造就绪／内嵌／删除引用场景，不直接断言全部 11 项值。 | 版本链、就绪引用、内嵌不可变和删除保护需继续回归；G4/G6 不能因目录变更丢引用。 |
| `src/PitWall.Web/src/test/fakes.ts:441-455`、`S3Panels.test.tsx`、`SetupModelAndTests.test.tsx:31,79`、`SetupLibraryPanel.test.tsx:26-40`、`HistoryPage.test.tsx:97-111`、`ReadinessPanel.test.tsx` | 假 API 和页面断言固定旧 11 项键、`f1_25-setup-baseline/1`、旧请求当前值、赛道和目录文案，覆盖生成、锁定、分析、测试、库、历史内嵌与就绪。 | G4 D4-08 的 Web 回归要保留这些行为，同时新增 21 项/四轮/旧数据/游戏隔离；G1 现有测试是功能对等基线。 |
| `tests/e2e/specs/s1-shell.spec.ts:163-194,639-735,1086-1128` | 真实浏览器验证调教生成、锁定前翼、保存版本、调教库复制/删除、11 项当前值与测试记录。 | G1 迁移后旧地址与流程仍须可达；G4 需扩展真实 UI／数据断言，不能以组件测试替代。 |
| `docs/verification/S3-partial.md:18-24,36-46`、`docs/verification/S4-partial.md:88-97,172-176`、`docs/verification/AC-traceability.md:60`、根 `README.md:42,47` | 历史证据明确写“仅现有 11 项目录”“未吸收 20 项参数／四轮胎压”“复制保留原建议”“关闭时内嵌调校副本”。 | 这些是 1.0.1 历史证据，G4 不得覆盖或改写成 21 项成果；G4/G6 新证据写新记录并说明差异。 |

## 3. (b) `TrackProfile` 与 F1 23／24／25 遥测赛道映射

### 3.1 当前赛道数据与读取点

| 位置 | 当前事实 | 边界／影响 |
|---|---|---|
| `src/PitWall.Engine/GameCatalog.cs:65-71,73-84` | `TrackProfile(Game, TrackName, LengthMetres, PitLaneLossSeconds, Source, IsProfileVerified)`；`Known` 只有 5 条 `F1_25` 条目，来源写“版本化目录基线，未完成全量游戏核对”，均 `false`；`Find(string trackName)` 仅按显示名查，不按游戏查。 | 这是当前“产品／工程赛道资料”的雏形，不是遥测映射。G3 D3-01 要建游戏专属、版本化的产品目录；不能用同名显示键跨游戏混用，也不能把未核对值升级为已核对。 |
| `src/PitWall.Engine/SetupEngine.cs:130-140` | 调校引擎按 `TrackCatalog.Find(input.TrackName)` 是否存在决定适用性说明和置信度（无资料 0.78、有资料 0.92）。 | 属于调校结果读取点。G3 加 26 条 F1 23 资料会直接改变此行为；必须按 PRD 4.3.2／4.2 处理“模型值/事实/来源”，不得顺手改调校评分或置信度规则。 |
| `src/PitWall.Engine/StrategyEngine.cs:197,329` | 策略引擎同样以 `TrackCatalog.Find` 判断是否补充“使用通用基线”的缺失说明。 | G3 不得借目录扩展改变策略生成规则；若 26 条进入后影响策略说明，需在 D3-04 明确既有直接依赖并验证原策略行为。 |
| `src/PitWall.Web/src/pages/SetupWorkbench.tsx:21,80,325-330` | 调教页硬编码 6 个赛道名（含“未收录测试赛道”），默认巴林；无搜索、无来源显示。 | G1 只搬现有选择；G3 D3-05 再扩 F1 23 的 26 条、搜索、附加标记、来源和共享选择。 |
| `src/PitWall.Web/src/pages/StrategyWorkbench.tsx:10,64,211-216` | 计划页另有一份 6 条硬编码赛道列表，固定 `F1_25`。 | G3 D3-04/D3-05 要统一跨页选择并隔离游戏；G1 不改计划规则。 |
| `src/PitWall.Web/src/pages/GaragePanels.tsx:173,240-246`、`StrategyLibraryPanel.tsx:11-18,49-52` | 调教库／策略库各有硬编码列表；调教库固定 `F1_25`。 | G1 原样承载；G3 要同步赛道；旧记录保留原游戏／赛道名。 |
| `src/PitWall.Web/src/pages/ReadinessPanel.tsx:45-46,85-94` | 就绪检查默认巴林，比较调教与策略的赛道／干湿；当前 `TrackProfile` 不参与。 | G3 共享赛道变更后要保证就绪检查仍按同一当前条件，不把旧游戏赛道带入新游戏。 |

### 3.2 遥测原始映射（必须保持各自职责）

| 游戏／位置 | 当前原始映射 | 边界 |
|---|---|---|
| F1 23：`src/PitWall.Telemetry/F123Codec.cs:354-395` `F123GameSemantics.Tracks`／`ResolveTrack` | 独立 1.0.1 Codec 的私有字典，ID 0–32；包含墨尔本、保罗·里卡德、上海、巴林等，也包含萨基尔／银石／美洲／铃鹿短赛道以及河内、赞德沃特、伊莫拉、波尔蒂芒、吉达、迈阿密、拉斯维加斯、卢赛尔。未知返回“未识别赛道”。 | 26 条主赛道产品目录只能提供选择，不能删除／重排这些原始 ID；短布局和不属于 26 条的名称仍可能来自协议，G3 不能用产品选择器的 26 条把它强行改名或合并。 |
| F1 24：`src/PitWall.Telemetry/F124Codec.cs:364-408` `F124GameSemantics.Tracks`／`ResolveTrack` | 自己的 0–32 字典与 `ResolveTrack`，不回落 F1 25 表；代码注释明确按游戏解释。 | F1 24 仍为本地方案；G3 不得加 F1 24 实时支持，也不得改其映射。 |
| F1 25：`src/PitWall.Telemetry/GameSemantics.cs:51-66` `F125GameSemantics.ResolveTrack`；`src/PitWall.Telemetry/SessionAssembler.cs:658-694` `TrackNameCatalog` | F1 25 语义委托既有 `TrackNameCatalog`；该共享目录含 ID 0–20、25–31（不列 21–24 短布局）。 | 保留 1.0.0 既有语义，不以新增 F1 23 目录重写 `TrackNameCatalog` 或改变 F1 25 显示。 |
| 统一入口：`src/PitWall.Telemetry/GameSemantics.cs:30-49` `GameSemanticsCatalog`；`src/PitWall.Telemetry/SessionAssembler.cs:274-288,353-376` | 按场次游戏取语义；会话创建／更新时用 `semantics.ResolveTrack` 写 `TrackName`。 | 遥测到产品目录若需关联，只能显式加有证据的映射；产品选择、搜索、模型输入和来源状态不能反向决定 UDP 解码。 |

### 3.3 现有证据与 G3 测试影响

- `tests/PitWall.Telemetry.Tests/F123CodecTests.cs:34-42` 断言 F1 23 原始语义含 ID 1 保罗·里卡德、ID 2 上海和未知 ID；`F124CodecTests.cs:39-40`、`F125CodecTests.cs:143-144` 各自断言原始 ID。G3 必须新增 26 条产品目录覆盖、游戏隔离、搜索和来源，同时保持这些遥测语义测试不回归。
- F1 23／24 的原始表含短布局和 26 条之外条目，这是 G3 “AC-TRK-04 不存在短／反向布局产品项”与“原始遥测仍正确识别”之间的关键边界。
- 当前没有发现针对 `TrackCatalog` 的独立测试；G3 D3-07 要把 26 条唯一性、附加标记、共享选择和旧记录保留纳入测试，不能只靠前端列表截图。

## 4. (c) AI 配置、可用状态、聊天、提案、对话与未来独立首推

### 4.1 当前配置与可用状态

| 位置 | 当前事实 | 对自动首推的意义 |
|---|---|---|
| `src/PitWall.Core/AiConfiguration.cs:3-18,20-57` | `AiModelMode` 为 Unconnected／Local／External；`AiModelConfig` 有 schema、模式、地址、模型、超时、修订号；校验地址、密钥以外的必填项。 | 复用配置是允许的；不能新增供应商、模式、密钥或设置。 |
| `src/PitWall.Ai/AiStorage.cs:106-168` | 配置写 `data/设置/ai.json`；密钥使用当前 Windows 用户 DPAPI 保存到 `ai-secret.dpapi`。 | 自动首推不得改写配置或密钥，不得把密钥带到浏览器或记录中。 |
| `src/PitWall.Ai/EngineerAi.cs:130-168` `AiConfigService.GetStatus` | `Unconfigured` 对应未连接；配置已存且密钥可读为 `Available`；密钥不可读为 `Unavailable`。**当前状态不是实时联网或模型可用性探测**。 | G5 触发按现有“可用”状态判断，不新增连接探测；需在 D5-03 处理既有状态语义与实际调用失败/超时的回退。 |
| `src/PitWall.Ai/EngineerAi.cs:215-244` `TestConnectionAsync`／`CompleteAsync` | 连接测试和单次补全可由配置服务执行，底层调用具备超时／错误分类。 | D5-02 可按计划复用配置、状态和底层调用；不能让自动首推调用聊天服务的降级文本生成并顺手落对话。 |
| `src/PitWall.Contracts/AiContracts.cs:3-28` | 公开状态只暴露 mode／model／state，主机状态多地址、超时、修订、是否有关键信息等；更新请求包含 API key。 | 新首推端点若需要模型标识，只返回结果所需最小标识；不能把主机配置接口扩大给远端。 |

### 4.2 聊天、提案与对话存储（现有写入路径）

| 位置／路径 | 当前写入行为 | 自动首推不得复用的原因 |
|---|---|---|
| `src/PitWall.Server/Endpoints/AiEndpoints.cs:127-255` `POST /api/v1/ai/chat` | 每次聊天构造事实包、调用 `EngineerAiService`，随后 `conversations.AddTurn(...)`（217-231）；结构化试算还可能 `proposals.Create(...)`（185-208）和 `conversations.AddDecision(...)`（232-241）。 | 它会新增对话轮次、改变用户聊天记录；自动首推要求不新增消息、不改聊天状态。 |
| `src/PitWall.Ai/EngineerAi.cs:312-364` `EngineerAiService.AskWithFallbackAsync` | 按聊天问题构建消息，AI 不可用或校验失败返回内置事实摘要；失败会尝试一次。 | 这是聊天答复与内置摘要规则；自动首推需要 21 项专用校验、算法回退与上下文去重，不能调用这条聊天链。 |
| `src/PitWall.Ai/EngineerAi.cs:366-419` `AskForProposalAsync` | 在聊天中生成策略调整提案，并限制为策略字段。 | 不是调校首推；策略提案的 21 项格式／字段不能照搬，也不能以此触发策略版本。 |
| `src/PitWall.Server/Ai/ProposalService.cs:30-76,118-199,201-260` | 创建、采用、忽略、过期都写 `ProposalStore`；采用还会调用 `StrategyStore.Save` 追加策略版本并写对话决策。 | 自动首推不是提案，不得写提案库、策略版本或决策记录。 |
| `src/PitWall.Storage/AiRecordStores.cs:7-95` `ProposalStore.Save` | 写 `data/对话和汇报记录/提案/{id}.json`。 | 不得作为自动首推结果载体；草案不能混入提案记录。 |
| `src/PitWall.Storage/AiRecordStores.cs:102-303` `AiConversationStore.AddTurn`／`AddDecision` | 按月份写对话 JSON；新增轮次会更新对话标题／时间，决策会追加决策。 | 不得调用；自动首推不得改对话列表、轮次、决策和摘要。 |
| `src/PitWall.Storage/DataDirectoryLayout.cs:18` | 对话与提案共用“对话和汇报记录”根目录。 | 存储边界要能证明自动首推未写该目录下对话／提案子目录。 |

### 4.3 客户端、既有入口与未来接入点

| 位置 | 当前事实 | 影响／不得做的事 |
|---|---|---|
| `src/PitWall.Web/src/ui/EngineerPanel.tsx:258-295,332-369,470-481,524-553,821-833` | 聊天面板单实例挂在 AppShell；消息、会话 ID、草稿、请求状态和提案卡片是面板内状态；AI 可用性来自 `/api/v1/ai/status`；无 AI 时隐藏聊天输入并显示降级说明。 | G1 D1-08/D1-12 要确认唯一实例与状态归属并验证切页连续；当前状态已随单实例面板存活，但不能依赖偶然挂载。自动首推不能读写这些状态。 |
| `src/PitWall.Web/src/state/uiStore.ts:12-31` | 只有 `engineerCollapsed`、未使用的移动端开合字段、`trialBase`；没有首推状态。 | G1 的全局聊天与 G5 的首推应在状态归属上分开；不能把首推塞进 `engineerCollapsed` 或复用聊天 store。 |
| `src/PitWall.Web/src/pages/SettingsPage.tsx:187-252` | 主机 AI 配置表单、测试连接、密钥不回显、外部发送说明。 | G1 保留原配置；G5 D5-07 更新自动首推说明和最小上下文披露，不能新增权限开关。 |
| `src/PitWall.Web/src/pages/RecordsPage.tsx:195-227,302-310` | 对话与提案记录仅主机可读；远端只显示不可读提示；列表来自对话／提案存储。 | 自动首推结果不得出现在这里，也不得改变主机／远端可见范围。 |
| `src/PitWall.Web/src/api/client.ts:314-369`、`queries.ts:461-583` | 已有 `ai/status`、聊天、采用／忽略、对话／提案读取的客户端与查询缓存。 | 自动首推应走 G5 D5-03 新端点及独立状态；不得只在前端缓存中伪造“已完成”或复用聊天 mutation。 |
| G5 接入点（当前不存在） | 计划 D5-02 专用 AI 结构化首推适配器、D5-03 自动首推编排器／端点、D5-05 前端承载、D5-06 聊天独立性验收、D5-07 隐私披露。 | 只有一个实际处于 F1 23 调教页、当前无可用调校数据的上下文才可触发；不得从总览、赛道、计划、实时或全局聊天框调用。 |

### 4.4 不得复用的写入路径清单

1. **聊天／提案写入**：`POST /api/v1/ai/chat`、`ProposalService.Create/Adopt/Ignore`、`ProposalStore.Save`、`AiConversationStore.AddTurn/AddDecision`。不得因自动首推产生对话轮次、提案、决策或策略版本。
2. **调校用户数据写入**：`POST /api/v1/setups`、复制／删除调校端点、`SetupStore.Save`／`CopyToNewSetup`／`DeleteVersion`、手动“保存版本”按钮。自动首推只能生成独立推荐草案，不能落成用户方案或当前值。
3. **测试／就绪写入**：`POST /api/v1/setup-tests`、`SetupTestRecordStore.Save`、`POST /api/v1/preparation/ready`、`PreparedPlanStore`。自动生成不是实际测试，也不能自动把方案标为就绪。
4. **AI 配置写入**：配置保存／密钥保存／清除、连接测试。自动首推不得新增或修改供应商、地址、密钥、超时或权限。
5. **聊天前端状态**：`useUiStore.engineerCollapsed`、`EngineerPanel` 的消息／草稿／会话、`trialBase`。自动首推不得以打开、关闭、补发消息或替换草稿的方式显示结果。

### 4.5 现有证据与 G5 专项

- Server：`tests/PitWall.Server.Tests/S5AiTests.cs:15-112,160-289`（配置、密钥、公开状态、聊天降级）；`S5AiTrialProposalTests.cs:15-232,270-371,379-487,599-690`（试算不写、提案显式采用、过期／拒绝、远端权限）。这些证明的是现有聊天／策略提案，不是调校首推。
- Storage／Web：`tests/PitWall.Telemetry.Tests/AiRecordStoreTests.cs:9-133`；`src/PitWall.Web/src/test/AiPanels.test.tsx`、`AiTrialProposalPanel.test.tsx`、`RecordsPage.test.tsx`；E2E `s1-shell.spec.ts:282-438,500-535` 覆盖真实 AI 降级、试算提案、采用写入对话与记录页权限。
- G5 D5-04／D5-06 必须在自动首推前后断言对话／提案文件未变化，且聊天框开合、草稿、滚动、进行中请求不变；仅看界面没有新消息不足以证明未写入。
- 当前 AI 系统提示／规则文本 `AiEndpoints.cs:269-273` 仍写“所有数值由内置算法计算，AI 只解释给定事实”；`SettingsPage.tsx:194` 也写“AI 只做解释、问答和待确认提案”。G5 上线自动首推后这些说法不再准确，须按 D5-07 更新；G1 不应提前把这些文案改成已提供首推。

## 5. (d) F1 23 车辆遥测现状与 G2 预留

### 5.1 F1 23 Codec 当前读取

| 位置 | 当前事实 | G2 边界 |
|---|---|---|
| `src/PitWall.Telemetry/F123Codec.cs:21-37` | 能力声明列有速度、油门、刹车、转向、挡位、转速、DRS、轮温／胎压、燃油、轮胎配方、年龄、ERS 能量／模式等；明确 ERS 只提供焦耳、不支持百分比，也列出尚未签收项。 | G2 不得把未核对字段提前声明为已支持；F1 23 的既有支持标签不能因面板新增而扩成完整签收。 |
| `src/PitWall.Telemetry/F123Codec.cs:102-117` | 仅接受包头 Packet ID 1、2、3、6、7、8；ID 10（Car Damage）和其余类型走 `UnsupportedPacketType`。 | 车辆损伤包读取是 G2 D2-02 的新增/核对范围，不在 G1 或其它游戏 Codec 中提前实现。协议文档 `docs/verification/1.0.1/protocol-f1-23.md:88` 列 Car Damage 953 字节、只解析主车。 |
| `src/PitWall.Telemetry/F123Codec.cs:189-233` `DecodeTelemetry` | 按玩家索引解析每车 60 字节；速度、油门、转向、刹车、挡位、转速、DRS、四轮刹车温度、胎面／胎内温度、发动机温度、四轮胎压、表面类型。实现按协议读取四轮数组，能力注释写 RL/RR/FL/FR 顺序；没有 UI 轮位归一化。 | G2 D2-01/D2-02 要核对轮位、数值方向和缺失语义；G2 D2-04 才能决定 UI 四角映射，不能直接把数组顺序当界面 FL/FR/RL/RR。 |
| `src/PitWall.Telemetry/F123Codec.cs:235-259` `DecodeStatus` | 读取玩家车燃油、容量、剩余圈燃油、DRS 允许、实际／视觉配方、轮胎年龄、FIA 旗标、ERS 焦耳、ERS 部署模式、网络暂停；没有把 ERS 能量换算成百分比。 | G2 的电池／ERS 百分比只有在有经核对游戏专属满额基准时才允许；超车字段也不存在于此当前模型，不能从车距等推断。 |
| `tests/PitWall.Telemetry.Tests/F123CodecTests.cs:68-85,120-151` | 用合成帧断言部分 Telemetry／Status 字段、ERS 焦耳和坏包拒绝；`F123PacketBuilder.cs:103-127` 目前只有 Telemetry／Status 构建器，没有 Car Damage 夹具。 | G2 D2-01/D2-02/D2-06 要新增损伤包夹具、字段校验和真实对账；当前没有 Car Damage 测试证据。 |

### 5.2 共享模型与会话装配

| 位置 | 当前事实 | G2 预留 |
|---|---|---|
| `src/PitWall.Telemetry/TelemetryModels.cs:56-82,98-107` | 有 `CarTelemetryData`（含四轮刹车／胎面／胎内温度、胎压、发动机温度、速度、油门、刹车、挡位、RPM 等）与 `CarStatusData`；`DecodedPacket` 有 `Telemetry`、`Status` 槽位；没有 `CarDamage` 记录。 | G2 D2-03 如需新数据模型，应在明确归一化层扩展；不得直接把 F1 25／F1 24 塞入 F1 23 分支或反向混用。 |
| `src/PitWall.Telemetry/SessionAssembler.cs:7-35,104-113` | `SessionSnapshot` 只含场次摘要、轮胎配方／年龄、燃油、天气、进站／退赛记录、计划所需样本等；没有车辆四轮／发动机／ERS／损伤字段。 | 新增只读车辆状态模型与实时输出是 G2 D2-03；不新建历史／回放体系。 |
| `src/PitWall.Telemetry/SessionAssembler.cs:115-216` | 处理 Session、Status、Laps、Event、FinalClassification；Status 只更新 `TyreCompound`、`TyreCompoundName`、`TyreAgeLaps`、`FuelKg`，并记录油耗样本；**没有消费 `packet.Telemetry`**，也没有 Damage 分支。 | 这是最大现状差异：Codec 已解码不等于实时页可用。G2 要补从有效帧到共享快照的读取、来源／时效／玩家／场次和切换清空；G2 不改变 Tick／记录规则。 |
| `src/PitWall.Telemetry/SessionAssembler.cs:163-170,335-350` | 新场次／停止时清理旧场次状态；当前没有车辆状态字段可清。 | G2 D2-03/D2-06 要验证切换游戏／场次／玩家立即清空，且停收不把已完赛场次回写。 |
| `tests/PitWall.Telemetry.Tests/SessionAssemblerTests.cs` | 当前测试围绕场次、圈速、轮胎／燃油、事件和计划样本；没有车辆面板字段验证。 | G2 D2-06 需增加四轮、缺失、过期、切换场次等数据层测试；不能用现有测试证明面板已备。 |

### 5.3 实时契约、SignalR 与前端接入点

| 位置 | 当前事实 | G2 预留 |
|---|---|---|
| `src/PitWall.Contracts/TelemetryContracts.cs:17-56` | `TelemetrySessionDto` 只有赛道、圈、位置、圈速、轮胎配方／年龄、燃油、天气、安全车、进站／退赛列表等；`TelemetryStatusDto` 只有连接、端口、最后有效时间、计数、模拟标记和场次。无车辆状态 DTO。 | G2 D2-03 要新增玩家车辆、游戏、场次、接收时间、有效／未知语义；不要改动既有实时字段含义或扩到其它游戏支持。 |
| `src/PitWall.Server/Telemetry/TelemetryRuntime.cs:284-303,312-363` | 解码成功后推进 `_lastValidAt` 并调用装配器；`BuildStatusLocked` 只把 `SessionSnapshot` 的既有字段投影到 `TelemetrySessionDto`；连接阈值目前为 `InterruptionThreshold`（页面说明写 3 秒）。 | G2 需让车辆状态随快照进入实时输出并标明来源／时效；PRD 对面板“超过 2 秒无新有效读数”的过期规则不能与连接总体中断混为一谈。 |
| `src/PitWall.Server/Realtime/LiveHub.cs:7-17` | 连接时发送 `telemetry` 和 `racePlan`；没有车辆专属事件。 | G2 D2-03 应明确扩展既有实时推送还是独立字段／事件；不能新造历史流或破坏原 `telemetry` 消费。 |
| `src/PitWall.Server/Realtime/LiveUpdateBroadcaster.cs:26-48` | 每 250 ms 读取 `GetStatus()`；序列化变化才广播 `telemetry`，并广播实时计划。 | 车辆状态变化也必须进入可比较的实时状态；不能只靠前端轮询／Canvas 轮换来伪造实时。 |
| `src/PitWall.Web/src/telemetry/LiveTelemetryBridge.tsx:21-47` | SignalR `/hub/live` 连接，收到 `telemetry` 写入 React Query 缓存；连接失败回退轮询。 | G2 D2-04 的车辆面板应消费同一实时源，切换一级页面不清空；不能复制另一份不同步的读数字段。 |
| `src/PitWall.Web/src/layout/AppShell.tsx:341-372` | 壳层渲染当前路由页面、工程师面板、移动导航和实时桥；当前 `/` 是 `DashboardPage`。 | G1 先在重构后的实时页放回现有实时功能；G2 D2-04 只在该页加入车辆面板，不改壳层和聊天。 |
| `src/PitWall.Web/src/pages/DashboardPage.tsx:76-314` | 当前实时页实际有连接／开始停止、场次摘要、提醒、比赛实时计划、模拟标记；显示轮胎配方／年龄和燃油；没有四轮温度／磨损／发动机／损伤／ERS／油门刹车条／挡位速度条，也没有车辆面板。 | G2 D2-04/D2-05 的车辆与轮胎区、驾驶舱条、状态、响应式均为后续新增；G1 D1-07 不能提前放模拟读数或占位假图。 |

### 5.4 G2 任务对应

- D2-01（协议与真实证据）、D2-02（F1 23 Codec 增量）、D2-03（实时模型／契约）、D2-04（G1 实时页内车辆面板）、D2-05（状态与响应式）、D2-06（自动与真实回归）、D2-07（真实读数对账与门禁送验）。
- 对应 AC-VEH-01～12；不得因 G2 在 G1 之后而等待 D3–D5，也不得顺手修改 F1 25／F1 24 解码、其它游戏支持标签或 G1 壳层。

## 6. (e) Web 壳层、路由、全局聊天、页面承载与旧地址

### 6.1 当前壳层与聊天

| 位置 | 当前事实 | G1 应搬／不得提前 |
|---|---|---|
| `src/PitWall.Web/src/App.tsx:8-46`；`src/PitWall.Web/src/ui/FirstRunGate.tsx:1-107`；`DisclaimerText.tsx` | 首次确认未完成时主机显示 FirstRunGate，远端显示 RemoteWaiting；确认后才挂 `AppShell`；完整声明由接口读取并复用组件。 | G1 D1-02/D1-03 保留首次门禁和同一份声明；新增“声明与帮助”一级页，不绕过确认。 |
| `src/PitWall.Web/src/layout/AppShell.tsx:34-40,112-124,272-289,341-372` | 当前五个一级导航：驾驶台 `/`、备战 `/prepare`、历史 `/history`、我的驾驶 `/profile`、车库 `/garage`；侧栏增益“记录 `/records`”（仅主机）和“设置 `/settings`”；顶栏有工程师开关；路由渲染在 `<Routes>`，聊天面板和实时桥挂在壳层。 | G1 要迁为七页一级导航、唯一路由表、旧地址解析、全站上下文和主机／远端原权限；“记录／设置”等旧入口不能消失，只能按 PRD 放入数据页或明确控制区。 |
| `src/PitWall.Web/src/ui/EngineerPanel.tsx:258-295,332-369,483-553,820-856`；`src/PitWall.Web/src/state/uiStore.ts:12-31` | 面板单实例；开合由 `engineerCollapsed` 控制，组件以 CSS 隐藏／显示，路由切换时 AppShell 未卸载故状态通常保留；消息、`conversationId`、草稿、请求状态、提案是面板内局部状态；移动端字段未实际接入。 | G1 D1-08/D1-12 要先验证现有连续性和唯一实例，再确认是否需要抽离独立状态源；不得依赖偶然挂载，也不得把自动首推状态混入聊天状态。 |
| `src/PitWall.Web/src/layout/AppShell.tsx:364-367`；`AppShell.module.css:90-96`；`EngineerPanel.module.css:1-20,210-227` | 桌面打开时当前有全屏遮罩 `engineerBackdrop`（fixed、z-index 60），面板 fixed 390px、z-index 70；手机上宽度 100vw。 | 当前桌面遮罩阻挡主页面操作，不是 PRD 要求的非模态；G1 D1-08 要改为桌面非模态、手机可关且不误触返回／Esc，保留单实例，不改聊天业务规则。 |
| `src/PitWall.Web/src/ui/EngineerPanel.tsx:539-553,820-835`；`src/PitWall.Web/src/pages/RecordsPage.tsx:195-227` | 无 AI 时隐藏聊天输入、保留内置试算；聊天“记录”链接直达 `/records`，记录页远端不可读。 | G1 保持无 AI 降级与主机／远端可见性；不能因自动首推新增聊天入口或解除 `host-only` 限制。 |

### 6.2 当前页面任务承载

| 旧路由／查询参数 | 当前组件及真实承载 | 1.1.0 新位置（按 PRD 附录 C 与 D1 任务） |
|---|---|---|
| `/` | `DashboardPage`：连接控制（主机）、有效帧／坏包计数、场次摘要、提醒、实时计划、三步开始／免责声明提示；同时承担“驾驶台”总览与实时内容。壳层还有比赛开始／结束提示。 | 总览承载总览内容；实时页承载实时内容。这是同一旧页面的功能拆分，具体路由在 D1-01/D1-02/D1-07 冻结，不能把实时功能丢进总览或反之。 |
| `/prepare?view=readiness` | `PreparePage` 默认视图，`ReadinessPanel`：读取调优／策略状态、保存就绪方案（发送前仍为人工按钮）、相关跳转。 | 计划页或 D1-01 冻结的“就绪”承载；不删除原就绪检查、阻断与保存行为。 |
| `/prepare?view=setup` | `SetupWorkbench`：旧 11 项目录、目标、当前值、症状、锁定、预览、保存版本、测试记录；不包含调教库／车辆性能完整面板。 | 调教页；库与性能通过调教的二级入口到达数据页的既有承载（D1-04/D1-06），不得复制另一套。 |
| `/prepare?view=strategy` | `StrategyWorkbench`（计划输入、生成、保存）＋ `RatePanel`（自动／手动倍率）＋“生成主/备选策略”；计划结果不作为自动首推入口。 | 计划页；实时重规划和 AI 提案仍留在实时／全局聊天，不在计划页新增自动行为。 |
| `/history` | `HistoryPage`：场次列表、单场复盘、采集时内嵌副本、计划执行对照、赛后总结、删除确认（主机）。 | 数据 → 记录与车库 → 历史与复盘；总览保留最近记录／结束入口，旧地址要可继续操作。 |
| `/profile` | `ProfilePage`：驾驶画像、偏好、清理（主机）；当前固定 `F1_25`。 | 数据 → 记录与车库 → 驾驶画像／测试；总览保留入口，旧地址不丢清理范围与确认。 |
| `/garage` | `GaragePage`：`PerformancePanel`＋`SetupLibraryPanel`＋`StrategyLibraryPanel`；库删除仅主机，复制为新链、最新版本保护。 | 数据 → 记录与车库；调教／计划上下文保留入口。旧路径深链功能和删除权限不变。 |
| `/settings?section=connection` | `SettingsPage`：主机游戏／连接、端口、默认设置、重启等（`ConnectionSettings`）；远端不可见。 | 顶栏／数据 → 游戏与连接；主机专属项仍只对主机开放。 |
| `/settings?section=ai`、`?section=voice` | 主机 AI 配置／连接测试、语音“待机／未实现”真实状态；远端隐藏。 | 数据 → AI 与语音；不新增语音、供应商或独立自动首推权限开关。 |
| `/settings?section=data` | 主机数据与备份：数据位置、占用、手动备份说明、导入导出／清理等现有入口（以 D0-01 基线为准）。 | 数据 → 项目与备份；不用浏览器 `localStorage`，不新增自动备份。 |
| `/settings?section=about` | `AboutSection`：完整免责声明（`DisclaimerText`）与开发辅助说明；远端可读。 | 声明与帮助一级页＋页脚入口；首次门禁仍保留。 |
| `/records` | `RecordsPage`：主机对话与提案记录；远端只读提示；数据来自对话／提案存储。 | 数据 → AI 对话与提案记录（D1-06 的二级资源）；主机专属保持。 |
| 未匹配路径 `*` | `NotFoundPage`。 | 未知路径仍 NotFound；已知旧路径必须先解析到新位置，不能 404／空白。 |

补充深链／锚点：`ReadinessPanel.tsx:76-77` 使用 `/prepare?view=setup#setup-workbench`、`/prepare?view=strategy#strategy-workbench`；`:146,200,209,218` 使用 `/`、`/settings?section=ai|voice|connection`。D1-10 要保留这些旧链接语义，更新为目标路由后仍能定位到对应子区域。

### 6.3 G1 应搬什么、不得提前做什么

**应搬（且只搬 1.0.1 基线已有行为）：**

1. 单一路由壳、七页一级导航、旧地址解析、顶栏上下文、首次门禁、比赛开始／结束提示、主机／远端权限和数据状态展示。
2. 上述各页已有功能：连接控制、场次摘要、提醒、实时计划、旧 11 项调教、测试与校准、策略生成／倍率／保存、库与性能、历史复盘／删除、画像、设置、AI 配置／聊天／提案／记录、备份说明与免责声明。
3. 全局 AI 聊天单实例和切页连续状态；旧页面地址进入对应新页仍可继续原操作。
4. G1 设计任务只标出后续车辆、26 条赛道、21 项调校、自动首推的承载位置；未实现时用真实“未提供／未启用／未生成”，不放模拟值。

**不得提前做：**

- 不新增 21 项字段／四轮独立胎压／载油量、26 条产品赛道／特性／基准、车辆状态面板或自动首推。
- 不把 F1 24／F1 25 的状态改成已核对，不改变游戏支持标签、默认端口、权限、数据位置或业务算法。
- 不把旧 11 项数据静默转换为新目录，不把旧快照重算成新值，不改写历史证据。
- 不把“曲线、手动轮胎／燃油、立即重规划”等计划文字中未在代码出现的能力用 G1 临时补做；先由 D0-01/D1-01 对照 G0 基线确认，见第 9 节待评审点。
- 不在 G2–G5 重复创建第二套壳层／导航／聊天；后续只扩各自区域（D1-01、D1-11、G1-GATE-01 约束）。

### 6.4 现有 G1 回归证据

- `src/PitWall.Web/src/test/ShellAndSettings.test.tsx:6-35` 断言旧五页导航、免责声明链接和未连接 AI 面板；`PrepareNavigation.test.tsx`、`S3Panels.test.tsx`、`SetupModelAndTests.test.tsx`、`SetupLibraryPanel.test.tsx`、`ReadinessPanel.test.tsx`、`HistoryPage.test.tsx`、`ProfilePage.test.tsx`、`RecordsPage.test.tsx`、`AiPanels.test.tsx`、`AiTrialProposalPanel.test.tsx`、`RaceLifecycle.test.tsx`、`LiveSignalRBridge.test.tsx` 覆盖现有页面和聊天。G1 D1-11/D1-12 要把这些旧能力逐项对等验证，且新增七页/旧地址/跨页聊天证据。
- `tests/e2e/specs/s1-shell.spec.ts` 当前包含主壳、移动导航、调教、历史、实时生命周期、AI 降级／提案、记录页远端权限和就绪流程；G1 迁移路由后必须更新到新地址并保住原操作与断言，不能以删减 E2E 换取通过。

## 7. (f) 边界、后续门禁／任务 ID 与验收风险

| 边界 | 后续门禁与任务 | 主要验收 | 关键风险／控制点 |
|---|---|---|---|
| 产品赛道目录 vs 遥测原始映射 | G3 D3-01～D3-07（尤其 D3-01 契约、D3-04 服务与消费点、D3-05 页面、D3-07 回归）；G5 D5-01～D5-03 使用特性和上下文。 | AC-TRK-01～07、G3-GATE-01；G6 复验。 | 把短布局／历史名称合并进 26 条；按显示名反向改解码；F1 23／24／25 支持状态或原始 ID 回归；26 条特性只有名称／长度冒充完整输入。 |
| 调校目录服务端单一来源、游戏／版本化 | G4 D4-01～D4-08（D4-02 目录契约、D4-03 引擎、D4-04 存储、D4-05 API、D4-06 页面、D4-07 关联界面、D4-08 回归）；G6 D6-02 数据复核。 | AC-SET-01～10、AC-DATA-01～05、G4 送验。 | 前端另存第二份范围；旧 11 项默认值／范围继续广播；静默截断或四舍五入；四胎压仍合并；旧文件被改写或复制规则错误；F1 24／25 继承 F1 23；AI 事实与内嵌快照未适配。 |
| 自动首推独立于聊天／提案且不自动保存 | G5 D5-01 算法、D5-02 AI 适配、D5-03 编排与端点、D5-04 后端测试、D5-05 前端、D5-06 独立性、D5-07 文案、D5-08 门禁包。 | AC-SET-11～18、AC-AI-08～09、G5 送验。 | 走聊天端点而写对话；写提案／策略版本；自动保存／采用；刷新或切页重复调用；旧请求覆盖新上下文；已存在用户值仍触发；AI 变可用自动替换算法结果；无赛道特性时伪造。 |
| AI 状态、聊天与记录权限 | G1 D1-08/D1-12；G5 D5-06/D5-07；G6 D6-02。 | AC-AI-01～07、AC-AI-08～09。 | 把 `Available`（配置／密钥可读）误当网络探测；新增供应商或权限开关；错误时隐藏入口或伪装正常回答；把聊天状态和首推状态混用；记录页主机／远端边界回归。 |
| G1 只做对等重构，后续在原壳层扩展 | G1 D1-01～D1-12（D1-02 壳层、D1-08 聊天、D1-10 旧地址、D1-11 对等、D1-12 回归）；G2 D2-04；G3 D3-05；G4 D4-06/D4-07；G5 D5-05；G6 D6-01～D6-03。 | AC-UI-01～10、AC-AI-01～07、G1-GATE-01、G6 红线审计。 | G1 删除旧入口／权限；提前做车辆／26 条／21 项／首推；用假数据填目标图；后续重做外壳；旧深链和自动切换路径失效；把真实基准缺失当可顺手修。 |
| F1 23 车辆状态读取与面板 | G2 D2-01～D2-07（D2-01 证据、D2-02 Codec、D2-03 实时模型、D2-04 页面、D2-05 状态、D2-06 测试、D2-07 真机对账）。 | AC-VEH-01～12、G2 送验。 | Car Damage 包未解码却显示损伤；四轮数组顺序直接当 UI 四角；用轮胎温度冒充刹车温度；ERS 百分比无满额基准；超车从车距推断；0 冒充缺失；过期／断流／切换场次不清空；改其它游戏或历史体系。 |

## 8. 范围合规结论

- 本次 D0-02 只新增 `docs/adr/0002-110-domain-and-gate-boundaries.md` 与 `docs/verification/1.1.0/D0-02-impact.md` 两份文档；未修改源码、配置、数据或界面，未改 PRD／开发计划，未构建、未运行测试、未调用外部 AI。
- 本文的边界结论全部来自第二版 PRD／开发计划已批准条款和当前代码事实，没有新增需求、降低 AC、改变门禁顺序或宣布某项功能已完成。
- 旧 11 项、遥测映射、AI 写入、车辆读取与路由承载的影响面均列出了真实位置；后续门禁、任务、AC 和主要风险已逐项对应。G1 开始前仍需用户明确确认 G0 通过，本记录本身不使 G0 或任何 AC 通过。

## 9. 待评审点

1. **G1 实时页文案与当前代码的差异（需 D0-01／D1-01 确认）：** PRD 4.5.1、G1 D1-07 和旧验证记录提到遥测曲线、轮胎／燃油分析、手动轮胎／燃油输入、立即重规划等；当前 `DashboardPage.tsx:76-314` 实际可见的是连接控制、场次摘要、提醒、比赛实时计划及轮胎配方／年龄／燃油，未发现曲线、手动轮胎／燃油输入或“立即重规划”控件。G1 必须先按 1.0.1 实际基线核对；如确属未实现功能，不得在 G1 以“迁移”为名补做，应记录差异并按变更流程处理。
2. **G1 赛道页“搜索／来源显示”的基线差异：** G1 D1-05 写“现有赛道选择、搜索、来源显示”；当前 `SetupWorkbench.tsx:21`、`StrategyWorkbench.tsx:10`、`GaragePanels.tsx:240-246`、`StrategyLibraryPanel.tsx:11-18` 是普通硬编码下拉／选项，未发现独立赛道搜索或来源展示。G3 才是 26 条、搜索、来源与特性的新增门禁，需确认 G1 仅承载现有选择，还是存在未在该树出现的基线入口。
3. **G1 调教“库和性能入口”的承载位置：** 当前库和性能在 `GaragePage`，调教页没有内嵌它们。D1-04 要求保留入口，D1-06 要求数据页整合车库；D1-01 需冻结二级位置与“两次点击内可达”的具体映射，避免在调教页复制一套库／性能流程。
4. **全局聊天的实际单状态源：** 当前聊天组件只挂一次且路由切换通常不卸载，但会话、消息、草稿在 `EngineerPanel` 局部状态，`uiStore` 只有开合与试算基准。D1-08 需确认是保留唯一面板并补足验证，还是把状态抽离到独立壳层状态源；无论哪种，都要补齐移动端独立开合、非模态与焦点验收。当前桌面全屏遮罩和移动端未使用的开合字段是已知差距。
5. **“AI 可用”的语义：** 现有 `AiConfigService.GetStatus` 不联网探测模型，只反映配置和密钥可读性；G5 触发、回退与“暂不可用”需在 D5-03/D5-04 明确如何沿用该状态而不新增探测或设置，同时避免把调用失败当成可继续等待。
6. **AI 说明文案的时点：** 当前 `AiEndpoints.cs:269-273` 与 `SettingsPage.tsx:194` 的“AI 只解释、不计算／不自动推荐”表述在 G5 自动首推后会失真。G1 只能使声明与 G1 当时能力一致；D5-07 必须统一更新 AI 设置、调校页和声明，且不能提前写成自动首推已上线。
7. **F1 23 支持说明与验证记录的表述差异：** `F123Codec.cs:25,36` 的能力说明仍保留“真实抓包尚未签收／真实抓包尚未签收项”等字样，而 `docs/verification/1.0.1/README.md:8-10,27-31` 记载用户有限签收并启用实时。D0-01 应确认这是仅能力文案未同步还是另有支持状态差异；G2 不得在未确认前改支持标签或文案，也不能把未覆盖场景写成已签收。
