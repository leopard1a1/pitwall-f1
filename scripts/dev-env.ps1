# Dot-source from PowerShell: keeps the SDK, package caches and browser cache inside the workspace.
$ErrorActionPreference = "Stop"
$script:PitWallRoot = Split-Path -Parent $PSScriptRoot
$root = $script:PitWallRoot
$dotnetRoot = Join-Path $root ".tools\dotnet100"
if (-not (Test-Path (Join-Path $dotnetRoot "dotnet.exe"))) {
    throw "未找到工作区 .NET SDK。请先安装并校验 .NET 10 SDK 到 .tools\dotnet100。"
}
$nodeCommand = Get-Command node -ErrorAction Stop
$nodeDirectory = Split-Path -Parent $nodeCommand.Source
$pnpmScript = Join-Path $root ".tools\pnpm\node_modules\pnpm\bin\pnpm.cjs"
if (-not (Test-Path $pnpmScript)) {
    throw "未找到工作区 pnpm。请先安装锁定版本 pnpm。"
}

$env:DOTNET_ROOT = $dotnetRoot
$env:DOTNET_CLI_HOME = Join-Path $root ".tools\dotnet-home"
$env:NUGET_PACKAGES = Join-Path $root ".tools\nuget"
$env:NUGET_CONFIG_FILE = Join-Path $root "NuGet.Config"
$env:APPDATA = Join-Path $root ".tools\appdata\Roaming"
$env:LOCALAPPDATA = Join-Path $root ".tools\appdata\Local"
$env:TEMP = Join-Path $root ".tools\temp"
$env:TMP = $env:TEMP
$env:npm_config_cache = Join-Path $root ".tools\npm-cache"
$env:PNPM_HOME = Join-Path $root ".tools\pnpm-home"
$env:PLAYWRIGHT_BROWSERS_PATH = Join-Path $root ".tools\ms-playwright"
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = "1"
$env:MSBUILDDISABLENODEREUSE = "1"
$env:PITWALL_ROOT = $root
$env:DOTNET = Join-Path $dotnetRoot "dotnet.exe"

$binDirectory = Join-Path $root ".tools\bin"
New-Item -ItemType Directory -Force -Path $binDirectory, $env:TEMP, $env:APPDATA, $env:LOCALAPPDATA | Out-Null
$pnpmShim = Join-Path $binDirectory "pnpm.cmd"
@"
@echo off
node "%~dp0..\pnpm\node_modules\pnpm\bin\pnpm.cjs" %*
"@ | Set-Content -LiteralPath $pnpmShim -Encoding ASCII

$env:PATH = "$dotnetRoot;$binDirectory;$nodeDirectory;$env:PATH"
Set-Location $root
