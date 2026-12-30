# PitWall · F1 工程师台 第三方组件清单（开发候选）

适用候选：`1.0.0`（开发验证版，不代表正式发布）。本清单记录当前分发内容与开发/测试所用到的主要第三方组件；许可证名称来自安装包元数据或项目公开标识。发布前应由发布责任方按实际分发方式补齐完整许可证/版权声明并完成法务审核；本开发候选不是法律意见。

## 1. 随 `wwwroot` 打包进浏览器代码的运行时组件

以下前端库被 Vite 构建进入候选的 JS bundle（不是独立的 node_modules 分发）。版本取自 `src/PitWall.Web/package.json` 及安装包元数据。

| 组件 | 版本 | 许可证 | 项目/来源 |
|---|---:|---|---|
| React | 19.1.1 | MIT | https://github.com/facebook/react |
| React DOM | 19.1.1 | MIT | https://github.com/facebook/react |
| React Router DOM | 7.9.4 | MIT | https://github.com/remix-run/react-router |
| TanStack React Query | 5.90.5 | MIT | https://github.com/TanStack/query |
| Zustand | 5.0.8 | MIT | https://github.com/pmndrs/zustand |
| Microsoft SignalR Client (`@microsoft/signalr`) | 8.0.7 | MIT | https://github.com/dotnet/aspnetcore |

## 2. 平台前置运行时（未在本候选中重新分发）

候选为框架依赖发布，不复制 .NET 运行时文件；目标机需自行安装以下 Microsoft 运行时/组件，其许可由 Microsoft 提供：

| 组件 | 版本要求 | 说明 |
|---|---|---|
| .NET Runtime (`Microsoft.NETCore.App`) | 10.0.0 | 框架依赖运行前提 |
| ASP.NET Core Runtime (`Microsoft.AspNetCore.App`) | 10.0.0 | Kestrel/服务端运行前提 |
| Windows Desktop Runtime (`Microsoft.WindowsDesktop.App`) | 10.0.0 | WinForms 托盘进程运行前提 |
| Windows 操作系统组件 | 随目标系统 | Windows 10/11 x64；资源管理器 Shell 用于“打开数据目录” |

## 3. 开发与测试工具（不包含在候选包内）

下列工具仅用于工作区构建、测试或自动化；候选脚本已排除测试工程、`node_modules`、源码/映射等开发产物。许可证信息按本地安装包元数据记录，发布候选不因此分发这些工具。

| 工具 | 版本 | 许可证 | 用途 |
|---|---:|---|---|
| Vite | 7.1.9 | MIT | Web 生产构建 |
| TypeScript | 5.9.3 | Apache-2.0 | 类型检查 |
| Vitest | 3.2.4 | MIT | 前端组件测试 |
| jsdom | 26.1.0 | MIT | 前端测试 DOM 环境 |
| Testing Library React | 16.3.0 | MIT | 组件测试 |
| Testing Library user-event | 14.6.1 | MIT | 组件交互测试 |
| Testing Library jest-dom | 6.8.0 | MIT | 测试断言 |
| Playwright | 1.56.1 | Apache-2.0 | Chromium E2E |
| xUnit | 2.9.3 | Apache-2.0 | .NET 单元/集成测试 |
| xUnit VS Runner | 3.1.5 | Apache-2.0 | .NET 测试发现/执行 |
| Microsoft.NET.Test.Sdk | 17.14.1 | MIT | .NET 测试宿主 |

## 4. 项目自有内容与游戏素材

- `PitWall.*` 产品程序集、前端业务代码、测试与脚本为本项目自有内容。
- 当前品牌资源已替换为前身项目自有的 PitWall 图标（`resources/brand/pitwall.ico` 与多尺寸 PNG）；不包含 F1、EA 或车队官方素材。公开分发前由发布责任方确认 PitWall 自有图形的授权与署名要求。
- 候选不包含任何游戏厂商官方素材、旧项目源码、游戏字体或游戏数据包。
- F1 25 遥测字段布局依据公开规范实现；没有附带回放/抓包数据或真实游戏文件。

## 5. 说明

- MIT / Apache-2.0 等许可证的具体义务以对应项目许可证全文为准；本清单只作组件识别与追溯，不替代许可证文本。
- 若后续改为自包含发布、内置模型/字体/音频或其他第三方数据，需同步更新本清单、候选说明和发布门禁证据。
- 本候选的依赖构建是离线工作区产物；开发测试工具版本与运行时前端库版本不同，不应混为同一分发清单。

