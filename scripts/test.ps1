param(
    [switch]$SkipFrontendInstall
)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\dev-env.ps1"

if (-not (Test-Path (Join-Path $root ".tools\nuget-source"))) {
    node "$root\scripts\fetch-nuget.mjs"
    if ($LASTEXITCODE -ne 0) { throw "本地 NuGet 包源准备失败。" }
}

$web = Join-Path $root "src\PitWall.Web"
if (-not $SkipFrontendInstall -and -not (Test-Path (Join-Path $web "node_modules"))) {
    & pnpm install --dir $web --frozen-lockfile --offline
    if ($LASTEXITCODE -ne 0) {
        & pnpm install --dir $web --frozen-lockfile
        if ($LASTEXITCODE -ne 0) { throw "前端依赖安装失败。" }
    }
}

function Invoke-Checked {
    param([string]$Label, [scriptblock]$Action)
    Write-Host "`n=== $Label ===" -ForegroundColor Cyan
    & $Action
    if ($LASTEXITCODE -ne 0) {
        throw "$Label 失败，退出码 $LASTEXITCODE。"
    }
}

Invoke-Checked "AI rules and document inventory" {
    node "$root\scripts\check-ai-governance.mjs"
}
Invoke-Checked "AI governance guard tests" {
    node "$root\scripts\ai-governance.test.mjs"
}

Invoke-Checked ".NET restore" {
    $projects = Get-ChildItem -Path (Join-Path $root "src"), (Join-Path $root "tests"), (Join-Path $root "tools") `
        -Filter "*.csproj" -Recurse -ErrorAction SilentlyContinue |
        Where-Object { $_.FullName -notmatch "\\(bin|obj)\\" }
    foreach ($project in $projects) {
        & dotnet restore $project.FullName --configfile NuGet.Config -p:RestoreUseStaticGraphEvaluation=true --verbosity quiet
        if ($LASTEXITCODE -ne 0) { throw "还原失败：$($project.FullName)" }
    }
}
Invoke-Checked ".NET build" {
    & dotnet build PitWall.sln -c Release --no-restore -m:1 --verbosity minimal
}
Invoke-Checked ".NET tests" {
    & dotnet test PitWall.sln -c Release --no-build --no-restore -m:1 --verbosity minimal
}
Invoke-Checked "Web typecheck" {
    & pnpm --dir $web typecheck
}
Invoke-Checked "Web tests" {
    & pnpm --dir $web test
}
Invoke-Checked "Web production build" {
    & pnpm --dir $web build
}
Invoke-Checked "Rebuild desktop with web assets" {
    & dotnet build "src\PitWall.Desktop\PitWall.Desktop.csproj" -c Release --no-restore -m:1 --verbosity minimal
}
Invoke-Checked "Build browser test host" {
    & dotnet build "tools\PitWall.TestHost\PitWall.TestHost.csproj" -c Release --no-restore -m:1 --verbosity minimal
}
if (Test-Path (Join-Path $root "tests\e2e\package.json")) {
    Invoke-Checked "Browser E2E" {
        & pnpm --dir "$root\tests\e2e" test
    }
}

Write-Host "`n全部已启用测试通过。" -ForegroundColor Green
