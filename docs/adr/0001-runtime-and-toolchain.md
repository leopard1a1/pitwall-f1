# ADR-0001：单进程 Windows 宿主与可复现工具链

- 生产环境只发布 `PitWall.exe`（`PitWall.Desktop`）。它在同一进程内组合 `PitWall.Server` 类库、Kestrel、领域引擎、托盘、单实例锁和数据目录锁。`PitWall.TestHost` 只用于自动化和浏览器测试，不进入安装包。
- .NET 10 SDK 10.0.100、pnpm 10.26.2 与 Node 依赖通过仓库锁文件和 `.tools/` 固定。测试宿主使用真实 Kestrel，不用内存 HTTP 替身覆盖权限或持久化。
- 运行数据固定在 `<程序目录>/data`。测试通过独立 TestHost 提供临时数据根，生产程序没有任意切换数据根的按钮或参数。
- 当前报告环境无法读取用户级 NuGet 配置时，使用仓库本地包源与工作区 APPDATA；这是构建环境适配，不改变应用架构或验收标准。

