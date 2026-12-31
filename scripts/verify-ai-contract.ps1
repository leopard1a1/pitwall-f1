param(
    [switch]$LintOnly
)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\dev-env.ps1"

if (-not $LintOnly) {
    & "$PSScriptRoot\test.ps1" -SkipFrontendInstall
    if ($LASTEXITCODE -ne 0) {
        throw "Full AI contract verification failed with exit code $LASTEXITCODE."
    }
    exit 0
}

node "$root\scripts\check-ai-governance.mjs"
if ($LASTEXITCODE -ne 0) {
    throw "AI governance lint failed."
}

node "$root\scripts\ai-governance.test.mjs"
if ($LASTEXITCODE -ne 0) {
    throw "AI governance guard tests failed."
}

Write-Host "`nAI rules and document contracts passed." -ForegroundColor Green
