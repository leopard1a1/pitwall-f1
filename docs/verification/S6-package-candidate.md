# S6 打包候选验证记录（开发候选，非发布签收）

日期：2026-12-30（第 28 轮起步，第 29 轮补充候选运行冒烟，第 30 轮随实时计划差异 UI 重新打包，第 31 轮随历史内嵌副本重新打包，第 32 轮随历史车辆性能快照内嵌重新打包，第 33 轮随玩家进站事件/计划执行对照重新打包，第 34～35 轮随历史赛后总结（AI/内置回退）重新打包，第 36 轮随数据与备份设置页重新打包，第 37 轮随“再跑 N 圈”试算重新打包，第 38 轮随使用说明/第三方组件清单随包发布重新打包，第 39 轮随无 AI 内置试算入口重新打包，第 40 轮随指定首次进站/首停后配方试算重新打包，第 41 轮随动态场景快捷按钮重新打包，第 42 轮随 AI 动态试算字段映射重新打包，第 43 轮随玩家/对手进站触发实时计划重新打包，第 44 轮随真实 UDP 进站集成测试与候选说明重新打包，第 45 轮随每圈完成触发与文档重新打包，第 46 轮随 RTMT 退赛事件接入与文档重新打包，第 47 轮随策略油耗持久化与燃油余量触发重新打包，第 48 轮随基准圈速/有效圈节奏偏差重新打包，第 49 轮随实际单圈油耗中位数优先与自动空闲端口冒烟重新打包，第 50 轮随历史删除级联清理实时计划重新打包，第 51 轮随实时计划阈值配置化重新打包，第 52 轮随计划版本阈值记录与阈值变更触发重新打包，第 53 轮随 SignalR 实时计划推送重新打包，第 54 轮随实际油耗采样规则配置化重新打包，吸收阶段一随调教模型/症状诊断/测试记录与文档重新打包）。范围：生成框架依赖的桌面构建候选、文件清单与哈希自检、候选说明与发布文档，以及**在隔离目录中对候选可执行文件的真实启动冒烟**。不是安装器、不是自包含发布，也不是 G4～G7 签收。

## 1.0.1 F1 24 / F1 23 独立遥测 Codec（当前候选）

- 打包与自检：`PitWall-1.0.1-win-x64-framework-dependent.zip` **1,160,529 字节**，SHA-256 `2a96890af778b6df52d0e43e4d74beae27ab70afa82382388df20cbb8760a313`；清单 45 文件、候选目录 47 文件；`scripts/package.ps1` 文件存在/大小/哈希与 `SHA256SUMS.txt` 自检通过。
- 隔离冒烟：`scripts/smoke-candidate.ps1` 复制到 `.tools` 后真实启动候选 `PitWall.exe`；首页/引导 200、`appVersion=1.0.1`、F1 25 与 F1 23 实时、F1 24 本地方案、构建 JS 可取、隔离数据目录初始化、候选目录 47 文件未变、停止后 TCP 端口释放。
- 正常目录副本：新候选程序文件复制到 `D:\Works\PitWall-1.0.1`，`PitWall.dll` SHA-256 与候选一致（`49DEF5A7A388875C656FDC2056E93F50F37F36514AD46074DB0CAFD87B427EFB`）。更新后实际启动副本 exe，引导接口确认 `appVersion=1.0.1`、F1 25 实时、F1 23 实时、F1 24 本地方案；副本 47 个程序/清单文件完整。未从 `dist` 直接运行验收。
- F1 23 真实抓包和用户直接决定的有限签收见 [F1 23 记录](1.0.1/f1-23.md) 与 [原始证据](1.0.1/evidence/f1-23-2026-12-30/manifest.json)；未覆盖完整圈、进站、最终分类等场景，仍在文档中明确保留。副本测试后已停止进程并清理测试 `data`；正式候选不含 TestHost 的替代支持目录开关。
- 完整门禁：.NET 258、前端组件 70、Chromium E2E 20，合计 348 通过，0 失败/0 跳过。详见 [1.0.1 验证总览](1.0.1/README.md)、[F1 24](1.0.1/f1-24.md) 与 [F1 23](1.0.1/f1-23.md)；1.0.0 运行体验修复与历史记录保留在下方。

## 1.0.0 单窗口控制台（当时版本，版本按用户要求固定为 1.0.0）

- 单窗口：启动前配置与运行控制合并在唯一 `PitWall 控制台`；未启动时同窗显示游戏/端口字段和“保存并启动”，成功后原地切换为运行 URL、打开 PitWall/打开日志/重启/退出并停止服务。运行中修改字段会提示待重启；重启服务保存当前字段并在同一进程内停止/启动宿主，窗口不关闭、不创建第二个窗口。关闭 X 在运行中隐藏到托盘，停止态退出。
- 标题栏：恢复标准最小化、最大化/还原、关闭三按钮（MinimizeBox/MaximizeBox 启用、Sizable、最小尺寸）；最小化只到任务栏，托盘菜单“打开控制台”恢复同一窗体。
- 运行时测试：新增 `PitWall.Desktop.Tests`，通过真实 `PitWallRuntime` 验证启动、换端口重启、旧端口释放、停止及资源释放；完整门禁 .NET **229**（Core 51、Server 75、Telemetry/Storage 44、Engine 58、Desktop Runtime 1）+ 前端 **68** + E2E **18** = **315 通过，0 失败/0 跳过**。
- 最终打包：`PitWall-1.0.0-win-x64-framework-dependent.zip` **1,139,806 字节**，SHA-256 `cbd23494e6e5a4dc4da73bc4bb26ea2ea5cdd6cdbd16d678420aeb9ca5d8f10d`；清单 **45** 文件、候选目录 **47** 文件；`CANDIDATE.json` generatedAtUtc `2026-12-30T08:22:15Z`；最终冒烟在端口 54340 通过（47 文件未变、端口释放）。
- 运行副本：`D:\Works\PitWall-1.0.0`，程序 DLL 与候选哈希一致，保留原有 `data`。
- 版本：代码、候选、窗口标题/关于页和文档均为 **1.0.0**；未获用户同意不修改版本号。
- 验证边界：Windows CUA 权限审批超时，未自动点击最终统一窗口进行截图级实机走查；已由同进程运行时集成测试、完整门禁、候选编译/冒烟与实际低层窗口启动测试支撑。最终鼠标视觉交互请从 `D:\Works\PitWall-1.0.0\PitWall.exe` 正常启动确认。

## 1.1.0 前身视觉移植、深色控制台与游戏选择（历史）

- 界面：前身样式令牌/品牌标记/自有图标导入当前 React 项目；顶栏 58px、侧栏 218px、两栏主布局、旧式品牌标记、卡片/红色强调；工程师面板由固定右栏改为右侧抽屉（顶栏或移动端入口，关闭和 Esc），保留 AI 对话、内置试算和提案；主机侧栏增加“记录”入口，远端不显示。
- 启动：浅色启动设置已被深色“PitWall 1.1.0 · 启动设置”替代，字段包含游戏选择（F1 25 实时遥测支持；F1 24/23 本地默认游戏、遥测未支持）、网页 TCP 和游戏 UDP；默认 8710/20777，保留绑定检查与手动修改。`--skip-startup-dialog` 仍用于无人值守冒烟。
- 控制台：启动后显示深色“PitWall 控制台”（标题、青色运行 URL、当前游戏/端口、托盘提示或动态受限模式提示、四按钮：打开 PitWall、打开日志、重启服务、退出并停止服务）；关闭窗口隐藏到托盘。`launcher.log` 仅记录启停/端口/游戏，不含秘密。
- 托盘/重启：右键新增“打开控制台”；重启继续使用新进程等待旧 PID 释放数据锁/端口的机制，子进程以 `--auto-start` 自动启动并恢复控制台；接收中拒绝重启。实机验证保存并重启后控制台重新出现、新进程在 8710 启动。
- 实机：从 `D:\Works\PitWall-1.1.0` 启动深色启动设置，游戏从 F1 24 切换为 F1 25（下拉标签与保存值均确认）、端口保持 8710/20777，启动成功；运行控制台截图确认文字完整显示；Windows NotifyIconSettings 存在 `D:\Works\PitWall-1.1.0\PitWall.exe` 条目（UID=1）；服务重启后 PID 30216、版本 1.1.0。
- 完整门禁：`scripts/test.ps1` 退出码 0；.NET **228**（Core 51、Server 75、Telemetry/Storage 44、Engine 58）+ 前端组件 **68** + Chromium E2E **18** = **314 通过，0 失败/0 跳过**。
- 最终打包：`scripts/package.ps1 -SkipWebBuild` 退出码 0；清单 **45** 文件、候选目录 **47** 文件（新增前身 PitWall 自有品牌资产）；zip `PitWall-1.1.0-win-x64-framework-dependent.zip` **1,125,914 字节**，SHA-256 `c70bd0189cbe3d47612dbf8cd1af108f0a7fd46ed5175b216135de80d44511c4`；`CANDIDATE.json` generatedAtUtc `2026-12-30T07:52:10Z`。最终冒烟在空闲端口 52691 通过（首页 508 字节、JS `index-rPx-hHsQ.js` 526,049 字符、候选目录 47 文件不变、端口释放）。
- 边界：React 页面保留当前功能/路由/数据流，只移植前身外壳、品牌与共享视觉，不复制前身 Node/原生 JS DOM；未增加 F1 24/23 实时解码器；外部设备/真实游戏/干净机门禁仍未签收。

## 1.0.1 体验修复候选（历史）

- 需求：正常启动显示独立端口设置界面（网页 TCP 默认 8710、游戏 UDP 默认 20777，均可手动修改）；设置页端口可编辑并支持“保存并重启本机服务”；托盘图标与右键菜单可用；备战改为下拉菜单的独立页面。
- 实现：`PitWall.Desktop/StartupSettingsForm.cs` 启动前端口设置与绑定检查；`Program` 支持进程内服务重启、子实例等待旧进程退出与 `--skip-startup-dialog` 自动化开关；托盘右键菜单增加“打开连接设置”“重启本机服务”；`/api/v1/system/restart` 主机专属并拒绝接收中重启；备战页 `?view=readiness|setup|strategy` 三个独立可见页面（就绪状态所需状态保存在 sessionStorage 并在后台挂载隐藏页）。
- 完整门禁：`scripts/test.ps1` 退出码 0；.NET **228**（Core 51、Server 75、Telemetry/Storage 44、Engine 58）+ 前端组件 **68** + Chromium E2E **18** = **314 通过，0 失败/0 跳过**。最终一次运行前出现过一次既有历史快照文件测试的瞬时竞态，立即重跑全部通过。
- 最终打包：`scripts/package.ps1 -SkipWebBuild` 退出码 0，候选 **31** 清单文件、目录 **33** 文件；zip `PitWall-1.0.1-win-x64-framework-dependent.zip` **819,001 字节**，SHA-256 `adefcc044c3b20243a058cd6e7127a3b58124d7b474e4dd4ce9ea47663645c7b`；`CANDIDATE.json` generatedAtUtc `2026-12-30T07:14:53Z`。
- 隔离冒烟：`scripts/smoke-candidate.ps1` 退出码 0（端口 58114，Javascript `index-DIIPr9OM.js` 526,087 字符，33 文件未变，端口释放）。冒烟以 `--no-browser --skip-startup-dialog` 直接使用预置端口启动。
- 本机运行副本：`D:\Works\PitWall-1.0.1`（工作区外，避免 DSH 工作区 Low 完整性影响托盘）。实际从该副本启动，观察到独立“PitWall 1.0.1 · 启动设置”窗口，默认 8710 / 20777；手动改为 8721 / 20779 后启动成功并保持运行；再通过设置接口改回 8710 / 20777 并调用重启，旧 8721 端口释放、新进程在 8710 以 1.0.1 启动。Windows `NotifyIconSettings` 中已出现该可执行文件条目（UID=1，工具提示“PitWall 1.0.1 · 本机运行中”）；Windows 11 可将其收入 `^` 隐藏区，用户可拖到任务栏。
- 仍需人工确认：托盘图标的右键菜单视觉交互、在真实桌面双击启动设置窗口后的完整鼠标键盘流程未由 CUA 自动点击（CUA 对 WinForms 无障碍读取曾崩溃）；启动窗口已通过截图确认，手动编辑端口已通过截图与 API 结果确认。

## 实际执行的命令与结果

| 步骤 | 命令 | 结果 |
|---|---|---|
| 离线发布探测 | 在 `scripts\dev-env.ps1` 环境中执行 `dotnet publish src\PitWall.Desktop\PitWall.Desktop.csproj -c Release --no-restore -p:UseAppHost=false -o .tools\publish-probe` | 退出码 1，日志仅“生成失败/0 警告/0 错误”；本裁剪离线 SDK 下无法完成 publish，未得到发布目录 |
| 生成候选（第 28 轮） | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package.ps1` | 退出码 0；Web 生产构建成功（164 modules），Desktop Release 构建 0 警告/0 错误，候选生成并自检通过 |
| 仅自检 | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\package.ps1 -VerifyOnly` | 退出码 0；清单文件大小/哈希与 `SHA256SUMS.txt` 全部一致 |
| 完整门禁（第 28 轮） | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1` | 退出码 0；.NET 189、前端组件 53、Chromium E2E 17，合计 **259 通过，0 失败/0 跳过** |
| 第 29 轮代码调整 | `PitWall.Desktop/Program.cs` 增加 `--no-browser` 命令行开关（仅跳过启动时自动打开默认浏览器；正常双击行为不变） | 用于自动化候选冒烟；完整门禁再次重跑（见下） |
| 候选重新打包（第 29 轮） | `scripts\package.ps1` / 最终 `scripts\package.ps1 -SkipWebBuild` | 退出码 0；候选生成并自检通过；zip 大小与哈希见下 |
| 候选运行冒烟（第 29 轮） | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\smoke-candidate.ps1` | 退出码 0（共运行三次：修复脚本统计后复跑、门禁后重打包复跑、最终说明更新后复跑均 OK）；结果见“候选运行冒烟” |
| 完整门禁（第 29 轮，Program.cs 改动后） | `powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1` | 退出码 0；.NET 189（Core 51、Server 56、Telemetry/Storage 35、Engine 47）、前端组件 53、Chromium E2E 17，合计 **259 通过，0 失败/0 跳过** |
| 实时计划差异 UI 与候选重打包（第 30 轮） | 扩展 `RacePlanPanel` 父版本差异；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **259 通过**（.NET 189、前端 53、E2E 17；前端用例数不变，扩展既有差异断言）；候选 zip 704,979 字节 / SHA-256 `6a684288e93f2c725e9df192df977cdbe59e9a856356733d7fc2e2254c85616d`；新 JS 资源 `index-IuHOSm1G.js`；隔离冒烟 OK |
| 历史内嵌副本与候选重打包（第 31 轮） | 关闭场次内嵌就绪方案/调教/策略/实时计划版本并展示；修复“已完赛后再停止接收错误改回未完成/重写快照”；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **262 通过**（.NET 191：Core 51、Server 58、Telemetry/Storage 35、Engine 47；前端 54；E2E 17）；最新候选 zip 709,661 字节 / SHA-256 `507dec31b8e589af5e8655940c1207abe86103f1844c63e1bb4161d8a3a53e14`；新 JS `index-H87t7De2.js`；隔离冒烟 OK |
| 历史车辆性能快照内嵌与候选重打包（第 32 轮） | 就绪方案保存性能赛季/车队，关闭时按引用内嵌车辆性能快照并展示；旧格式缺定位信息时降级不伪造；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **264 通过**（.NET 192：Core 51、Server 59、Telemetry/Storage 35、Engine 47；前端 55；E2E 17）；最新候选 zip 711,119 字节 / SHA-256 `e99cb44f18163e9f79f3efd4f44c09fb1fbae8e0dbd658cd1f2085a781669e5b`；新 JS `index-HXh2waiz.js`；隔离冒烟 OK |
| 玩家进站事件、计划执行对照与候选重打包（第 33 轮） | 遥测记录玩家 `PlayerPitEntry`/`PlayerPitExit` 边界事件；复盘按内嵌策略主方案进站窗口与实际观察进站对照（优先事件、无事件时轮胎跳变推断并声明可能漏检）；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **267 通过**（.NET 193：Core 51、Server 59、Telemetry/Storage 36、Engine 47；前端 57；E2E 17）；最新候选 zip 713,091 字节 / SHA-256 `baafa1e576257bf76f2e6f8a1a0f791595297ff773162c249f6edb721af6f291`；新 JS `index-_2e5rnsj.js`；隔离冒烟 OK |
| 历史赛后总结（AI/内置回退）与候选重打包（第 34～35 轮） | 新增事实包构建、兼容 AI 引用/Schema 校验、无 AI/失败内置规则摘要、总结持久化与历史页 AI/内置标签/依据/局限/重新生成；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **271 通过**（.NET 195：Core 51、Server 61、Telemetry/Storage 36、Engine 47；前端 59；E2E 17）；最新候选 zip 721,797 字节 / SHA-256 `3dba50aeaa8987e84970f4dc1738466faaab617a174dc7df7d6f6cd6408a914f`；新 JS `index-DwhjGaAV.js`；隔离冒烟 OK |
| 数据与备份设置页与候选重打包（第 36 轮） | 主机数据目录只读占用统计、打开目录（注入 opener 测试）、完整手动备份/恢复步骤；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **273 通过**（.NET 196：Core 51、Server 62、Telemetry/Storage 36、Engine 47；前端 60；E2E 17）；最新候选 zip 729,507 字节 / SHA-256 `03e558ee301b40182892a032d822bffb43214acb5328ce30d060a2475ad0836d`；新 JS `index-C-kZpawk.js`；隔离冒烟 OK |
| “再跑 N 圈”试算与候选重打包（第 37 轮） | 试算支持总圈数 +1～20 后内置引擎重算、只读不写版本且不可采用；表单范围校验与请求；AI 范围事实纠正；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **273 通过**（.NET 196：Core 51、Server 62、Telemetry/Storage 36、Engine 47；前端 60；E2E 17；既有用例扩展无新增数）；最新候选 zip 730,562 字节 / SHA-256 `cbcfbff74f71a4f0c4e2a95038dd7124813123f771beba7b99d7721cbcd07c1a`；新 JS `index-_eaXpolT.js`；隔离冒烟 OK |
| 使用说明/第三方清单随候选发布（第 38 轮） | 新增 `packaging/USAGE.md`、`packaging/THIRD-PARTY.md`，打包脚本复制到候选 `docs/` 并纳入必需文件/清单/哈希；候选说明更新；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 打包与冒烟退出码均 0；清单 **31** 文件、候选目录 **33** 文件、`SHA256SUMS.txt` 32 行；zip 739,468 字节 / SHA-256 `0e8aa43fc769d9f1c1a86ee40a5cceac558e821c8aac3c486604345a7e06873b`；隔离冒烟 OK（33 文件未变）；无产品代码变化，上一轮完整门禁 273 项继续有效并复跑 |
| 无 AI 内置试算入口与候选重打包（第 39 轮） | AI 未配置/不可用时不显示聊天输入但保存策略后显示内置参数试算表单并展示本地结果；更新使用/候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **274 通过**（.NET 196：Core 51、Server 62、Telemetry/Storage 36、Engine 47；前端 61；E2E 17）；最新候选 zip 739,791 字节 / SHA-256 `ed95385d5af5e65f3c5502ab9e451cae916d0ac2269f60e0b71c24a08d63b468`；新 JS `index-B0x7DKzU.js`；隔离冒烟 OK（33 文件未变） |
| 指定首次进站/首停后配方试算与候选重打包（第 40 轮） | 引擎按基准首段/停站次数重构受约束主/备选；服务校验进站圈与干湿配方、禁止采用；表单新增指定首次进站圈与首停后配方、范围校验/请求；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **274 通过**（.NET 196：Core 51、Server 62、Telemetry/Storage 36、Engine 47；前端 61；E2E 17；既有用例扩展无新增数）；最新候选 zip 742,839 字节 / SHA-256 `bfeaf3411ae2359d044cd6f87771a000318d1727f3f26d1d5321a522289fe9d3`；新 JS `index-CZLmvCY8.js`；隔离冒烟 OK（33 文件未变） |
| 动态场景快捷按钮与候选重打包（第 41 轮） | 有试算基准时在 AI 可用/不可用两种面板显示“再跑 5 圈”“第 N 圈进站换硬胎”快捷按钮，直接调用本地试算、不调用 AI、不改当前方案；更新使用/候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **274 通过**（.NET 196：Core 51、Server 62、Telemetry/Storage 36、Engine 47；前端 61；E2E 17；既有用例扩展无新增数）；最新候选 zip 743,219 字节 / SHA-256 `a74ce6bd7a1f87380a3292ab5cd02d138fea06ca564343dc843f31e38e517d98`；新 JS `index-Deob_e5d.js`、CSS `index-CiKAxnJi.css`；隔离冒烟 OK（33 文件未变） |
| AI 动态试算字段映射与候选重打包（第 42 轮） | AI Schema/校验/对话允许动态字段：extraLaps/pitAtLap/nextCompound 只触发本地试算、不创建可采用提案；静态字段仍可创建待采用提案；新增 Server 集成测试；更新使用/候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **275 通过**（.NET 197：Core 51、Server 63、Telemetry/Storage 36、Engine 47；前端 61；E2E 17）；最新候选 zip 744,751 字节 / SHA-256 `23680ffcc2d1b2806035cbdc29ae90da910af2786fe134fddfaa7f630b85f84b`；JS/CSS 未变；隔离冒烟 OK（33 文件未变） |
| 玩家/对手进站触发实时计划与候选重打包（第 43 轮） | 遥测快照/DTO 新增玩家进站列表；实时计划输入接入玩家/对手进站列表，新增非阻断建议、`player-pit`/`opponent-pit` 触发与中文标签，计数变化改变自动版本键；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **276 通过**（.NET 198：Core 51、Server 63、Telemetry/Storage 36、Engine 48；前端 61；E2E 17）；当轮候选 zip 746,119 字节 / SHA-256 `e33df29395a7c6c995d201ec02b66b92dd0fd51bd837a85bf92d76861559d4fb`；新 JS `index-BRJK6vo-.js`；隔离冒烟 OK（33 文件未变） |
| 真实 UDP 进站帧→实时计划版本集成测试与候选重打包（第 44 轮） | `UdpFrameFactory.Laps` 增加进站状态字段；新增 Server 回环 UDP 集成用例：同圈对手→玩家进站帧驱动自动版本，重复帧不新增，计划窗口不变，遥测列表含进站记录；更新候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **277 通过**（.NET 198：Core 51、Server 64、Telemetry/Storage 36、Engine 48；前端 61；E2E 17）；当轮候选 zip 746,191 字节 / SHA-256 `0c07a9c0e1702994840f3bfe3c855ed44dd345dd54922f9e47012a5636d61ed0`；JS/CSS 未变；隔离冒烟 OK（33 文件未变） |
| 每圈完成触发与候选重打包（第 45 轮） | Engine 在圈数相对已有非零上一版本前进时追加 `lap-complete`；当前圈数纳入自动键与版本签名，每圈追加一次 `Auto` 版本；真实 UDP 跨圈集成测试覆盖 3→4→5 圈、重复帧不追加、计划字段不变；面板新增“完成一圈”标签；更新使用/候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **279 通过**（.NET 201：Core 51、Server 65、Telemetry/Storage 36、Engine 49；前端 61；E2E 17）；当轮候选 zip 746,447 字节 / SHA-256 `fb5928b2eb393f848c76062ac55d5585b442e82275796f185410277fcaf0e162`；新 JS `index-DqTXkqHu.js`；隔离冒烟 OK（33 文件未变） |
| RTMT 退赛事件接入与候选重打包（第 46 轮） | 遥测快照/DTO 新增 `Retirements`（按 CarIndex 去重、玩家标志、原因码/序号）；`RTMT` 事件接入实时计划输入，新增 `player-retirement`/`opponent-retirement` 非阻断建议与触发；真实 UDP 退赛集成测试、Telemetry 去重与 Engine 测试；面板新增退赛标签；更新使用/候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **282 通过**（.NET 204：Core 51、Server 66、Telemetry/Storage 37、Engine 50；前端 61；E2E 17）；当轮候选 zip 748,604 字节 / SHA-256 `9060d7e80662f55b6cc61450e4bb3b613cef9157bf7c8cc73cd7169831ff8923`；新 JS `index-Cp2B10yE.js`；隔离冒烟 OK（33 文件未变） |
| 策略油耗持久化与燃油余量触发（第 47 轮） | `StrategyVersion`/DTO 新增可选 `FuelPerLapKg` 并映射；实时计划按保存每圈油耗 × 剩余圈数 + 0.5 kg 工程余量比较当前燃油，低于阈值加 `fuel-margin` 非阻断建议/触发；缺少油耗/读数、最后一圈不判断，不改窗口；Engine 阈值语义与真实 UDP 低燃油集成测试；面板新增“燃油余量偏差”标签；更新使用/候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **284 通过**（.NET 206：Core 51、Server 67、Telemetry/Storage 37、Engine 51；前端 61；E2E 17）；当轮候选 zip 749,412 字节 / SHA-256 `211b4f908557ad2876427a79a0305f979f93dc70883063af0b8f5ec60a9799f4`；新 JS `index-FGQRKM7o.js`；隔离冒烟 OK（33 文件未变） |
| 基准圈速/有效圈节奏偏差与候选重打包（第 48 轮） | `StrategyVersion`/DTO 新增可选 `BaseLapSeconds` 并映射；遥测快照保留最近 5 个有效圈时间；引擎取最近 3 个有效圈平均，慢于保存基准至少 0.75 秒时加 `pace-deviation` 非阻断建议/触发，计划窗口不变；Engine/Telemetry/真实 UDP Server 集成测试；面板新增“节奏慢于基准”标签；更新使用/候选说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **287 通过**（.NET 209：Core 51、Server 68、Telemetry/Storage 38、Engine 52；前端 61；E2E 17）；当轮候选 zip 751,431 字节 / SHA-256 `84377dd1ed5a69b553eb9b1ff2a915b378676a939bade9efaf9aa02255ea789a`；新 JS `index-DIGEGtxr.js`；隔离冒烟 OK（33 文件未变） |
| 实际单圈油耗中位数优先与候选重打包（第 49 轮） | 遥测快照新增最近 5 个单圈实际油耗样本（仅 Status 帧按圈比较、正消耗且 ≤10 kg/圈、3 位小数）；引擎至少 2 个正样本时优先用中位数，否则回退保存计划油耗，仍走 `fuel-margin` 且不改窗口；Engine/Telemetry/真实 UDP Server 集成测试；冒烟脚本支持自动空闲端口并在隔离副本预置 settings；更新说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **290 通过**（.NET 212：Core 51、Server 69、Telemetry/Storage 39、Engine 53；前端 61；E2E 17）；当轮候选 zip 753,329 字节 / SHA-256 `4e857de9de4f5e13b3a55b3e99d3578ef2babbe84cf0253497b02e419cd99b01`；JS 未变 `index-DIGEGtxr.js`；隔离冒烟在空闲端口 50646 OK（33 文件未变） |
| 历史删除级联清理实时计划与候选重打包（第 50 轮） | `RacePlanStore.DeleteSession` 校验路径并清理该场 `data/比赛计划/{sessionId}` 目录、返回 `v*.json` 数量；历史删除端点清理并在 `SessionDeletedDto`/摘要/诊断中体现，界面显示清理数量；扩展 Server 真实文件测试（被删目录移除、保留场次文件不变、计数 2/1）与前端删除提示断言；更新说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁仍 **290 通过**（.NET 212：Core 51、Server 69、Telemetry/Storage 39、Engine 53；前端 61；E2E 17；既有用例扩展无新增数）；当轮候选 zip 754,030 字节 / SHA-256 `cdba1dcd7137af2139ad3be476a518ca26f7edf1a10c9360677af0dffe06b0ca`；新 JS `index-CaJLBwNZ.js`；隔离冒烟在空闲端口 58032 OK（33 文件未变） |
| 实时计划阈值配置化与候选重打包（第 51 轮） | `RacePlanThresholds` 加入设置/DTO/校验/API/页面与引擎可选参数，5 个阈值（轮胎/窗口/燃油/节奏样本/节奏容差）默认值保持；`RacePlanService` 注入设置并用于自动/手动评估；Engine 配置化语义、Server 设置持久化/非法值/真 UDP 轮胎触发、前端设置表单请求断言；面板文案修正；更新说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **292 通过**（.NET 214：Core 51、Server 70、Telemetry/Storage 39、Engine 54；前端 61；E2E 17）；当轮候选 zip 757,595 字节 / SHA-256 `51cafe3b9375a8fc735f7bebf8761e94e80b3a714ad83f9d23f7024d9f05e9cd`；新 JS `index-C5Tk82A-.js`；隔离冒烟在空闲端口 62182 OK（33 文件未变） |
| 计划版本阈值记录/阈值变更触发与候选重打包（第 52 轮） | `RacePlanVersionDto` 新增 `Thresholds`，新版本写入当轮阈值并纳入自动键/签名；阈值变化自动以 `thresholds` 触发追加版本；面板显示阈值与“阈值变更”标签；真实 UDP 容差 1→2 版本审计集成测试；首次门禁因回退误改 `re-evaluation` 致 3 个 E2E 失败后恢复 `initial`；更新说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁仍 **292 通过**（.NET 214：Core 51、Server 70、Telemetry/Storage 39、Engine 54；前端 61；E2E 17；既有测试扩展无新增数）；当轮候选 zip 758,644 字节 / SHA-256 `e6fcd736d5f3a82fd0131e850f400289774cfdcf34d93ecea50173009521cef0`；新 JS `index-DupBGN-1.js`；隔离冒烟在空闲端口 62045 OK（33 文件未变） |
| SignalR 实时计划推送与候选重打包（第 53 轮） | LiveHub 连接补发 `racePlan`；广播器按 Session/Ready/Current ID/历史数量/Notes 去重并推送完整计划状态；前端桥接监听 `racePlan` 写入查询缓存、保留 2 秒轮询；Server 真实 WebSocket/SignalR 初始/更新测试、前端桥接 mock 测试；更新说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **294 通过**（.NET 215：Core 51、Server 71、Telemetry/Storage 39、Engine 54；前端 62；E2E 17）；当轮候选 zip 759,275 字节 / SHA-256 `75149964a00154f218d2b3902f6cfca46452f0c785168d407082beea8b441e23`；新 JS `index-ZuueZ3AB.js`；隔离冒烟在空闲端口 53505 OK（33 文件未变） |
| 实际油耗采样规则配置化与候选重打包（第 54 轮） | `RacePlanThresholds` 追加最少样本/窗口/单圈上限，纳入 `ThresholdKey`/版本记录并进入设置页；`SessionAssembler` 动态读取采样选项、引擎按窗口与样本门槛计算；Engine 配置化测试扩展、Server 真实 UDP 上限过滤测试与阈值变更（采样上限 10→1.5）测试、前端设置表单默认值断言；修复释放阶段日志器权限错误不再影响关闭；更新说明；`scripts\test.ps1`；`scripts\package.ps1 -SkipWebBuild`；`scripts\smoke-candidate.ps1` | 退出码均 0；完整门禁 **295 通过**（.NET 216：Core 51、Server 72、Telemetry/Storage 39、Engine 54；前端 62；E2E 17）；最新候选 zip 761,733 字节 / SHA-256 `987d1f6cf1a4d14d6d240f1ba077924c4156d3cd06b6ef81ad4f1ea035ad80dd`；新 JS `index-R5F9Ip-O.js`；隔离冒烟在空闲端口 59882 OK（33 文件未变） |

| 吸收前身功能阶段一与候选重打包（2026-12-30） | `SetupModelEngine`/可选目标、当前值、症状/指标/敏感度/诊断；主机测试记录存储、API、至少 3 条可比记录校准与审计；`SetupWorkbench` 分析/记录界面；Engine/Storage/Server/组件/Chromium E2E | `scripts/test.ps1` 退出码 0，完整门禁 **310 通过**（.NET 227：Core 51、Server 74、Telemetry/Storage 44、Engine 58；前端 65；E2E 18）；`scripts/package.ps1` 与更新文档后 `scripts/package.ps1 -SkipWebBuild` 均成功；冒烟在空闲端口 53070 通过，33 文件未变 |

## 候选产物（吸收阶段一历史文件，1.0.1 见上方当前分发）

- 目录：`dist/candidate/PitWall-1.0.0-dev.1-win-x64-framework-dependent/`
- Zip：`dist/candidate/PitWall-1.0.0-dev.1-win-x64-framework-dependent.zip`，**810,333 字节**
- Zip SHA-256（`*.zip.sha256`）：`6cd9576475d7ea04e555935b6cb3cf433dd786fa621129a8fa8398b0485e3e7e`
- `CANDIDATE.json`：`schemaVersion=1`，`version=1.0.0-dev.1`，`generatedAtUtc=2026-12-30T05:54:00Z`，`deployment=framework-dependent`，`targetFramework=net10.0-windows`，`entryPoint=PitWall.exe`，**files 列表 31 项**（每项记录相对路径、字节数、SHA-256）；`devArtifactsExcluded`、`brandIcon`、`externalGatesNotSigned` 如实记录排除项与未签收门禁。
- `SHA256SUMS.txt`：32 行（31 个清单文件 + `CANDIDATE.json`；`SHA256SUMS.txt` 自身不列入）；`CANDIDATE-NOTES.md` 在候选根目录，`docs/USAGE.md` 与 `docs/THIRD-PARTY.md` 在候选 `docs/`。
- 关键文件实测：`PitWall.exe` 165,376 字节（SHA-256 `ef0b1e67f437288ff72c802932be57d3e93ae2ddcedecf474a2b08cbd5597189`）、`PitWall.dll` 17,408 字节（SHA-256 `f91e85f9e09f41c95d8df21ca5974b457101b902596064c77263a4c126537826`，吸收阶段一改变）、`PitWall.Server.dll` 208,384 字节（SHA-256 `e3135a902bddde9dd193496cd58ba2f947cad63a66d26b08b5fe1b476980a572`）、`wwwroot/assets/index-HJcPRgTT.js` 521,761 字节（SHA-256 `4b54ba65ccd3a00bbb4bfddabac4da05c88290fd082dd40a37c5d1cb14a3dc58`）、`wwwroot/assets/index-Co5nGjGg.css` 66,522 字节（SHA-256 `6620751ba8fcf3e7252aa6e691d1a6a89382fa85c446d242979fccc2e5813019`）、占位图标 `resources/brand/pitwall-placeholder.ico` 2,686 字节、`CANDIDATE-NOTES.md` 10,789 字节（SHA-256 `8a07cafa81f7b1673b85cd7d2e86bd605c5ed1cef5c5352480fc3074d2421e1c`，吸收阶段一补调教分析与测试记录边界）、`docs/USAGE.md` 17,188 字节（SHA-256 `c7c16903f89022c6f577ad5a462abcc5ba87aad0dfeb8a389b3824ef8c400426`）、`docs/THIRD-PARTY.md` 3,811 字节（SHA-256 `5563d54f550af05ddf90575f5085ffc9173453b129bc7d4ca807a2bf14a8b635`）。
- 历史记录（不覆盖前几轮事实）：第 28 轮初版 zip 为 704,056 字节 / SHA-256 `9ed9b6b7bbf60d08673102e6bb58fa616cd9ee6b0e82077ac2a40360c27522bf`；仅在 Program.cs 改动后的中间版为 704,260 字节 / `d749be2ce406664b9bf089b289e3ab42fe92c7d969245217106a529abc601fc7`；第 29 轮最终版为 704,380 字节 / `8fb0993b2e241083353aef58956c87c8b0d8c4981baf5b4ab91fb32988528a4a`；第 30 轮差异 UI 后为 704,979 字节 / `6a684288e93f2c725e9df192df977cdbe59e9a856356733d7fc2e2254c85616d`；第 31 轮历史内嵌副本后为 709,661 字节 / `507dec31b8e589af5e8655940c1207abe86103f1844c63e1bb4161d8a3a53e14`；第 32 轮性能快照后为 711,119 字节 / `e99cb44f18163e9f79f3efd4f44c09fb1fbae8e0dbd658cd1f2085a781669e5b`；第 33 轮玩家进站事件/计划对照后为 713,091 字节 / `baafa1e576257bf76f2e6f8a1a0f791595297ff773162c249f6edb721af6f291`；第 34～35 轮赛后总结后为 721,797 字节 / `3dba50aeaa8987e84970f4dc1738466faaab617a174dc7df7d6f6cd6408a914f`；第 36 轮数据与备份设置后为 729,507 字节 / `03e558ee301b40182892a032d822bffb43214acb5328ce30d060a2475ad0836d`；第 37 轮“再跑 N 圈”后为 730,562 字节 / `cbcfbff74f71a4f0c4e2a95038dd7124813123f771beba7b99d7721cbcd07c1a`；第 38 轮发布文档后为 739,468 字节 / `0e8aa43fc769d9f1c1a86ee40a5cceac558e821c8aac3c486604345a7e06873b`；第 39 轮无 AI 内置试算入口后为 739,791 字节 / `ed95385d5af5e65f3c5502ab9e451cae916d0ac2269f60e0b71c24a08d63b468`；第 40 轮指定首次进站/首停后配方后为 742,839 字节 / `bfeaf3411ae2359d044cd6f87771a000318d1727f3f26d1d5321a522289fe9d3`；第 41 轮动态快捷按钮后为 743,219 字节 / `a74ce6bd7a1f87380a3292ab5cd02d138fea06ca564343dc843f31e38e517d98`；第 42 轮 AI 动态字段映射后为 744,751 字节 / `23680ffcc2d1b2806035cbdc29ae90da910af2786fe134fddfaa7f630b85f84b`；第 43 轮进站触发实时计划后为 746,119 字节 / `e33df29395a7c6c995d201ec02b66b92dd0fd51bd837a85bf92d76861559d4fb`；第 44 轮真实 UDP 进站集成测试与候选说明更新后为 746,191 字节 / `0c07a9c0e1702994840f3bfe3c855ed44dd345dd54922f9e47012a5636d61ed0`；第 45 轮每圈完成触发与文档更新后为 746,447 字节 / `fb5928b2eb393f848c76062ac55d5585b442e82275796f185410277fcaf0e162`；第 46 轮 RTMT 退赛事件与文档更新后为 748,604 字节 / `9060d7e80662f55b6cc61450e4bb3b613cef9157bf7c8cc73cd7169831ff8923`；第 47 轮策略油耗/燃油余量触发与文档更新后为 749,412 字节 / `211b4f908557ad2876427a79a0305f979f93dc70883063af0b8f5ec60a9799f4`；第 48 轮基准圈速/节奏偏差与文档更新后为 751,431 字节 / `84377dd1ed5a69b553eb9b1ff2a915b378676a939bade9efaf9aa02255ea789a`；第 49 轮实际油耗中位数优先与文档更新后为 753,329 字节 / `4e857de9de4f5e13b3a55b3e99d3578ef2babbe84cf0253497b02e419cd99b01`；第 50 轮历史删除级联清理与文档更新后为 754,030 字节 / `cdba1dcd7137af2139ad3be476a518ca26f7edf1a10c9360677af0dffe06b0ca`；第 51 轮阈值配置化与文档更新后为 757,595 字节 / `51cafe3b9375a8fc735f7bebf8761e94e80b3a714ad83f9d23f7024d9f05e9cd`；第 52 轮计划版本阈值记录/变更触发与文档更新后为 758,644 字节 / `e6fcd736d5f3a82fd0131e850f400289774cfdcf34d93ecea50173009521cef0`；第 53 轮 SignalR 计划推送与文档更新后为 759,275 字节 / `75149964a00154f218d2b3902f6cfca46452f0c785168d407082beea8b441e23`；第 54 轮实际油耗采样规则配置化与文档更新后最新版即上列为 **761,733 字节** / `987d1f6cf1a4d14d6d240f1ba077924c4156d3cd06b6ef81ad4f1ea035ad80dd`。
- 吸收阶段一最终候选：初始构建 zip 809,575 字节 / SHA-256 `783a924d7f6066676706f46b4f385d97a722293f543883dfd2f04652686f4c1d`；更新候选说明与使用文档后最终 zip 810,333 字节 / SHA-256 `6cd9576475d7ea04e555935b6cb3cf433dd786fa621129a8fa8398b0485e3e7e`；模板与候选内文档哈希见上，候选清单 31 项、目录 33 文件。
- `PitWall.runtimeconfig.json` 要求三个共享框架：`Microsoft.NETCore.App 10.0.0`、`Microsoft.WindowsDesktop.App 10.0.0`、`Microsoft.AspNetCore.App 10.0.0`（因此目标机需要 .NET 10 Desktop Runtime 与 ASP.NET Core Runtime，非自包含）。

## 候选内容与生成方式

- **生成方式**：`scripts/package.ps1` 先构建 Web 生产资源（`pnpm --dir src/PitWall.Web build`，输出到 `src/PitWall.Server/wwwroot`），再以 Release 构建 `src/PitWall.Desktop/PitWall.Desktop.csproj`，然后**复制桌面 Release 构建输出**（`src/PitWall.Desktop/bin/Release/net10.0-windows/`）到干净候选目录。由于离线 SDK 的 `dotnet publish` 不可用（上表），这不是 `publish` 产物；`CANDIDATE.json` 的 `publishMethod` 字段明确写为 “copy of Release desktop build output (offline SDK; dotnet publish target unavailable)”。
- **wwwroot 刷新**：复制构建输出后，脚本删除候选里的 `wwwroot` 并从 `src/PitWall.Server/wwwroot` 重新复制，确保候选只含当前 Vite 哈希资源，不携带构建目录中可能遗留的旧哈希 bundle。
- **候选说明与发布文档**：复制 `packaging/CANDIDATE-NOTES.md` 为候选根目录的 `CANDIDATE-NOTES.md`（运行前提、运行方式、`--no-browser` 冒烟说明、校验、已知阻断与不包含内容）；复制 `packaging/USAGE.md`、`packaging/THIRD-PARTY.md` 到候选 `docs/`（第 38 轮新增；模板缺失时打包失败）。
- **包含**：`PitWall.exe`（apphost）、`PitWall.dll`、全部产品依赖 DLL 与 PDB、`PitWall.deps.json`、`PitWall.runtimeconfig.json`、`wwwroot`（index.html + 构建 JS/CSS）、`resources/brand` 占位图标、`CANDIDATE-NOTES.md`、`docs/USAGE.md`、`docs/THIRD-PARTY.md`、`CANDIDATE.json`、`SHA256SUMS.txt`。
- **不包含（脚本断言）**：任何 `PitWall.TestHost*`、`PitWall.ProtocolLab*`、`.csproj`、`.map`、`.ts`、`.tsx`；`node_modules`、测试工程、源码不在桌面构建输出中。脚本在生成时发现上述任一即抛错终止。
- **必需文件检查**：`PitWall.exe`、`PitWall.dll`、`PitWall.runtimeconfig.json`、`PitWall.deps.json`、`wwwroot/index.html`、`CANDIDATE-NOTES.md`、`docs/USAGE.md`、`docs/THIRD-PARTY.md`；`wwwroot/assets` 至少含 `index-*.js` 与 `index-*.css`；`resources/brand` 至少含 `.ico`/`.png` 占位资源；缺失即失败。
- **哈希自检**：候选目录逐文件计算 SHA-256 写入 `CANDIDATE.json`；随后对清单内每个文件核对存在、字节数与哈希，再逐行核对 `SHA256SUMS.txt`（含 `CANDIDATE.json`）。`-VerifyOnly` 可单独重跑该检查（第 28 轮已实际运行并通过；第 29 轮每次打包脚本末尾均再次执行）。
- **zip**：以 `Compress-Archive -CompressionLevel Optimal` 将候选目录内容打成 zip，并写同名 `.sha256`（“哈希  文件名”单行）。未自动解压 zip 做二次比对；zip 内容来自已验证的候选目录，解压后可用 `-VerifyOnly` 复核。

## 候选运行冒烟（第 29 轮新增，第 30～38 轮复跑，`scripts/smoke-candidate.ps1`）

脚本流程（ASCII-only；隔离副本避免污染真实数据与候选目录）：

1. 要求候选目录存在；统计候选目录文件数（第 38 轮最终为 **33**，即 31 个清单文件 + `CANDIDATE.json` + `SHA256SUMS.txt`）；第 49 轮起可通过 `-WebPort` 指定端口，未指定（0）时自动取一个空闲回环端口。
2. 清空并复制候选到 `.tools/candidate-smoke/`；在隔离副本的 `data/设置/settings.json` 预置合法设置（`webPort` 为选定端口、遥测端口 20778、回环监听、未确认状态、无密钥）；以 `PitWall.exe --no-browser` 在**隔离副本目录**启动（数据目录为该副本旁的 `data`，不使用 dist 候选目录、不打开默认浏览器）；隐藏窗口。
3. 最多 45 秒内轮询 `http://127.0.0.1:<WebPort>/`，要求进程未提前退出且 HTTP 200、页面含 `<div id="root">`。
4. 请求 `http://127.0.0.1:<WebPort>/api/v1/bootstrap`，要求 HTTP 200、`isHost=true`、首次运行 `confirmation.confirmed=false`。
5. 从首页 HTML 解析构建 JS 资源 `/assets/index-*.js` 并请求，要求 HTTP 200 且内容长度 ≥1000。
6. 要求隔离目录初始化了数据（`.pitwall-version.json` 存在）；要求候选 dist 目录文件数前后不变（第 38 轮为 33）。
7. `finally`：`taskkill /T /F` 结束进程树，等待后探测本机 TCP `<WebPort>` 可再次绑定（确认端口释放），删除 `.tools/candidate-smoke`。若任何断言失败或端口未释放则退出码 1。

**实测结果（第 29～54 轮及吸收阶段一累计多次运行均退出码 0；以下为吸收阶段一最终文档打包后的最后一次）**：

```
Smoke port: 53070
Home page: HTTP 200 (521 bytes)
Bootstrap: HTTP 200, isHost=True, confirmed=False
Built JS asset: /assets/index-HJcPRgTT.js HTTP 200 (521761 chars)
Isolated data directory initialised: ...\.tools\candidate-smoke\data
Candidate dist file count unchanged: 33
Candidate smoke: OK
Port 53070 released after process stop: True
```

- 发现并修正的脚本问题：初版冒烟用 `@(Get-ChildItem ... | Measure-Object).Count` 统计文件数，实际得到的是 Measure-ObjectInfo 计数（恒为 1）；已改为 `@(Get-ChildItem ...).Count` 并重跑，确认当时候选目录 31 个文件在冒烟前后未变（第 38 轮加入两份发布文档后为 33）。
- **端口冲突处理（第 49 轮）**：首次冒烟因本机 8710 被另一工作区的用户 Node 服务占用而失败（首页命中别的服务且端口不可释放）；未终止该进程。冒烟脚本改为默认自动选择空闲端口，并在隔离副本中预置对应的 `webPort` 设置；重跑在端口 50646 上通过，用户进程仍保持运行。该改动仅影响冒烟工具，不改变产品默认端口 8710。
- **冒烟覆盖**：已打包的 `PitWall.exe` 能在本开发机启动、绑定所选空闲端口、提供首页/引导接口/构建 JS、在可执行文件旁初始化隔离数据目录、进程终止后释放该端口、不写入候选目录。
- **冒烟未覆盖**：托盘图标/右键菜单与窗口行为、默认浏览器打开（被 `--no-browser` 跳过）、完整首次确认 UI 走查、真实游戏数据/局域网/真实手机、`taskkill /F` 非正常退出后的数据锁恢复（隔离目录已删除，未验证再启动恢复）、无交互桌面/服务会话、干净 Win10/11。冒烟在已有 .NET 10 运行时的开发工作区进行，**不是**干净机验收。

## 候选说明与已知阻断（不得作为正式发布）

候选说明与 `CANDIDATE.json` 均记录：品牌为带 DEV 字样的占位图标（授权旧图标未取得，发布阻断）；F1 25 未经真实抓包签收、F1 24/23 未实现；语音未实现；其余动态试算场景未实现；真实 AI/语音硬件/真实手机/干净 Win10/11 未验证；备份恢复、迁移回滚、覆盖升级、强杀演练未完成；没有安装器、快捷方式、代码签名或自包含运行时。

## 仍未做（保持缺口）

- 未在干净 Win10/11 虚拟机或真实手机上安装/运行；未验证托盘菜单与浏览器打开；未做首次确认全 UI 走查与真实游戏数据冒烟。
- 未生成自包含发布（离线包源缺 win-x64 运行时包）或安装器（PKG-01/02）、快捷方式、卸载、文件关联、代码签名、升级/迁移前备份与回滚。
- 未写使用说明/备份恢复/防火墙步骤/第三方组件清单（PKG-03）；未做最终 AC 签收（见 `AC-traceability.md`，AC-32 未完成）。
- 未做 zip 解压后的再次冒烟（仅在候选目录副本上运行）；zip 本身由已验证目录生成，当前 zip 为 **810,333 字节**、SHA-256 见上。

## 复现方式

先确保已运行过 `scripts\test.ps1`（准备 `.tools` 工具链、NuGet 包与 Web `node_modules`），然后：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\package.ps1
powershell -ExecutionPolicy Bypass -File scripts\package.ps1 -VerifyOnly
powershell -ExecutionPolicy Bypass -File scripts\smoke-candidate.ps1
```

输出固定位于 `dist/candidate/`；版本号默认 `1.0.0-dev.1`，可用 `-Version` 覆盖。若只需重打包且不想重跑 Vite，可加 `-SkipWebBuild`（会复用当前 Server `wwwroot`）。打包与冒烟脚本均为 ASCII-only，避免 Windows PowerShell 5.1 对无 BOM UTF-8 的解析问题；中文候选说明来自 `packaging/CANDIDATE-NOTES.md`（UTF-8）。桌面入口新增的 `--no-browser` 仅用于自动化冒烟，正常双击启动行为不变。
