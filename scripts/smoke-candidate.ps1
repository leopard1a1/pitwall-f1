param(
    [string]$Version = "1.1.0",
    [int]$TimeoutSeconds = 45,
    [int]$WebPort = 0
)

$ErrorActionPreference = "Stop"
. "$PSScriptRoot\dev-env.ps1"

if ($WebPort -le 0) {
    $probe = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, 0)
    $probe.Start()
    try {
        $WebPort = ([System.Net.IPEndPoint]$probe.LocalEndpoint).Port
    } finally {
        $probe.Stop()
    }
}

$candidate = Join-Path $root "dist\candidate\PitWall-$Version-win-x64-framework-dependent"
if (-not (Test-Path -LiteralPath (Join-Path $candidate "PitWall.exe"))) {
    throw "Candidate not found: $candidate. Run scripts\package.ps1 first."
}
$distBefore = @(Get-ChildItem -LiteralPath $candidate -Recurse -File).Count
$smokeRoot = Join-Path $root ".tools\candidate-smoke"
if (Test-Path -LiteralPath $smokeRoot) { Remove-Item -LiteralPath $smokeRoot -Recurse -Force }
New-Item -ItemType Directory -Force -Path $smokeRoot | Out-Null
Copy-Item -Path (Join-Path $candidate "*") -Destination $smokeRoot -Recurse -Force

$settingsDirectory = Join-Path $smokeRoot ("data\" + [char]0x8BBE + [char]0x7F6E)
New-Item -ItemType Directory -Force -Path $settingsDirectory | Out-Null
$settings = [ordered]@{
    schemaVersion = 1
    revision = 0
    defaultGame = "F1_25"
    webPort = $WebPort
    telemetryPort = 20777
    listenScope = "Loopback"
    autoSwitchToLive = $true
    lastReceiveEnabled = $false
    disclaimerVersion = $null
    disclaimerHash = $null
    disclaimerAcceptedAt = $null
}
$settingsJson = $settings | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText(
    (Join-Path $settingsDirectory "settings.json"),
    $settingsJson,
    (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Smoke port: $WebPort"

$exe = Join-Path $smokeRoot "PitWall.exe"
$stdout = Join-Path $smokeRoot "smoke-stdout.log"
$stderr = Join-Path $smokeRoot "smoke-stderr.log"
$process = $null
$failure = $null
try {
    $process = Start-Process -FilePath $exe -ArgumentList "--no-browser --skip-startup-dialog" -WorkingDirectory $smokeRoot -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    $index = $null
    while ((Get-Date) -lt $deadline) {
        if ($process.HasExited) { throw "PitWall.exe exited early with code $($process.ExitCode)." }
        try {
            $response = Invoke-WebRequest -Uri "http://127.0.0.1:$WebPort/" -UseBasicParsing -TimeoutSec 3
            if ($response.StatusCode -eq 200) { $index = $response; break }
        } catch {
            Start-Sleep -Milliseconds 400
        }
    }
    if ($null -eq $index) { throw "Home page did not respond within $TimeoutSeconds seconds." }
    $content = [string]$index.Content
    if ($content -notmatch '<div id="root"') { throw "Home page did not contain the React root element." }

    $bootstrapResponse = Invoke-WebRequest -Uri "http://127.0.0.1:$WebPort/api/v1/bootstrap" -UseBasicParsing -TimeoutSec 5
    if ($bootstrapResponse.StatusCode -ne 200) { throw "Bootstrap endpoint did not return 200." }
    $boot = $bootstrapResponse.Content | ConvertFrom-Json
    if ($boot.isHost -ne $true) { throw "Bootstrap isHost was not true on loopback." }
    if ($boot.confirmation.confirmed -ne $false) { throw "Expected first-run disclaimer to be unconfirmed in the isolated data directory." }
    if ($boot.appVersion -ne $Version) { throw "Candidate appVersion '$($boot.appVersion)' does not match $Version." }
    $games = @($boot.telemetryGames)
    if ($games.Count -ne 3) { throw "Bootstrap should expose exactly three telemetry support entries." }
    $live = @($games | Where-Object { $_.liveTelemetryEnabled -eq $true } | ForEach-Object { $_.game })
    if (($live -join ',') -ne 'F1_25,F1_23') { throw "Production support gate must enable F1 25 and signed F1 23, got: $($live -join ',')." }
    $f124 = $games | Where-Object { $_.game -eq 'F1_24' }
    if ($f124.supportKind -ne 'LocalPlan' -or
        $f124.optionLabel -notmatch '^F1 24 ') {
        throw "Production bootstrap labels do not match local-plan gate."
    }

    $match = [regex]::Match($content, '/assets/index-[A-Za-z0-9_-]+\.js')
    if (-not $match.Success) { throw "No built index JS reference found in index.html." }
    $asset = Invoke-WebRequest -Uri ("http://127.0.0.1:$WebPort" + $match.Value) -UseBasicParsing -TimeoutSec 5
    if ($asset.StatusCode -ne 200 -or ([string]$asset.Content).Length -lt 1000) { throw "Built JS asset could not be fetched." }

    $dataDir = Join-Path $smokeRoot "data"
    if (-not (Test-Path -LiteralPath (Join-Path $dataDir ".pitwall-version.json"))) { throw "Isolated data directory was not initialized next to the executable." }
    $distAfter = @(Get-ChildItem -LiteralPath $candidate -Recurse -File).Count
    if ($distAfter -ne $distBefore) { throw "Candidate distribution directory changed during the smoke run." }

    Write-Host "Home page: HTTP 200 ($($index.RawContentLength) bytes)"
    Write-Host "Bootstrap: HTTP 200, isHost=$($boot.isHost), confirmed=$($boot.confirmation.confirmed)"
    Write-Host "Version/support: $($boot.appVersion), live=$($live -join ','), F1 24=LocalPlan"
    Write-Host "Built JS asset: $($match.Value) HTTP 200 ($(([string]$asset.Content).Length) chars)"
    Write-Host "Isolated data directory initialised: $dataDir"
    Write-Host "Candidate dist file count unchanged: $distBefore"
    Write-Host "Candidate smoke: OK"
} catch {
    $failure = $_
    Write-Host "Candidate smoke failed: $($_.Exception.Message)"
    if (Test-Path -LiteralPath $stderr) { Write-Host "--- stderr ---"; Get-Content -LiteralPath $stderr -Tail 20 }
    if (Test-Path -LiteralPath $stdout) { Write-Host "--- stdout ---"; Get-Content -LiteralPath $stdout -Tail 20 }
} finally {
    if ($null -ne $process -and -not $process.HasExited) {
        & taskkill.exe /PID $process.Id /T /F *> $null
        try { $process.WaitForExit(8000) | Out-Null } catch { }
    }
    Start-Sleep -Milliseconds 800
    $released = $true
    $check = New-Object System.Net.Sockets.TcpListener([System.Net.IPAddress]::Loopback, $WebPort)
    try { $check.Start(); $check.Stop() } catch { $released = $false }
    Write-Host "Port $WebPort released after process stop: $released"
    if (-not $released) {
        if ($null -eq $failure) { $failure = "Port $WebPort was not released after stopping the candidate process." }
    }
    if (Test-Path -LiteralPath $smokeRoot) { Remove-Item -LiteralPath $smokeRoot -Recurse -Force -ErrorAction SilentlyContinue }
}
if ($null -ne $failure) { exit 1 }
exit 0
