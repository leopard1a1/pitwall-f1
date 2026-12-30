$ErrorActionPreference = "Stop"
. "$PSScriptRoot\dev-env.ps1"

node "$root\scripts\fetch-nuget.mjs"
if ($LASTEXITCODE -ne 0) { throw "NuGet 包下载失败。" }
& pnpm install --dir "$root\src\PitWall.Web" --frozen-lockfile
if ($LASTEXITCODE -ne 0) { throw "前端依赖安装失败。" }
& pnpm --dir "$root\tests\e2e" install --frozen-lockfile
if ($LASTEXITCODE -ne 0) { throw "E2E 依赖安装失败。" }
& pnpm --dir "$root\tests\e2e" exec playwright install chromium
if ($LASTEXITCODE -ne 0) { throw "Chromium 下载失败。" }

