# PitWall 1.1.0 G0 D0-01：1.0.1 基线清单

| 项目 | 内容 |
|---|---|
| 文档编号 | D0-01 |
| 所属门禁／验收项 | G0 范围冻结与基线盘点；G0-01 基线清单 |
| 计划依据 | [第二版计划总则与索引](<../../../../各版本PRD对应的开发计划/PitWall · F1 工程师台 1.1.0 开发计划（第二版·分册）/00-总览与执行总则.md>)；[G0-范围冻结与基线盘点.md](<../../../../各版本PRD对应的开发计划/PitWall · F1 工程师台 1.1.0 开发计划（第二版·分册）/G0-范围冻结与基线盘点.md>)；[1.1.0 开发计划（分阶段门禁）（第二版）](<../../../../各版本PRD对应的开发计划/PitWall · F1 工程师台 1.1.0 开发计划（分阶段门禁）（第二版）.md>) 第 4.2 节 D0-01 |
| PRD 依据 | [1.1.0 PRD（第二版）](<../../../../各版本产品需求文档 PRD/PitWall · F1 工程师台 1.1.0 产品需求文档 (PRD)（第二版）.md>) 第 2、6、7.2 节；核对页面去向时参照第 3、4.9 节与附录 C |
| 基线对象 | 当前工作树 `PitWall · F1/`（1.0.1 工程） |
| 编制日期 | 2026-12-31 |
| 文档状态 | **待用户验收**（G0-01 文件已形成，未获用户“通过”确认；G0 整体未通过） |

**口径说明**

- 本文件的所有“现状”均来自本次对源码、配置、前端页面、存储代码与 1.0.1 文档的只读核对；路径均相对于 `PitWall · F1/`，工作区级文档除外。标注“文档记载”的数字是历史记录，不是本次实测。
- 本次 D0-01 只读盘点：未运行构建、测试、启动或冒烟；未修改源码、配置、数据、界面、测试；未调用 CUA；未访问外部网络；仅在 `docs/verification/1.1.0/` 新增本文件。
- 文中【现状】= 当前 1.0.1 工作树实际存在的行为或文档记载；“G1 待迁移 / 后续门禁”= 1.1.0 计划中的未来范围，均未开始、未实现，不构成当前能力。
- 发现文档与代码不一致时只记录差异（见第 8、10 节），不据盘点结果改代码、改需求或自行选定基线口径。

## 0. 关键发现摘要

1. 当前源码分支为 `main`，HEAD `944c334de978bc97cc102b4730985dae7340af78`（2026-12-30，`release: PitWall 1.0.1`），跟踪 `origin/main`，HEAD 有标签 `v1.0.1`；盘点时 `git status --porcelain` 为空。
2. 1.0.1 没有七页一级导航，也没有“声明与帮助”一级页。当前主导航 5 项（驾驶台、备战、历史、我的驾驶、车库），另有主机可见的“记录”、所有人可见的“设置”和免责声明链接；路由为 `/`、`/prepare`、`/history`、`/profile`、`/garage`、`/settings`、`/records`、`*`。
3. 主机／远端边界实际由“请求来源是否为回环地址”判定；主机/远端能力映射在 `AccessPolicy` 中，16 项能力里只有查看数据、非破坏性写入对远端开放，其余均为主机专属。
4. 代码中的默认值为：网页 TCP **8710**、游戏 UDP **20777**、监听范围仅本机（网页服务实际绑定 `0.0.0.0`）、默认游戏 F1 25、比赛开始自动切换实时视图开启。**1.0.1 PRD 写的是游戏 UDP 默认 20778（§2.4、§5.8、§8、AC-04）**，与代码/README/启动窗口/测试中的 20777 不一致，列入未确定事实（第 10 节）。
5. 工程师 AI 是可选配置（未连接／本地模型／外部兼容接口），已有配置、连接测试、聊天、结构化提案、DPAPI 密钥、引用/Schema 校验、失败回退、对话/提案/历史总结落盘；但无流式输出、无真实模型端点验收、无自动首推。语音为**未实现**：`src/PitWall.Voice` 只有 `.csproj`，设置页为占位，工程师面板只显示静态“待机”，就绪检查明写“语音能力尚未实现”。
6. 三款游戏：F1 23 = 实时遥测（基于 2026-12-30 真实上海站短程数据的**有限签收**）；F1 24 = 本地方案（仅合成验证，正式运行不注册其 Codec，UDP 被拒绝且不建场次）；F1 25 = 保留 1.0.0“实时遥测”基线标签（真实抓包仍未签收）。1.0.1 总体**未签收**。
7. 当前调校目录是 11 项共用基线（所有游戏共用，`VerifiedByGameUi=false`）；`TrackCatalog` 只有 5 条 `F1_25` `TrackProfile`，全部 `IsProfileVerified=false`；调校、策略、车库、画像、就绪、倍率页面大量硬编码 `F1_25`。实时摘要只到 `TelemetrySessionDto` 字段，尚无车辆状态面板 DTO，F1 23 不处理车辆损伤包。
8. 历史完整门禁记载为 **348 通过（.NET 258 + 前端组件 70 + Chromium E2E 20）**，但只存在于文档，且只证明开发环境与自动化/模拟数据下的行为。D0-01 未复测；当前真实测试基线由 D0-04 负责。
9. 发现若干 1.1.0 文档所称“1.0.1 已有能力”在现行代码中找不到对应实现（轮胎/燃油分析、遥测曲线、演示/手动输入、计划导出、数据导出/导入等），且 1.0.1 仓库缺少通用约定文件、运行副本路径在当前环境不存在；这些都需要用户确认基线口径，不能默默补做或删功能。

---

## 1. 盘点范围、仓库与目录

### 1.1 盘点范围【现状】

- 源码：`src/PitWall.Core`、`PitWall.Contracts`、`PitWall.Engine`、`PitWall.Storage`、`PitWall.Telemetry`、`PitWall.Ai`、`PitWall.Voice`、`PitWall.Server`、`PitWall.Desktop`、`PitWall.Web/src`。
- 测试与工具：`tests/`（5 个 .NET 测试工程 + `tests/e2e`）、`tools/PitWall.ProtocolLab`、`tools/PitWall.TestHost`、`scripts/`、`packaging/`。
- 文档：项目 `README.md`、`docs/verification/`、`docs/adr/`；工作区 `各版本PRD对应的开发计划/`、`各版本产品需求文档 PRD/`。
- 不计入源码基线：被 `.gitignore` 忽略的 `.tools/`、`dist/`、`node_modules/`，以及不提交的运行数据（项目根 `README.md`“GitHub 提交与发布”）。

### 1.2 仓库状态【现状】

| 项目 | 实际值 | 依据 |
|---|---|---|
| 分支 | `main`（跟踪 `origin/main`） | `git branch -vv` |
| HEAD | `944c334de978bc97cc102b4730985dae7340af78`，2026-12-30 19:25:40 +0800，`release: PitWall 1.0.1` | `git log -1` |
| HEAD 标签 | `v1.0.1` | `git tag --points-at HEAD` |
| 远端 | `origin https://github.com/leopard1a1/pitwall-f1.git` | `git remote -v` |
| 未提交变更 | 0 条（`git status --porcelain` 无输出） | 盘点时查询 |
| 应用版本字符串 | `DisclaimerCatalog.AppVersion = "1.0.1"`；免责声明版本 `"1.0"` | `src/PitWall.Core/DisclaimerCatalog.cs:16,20` |
| 被忽略但存在的目录 | `.tools/`（离线 SDK/包源/浏览器等）、`dist/`、`src/PitWall.Web/node_modules/`、`tests/e2e/node_modules/` | `git status --ignored`；项目 `README.md:55,84-86,101` |

### 1.3 实际目录

| 目录/文件 | 实际内容【现状】 |
|---|---|
| 项目根 | `.gitignore`、`Directory.Build.props`、`Directory.Packages.props`、`global.json`、`NuGet.Config`、`package.json`、`PitWall.sln`、`README.md` |
| `src/` | `PitWall.Ai`、`PitWall.Contracts`、`PitWall.Core`、`PitWall.Desktop`、`PitWall.Engine`、`PitWall.Server`、`PitWall.Storage`、`PitWall.Telemetry`、`PitWall.Voice`、`PitWall.Web` |
| `src/PitWall.Voice/` | **只有** `PitWall.Voice.csproj`（无任何 `.cs` 实现）；被 `PitWall.sln` 与 `PitWall.Server.csproj` 引用 |
| `src/PitWall.Web/src/` | `pages/`、`layout/AppShell.tsx`、`ui/`、`telemetry/`、`api/`、`state/`、`styles/`、`test/` |
| `tests/` | `PitWall.Core.Tests`、`PitWall.Desktop.Tests`、`PitWall.Engine.Tests`、`PitWall.Server.Tests`、`PitWall.Telemetry.Tests`、`e2e/` |
| `scripts/` | `dev-env.ps1`、`fetch-nuget.mjs`、`package.ps1`、`restore-deps.ps1`、`smoke-candidate.ps1`、`test.ps1` |
| `tools/` | `PitWall.ProtocolLab/`、`PitWall.TestHost/` |
| `packaging/` | `CANDIDATE-NOTES.md`、`THIRD-PARTY.md`、`USAGE.md` |
| `resources/` | 品牌资源目录（2 个顶层条目） |
| `docs/` | `adr/0001-runtime-and-toolchain.md`、`verification/`（含 `1.0.1/`）、`images/` |
| `dist/candidate/`（被忽略的构建产物） | 1.0.0-dev.1、1.0.0、1.0.1、1.1.0 命名的框架依赖候选目录及 zip；1.0.1 zip 大小 1,160,529 字节，与 [1.0.1 验证总览](<../1.0.1/README.md>) 记载一致 |

### 1.4 缺失的通用约定文件【现状，不作原因推测】

工作区根 `AGENTS.md` 与根 `README.md` 把以下文件列为源码项目的通用约定；本次核对结果：

| 期望文件 | 实际 | 依据 |
|---|---|---|
| `PitWall · F1/AGENTS.md` | **不存在** | 项目根实际文件清单；`Test-Path` 为 False |
| `PitWall · F1/project.config.json` | **不存在** | 同上 |
| `PitWall · F1/scripts/release-local.ps1` | **不存在** | `scripts/` 实际文件清单（见 1.3） |
| 根样板 README 列出的其它收尾脚本（如 `build.ps1`、`install-local.ps1`、`create-shortcut.ps1`、`verify-local-setup.ps1`、`common.ps1`） | 均不存在 | 根 `README.md:5-36` 与 `scripts/` 实际清单 |

现有验证/打包入口只有项目 `README.md` 和 `scripts/` 中的 `restore-deps.ps1`、`test.ps1`、`package.ps1`、`smoke-candidate.ps1`。根 `AGENTS.md:10-13` 要求代码改动后通过 `scripts\release-local.ps1` 完成“构建→测试→安装→校验”，但该脚本在源码项目内不存在；本项目应如何执行收尾流程需用户/主代理决定，本文件不自行补写或假设位置。

### 1.5 工作区/运行副本/构建产物的补充观察【现状】

- 源码项目根下**没有** `data/` 目录（业务数据不在源码仓库内）；`src/PitWall.Web/dist/` 也不存在。
- [1.0.1 验证总览](<../1.0.1/README.md>) 与项目 `README.md:38` 记载当前运行副本为 `D:\Works\PitWall-1.0.1`；本次盘点 `Test-Path` 为 **False**，当前环境未发现该目录，因此本次无法核对运行副本的文件哈希、完整性标签、数据目录或实际启动状态。
- `dist/candidate/` 下存在 `PitWall-1.1.0-win-x64-framework-dependent/` 及同名 zip（时间戳 2026-12-30 15:52），早于 1.0.1 候选（18:53）。`dist/` 被 Git 忽略，项目 `README.md:102` 说明候选 zip 不是源码历史；本次未核实该 1.1.0 命名产物的生成来源或内容，也**不把它的存在当作 1.1.0 已有实现或已验收的证据**。此点列入未确定事实。

---

## 2. 1.0.1 页面、旧入口、路由与现有功能

### 2.1 进入主界面之前【现状】

- 前端入口 `src/PitWall.Web/src/main.tsx` 使用 `BrowserRouter`；`App.tsx` 在挂载时请求 `GET /api/v1/bootstrap`。
- 加载中显示启动屏；加载失败显示原因、关联编号与“重新检查”。
- `bootstrap.confirmation.required == true` 时：主机显示 `FirstRunGate`（完整免责声明、四条要点、“退出 PitWall”、“我已阅读并了解”）；非主机显示 `RemoteWaiting`（等待主机确认、只读完整声明）。确认前不渲染 `AppShell`。
- 免责声明确认由主机通过 `POST /api/v1/system/disclaimer/confirm` 写入本机设置，需 CSRF；主机确认后所有设备的业务 API 才解除 428 确认门。依据：`App.tsx:8-46`、`ui/FirstRunGate.tsx`、`ui/RemoteWaiting.tsx`、`Security/RequestGuardMiddleware.cs:74-92`。

### 2.2 当前路由表（AppShell 实际）【现状】

`src/PitWall.Web/src/layout/AppShell.tsx:341-360` 的 `<Routes>` 是唯一前端路由表：

| 路由 | 页面组件 | 现有功能概要 | 入口/权限 |
|---|---|---|---|
| `/` | `DashboardPage` | 连接状态与主机接收控制、当前场次实时摘要、离线提醒、实时计划、三步开始、进入备战 | 主导航“驾驶台”（默认首页）；远端可看，开始/停止接收仅主机 |
| `/prepare` | `PreparePage` | 通过 `?view=readiness／setup／strategy` 切换三个页内页面；缺省且非法值为 `readiness` | 主导航“备战” |
| `/history` | `HistoryPage` | 历史列表/筛选、单场复盘、内嵌快照、计划执行对照、赛后总结、删除场次 | 主导航“历史”；删除仅主机 |
| `/profile` | `ProfilePage` | 驾驶画像、干湿筛选、独立偏好、清空画像 | 主导航“我的驾驶”；清空仅主机 |
| `/garage` | `GaragePage` | 车队性能快照、调教库、策略库 | 主导航“车库”；删除库版本仅主机 |
| `/settings` | `SettingsPage` | 通过 `?section=connection／ai／voice／data／about` 切换；主机缺省 `connection`，远端缺省/仅可见 `about`；非法值落回 `about` | 侧栏“设置”（所有人）；远端仅“关于与免责声明”只读 |
| `/records` | `RecordsPage` | AI 对话记录、AI 提案列表、决策与详情 | 侧栏“记录”链接仅主机渲染，后端接口为主机专属；远端手输 URL 进入壳后只显示“对话与提案记录仅主机可查看”提示，不发起记录查询 |
| `*` | `NotFoundPage` | 404 提示，返回 `/` | 兜底 |

**旧入口/地址现状：**【现状】没有单独的旧路由别名或重定向；现存“旧入口”就是上表路径与查询参数，以及页面内跳转使用的片段地址：`/prepare?view=setup#setup-workbench`、`/prepare?view=strategy#strategy-workbench`、`/settings?section=about`（页脚免责声明链接）。【G1 待迁移】统一单一路由表、把旧地址解析到七页新位置、检查无死链、保留旧功能入口，属于 G1 D1-02/D1-10 待完成范围，不是现状。依据：`AppShell.tsx:113-124`、`ReadinessPanel.tsx:76-77`、`G1-界面重构与全局AI聊天框.md:41,54,62`。

### 2.3 全站外壳【现状】

- **顶栏**（`AppShell.tsx:247-290`）：品牌；当前游戏（支持状态标签）、赛道（无则“待识别”）、车队（**硬编码“未设置”**）、赛制、天气/温度；工程师面板开关；`TelemetryStatusPill`；时钟。
- **左侧导航**（`:292-294`、`:83-127`）：主导航 5 项（驾驶台、备战、历史、我的驾驶、车库）；底部“游戏通道”卡显示当前游戏支持标签与 UDP 端口（`telemetry.port || 20777`）；主机可见“记录”；“设置”；“免责声明”文本链接（`/settings?section=about`）；“非官方粉丝工具 · DeepSeek Harness 辅助生成”。
- **移动端底部导航**（`:369-371`）：同一 5 项主导航（短标签）。
- **比赛开始/结束页内提示**（`:132-236, 298-340`）：仅在观测到进入冲刺赛/正赛的转换时，按设置（主机读取主机设置；远端不读取主机设置，回退默认值 `true`）仅页内导航到 `/`，或只显示开始提示手动进入；比赛结束显示“比赛结束 · 查看复盘”链接到 `/history`，不强制跳转。**未发现** 1.0.1 PRD §2.2 所述“比赛进行中 · 第几圈 / 返回驾驶台”在其它页面常驻显示；AC 追溯矩阵 AC-30 也记为“历史页‘比赛返回提示’未实现/未验证”。
- **工程师面板**（`:367`）：`EngineerPanel` 在 `AppShell` 中只挂载一次、位于 `<Routes>` 之外；折叠状态在内存 zustand `uiStore`（默认收起，不持久化），聊天消息、会话 ID 等保存在组件本地 state。见第 5、9 节。
- **实时桥**（`:372`）：`LiveTelemetryBridge` 订阅 `/hub/live` 的 `telemetry`、`racePlan` 事件更新 React Query 缓存；断线自动重连，注释说明 React Query 轮询作为后备。依据：`telemetry/LiveTelemetryBridge.tsx`、`Realtime/LiveUpdateBroadcaster.cs`。

### 2.4 各页面实际功能【现状】

| 页面 | 现有功能与边界（实际代码） | 主要依据 |
|---|---|---|
| `/` 驾驶台 | ① `RemindersPanel`：离线提醒列表与确认（`POST /reminders/{id}/ack` 属非破坏写，远端可用）；② `RacePlanPanel`：当前实时计划、依据/局限、重新评估、锁定/解除进站窗口、恢复旧版、历史版本、与父版本字段差异、任选两版本对比、被阻止变更；无任何向游戏发送操作的控件；③ 连接卡：状态、`TCP 8710` 与 `UDP 20777`（**硬编码显示**，不反映自定义端口）、监听地址、最后有效数据、主机开始/停止接收、活动场次停止前确认封存、有效/坏包/队列计数；④ 场次卡：圈数、位置、最后/最快圈、轮胎/年龄、燃油、天气/温度；⑤ “三步开始”与“先去备战”卡片（“尚未保存就绪方案”为**硬编码文本**）；⑥ 测试/模拟源提示。**未见**轮胎/燃油分析面板、遥测曲线、演示/手动输入入口。 | `DashboardPage.tsx:25-311`、`RemindersPanel.tsx`、`RacePlanPanel.tsx`、`PitWall.Server/Endpoints/RacePlanEndpoints.cs`、`ReminderEndpoints.cs` |
| `/prepare?view=readiness` | `ReadinessPanel`：逐项显示连接、同性能、赛道/干湿一致、性能引用、调教/策略已保存且未过期、工程师 AI（非阻断）、语音（非阻断，明写“语音能力尚未实现”）、自动切换提示；可跳转到对应工作台/设置；条件满足时可“保存就绪方案”（**接口硬编码 `F1_25`**）并显示当前修订；明确不向游戏发送指令、无开始按钮。 | `PreparePage.tsx:16-56`、`ReadinessPanel.tsx:39-368` |
| `/prepare?view=setup` | `SetupWorkbench`：目标、当前值、锁定、症状、推荐预览与依据、模型评估/敏感度/症状诊断；11 项锁定参数与 11 项当前值（硬编码）；赛道下拉为 6 项固定列表（含“未收录测试赛道”）；生成、保存、测试记录（主机专属新建/删除并写审计）、测试校准（至少 3 条可比记录才提高置信度）、性能历史引用；接口把游戏**硬编码为 `F1_25`**。 | `SetupWorkbench.tsx:21-34,79-120,145-205`、`Endpoints/SetupEndpoints.cs`、`SetupTestEndpoints.cs` |
| `/prepare?view=strategy` | `StrategyWorkbench`：赛制/赛程/天气/风险/偏好/基准圈速/进站损失/油耗/倍率等输入、策略八组合生成、主/备选与预计时间、区间/置信/局限、保存版本、过期提示；`RatePanel` 显示自动学习倍率证据与仅主机的手动倍率/重新学习；赛道下拉同上 6 项；存档接口**硬编码 `F1_25`**。 | `StrategyWorkbench.tsx:10,64,85-111`、`RatePanel.tsx:53-56`、`Engine/StrategyEngine.cs` |
| `/history` | 列表筛选：游戏（F1_25/24/23）、场次类型（正赛/排位/练习/冲刺排位）、天气（干/湿/未知）；详情：逐圈记录、关键事件、原始数据段（gzip JSONL）、采集时内嵌副本（就绪方案/调教/策略/车辆性能/实时计划）、计划与实际执行对照、赛后总结（按需生成，AI 或内置规则摘要非 AI，可重新生成）、主机页内确认删除场次（拒绝 Active 场次；删除后画像/自动倍率按剩余场次重建并写审计、清理该场实时计划目录）。 | `HistoryPage.tsx:204-300,431-560,639-760`、`Endpoints/HistoryEndpoints.cs`、`History/SessionSnapshotService.cs`、`SessionReviewService.cs` |
| `/profile` | 画像总体与维度、依据/样本/置信/局限；仅**硬编码 `F1_25`** 查询/偏好/清空；干湿筛选（全部/干地/湿地）；个人偏好独立保存（远端可改）；清空画像仅主机页内确认，写清理纪元，保留历史/车库/对话/偏好。 | `ProfilePage.tsx:104-253`、`Endpoints/ProfileEndpoints.cs` |
| `/garage` | `PerformancePanel`：性能快照录入/历史/同性能（**硬编码 `F1_25`**，远端可新增，接口 `WriteNonDestructive`）；`SetupLibraryPanel`：调教库版本列表、复制为新链（接口 `F1_25`）、主机页内确认删除旧版本（最新/在用受保护）；`StrategyLibraryPanel`：策略库同样复制、主机删除（接口 `F1_25`）。页面底部提示“清空画像与删除比赛尚未开放”与实际已实现的主机清空画像/删除比赛功能不一致（见第 8 节）。 | `GaragePage.tsx:6-23`、`GaragePanels.tsx:39-40,62,174-176`、`StrategyLibraryPanel.tsx:50-52` |
| `/settings` | 分区：游戏与连接（默认游戏、网页/遥测端口、监听范围、自动切换、保存/重启；主机专属）、AI 模型（主机专属，见第 5 节）、语音与按键（**占位，未实现**）、数据与备份（主机专属：数据目录、只读占用、只读打开目录、手动备份/恢复说明、DPAPI 提示；无自动备份/一键还原）、关于与免责声明（所有人可读：版本、免责声明版本、完整文本、DeepSeek Harness 说明）。 | `SettingsPage.tsx:23-86,88-131,134-260,613-722` |
| `/records` | 主机查看 AI 对话记录列表/详情（轮次、证据、试算、决策、提案）与 AI 提案列表；接口 `GET /api/v1/host/ai/proposals`、`/api/v1/host/ai/conversations...` 全部 `Capability.ViewAiRecords`（主机专属）。 | `RecordsPage.tsx`、`Endpoints/AiEndpoints.cs:98-125`、`AccessPolicy.cs:65` |
| 工程师面板（非路由） | 壳层右侧抽屉：模型状态、语音静态标签；AI 可用时文字问答、新对话、主机“记录”入口、试算基准、AI 提案采用/忽略；AI 不可用时仅显示“内置算法继续工作”，仍可在已保存策略为基准时使用内置参数试算与两个快捷试算（均不调用 AI、不可保存/采用）。 | `ui/EngineerPanel.tsx`、`state/uiStore.ts` |

---

## 3. 主机／远端权限边界与敏感操作【现状】

### 3.1 主机判定与请求防线

- **主机 = 回环地址**：`AccessPolicy.IsHost` 读取 `Connection.RemoteIpAddress`，将 IPv4-mapped IPv6 映射为 IPv4 后返回 `IPAddress.IsLoopback(address)`；不依赖登录、Cookie 或设备名。主机若从同一台机器的局域网 IP 访问，也会被判定为非主机。依据 `src/PitWall.Server/Security/AccessPolicy.cs:26-49`。
- **Host 校验**：仅允许 `localhost`、`127.0.0.1`、`::1`、机器名、所有已启用网卡的 IP、`AdditionalAllowedHostNames`，且请求 Host 端口必须等于本地端口；否则 400 `INVALID_HOST`。依据 `Security/RequestBoundary.cs:42-52`、`RequestGuardMiddleware.cs:17-26`。
- **Origin 校验**：`/api/v1` 的非安全方法（POST/PUT/PATCH/DELETE）与 `/hub/live` 必须同 scheme、同 Host、同本地端口、Host 在白名单；否则 403 `ORIGIN_NOT_ALLOWED`。依据 `RequestBoundary.cs:54-69`、`RequestGuardMiddleware.cs:28-47`。
- **CSRF**：`/api/v1` 非安全方法必须携带 `X-PitWall-CSRF`，令牌在进程启动时随机生成，常量时间比较；否则 403 `CSRF_REJECTED`。依据 `ServerSecurityState.cs`、`RequestGuardMiddleware.cs:49-58`。
- **SignalR 票据**：`/hub/live` 需从 `/api/v1/live/ticket` 获取一次性票据，经中间件消费；30 秒生命周期、使用一次即删除；失败 401 `LIVE_TICKET_REQUIRED`。依据 `Realtime/LiveTicketService.cs`、`Realtime/LiveTicketMiddleware.cs`、`Endpoints/TelemetryEndpoints.cs:40-42`。
- **免责声明确认门**：除 `/api/v1/bootstrap`、`/api/v1/disclaimer`、`/api/v1/system/disclaimer/confirm`、`/api/v1/system/exit` 外，所有 `/api/v1` 请求在未确认当前版本/哈希时返回 428 `DISCLAIMER_NOT_CONFIRMED`。依据 `RequestGuardMiddleware.cs:74-92,111-135`。
- **无账号/登录/公网防护**：README 明确仅限可信局域网，不提供账号和公网防护；不要把端口映射到公网（`README.md:29-33`）。

### 3.2 能力映射（`AccessPolicy.cs:51-70`）

| 能力 | 远端（非回环） | 主机 | 对应主要接口/操作 |
|---|---:|---:|---|
| `ViewData` 查看数据 | 允许 | 允许 | 所有只读业务 GET、聊天 `POST /api/v1/ai/chat`、试算 `POST /api/v1/ai/trials` 等 |
| `WriteNonDestructive` 保存方案 | 允许 | 允许 | 调教/策略生成与保存、复制、性能快照、偏好、就绪方案、实时计划评估/锁定/恢复、AI 提案采用/忽略、提醒确认、历史赛后总结生成 |
| `ConfirmDisclaimer` 确认免责声明 | 禁止 | 允许 | `/api/v1/system/disclaimer/confirm` |
| `ExitApplication` 退出程序 | 禁止 | 允许 | `/api/v1/system/exit` |
| `ManageSettings` 修改主机设置 | 禁止 | 允许 | `GET/PUT /api/v1/host/settings` |
| `ManageConnection` 修改连接 | 禁止 | 允许 | `/api/v1/host/telemetry/start`、`/api/v1/host/telemetry/stop`、`/api/v1/system/restart` |
| `ManageAiConfiguration` 配置 AI | 禁止 | 允许 | `GET /api/v1/host/ai/status`、`PUT /api/v1/host/ai/config`、`POST /api/v1/host/ai/test` |
| `UseVoice` 使用语音 | 禁止 | 允许 | 能力已定义；**未发现对应端点与功能实现** |
| `DeleteSessions` 删除比赛 | 禁止 | 允许 | `DELETE /api/v1/history/{sessionId}` |
| `ClearDriverProfile` 清空画像 | 禁止 | 允许 | `POST /api/v1/profile/clear` |
| `OpenDataDirectory` 打开数据目录 | 禁止 | 允许 | `POST /api/v1/host/data-directory/open` |
| `ReadHostSystemInfo` 查看主机信息 | 禁止 | 允许 | `GET /api/v1/host/system/info`、`GET /api/v1/host/data-directory` |
| `ViewAiRecords` 查看对话/提案记录 | 禁止 | 允许 | `/api/v1/host/ai/proposals`、`/api/v1/host/ai/conversations...`、前端 `/records` |
| `ManageRates` 管理损耗倍率 | 禁止 | 允许 | `PUT /api/v1/host/rates/manual`、`POST /api/v1/host/rates/manual/clear`、`POST /api/v1/host/rates/recompute` |
| `DeleteGarageVersions` 删除车库版本 | 禁止 | 允许 | `DELETE /api/v1/setups/{versionId}`、`DELETE /api/v1/strategies/{versionId}` |
| `ManageSetupTests` 管理调教测试 | 禁止 | 允许 | `POST /api/v1/setup-tests`、`DELETE /api/v1/setup-tests/{recordId}`；`GET /api/v1/setup-tests` 为只读 |

### 3.3 敏感操作清单【现状】

主机专属：确认免责声明、退出应用、重启本机服务、修改默认游戏/端口/监听范围/自动切换/阈值、开始/停止遥测、修改或测试 AI 配置、打开数据目录、查看主机信息与数据目录占用、查看 AI 对话与提案记录、手动修改/清除/重算损耗倍率、删除历史场次、清空驾驶画像、删除调教/策略旧版本、新建/删除调教测试记录、使用语音（能力位存在、无实现）。

远端可做（在主机已确认免责声明的前提下）：查看页面与数据、查看/确认离线提醒、查看与重新评估实时计划/锁定/恢复、生成并保存调教与策略（非破坏性）、保存性能快照、复制方案、保存偏好与就绪方案、修改并保存自己的画像偏好、AI 可用时文字聊天与试算、采用/忽略 AI 提案、生成历史赛后总结（触发 AI 或内置摘要并落盘）。

【G1 约束】上述权限、入口、默认值必须在界面重构中原样保留；敏感入口不得下放远端，也不得新增权限模型（`G1` 计划第 3 节、`00-总览与执行总则.md` 第 2 节）。

---

## 4. 默认端口、数据/配置位置与文件格式概要

### 4.1 默认值与端口【现状：代码】

| 项目 | 代码默认值 | 依据 |
|---|---|---|
| 网页端口 | TCP `8710` | `src/PitWall.Core/PitWallSettings.cs:8,14` |
| 游戏数据端口 | UDP `20777` | `PitWallSettings.cs:9,15`；`AppShell.tsx:108`；`DashboardPage.tsx:115`；`ReadinessPanel.tsx:54`；`SettingsPage.tsx:282,423`；`Desktop/StartupSettingsForm.cs:49`；`Desktop/PitWallConsoleForm.cs:114,520`；`src/PitWall.Web/src/telemetry/presentation.ts:27` |
| 默认游戏 | `F1_25` | `PitWallSettings.cs:13` |
| UDP 监听范围 | `Loopback`（默认仅 `127.0.0.1`；可选 `Lan` 则 `0.0.0.0`） | `PitWallSettings.cs:16`、`Security/../Telemetry/TelemetryRuntime.cs:91,127` |
| 网页服务绑定 | 始终 `http://0.0.0.0:{WebPort}`（不是仅回环）；本机打开 `http://127.0.0.1:{port}` | `Desktop/PitWallRuntime.cs:238,246`；`README.md:28-31` |
| 自动切换实时视图 | `true` | `PitWallSettings.cs:17` |
| 上次接收开关 | `false` | `PitWallSettings.cs:18` |
| 端口校验 | 1024～65535 的整数；占用/无效要报错，不静默失败 | `PitWallSettings.cs:140-150`；`PitWallRuntime.cs:363-372`；`DashboardPage.tsx:34-39,183-190` |
| 启动参数 | `--no-browser`、`--skip-startup-dialog`（另有内部 `--wait-for-pid`） | `Desktop/Program.cs:21-24` |
| 免责声明版本 | `1.0`（哈希取自内置完整文本）；应用版本 `1.0.1` | `DisclaimerCatalog.cs:16-20,41-52` |
| 比赛计划阈值默认 | `RacePlanThresholds` 默认构造（`PitWallSettings.cs:19`；具体字段/默认值在 `src/PitWall.Contracts/RacePlanContracts.cs`） | `PitWallSettings.cs:19` |

**与 1.0.1 PRD 的差异（不自行裁定）：** 1.0.1 PRD §2.4（`第 247-252 行`）、§5.8（`第 450 行`）、§8 第 3 条（`第 592 行`）、AC-04（`第 654-656 行`）均写“游戏数据默认端口 **20778**”；代码、启动窗口、设置页初始值、测试与 README 为 **20777**。见第 10 节。

### 4.2 数据根与配置位置【现状】

- **数据根**：`Path.Combine(AppContext.BaseDirectory, "data")`，即可执行文件旁的 `data/`；不依赖 `%APPDATA%`、云盘或注册表。依据 `src/PitWall.Desktop/Program.cs:31-32`、`1.0.1 PRD §7.1`、`README.md:76`。
- 单实例与数据目录独占锁：`.pitwall.lock`（`DataDirectoryLock`，`FileShare.None`）；实例互斥由 `SingleInstanceCoordinator(dataRoot)` 管理。依据 `Program.cs:33-49`、`DataRootBootstrapper.cs:68-101`。
- 数据根格式标记：`.pitwall-version.json`；当前 `SupportedFormatVersion = 1`、`WriterVersion = "1.0.0"`；更高格式/损坏标记拒绝加载并保留原文件。依据 `DataRootBootstrapper.cs:12,15-66`、`DataDirectoryLayout.cs:6-7`。
- AI 配置：`data/设置/ai.json`（模式、地址、模型、超时、修订，无密钥）；密钥：`data/设置/ai-secret.dpapi`（Windows 当前用户 DPAPI 密文，不写明文/日志/明文备份）。依据 `Ai/AiStorage.cs:106-168`、`1.0.1 PRD §7.5`。
- 业务数据实际目录：`DataDirectoryLayout.cs:8-20` 定义 `设置/`、`玩家档案/`、`比赛记录/`、`车队与车辆性能/`、`调教方案/`、`调教测试记录/`、`比赛策略/`、`备战方案/`、`比赛计划/`、`赛道与损耗倍率/`、`对话和汇报记录/`、`日志和备份/`（含 `logs/`）。其中 `调教测试记录/`、`备战方案/`、`比赛计划/` 是 1.0.1 实现实际存在的目录，1.0.1 PRD §7.1 的目录列表未列出它们。

### 4.3 文件格式概要【现状】

统一约定：结构化文档为 UTF-8 JSON，`JsonSerializerDefaults.Web`（camelCase）、缩进输出、枚举写字符串、不接受注释/尾逗号；写入通过同目录临时文件 `.{name}.tmp-{guid}`、刷盘后原子替换，失败不截断旧文件。依据 `Storage/JsonFiles.cs:6-18`、`Storage/AtomicFileWriter.cs:23-89`。各存储对象的 `SchemaVersion` 当前为 `1`（无统一迁移器；设置与数据根只校验格式版本）。未见 SQLite；所有业务数据在服务端文件，浏览器仅保存界面态（见 4.4）。

| 位置（相对 `data/`） | 格式与内容 | 依据 |
|---|---|---|
| `.pitwall-version.json` | JSON：`dataFormatVersion`、`minimumReaderVersion`、`writerVersion` | `DataRootBootstrapper.cs:5-8` |
| `.pitwall.lock` | 独占锁文件（非业务数据） | `DataDirectoryLayout.cs:7`、`DataRootBootstrapper.cs:68-101` |
| `设置/settings.json` | `PitWallSettings` schemaVersion 1：默认游戏、两端口、监听范围、自动切换、上次接收、阈值、免责声明版本/哈希/确认时间、修订号 | `PitWallSettings.cs:5-36`、`SettingsRepository.cs` |
| `设置/ai.json`、`设置/ai-secret.dpapi` | AI 配置 JSON（schemaVersion 1，`mode`/`baseUrl`/`model`/`timeoutSeconds`/`revision`）与 DPAPI 密钥字节 | `Core/AiConfiguration.cs:10-18`、`Ai/AiStorage.cs:165-167` |
| `玩家档案/{F1 25｜F1 24｜F1 23}/profile-state.json`、`preferences.json` | 画像清理状态与独立偏好，JSON；按游戏目录 | `PlayerProfileStore.cs:84-89` |
| `比赛记录/{游戏}/{yyyy-MM-dd}/{赛道}/{场次类型}_{赛程}_{HH-mm-ss}/` | `manifest.json`（schemaVersion 1：场次、游戏、UID、状态、模拟标记、已提交圈/事件/原始段及其哈希与大小）；`laps/{圈号:D4}.json`；`events/{序号:D6}.json`；`raw/seg-{序号:D6}.jsonl.gz`（每行一个 `RawTelemetryFrame` JSON，gzip）；`snapshots/embedded.v1.json`（关闭时内嵌就绪/调教/策略/性能/实时计划副本）；`snapshots/review.v1.json`（按需生成的赛后总结） | `SessionStore.cs:24-54,340-390`、`SessionModels.cs`、`History/SessionSnapshotService.cs:189-192`、`SessionReviewService.cs:113,274-277` |
| `车队与车辆性能/{游戏}/{赛季}/{车队}/` | `snapshots/v{版本:D4}.json`（不可变性能快照）、`current.json`（当前指针） | `GarageStore.cs:18-54,111-119` |
| `调教方案/{游戏}/{赛道}/{setupId}/v{版本:D4}.json` | 不可变调教版本链（含 11 项建议/版本/父引用/目录版本等） | `SetupStore.cs:15-56,88-93` |
| `调教测试记录/{id}.json` | 单条测试记录（JSON，含当时固化的调教快照、天气/温度/圈速/主观反馈等，schemaVersion 1） | `SetupTestRecordStore.cs:79-107` |
| `比赛策略/{游戏}/{赛道}/{strategyId}/v{版本:D4}.json` | 不可变策略版本（主/备选、参数、依据、免责声明） | `StrategyStore.cs:15-50,90-95` |
| `备战方案/{游戏}/{赛道}/v{修订:D4}.json` | 追加式就绪方案修订，最新修订为当前 | `PreparedPlanStore.cs:6-30` |
| `比赛计划/{sessionId}/v{版本:D4}.json` | 追加式实时计划版本；`Current` 为最高版本 | `RacePlanStore.cs:6-36` |
| `赛道与损耗倍率/{游戏}/{赛道}/profile.v1.json`、`rates/{scope}.json` | 手动倍率/锁定在 profile；每个自动学习范围单独 JSON | `TrackRateStore.cs:13,186-201` |
| `对话和汇报记录/{yyyy-MM}/{conversationId}.json`、`对话和汇报记录/提案/{proposalId}.json` | 对话轮次/决策；策略提案记录（schemaVersion 1）；不含原始录音 | `AiRecordStores.cs:6-95,98-310` |
| `日志和备份/logs/launcher.log`、`garage-deletions.jsonl`、`history-deletions.jsonl`、`setup-test-deletions.jsonl` | 启动器日志（约 1 MB 轮转为 `.old`）；删除审计 JSONL | `Desktop/LauncherLog.cs:12-31`、`DeletionAuditLog.cs:21,63`、`SetupTestDeletionAuditLog.cs:21` |

### 4.4 备份、恢复与浏览器存储【现状】

- 手动备份/恢复：关闭程序后复制整个 `data/`；恢复前先另存当前 `data/` ；更高格式/损坏标记会拒绝加载并保留原资料。设置页“数据与备份”只显示数据目录、占用、打开目录和步骤说明；**无自动备份、无一键还原、无云同步**。依据 `SettingsPage.tsx:613-722`、`1.0.1 PRD §7.5-7.6`、`AC-traceability.md` AC-28/AC-29。
- **未发现**数据导出/导入接口或界面（在 `src/PitWall.Server/Endpoints` 与 `src/PitWall.Web/src/pages` 检索“导出/导入/Export/Import”无匹配）；这与 1.1.0 PRD 第 4.9 节/附录 C 把“导出/导入”列为 1.0.1 已有能力不一致，见第 8、10 节。
- 浏览器业务数据：服务端文件为唯一业务数据源；前端 `state/preparationStore.ts` 使用 `sessionStorage`（键 `pitwall-preparation-readiness`）保存就绪页的工作输入预览状态，不是业务数据；未发现 `localStorage` 业务存储。依据 `state/preparationStore.ts:42-56`、`Api/queries.ts`（React Query 缓存）。

---

## 5. AI 状态与能力边界、语音状态

### 5.1 工程师 AI【现状】

**配置与状态**

- 模式：`Unconnected`（默认）／`Local`／`External`；`timeoutSeconds` 默认 30、允许 1～120；非 `Unconnected` 时必须提供有效 HTTP/HTTPS `baseUrl`（不得含 UserInfo）与模型名。依据 `Core/AiConfiguration.cs:3-63`。
- 状态计算（`AiConfigService.GetStatus`）：未连接 → `Unconfigured`（提示内置算法继续）；已配置且密钥可读 → `Available`；密钥文件无法用当前 Windows 用户 DPAPI 解密 → `Unavailable`。**`Available` 只表示配置已保存且密钥可读，不代表刚刚探测过模型服务连通性**；实际失败在调用时发生。依据 `Ai/EngineerAi.cs:148-168`。
- 前端显示：`未连接 AI`／`本地模型`／`外部接口`／`暂时不可用`；`Available` 且非 `Unconnected` 才显示聊天输入。依据 `ui/EngineerPanel.tsx:288-295,511-538`。
- 公开状态 `GET /api/v1/ai/status` 仅返回 mode/model/state/message（`ViewData`），主机完整配置 `GET /api/v1/host/ai/status` 为主机专属；界面地址/密钥/修订不下发远端。依据 `Endpoints/AiEndpoints.cs:16-24`、`S5-partial.md`。

**客户端与调用**

- `OpenAiCompatibleClient`：向 `BaseUrl + "/chat/completions"` POST，`temperature=0`、`stream=false`；有密钥时 `Authorization: Bearer`；`HttpClient` 自身无限超时，由 `CancellationTokenSource` 按配置秒数取消；401/403、404、408/429、5xx 与断网分别给出中文错误；响应缺 `choices[0].message.content` 视为不可识别响应。依据 `Ai/EngineerAi.cs:27-112`。
- 只支持一次性非流式响应；没有流式输出、工具调用或其它供应商专用接口。

**AI 实际使用点（均由用户点击/提交触发，除按需生成历史总结外无自动调用）**

1. **文字问答**：`POST /api/v1/ai/chat`（`ViewData`，远端可用）；构建当前遥测状态与该页的 `AiFact` 事实包；`EngineerAiService` 校验模型返回 JSON 的引用 ID 与 Schema，失败时追加一次纠正提示后重试一次，仍失败则回退内置事实摘要（`UsedFallback=true`，状态 `Unavailable`）。依据 `AiEndpoints.cs:127-255`、`EngineerAi.cs:317-364`。
2. **结构化策略提案/试算**：当聊天请求带 `trialContext`（以已保存策略版本为基准）时，允许模型返回类型化调整（风险、偏好、圈速/进站损失/油耗/手动倍率、`extraLaps`、`pitAtLap`、`nextCompound` 等）；数值由服务端内置引擎重算，模型不计算结果；静态字段生成待采用/忽略的提案，动态字段只返回本地试算结果、不生成可采用提案、不保存；采用由服务端重新校验并新增策略版本、保留父版本。依据 `AiEndpoints.cs:156-215`、`Server/Ai/StrategyTrialService.cs`、`S5-partial.md`。
3. **无 AI 的内置试算**：工程师面板在 AI 不可用时仍会显示“未选择已保存策略作为试算基准”提示；保存策略作为基准后可运行“参数试算”“再跑 5 圈”“第 N 圈进站换硬胎”等内置试算（不调用 AI、不保存、不可采用）。依据 `EngineerPanel.tsx:420-476,535-540,566-610`、`S5-partial.md`、`AC-traceability.md` AC-22。
4. **历史赛后总结**：`POST /api/v1/history/{sessionId}/ai-summary`（`WriteNonDestructive`），基于已提交圈/事件/清单/内嵌副本构建事实包，AI 经引用/Schema 校验，失败/未配置回退内置规则摘要（非 AI）；写入 `比赛记录/.../snapshots/review.v1.json`，Active 场次拒绝；页面显示“AI 生成/内置规则摘要（非 AI）”、模型、依据、局限、降级原因，可重新生成覆盖上一份。依据 `HistoryEndpoints.cs:72-77`、`History/SessionReviewService.cs`、`AC-traceability.md` AC-25。

**落盘与记录**

- 每轮问答写入 `对话和汇报记录/{yyyy-MM}/{conversationId}.json`；采用/忽略/过期/拒绝决策追加到同一对话；提案写入 `对话和汇报记录/提案/{proposalId}.json`。依据 `AiRecordStores.cs`、`Endpoints/AiEndpoints.cs:217-242`。
- `/records` 仅主机可见（`ViewAiRecords`），展示对话轮次、引用、试算、决策、提案状态；`EngineerPanel` 中的“记录”链接也仅主机渲染。

**AI 能力边界与限制（当前事实）**

- 不连接 AI 时，画像、调校、策略、损耗、提醒、历史、内置试算继续工作（`EngineerPanel.tsx:524-538`、`ReadinessPanel.tsx:194-202`、`1.0.1 PRD §8 第 17 条`）。
- 不存在自动触发的无数据调校首推；`POST /api/v1/ai/chat` 仅在用户提交时调用。1.1.0 新增的“F1 23 无数据自动首推”属 G5，当前未实现。
- 无语音、无流式、无真实 AI 服务验收记录；FAKE 客户端/回环测试证据详见 `S5-partial.md`、`AC-traceability.md` AC-22/AC-23。
- 远端可见公开 AI 状态并可在可用时聊天；远端不可见完整配置、不能测试连接、不能查看 AI 记录。

### 5.2 语音【现状：未实现】

- `src/PitWall.Voice/PitWall.Voice.csproj` 为空壳（只有目标框架 `net10.0` 与对 Core/Contracts 的引用），目录内无任何 `.cs` 文件；`PitWall.sln` 和 `PitWall.Server.csproj` 引用它，但没有可调用实现。
- 设置页“语音与按键”仅渲染 `PendingSection`，文字为“语音只在本机使用，模型离线运行，原始录音不上传也不保存。没有可用工程师 AI 时语音入口保持不可用。”状态为“尚未选择音频设备与按键”；没有设备选择、按键绑定、连续对话或静音控件。依据 `SettingsPage.tsx:72-78`。
- 工程师面板“语音”胶囊始终显示 `待机`（静态），不反映任何真实语音状态。依据 `EngineerPanel.tsx:518-521`。
- 就绪检查明确显示“语音能力尚未实现；不影响本地调教、策略与就绪（非必需）”。依据 `ReadinessPanel.tsx:203-211`。
- 1.0.1 PRD §8 第 18 条与 AC-24 要求语音（按住说话、连续对话、按键绑定、静音等），但 [AC 追溯矩阵](<../AC-traceability.md>) AC-24 状态为“未实现”，`README.md:47-48,87` 也列为未完成。
- 【G1 约束】G1 只保留语音的**原状态与真实入口/说明**，不新增语音功能；1.1.0 的“明确不做”仍不包含语音新增（`G1` 计划第 3 节、1.1.0 PRD §6.2）。

---

## 6. 三种游戏支持状态与精确限制【现状】

编译期不可变支持目录 `src/PitWall.Core/TelemetrySupportCatalog.cs:52-86` 与 1.0.1 验证文档一致：

| 游戏 | 正式标签（`SupportKind`） | 合成帧验证 | 真实抓包签收 | Codec 版本 | 正式运行解码 | 证据/说明 |
|---|---:|---:|---:|---|---|---|
| F1 25 | 实时遥测（`IsBaselineException=true`） | 是 | **否** | `f1-25-udp/1` | 注册 F1 25 Codec | 保留 1.0.0 既有入口与标签；真实抓包缺口未关闭（`S2.md`、`docs/verification/1.0.1/README.md`） |
| F1 24 | 本地方案（`LocalPlan`） | 是 | **否** | `f1-24-udp/1` | **不注册** | 真实抓包未执行/未签收；正式运行收到 F1 24 UDP 只拒绝、不建场次（`docs/verification/1.0.1/f1-24.md`） |
| F1 23 | 实时遥测（`LiveTelemetry`） | 是 | **是（有限签收）** | `f1-23-udp/1` | 注册 F1 23 Codec | 用户依据 2026-12-30 上海站短程真实数据明确授权“直接签收，并改为实时遥测”（`docs/verification/1.0.1/f1-23.md`） |

**支持目录约束**

- 目录必须且只能包含 F1 25、F1 24、F1 23 各一项；F1 25 必须保留“唯一基线例外 + 实时遥测”；F1 23/F1 24 只有“合成帧验证 + 真实抓包签收 + 非空证据引用”全部成立才允许 `LiveTelemetry`，否则 `LocalPlan`。校验在构造时执行（`TelemetrySupportCatalog.cs:29-50,144-178`）。
- 生产默认只注册实时条目（F1 25、F1 23）；F1 24 不注册。`PitWallServerOptions.TelemetrySupport` 只供测试宿主注入，**没有设置项、环境变量、HTTP 或发行命令行可修改**（`PitWallServerOptions.cs:17-19`、`README.md:38`、`1.0.1/README.md:27-29`）。
- `TelemetryRuntime.ProcessLoopAsync` 在解码前检查所选默认游戏的 `SupportKind`；非实时条目只增加 `RejectedFrames` 并记录该游戏专门错误，不调用 Codec、不更新有效时间/场次（`TelemetryRuntime.cs:273-284`）。`README.md:38` 与测试记录确认 F1 24 收到 UDP 时拒绝且不建场次。
- F1 23/F1 24 各自拥有独立 `F123Codec`/`F124Codec`、独立协议来源、独立语义；F1 25 不加新游戏分支；生产默认注册表不含 F1 24（`1.0.1/README.md:25-33`）。

**三款的具体限制（逐条）**

- **F1 23（有限签收）**：仅覆盖 2026-12-30 18:16:53–18:17:26（UTC 10:16:53–10:17:26）收到的上海站短程真实帧：**692 有效帧**（Session 16、Lap Data 157、Event 205、Car Telemetry 157、Car Status 157）、拒绝帧 **795**、队列丢弃 0，`simulated=false`，会话 `StoppedIncomplete`；读取到上海国际赛车场、5 圈短赛程、场次类型 10（显示“未确认场次（R/R2/R3）”）、第 1/5 圈、第 18 位、C4、轮胎年龄 0、约 11.4 kg 燃油、阴天 18℃/赛道 26℃。**未覆盖**：完整圈、圈速/最快圈/分段/圈提交、进站/换胎、最终分类/方格旗、练习/排位、冲刺赛、湿地/降雨、安全车/VSC 真实场景；795 个拒绝帧未按类型逐项落盘；未取得游戏版本/补丁号与游戏内同屏截图。F1 23 的冲刺赛/正赛无独立协议字段，保持“未确认”。依据 `docs/verification/1.0.1/f1-23.md:44-91`、`evidence/f1-23-2026-12-30/manifest.json`。
- **F1 24（本地方案）**：仅有独立 Codec 与合成 UDP 帧验证；真实 PC 游戏抓包未执行，签收表全部“未执行/未签收”；正式目录不注册、生产收包拒绝。不得声称 F1 24 实时遥测已开放。依据 `docs/verification/1.0.1/f1-24.md:5-15,43-68`。
- **F1 25（既有标签/真实抓包缺口）**：保留 1.0.0 既有入口、Codec 与“实时遥测”标签，但真实抓包仍未签收；本版不关闭该缺口，也不新增“已真实验证”表述。依据 `TelemetrySupportCatalog.cs:54-64`、`1.0.1/README.md:9,75`、`AC-traceability.md` AC-42。
- 公共限制：三款共享的 `TelemetryModels` 目前只承载 Session/Lap/Telemetry/Status/Event/FinalClassification 六类目标包；F1 23/F1 24 的能力声明见各自 Codec。F1 23 的 `CarTelemetryData` 解码速度、油门、刹车、转向、挡位、转速、DRS、四轮刹车温度、四轮内外温度、发动机温度、四轮胎压；`CarStatusData` 有燃油、配方、年龄、ERS 焦耳/模式；**F1 23 Codec 没有车辆损伤包（CarDamage）分支**，`F123Codec.cs:102-117` 只接受包 ID 1/2/3/6/7/8；`TelemetryStatusDto`/`TelemetrySessionDto` 不含四轮磨损、刹车温度、部件损伤、ERS/超车等车辆状态面板字段。这属于 G2 待实现范围，当前不存在。

【G2 待办（非现状）】按 1.1.0 PRD §4.5/§7.4，仅 G2 在已重构实时页内加入车辆状态面板及必要且经核对的 F1 23 读取；不改变 F1 23 现有支持标签、不改 F1 24/25 支持状态。

---

## 7. 与 1.1.0 有关的现状：11 项调校、TrackProfile、实时摘要

### 7.1 调校目录（当前 11 项，全部游戏共用）【现状】

`src/PitWall.Engine/GameCatalog.cs:5-63`：

- 枚举 `SetupParameter` 共 **11 项**；`Baseline` 为 11 项定义；`GameSetupCatalog.All` 对 F1 25/F1 24/F1 23 都使用**同一份 `Baseline`**，版本为 `f1-25-setup-baseline/1` 等 `{game}-setup-baseline/1`，`VerifiedByGameUi=false`。

| 参数键 | 显示名 | 范围 | 步长 | 湿地敏感 | 依据 |
|---|---|---|---|---:|---|
| `FrontWing` | 前翼 | 0～50 | 1 | 是 | `GameCatalog.cs:44` |
| `RearWing` | 后翼 | 0～50 | 1 | 是 | `:45` |
| `OnThrottleDifferential` | 油门差速 | 10～100 | 5 | 否 | `:46` |
| `OffThrottleDifferential` | 收油差速 | 10–100 | 5 | 否 | `:47` |
| `FrontAntiRollBar` | 前防倾杆 | 1–11 | 1 | 否 | `:48` |
| `RearAntiRollBar` | 后防倾杆 | 1–11 | 1 | 否 | `:49` |
| `FrontRideHeight` | 前离地高度 | 1–11 | 1 | 是 | `:50` |
| `RearRideHeight` | 后离地高度 | 1–11 | 1 | 是 | `:51` |
| `BrakeBiasPercent` | 刹车偏置 | 50–70 | 0.5 | 是 | `:52` |
| `FrontTyrePressurePsi` | 前轮胎压 | 20–26 | 0.1 | 是 | `:53` |
| `RearTyrePressurePsi` | 后轮胎压 | 20–26 | 0.1 | 是 | `:54` |

- 前端 `SetupWorkbench.tsx:22-34` 硬编码同名 11 项锁定参数；完整当前值要求填满 11 项（`:447` 文案“请完整填写 11 项当前调教值”）；`SetupEngine.cs:88-128` 用目录校验 CurrentValues 并生成建议；`SetupStore.cs:22-28` 保存时校验建议数量与参数集合与当前目录一致。
- 前端调教、测试记录、性能引用、策略保存、倍率面板、车库调教库/策略库、画像、就绪方案都把 `"F1_25"` 写死（见第 2.4 节与 `7.4`）。因此在 1.0.1 界面里切换默认游戏为 F1 23/F1 24**不会**让这些本地调校/策略/画像操作改用相应游戏的目录；服务端 API 接受 `game` 参数，但当前前端固定传 `F1_25`。
- 该 11 项目录被所有游戏共用，**不是** F1 23 的 21 项目录：没有四轮独立胎压、前后倾角/前束、前后悬挂、刹车压力、载油量等 F1 23 字段，也没有合法档位/分组/版本绑定；`VerifiedByGameUi=false` 表示目录未在游戏 UI 核对。模型系数与症状方向同样未用真实 F1 25 核验（`AC-traceability.md` AC-15、README 当前状态）。

【G4 待办（非现状）】1.1.0 PRD §4.2 要求 F1 23 完整 20 项车辆参数 + 1 项载油量（21 项）、单位/方向/合法档位、四轮独立胎压，并支持手动推荐、锁定、测试、库、历史、AI 引用与旧方案只读兼容；F1 24/25 不继承 F1 23 规则。属 G4，当前未开始。

### 7.2 `TrackProfile`（当前仅 5 条 F1 25，均未核对）【现状】

`src/PitWall.Engine/GameCatalog.cs:65-85` 的 `TrackCatalog.Known`：

| 游戏 | 赛道 | 长度（m） | 进站损失（s） | 来源 | 已核对 |
|---|---|---:|---:|---|---:|
| F1 25 | 巴林国际赛道 | 5412 | 22 | 版本化目录基线，未完成全量游戏核对 | false |
| F1 25 | 上海国际赛车场 | 5451 | 23 | 同上 | false |
| F1 25 | 银石 | 5891 | 21 | 同上 | false |
| F1 25 | 蒙扎 | 5793 | 23 | 同上 | false |
| F1 25 | 新加坡滨海湾 | 4940 | 25 | 同上 | false |

- 恰好 **5 条**，全部 `F1_25`，`IsProfileVerified=false`；没有 F1 23/F1 24 的产品赛道条目，没有 26 条 F1 23 主赛道、三条附加赛道、来源标识、赛道特性输入或干湿基准。
- `TrackCatalog.Find(string trackName)` 仅按赛道名（序数比较）查询、**无游戏参数/隔离**；引擎只把它当“是否有版本化资料”的存在性检查：调教缺失时添加“该赛道没有版本化工程资料，使用通用基线并降低置信度”并把基础置信度乘 0.78（存在时 0.92），策略缺失时添加“该赛道没有版本化策略资料，使用通用基线”。**`LengthMetres`、`PitLaneLossSeconds` 在引擎中未被读取**（策略的进站损失取自策略请求/输入，不是 `TrackProfile`）。依据 `GameCatalog.cs:73-85`、`SetupEngine.cs:130-140`、`StrategyEngine.cs:197,329`。
- 前端调校、策略、车库、就绪、倍率页的赛道下拉都是 6 项固定列表（巴林/上海/银石/蒙扎/新加坡滨海湾/未收录测试赛道），与 `TrackProfile` 的 5 条不完全等同（多了测试项）；没有产品目录 API 或跨页统一目录。依据 `SetupWorkbench.tsx:21`、`StrategyWorkbench.tsx:10`、`GaragePanels.tsx`、`RatePanel.tsx`、`ReadinessPanel.tsx:45`。

【G3 待办（非现状）】1.1.0 PRD §4.3 要求 F1 23 的 26 条主赛道目录（含 3 条附加赛道标记）、每条来源、全部 26 条赛道特性输入、干湿基准规则与游戏隔离；产品目录与遥测原始赛道映射分责。属 G3，当前未开始。

### 7.3 实时摘要与遥测现状【现状】

- **实时通道**：`TelemetryRuntime` 通过 UDP 接收并按默认游戏的支持状态/Codec 解码；`LiveUpdateBroadcaster` 每 250ms 检查 `TelemetryStatusDto` 序列化是否变化，变化时经 SignalR `/hub/live` 广播 `telemetry`；`racePlan` 状态变化时广播；`LiveTelemetryBridge` 更新 React Query 缓存，断线自动重连并以 React Query 轮询为后备。依据 `Realtime/LiveUpdateBroadcaster.cs:19-58`、`LiveTelemetryBridge.tsx:21-47`。
- **摘要 DTO**（`src/PitWall.Contracts/TelemetryContracts.cs:17-56`）：`TelemetryStatusDto` 含 Receiving、Game、ConnectionState（Stopped/Waiting/Connected/Interrupted）、ListenAddress、Port、LastValidAt/LastErrorAt/LastError、Accepted/Rejected/Dropped 帧计数、Simulated、Session；`TelemetrySessionDto` 含 SessionId、HasActiveSession、Complete、TrackName、SessionType、RaceLength、TotalLaps、CurrentLap、Position、LastLapMs、BestLapMs、TyreCompound/TyreCompoundName、TyreAgeLaps、FuelKg、TrackTemperatureC、AirTemperatureC、Weather、SafetyCarStatus、OpponentPitEntries、PlayerPitEntries、Retirements、RecentValidLapTimesMs、RecentFuelSamplesKgPerLap。
- **页面实际展示**：驾驶台连接卡与场次卡（圈数/位置/最后/最快圈/轮胎年龄/燃油/天气温度）、提醒、实时计划；工程师面板（AI/内置试算）。**未发现**完整车辆状态面板（自绘俯视车辆、四轮独立磨损/温度、刹车温度、发动机温度、部件损伤、电池/ERS、挡位/速度/转速/刹车/油门/超车等面板），也没有把 `CarTelemetryData` 的刹车温度、轮胎内外温度、发动机温度、四轮胎压暴露到前端实时摘要 DTO/页面；`CarDamage` 包未解码。G2 计划明确 `TelemetryModels.cs`、`SessionAssembler.cs`、`TelemetryContracts.cs` 与实时流需新增只读车辆状态模型/DTO，当前没有。
- 已有遥测/计划相关真实回环测试（合成帧）与模拟数据不能当作真实游戏车辆状态验证；真实 F1 23 摘要数据只到有限签收范围（见第 6 节）。

### 7.4 其它与 1.1.0 相关的当前事实

- 前端所有“本地调校/策略/车库/画像/就绪/倍率”请求固定 `F1_25`（见 7.1）；历史列表筛选支持三游戏，但其实时归档是否产生由支持目录决定。
- AI 自动首推（无数据时自动生成 F1 23 21 项推荐草案、AI 优先/算法回退、不保存/不覆盖、与聊天框互不影响）**当前不存在**；现有 AI 仅在用户提问/试算时调用，只有手动生成调校（`SetupWorkbench` 需点击生成）。属 G5。
- 当前没有任何 1.1.0 七页导航、统一新外壳、声明与帮助页、全局 AI 聊天框的 G1 专门行为/验收（当前 `EngineerPanel` 壳层单实例是 1.0.1 原有实现，不等于 G1 已完成）。
- 当前 `uiStore` 的工程师面板折叠状态是内存态，刷新重置；`preparationStore` 就绪预览使用 sessionStorage；聊天消息/草稿在 `EngineerPanel` 本地 state，刷新即丢失当前视图（服务器对话记录仍保留）。这些现状在 G1 AC-AI-02/03/05 的连续性验收下需要重新核对，本清单不把现状当作 G1 通过。

---

## 8. 现有验证记录与已知缺口

### 8.1 现有验证记录（文档记载，不等于本次实测）

| 记录 | 日期/性质 | 文档记载的结果摘要 |
|---|---|---|
| [S1.md](<../S1.md>) | 2026-12-29～30，退出码 0 | 记录当时 Core/Storage 51、Kestrel/Server 13、前端组件 7、Chromium E2E 3 通过；生产构建/桌面输出成功 |
| [S2.md](<../S2.md>) | 2026-12-29，退出码 0 | Core/Storage 51、Server 18、Telemetry/Storage 21、前端组件 9、E2E 4 通过 |
| [S3-partial.md](<../S3-partial.md>) | 2026-12-29，阶段进行中，退出码 0 | 记录合计 141 通过（Engine 19、Storage 6、Server 6、前端 14 等） |
| [S4-partial.md](<../S4-partial.md>) | 2026-12-29～30，阶段进行中，退出码 0 | 记录合计 296 通过（Core 51、Server 72、Telemetry/Storage 39、Engine 54、前端 63、E2E 17）；策略/倍率/实时计划/历史/提醒等；阶段未完成 |
| [S5-partial.md](<../S5-partial.md>) | 2026-12-29～30，阶段进行中，退出码 0 | AI 配置、密钥、兼容客户端、引用校验/重试/回退、试算/提案、对话/记录、远端边界等；只用假兼容客户端；阶段未完成 |
| [S6-package-candidate.md](<../S6-package-candidate.md>) | 2026-12-30，开发候选/非发布 | 框架依赖候选：zip 1,160,529 字节、SHA-256 `2a96890af778b6df52d0e43e4d74beae27ab70afa82382388df20cbb8760a313`；隔离冒烟与 47 文件自检通过；不是安装器、不是自包含、不是 G4～G7 签收 |
| [1.0.1/README.md](<../1.0.1/README.md>) | 2026-12-30 | 记载 1.0.1 最后一次完整门禁退出码 0：.NET **258**（Core 63、Server 80、Telemetry/Storage 56、Engine 58、Desktop Runtime 1）+ 前端组件 **70**（20 个测试文件）+ Chromium E2E **20** = **348 通过，0 失败，0 跳过**；明确 F1 23 有限签收、F1 24 本地方案、F1 25 缺口；1.0.1 总体未签收 |
| [AC-traceability.md](<../AC-traceability.md>) | 2026-12-30 快照 | 1.0.0 原矩阵 + 1.0.1 增量复评；列明 AC-01～AC-44 现状；总体**未签收**，没有 AC 标记全部通过/已签收；语音 AC-24 未实现 |
| [f1-23.md](<../1.0.1/f1-23.md>)、[f1-24.md](<../1.0.1/f1-24.md>) | 2026-12-30 | F1 23 有限签收范围与未覆盖项；F1 24 合成通过、真实抓包未执行/未签收 |
| [protocol-f1-23.md](<../1.0.1/protocol-f1-23.md>)、[protocol-f1-24.md](<../1.0.1/protocol-f1-24.md>) | 2026-12-30 | F1 23/F1 24 UDP 规范、包表、偏移、前身对照与差异；文档成文时尚未真实抓包，后续签收状态以 f1-23 记录/支持目录为准 |
| [evidence/f1-23-2026-12-30](<../1.0.1/evidence/f1-23-2026-12-30/README.md>) | 2026-12-30 | 真实有效帧只读证据（manifest、raw/seg-*.jsonl.gz、events、snapshots）；692 有效帧；原始清单 SHA-256 `c31f5d6a00f74d09b8a5319d4b0b8c354415364f9535b2da94896883721ca4d7` |
| 项目 [README.md](<../../../README.md>) | 1.0.1 发布说明 | 记录相同 348 汇总、候选/副本、已知缺口；另称运行副本位于 `D:\Works\PitWall-1.0.1`（本次环境不存在） |

> **重要：** 上述 348 是 2026-12-30 文档记载的最后一次完整运行结果，本次 D0-01 未运行 `scripts/test.ps1` 或任何构建/测试/启动命令，不能把 348 当作当前工作树的实测结果。当前实际命令、环境、耗时、失败项应由 D0-04 另行采集并写入基线与证据。

### 8.2 已知缺口（按来源）

1. **1.0.1 总体未签收**：AC-08 完整场景矩阵、AC-32 总体完成判定未通过；没有 AC 可标“全部通过/已签收”。依据 `docs/verification/1.0.1/README.md:9-10,71-76`、`AC-traceability.md:18-19,33,40`。
2. **真实抓包缺口**：F1 25 真实抓包未签收；F1 24 真实抓包未执行（保持本地方案、正式拒绝 UDP）；F1 23 仅有限签收（未覆盖完整圈、圈速/分段、进站/换胎、最终分类/方格旗、练习/排位、冲刺赛、湿地/安全车、游戏版本/补丁号/游戏内截图；795 个拒绝帧未分类；冲刺/正赛未确认）。依据第 6 节。
3. **语音未实现**：`PitWall.Voice` 占位、设置页占位、工程师面板静态状态、就绪页明示未实现；与 1.0.1 PRD §8 第 18 条/AC-24 的差距保持。依据 `AC-traceability.md:69`、`ReadinessPanel.tsx:203-211`、项目 `README.md:47-48,87`。
4. **AI 真实验收缺口**：真实本地/外部兼容模型端点未验收，只有假兼容客户端/回环证据；AI 动态试算仅覆盖 `extraLaps`/`pitAtLap`/`nextCompound` 三个受支持字段（从当前比赛圈继续、后续每次进站逐一指定、指定圈降雨/安全车等仍未实现）；无流式输出。依据 `AC-traceability.md` AC-22、`S5-partial.md`、项目 `README.md:47-48`。
5. **发布/环境门禁缺口**：无安装器、无自包含发布、无代码签名、未在干净 Windows 10/11 运行、未在真实手机/真实硬件验证、无外部门禁/发布审阅；`dist/candidate` 仅为框架依赖开发候选。依据 `S6-package-candidate.md`、`1.0.1/README.md:62-76`、项目 `README.md:49-50,86-87`。
6. **迁移/恢复/升级演练缺口**：关闭程序复制/换回 `data/`、损坏/更高格式备份拒绝、DPAPI 换机/换用户不可解、覆盖升级/迁移前副本/回滚等手工演练未完成（AC-28/AC-29）。依据 `AC-traceability.md:73-74`。
7. **目录/模型未核对**：11 项调校目录 `VerifiedByGameUi=false`；模型系数、症状方向与范围未用真实 F1 25 核验；测试记录依赖手工输入，未从真实场次自动提取（AC-15）。依据 `GameCatalog.cs:36-39,57-59`、`AC-traceability.md:60`、项目 `README.md:42`。
8. **代码/文案与文档不一致（仅记录，不修复）**：
   - 默认遥测端口：代码/README/启动窗口 20777，1.0.1 PRD §2.4/§5.8/§8/AC-04 写 20778（见 4.1、10）。
   - 1.1.0 PRD §4.9/附录 C 将“轮胎/燃油分析、遥测曲线、演示/手动输入、计划导出、数据导出/导入、Top 3”等表述为 1.0.1 已有能力，但当前 `src/PitWall.Web/src/*` 与 `src/PitWall.Server/Endpoints` 中检索不到对应组件/接口（`AC-traceability` 也只记录已实现的部分）；具体取舍需用户确认（见第 10 节）。
   - `GaragePage.tsx:17-19` 文案“清空画像与删除比赛尚未开放”与 `ProfilePage`/`HistoryPage`/服务端已实现的主机清空画像、删除场次不符（旧文案）。
   - `DashboardPage.tsx:111,115` 连接卡显示固定 `TCP 8710` / `UDP 20777`，不读取自定义端口；`:201` “尚未保存就绪方案”为固定文本，不反映已保存修订。
   - `ReadinessPanel.tsx:45-47`、`ProfilePage.tsx:109-112`、`GaragePanels.tsx:39-40,174-176`、`RatePanel.tsx:53-56`、`StrategyLibraryPanel.tsx:50-52`、`StrategyWorkbench.tsx:10,85`、`SetupWorkbench.tsx:21-34,115-120` 硬编码 `F1_25`/固定赛道列表；默认游戏切换不影响这些本地工作台。
   - 1.0.1 PRD §2.2 要求的其它页面“比赛进行中 · 返回驾驶台”常驻提示未在 `AppShell` 实现（AC-30 已记录历史页该提示未实现）。
   - `F123Codec.cs:25,36` 能力说明仍写“真实抓包尚未签收”，而同一文件 `VerifiedByRealCapture=true`（`:42`）及支持目录/F1 23 验证记录均为“有限签收”；属说明文字滞后（不改变支持状态与行为）。
   - `DashboardPage`/`AppShell` 的固定 20777 与默认值一致，但 1.0.1 PRD 的 20778 若被采纳为基线，则会构成界面/默认值冲突；等待用户裁定。
9. **通用约定文件缺失**：源码内无 `AGENTS.md`、`project.config.json`、`scripts/release-local.ps1`（见 1.4）；这是工具链/收尾流程缺口，不是产品行为。
10. **环境观察未核实项**：运行副本 `D:\Works\PitWall-1.0.1` 当前不存在；`dist/candidate/PitWall-1.1.0-...` 命名产物来源/内容未核实（见 1.5、10）。

---

## 9. 现状事实与 G1 待迁移范围 / 后续门禁范围

> 本节明确分隔：左列是本次实际核对到的 1.0.1 现状；中列 G1 与右列 G2–G6 均为**计划中的未来范围，当前未开始、未实现、未通过**。G0 未获用户确认前，不启动 G1 任何实现。

| 领域 | 【现状事实】1.0.1 实际（1.0.1 工作树/1.0.1 文档） | 【G1 待迁移范围】界面重构与全局 AI 聊天框（未开始） | 【后续门禁】G2–G6（未开始） |
|---|---|---|---|
| 一级导航与外壳 | 5 项主导航（驾驶台/备战/历史/我的驾驶/车库）+ 设置、主机记录、免责声明链接；7 个页面路由 + 404；无“总览/调教/赛道/计划/实时/数据/声明与帮助”七页 | 七页一级导航、全站外壳、顶栏上下文/状态、旧地址迁移、响应式/可访问性、目标视觉 token；所有 1.0.1 功能有真实入口且不丢权限/业务；建立单一路由表 | G2–G5 只在 G1 壳层与页面内接入各自内容；G6 全量复核与红线审计 |
| 首次使用与免责声明 | `FirstRunGate`（主机）/`RemoteWaiting`（远端）；免责声明入口在设置“关于与免责声明”、脚注链接；声明版本 1.0 | 保留首次门禁与已有声明内容/入口；新增“声明与帮助”一级页承载既有声明与帮助（G1 范围）；不提前写入后续未实现能力的说明 | G5 自动首推上线时更新相关披露（D5-07）；G6 复核 |
| 总览/驾驶台 | 现有连接控制、场次摘要、提醒、实时计划、三步开始；未实现轮胎/燃油分析、遥测曲线、演示/手动输入等 PRD 4.9 所列项（以实际代码为准） | 把现有 1.0.1 能力迁入“总览”目标层次；不新增目标图中无真实来源的控件；不提前填写车辆/赛道/调校/首推 | G2 车辆状态面板在“实时”；G3/G4 赛道/调校内容由对应页接入；G5 自动首推不在总览 |
| 备战/调教/策略/计划 | `/prepare` 三视图（就绪、调教生成与版本、策略与赛道倍率）；11 项共用目录；生成/保存/锁定/测试记录/版本/性能引用/就绪；前端固定 `F1_25`；赛道固定 6 项 | 把现有调校、测试与校准、策略/倍率、就绪和性能入口迁入“调教/计划/数据”等目标层次；保留现有字段、规则、目标、流程与权限；**不提前做 21 项或自动首推** | G3：F1 23 26 条赛道/特性/基准；G4：F1 23 21 项目录、手动推荐/锁定/测试/库/历史/AI 引用/旧数据兼容；G5：无数据自动首推（必须用 G3 特性与 G4 目录） |
| 赛道 | 前端固定 6 项赛道下拉（含测试项）；`TrackCatalog` 仅 5 条 F1 25 `TrackProfile`，未核对；无产品目录 API、无 26 条 F1 23 赛道、无特性/基准 | 保留现有赛道选择、显示、搜索/来源（如有）与计划输入；不提前补 26 条、不造假数据 | G3 建 F1 23 26 条主赛道、三条附加标记、来源、全部特性输入、干湿基准与游戏隔离；不改遥测原始赛道映射 |
| 实时 | 等待/接收、摘要、离线提醒、实时计划、工程师面板中的 AI 试算/提案；无车辆状态面板；F1 23 不解析 CarDamage，`TelemetrySessionDto` 无四轮/损伤/ERS 面板字段 | 迁移现有等待/接收、摘要、提醒、重规划、试算、AI 提案/结束流程；**不含车辆状态面板**，不得用假读数占位 | G2 在已重构实时页接入车辆状态面板及必要经核对 F1 23 读取；不改其它游戏支持状态/Codec；不做历史高频/回放/预测 |
| 历史/车库/我的驾驶/数据 | 实际实现的列表/筛选、单场复盘（逐圈/事件/原始段/内嵌快照/执行对照/赛后总结）、删除确认；性能/调教库/策略库；画像/偏好/清空确认；设置/数据与备份（手动复制 data）；主机/远端权限边界 | 把这些旧功能与入口迁移到“数据/声明与帮助/总览/调教/计划”等目标位置，保持真实入口、操作前提、结果、确认与远端边界；保留旧地址可达；不丢测试记录、库、备份说明、AI 记录 | G3/G4 涉及赛道/调校数据时同步兼容旧数据/旧方案（G4 旧方案只读、复制规则、目录版本）；G6 全量回归与数据/权限复核 |
| AI 与全局聊天框 | `EngineerPanel` 在壳层单实例挂载（1.0.1 原有）；折叠/会话状态内存，聊天/草稿在组件 state；AI 手动触发、兜底、提案/试算/记录/历史总结；无自动首推、无语音、无流式 | 建立七页共用的**一个**全局 AI 聊天框：独立开合、切页不重建、不自动开关、保留对话/草稿/滚动/进行中请求/错误/待处理提案；桌面非模态、手机可关、可访问性；原 AI 规则/降级/提案不变；不接尚不存在的自动首推 | G5 增加唯一自动调用（F1 23 无数据首推）并专项验证与聊天框互不影响；不新增其它 AI 行为/供应商 |
| 语音 | 未实现：Voice 空项目、设置占位、就绪明示未实现、面板静态“待机” | 保留语音原状态与真实入口/说明，不新增语音功能，不把未来语音写成已可用 | G2–G5 不改语音状态；1.1.0 明确不做语音新增（PRD §6.2） |
| 游戏支持与权限/默认值 | F1 23 实时（有限签收）、F1 24 本地方案、F1 25 实时标签（真实抓包缺口）；主机/远端 16 能力边界；默认端口/数据位置/权限规则见第 3、4 节 | 保持三款支持标签、后端解码能力、权限、默认端口、默认游戏、数据位置、敏感入口位置不变；不新增端口/权限/存储位置/登录/云同步 | G2–G5 不改其它游戏支持状态、不改默认值/权限/数据位置；G6 复核全部 AC、红线与最终用户确认 |
| 验证状态 | 历史记录 348 仅文档；1.0.1 总体未签收；当前工具/副本状态见第 1、8 节 | G1 验收以 G0 核对的 1.0.1 现有功能为准（AC-UI-01～10、AC-AI-01～07、G1-GATE-01）；不得用目标图未实现内容填图 | G2 AC-VEH-01～12；G3 AC-TRK-01～07 + G3-GATE-01；G4 AC-SET-01～10；G5 AC-SET-11～18、AC-AI-08～09；G6 AC-SCOPE-01～05、AC-DATA-01～05 及全部 AC 复验 |

**G0 当前红线说明：** 本次 D0-01 没有修改上述任何产品行为；G1 及以后均未开始。只有用户明确确认“G0 通过”后才可进入 G1（`G0-范围冻结与基线盘点.md:48-54`、`00-总览与执行总则.md:50-67`）。

---

## 10. G0-01 状态与未确定事实

### 10.1 G0-01 状态

- **D0-01 交付物：本文件已形成；G0-01 状态 = 待用户验收。**
- 本文件不代表 G0 通过，也不代表 G0-02（影响面/ADR）、G0-03（AC 映射/模板）、G0-04（工具与实测基线）完成；这些由对应任务另行交付。
- 用户验收前不进入 G1；未获用户确认前不因本清单发现的问题自行修复、删需求、改代码、改数据或改界面。

### 10.2 未确定事实（需用户/主代理确认，不在 G0-01 自行裁定）

1. **默认游戏数据端口口径**：代码/README/启动窗口/测试 = UDP **20777**；1.0.1 PRD §2.4/§5.8/§8/AC-04 = UDP **20778**。本次只如实列出，需确认以哪一份为 1.0.1 基线口径；不修改默认值或文档。
2. **1.1.0 PRD §4.9/附录 C 所列 1.0.1 能力与当前代码不一致**：轮胎/燃油分析、遥测曲线、演示/手动输入、计划导出/Top 3、数据导出/导入等在当前 `src/PitWall.Web/src`/`src/PitWall.Server/Endpoints` 未找到实现或入口（G0 未改任何代码）。这些项是否属于 G1“必须保留”的 1.0.1 基线、还是记录为历史未实现缺口，需要用户按 PRD 变更/确认流程裁定；在确认前不得把“按目标图补做”或“直接删除”当作已授权。
3. **运行副本缺失**：文档称当前运行副本为 `D:\Works\PitWall-1.0.1`，本次 `Test-Path` 为 False；无法核对运行副本二进制哈希、数据与启动状态。需确认副本是否置于他处/需由谁提供，才能完成 D0-04 的副本与本机基线核对。
4. **`dist/candidate/PitWall-1.1.0-win-x64-framework-dependent/` 及 zip**：为 Git 忽略产物，时间戳早于 1.0.1 候选；本次未核实其来源、内容、版本字符串或是否包含未来功能。不得据其存在推断 1.1.0 已实现或已验收；需确认是否清理/归档或由何处生成。
5. **通用约定文件缺失的处理**：源码项目无 `AGENTS.md`、`project.config.json`、`scripts/release-local.ps1`（也无根样板 README 所列其它收尾脚本）。根 `AGENTS.md` 要求代码改动后通过该脚本构建→测试→安装→校验；本项目后续 G1 及以后如何满足这一收尾约定、是否需在后续阶段补建配置/脚本，需要用户在范围/工具链决定中明确（G0 不创建这些文件）。
6. **当前实测基线尚未取得**：本任务未运行任何构建/测试/启动/冒烟；`scripts/test.ps1` 实际退出码、耗时、失败/跳过、环境限制与当前副本状态须由 D0-04 采集；历史 348 不能冒充当前结果。另需确认测试是否允许在当前工作区执行或必须在隔离副本执行（主代理正在副本中跑测试）。
7. **F1 23 真实抓包的不可补证项**：游戏版本/补丁号、游戏内同屏截图未取得；795 个拒绝帧未按包类型逐项落盘；完整圈/进站/最终分类/练习排位/冲刺/湿地/安全车场景未覆盖；冲刺/正赛区分未确认。这些是既有签收限制，不是本任务新发现的事实；后续完整 AC-08 如何补证需用户安排，不自行伪造。
8. **文档差异/旧文案的处置**：`GaragePage` 旧提示、`DashboardPage` 固定端口/就绪文本、`F123Codec` 滞后能力说明、1.0.1 PRD/1.1.0 PRD 与实现的口径差异等，本次只登记为已知缺口；是否在 G1 或后续门禁修复、以及是否属于允许范围，需用户按变更控制确认，G0 不顺手修复。
9. **G0 用户验收本身**：G0-01 目前没有用户“通过”记录；G0 整体是否通过、能否进入 G1，待用户审阅 G0 包后明确确认。在此之前 G1 不得启动。

---

**文档结束。** 本文件为 D0-01 基线清单交付物；G0-01 待用户验收，未确定事实保持开放，不改变任何现有行为。
