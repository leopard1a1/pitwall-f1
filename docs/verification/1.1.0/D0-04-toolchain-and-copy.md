# D0-04 基线和工具链核对

| 项目 | 记录 |
|---|---|
| 记录时间 | 2026-12-31 13:50–13:55（Asia/Shanghai） |
| 源码基线 | `PitWall · F1`，分支 `main`，提交 `944c334de978bc97cc102b4730985dae7340af78` |
| 源码工作树 | 复制前 `git status --short --branch` 仅显示 `## main...origin/main`，无未提交源码改动 |
| 测试副本 | `D:\Works\PitWall · F1 工程师台 1.1.0`（用户指定，位于工作区外） |
| 复制方式 | `robocopy`，`/E /XJ /COPY:DAT /DCOPY:T /R:1 /W:1 /MT:16`，退出码 1（成功复制了文件，robocopy 的常规成功码） |
| 复制完整性 | 源与副本均为 28,693 个文件、3,346,939,701 字节；3868 个目录；`FAILED=0`、`Extras=0` |
| 副本 Git | 分支 `main`，HEAD `944c334de978bc97cc102b4730985dae7340af78`，复制后工作树干净 |
| 宿主环境 | Windows 10.0.22631，X64；Windows PowerShell 5.1.22621.6345 |
| .NET SDK | 副本 `.tools\dotnet100\dotnet.exe --version` → `10.0.100`（`global.json` 要求 10.0.100） |
| Node.js | `v24.22.1`；工作区锁定包管理器 `pnpm@10.26.2` |
| 现有脚本 | `scripts\test.ps1`、`scripts\package.ps1`、`scripts\smoke-candidate.ps1`、`scripts\restore-deps.ps1`、`scripts\dev-env.ps1` |
| 源目录缺失的通用约定文件 | `AGENTS.md`、`project.config.json`、`scripts\release-local.ps1` 均不存在 |
| README 记载的运行副本 | `D:\Works\PitWall-1.0.1` 当前不存在；这是与旧文档的基线差异，G0 不修复 |
| 现有 `dist` | 源工作树复制前已存在被忽略的候选目录（含 1.0.0、1.0.1、1.1.0 历史候选）；G0 不把它们当作本次测试结果或发布依据 |
| G0 前历史测试数字 | README 与 1.0.1 验证记录记载 348 项通过；仅作历史依据，不是本次实测结果 |

## 实际执行尝试

1. 在源码工作区读取项目约定、计划、README、脚本与验证记录；未启动源码构建。
2. 使用 `robocopy` 把整个源码项目复制到用户指定的工作区外副本；复制完成后核对文件数、字节数、Git HEAD 与工作树。
3. 尝试在副本内执行现有完整测试入口：

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\test.ps1
   ```

   - 第一次后台调用因外层 PowerShell 的重定向语法错误，未进入 `test.ps1`。
   - 后续调用因当前会话仅有 `workspace-write` 权限，写入工作区外副本被拒绝；申请 `danger-full-access` 后用户未批准外部副本写入，用户指示“先完成开发”。
   - 因此本轮**没有**任何当前版本的 .NET、前端、E2E 或启动 smoke 实测结果；不得把失败的命令调用记成测试通过，也不得用历史 348 项替代。

## 结论和限制

- D0-04 状态：**进行中／权限阻塞，测试未执行**。
- 工具链版本与副本完整性可复查；完整自动测试和启动 smoke 待用户提供可写入外部副本的执行权限或在普通 PowerShell 中执行后补证。
- G0 不修复现有失败或缺失工具链；后续门禁的真实测试结果必须来自副本或用户提供的等价外部执行记录，并保留原始日志。
