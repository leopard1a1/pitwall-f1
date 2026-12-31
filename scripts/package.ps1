param(
    [string]$Version = "1.1.0",
    [switch]$SkipWebBuild,
    [switch]$VerifyOnly
)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\dev-env.ps1"

$web = Join-Path $root "src\PitWall.Web"
$project = Join-Path $root "src\PitWall.Desktop\PitWall.Desktop.csproj"
$buildOut = Join-Path $root "src\PitWall.Desktop\bin\Release\net10.0-windows"
$serverWeb = Join-Path $root "src\PitWall.Server\wwwroot"
$notesSource = Join-Path $root "packaging\CANDIDATE-NOTES.md"
$usageSource = Join-Path $root "packaging\USAGE.md"
$tutorialSourceName = "$([char]0x4F7F)$([char]0x7528)$([char]0x6559)$([char]0x5B66).md"
$tutorialPackageName = "USAGE-TUTORIAL.md"
$tutorialSource = Join-Path $root ("docs\" + $tutorialSourceName)
$thirdPartySource = Join-Path $root "packaging\THIRD-PARTY.md"
$distRoot = Join-Path $root "dist\candidate"
$name = "PitWall-$Version-win-x64-framework-dependent"
$stage = Join-Path $distRoot $name
$zip = "$stage.zip"
$manifestPath = Join-Path $stage "CANDIDATE.json"
$sumsPath = Join-Path $stage "SHA256SUMS.txt"

function Invoke-Checked {
    param([string]$Label, [scriptblock]$Action)
    & $Action
    if ($LASTEXITCODE -ne 0) { throw "$Label failed with exit code $LASTEXITCODE." }
}

function Get-RelativePath {
    param([string]$Base, [string]$Path)
    return $Path.Substring($Base.Length + 1).Replace('\', '/')
}

function Test-Candidate {
    if (-not (Test-Path -LiteralPath $manifestPath)) { throw "Candidate manifest missing: $manifestPath" }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw -Encoding UTF8 | ConvertFrom-Json
    $mismatch = New-Object System.Collections.ArrayList
    foreach ($entry in $manifest.files) {
        $path = Join-Path $stage ($entry.path.Replace('/', '\'))
        if (-not (Test-Path -LiteralPath $path)) { [void]$mismatch.Add("missing:$($entry.path)"); continue }
        $item = Get-Item -LiteralPath $path
        if ($item.Length -ne [long]$entry.bytes) { [void]$mismatch.Add("size:$($entry.path)"); continue }
        $hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($hash -ne $entry.sha256) { [void]$mismatch.Add("hash:$($entry.path)") }
    }
    if ($mismatch.Count -gt 0) { throw "Candidate file verification failed: $($mismatch -join ', ')" }
    if (-not (Test-Path -LiteralPath $sumsPath)) { throw "SHA256SUMS.txt missing." }
    foreach ($line in (Get-Content -LiteralPath $sumsPath -Encoding ASCII)) {
        if ($line -notmatch '^([0-9a-f]{64})  (.+)$') { throw "Bad SHA256SUMS line: $line" }
        $expected = $Matches[1]
        $rel = $Matches[2]
        $path = Join-Path $stage ($rel.Replace('/', '\'))
        if (-not (Test-Path -LiteralPath $path)) { throw "SHA256SUMS references missing file: $rel" }
        $actual = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($actual -ne $expected) { throw "SHA256SUMS mismatch: $rel" }
    }
    return $manifest
}

if (-not $VerifyOnly) {
    if (-not (Test-Path (Join-Path $web "node_modules"))) {
        throw "Web dependencies are missing. Run scripts\test.ps1 (or restore-deps) first."
    }
    if (-not (Test-Path -LiteralPath $notesSource)) { throw "Candidate notes template missing: $notesSource" }
    if (-not (Test-Path -LiteralPath $usageSource)) { throw "Usage guide template missing: $usageSource" }
    if (-not (Test-Path -LiteralPath $tutorialSource)) { throw "Usage tutorial template missing: $tutorialSource" }
    if (-not (Test-Path -LiteralPath $thirdPartySource)) { throw "Third-party component list template missing: $thirdPartySource" }
    if (-not $SkipWebBuild) {
        Invoke-Checked "Web production build" { & pnpm --dir $web build }
    }
    Invoke-Checked "Desktop Release build" { & dotnet build $project -c Release --no-restore -m:1 --verbosity minimal }
    if (-not (Test-Path -LiteralPath (Join-Path $buildOut "PitWall.exe"))) {
        throw "Desktop build output not found: $buildOut"
    }
    if (-not (Test-Path -LiteralPath (Join-Path $serverWeb "index.html"))) {
        throw "Built web assets are missing: $serverWeb\index.html"
    }
    if (Test-Path -LiteralPath $stage) { Remove-Item -LiteralPath $stage -Recurse -Force }
    if (Test-Path -LiteralPath $zip) { Remove-Item -LiteralPath $zip -Force }
    if (Test-Path -LiteralPath "$zip.sha256") { Remove-Item -LiteralPath "$zip.sha256" -Force }
    New-Item -ItemType Directory -Force -Path $stage | Out-Null
    Copy-Item -Path (Join-Path $buildOut "*") -Destination $stage -Recurse -Force

    # Refresh web assets from the freshly built Server wwwroot so stale hashed bundles can never remain.
    $stageWeb = Join-Path $stage "wwwroot"
    if (Test-Path -LiteralPath $stageWeb) { Remove-Item -LiteralPath $stageWeb -Recurse -Force }
    Copy-Item -LiteralPath $serverWeb -Destination $stageWeb -Recurse -Force
    Copy-Item -LiteralPath $notesSource -Destination (Join-Path $stage "CANDIDATE-NOTES.md") -Force
    $stageDocs = Join-Path $stage "docs"
    New-Item -ItemType Directory -Force -Path $stageDocs | Out-Null
    Copy-Item -LiteralPath $usageSource -Destination (Join-Path $stageDocs "USAGE.md") -Force
    Copy-Item -LiteralPath $tutorialSource -Destination (Join-Path $stageDocs $tutorialPackageName) -Force
    Copy-Item -LiteralPath $thirdPartySource -Destination (Join-Path $stageDocs "THIRD-PARTY.md") -Force

    $forbidden = @(Get-ChildItem -LiteralPath $stage -Recurse -File | Where-Object {
        $_.Name -match '^(PitWall\.TestHost|PitWall\.ProtocolLab)' -or
        $_.Extension -in '.csproj', '.map', '.ts', '.tsx'
    })
    if ($forbidden.Count -gt 0) {
        throw "Development artifacts found in candidate: $($forbidden.Name -join ', ')"
    }
    foreach ($rel in @("PitWall.exe", "PitWall.dll", "PitWall.runtimeconfig.json", "PitWall.deps.json", "wwwroot\index.html", "CANDIDATE-NOTES.md", "docs\USAGE.md", ("docs\" + $tutorialPackageName), "docs\THIRD-PARTY.md")) {
        if (-not (Test-Path -LiteralPath (Join-Path $stage $rel))) { throw "Required candidate file missing: $rel" }
    }
    $assets = @(Get-ChildItem -LiteralPath (Join-Path $stage "wwwroot\assets") -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -match '^index-.*\.(js|css)$' })
    if ($assets.Count -lt 2) { throw "Built web bundles are missing from candidate." }
    $icon = @(Get-ChildItem -LiteralPath (Join-Path $stage "resources\brand") -File -ErrorAction SilentlyContinue | Where-Object { $_.Extension -in '.ico', '.png' })
    if ($icon.Count -lt 1) { throw "Brand placeholder resources are missing from candidate." }

    $files = @(Get-ChildItem -LiteralPath $stage -Recurse -File |
        Where-Object { $_.FullName -ne $manifestPath -and $_.FullName -ne $sumsPath } |
        Sort-Object FullName)
    $entries = @()
    foreach ($file in $files) {
        $entries += [ordered]@{
            path = Get-RelativePath -Base $stage -Path $file.FullName
            bytes = $file.Length
            sha256 = (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
        }
    }
    $manifest = [ordered]@{
        schemaVersion = 1
        product = "PitWall - F1 Engineer Desk"
        version = $Version
        candidate = $name
        generatedAtUtc = (Get-Date).ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ")
        configuration = "Release"
        targetFramework = "net10.0-windows"
        deployment = "framework-dependent"
        publishMethod = "copy of Release desktop build output (offline SDK; dotnet publish target unavailable)"
        entryPoint = "PitWall.exe"
        runtimesRequired = @("Microsoft.NETCore.App 10.0.0", "Microsoft.WindowsDesktop.App 10.0.0", "Microsoft.AspNetCore.App 10.0.0")
        devArtifactsExcluded = @("PitWall.ProtocolLab", "PitWall.TestHost", "csproj", "source maps", "node_modules", "test projects")
        brandIcon = "PitWall brand assets imported from the predecessor project; publication authorization still to be confirmed"
        externalGatesNotSigned = @(
            "real F1 25 capture verification",
            "real F1 24 capture verification (F1 24 remains LocalPlan)",
            "F1 23 complete real-game scenario matrix (limited owner signoff enables live; full laps/pit/final classification/practice/sprint/wet/SC not covered)",
            "clean Windows 10/11 install and run",
            "licensed legacy brand icon",
            "real AI endpoint and voice hardware verification",
            "real phone LAN verification",
            "backup/restore, migration, overwrite-upgrade and forced-kill drills"
        )
        files = $entries
    }
    $manifest | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    $sumLines = @()
    foreach ($file in @(Get-ChildItem -LiteralPath $stage -Recurse -File | Sort-Object FullName)) {
        $sumLines += "{0}  {1}" -f (Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), (Get-RelativePath -Base $stage -Path $file.FullName)
    }
    Set-Content -LiteralPath $sumsPath -Value ($sumLines -join "`n") -Encoding ASCII
    Compress-Archive -Path (Join-Path $stage "*") -DestinationPath $zip -CompressionLevel Optimal -Force
    $zipHash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "{0}  {1}" -f $zipHash, (Split-Path -Leaf $zip) | Set-Content -LiteralPath "$zip.sha256" -Encoding ASCII
}

$verified = Test-Candidate
Write-Host "Candidate directory: $stage"
Write-Host "Version: $($verified.version)"
Write-Host "Files in manifest: $($verified.files.Count)"
if (Test-Path -LiteralPath $zip) {
    $zipItem = Get-Item -LiteralPath $zip
    Write-Host "Zip: $zip ($($zipItem.Length) bytes)"
    Write-Host "Zip SHA256: $((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant())"
}
Write-Host "Verification: OK (manifest sizes/hashes + SHA256SUMS)"
