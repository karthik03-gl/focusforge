[CmdletBinding()]
param(
    [switch] $NoBrowser,
    [switch] $NoTray,
    [int] $Port = 17420,
    [string] $DataDirectory = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FocusForge')
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$agentScript = Join-Path $root 'apps\local-agent\server.mjs'
$trayScript = Join-Path $PSScriptRoot 'Tray-Agent.ps1'

if (-not (Get-Command node -ErrorAction SilentlyContinue)) {
    throw 'Node.js 24+ is required. Install it from https://nodejs.org/ and retry.'
}

$nodeMajor = [int]((node -p "process.versions.node.split('.')[0]").Trim())
if ($nodeMajor -lt 24) {
    throw "Node.js 24+ is required (found v$nodeMajor)."
}

New-Item -ItemType Directory -Path $DataDirectory -Force | Out-Null
$url = "http://127.0.0.1:$Port"

$alreadyRunning = $false
try {
    $resp = Invoke-RestMethod -Uri "$url/api/request" -Method Post -ContentType 'application/json' -Body '{"version":1,"operation":"health.get"}' -TimeoutSec 2
    if ($resp.success) { $alreadyRunning = $true }
} catch {}

if (-not $alreadyRunning) {
    $env:FocusForge__DataDirectory = $DataDirectory
    $env:FocusForge__Port = [string]$Port
    $agentProc = Start-Process -FilePath (Get-Command node).Source -ArgumentList @("`"$agentScript`"") -WorkingDirectory $root -WindowStyle Hidden -PassThru
    $deadline = (Get-Date).AddSeconds(10)
    $ready = $false
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 250
        try {
            $resp = Invoke-RestMethod -Uri "$url/api/request" -Method Post -ContentType 'application/json' -Body '{"version":1,"operation":"health.get"}' -TimeoutSec 2
            if ($resp.success) { $ready = $true; break }
        } catch {}
    }
    if (-not $ready) {
        if ($agentProc -and -not $agentProc.HasExited) { Stop-Process -Id $agentProc.Id -Force }
        throw 'FocusForge background agent failed to become ready in time.'
    }
    Write-Host "Started FocusForge background agent (PID $($agentProc.Id)) at $url/"
} else {
    Write-Host "FocusForge background agent is already running at $url/"
}

$trayPidFile = Join-Path $DataDirectory 'tray.json'
$trayRunning = $false
if (Test-Path -LiteralPath $trayPidFile) {
    try {
        $info = Get-Content -LiteralPath $trayPidFile -Raw | ConvertFrom-Json
        if ($info.pid -and (Get-Process -Id ([int]$info.pid) -ErrorAction SilentlyContinue)) { $trayRunning = $true }
    } catch {}
}

if (-not $NoTray -and -not $trayRunning -and (Test-Path -LiteralPath $trayScript)) {
    Start-Process -FilePath 'powershell.exe' -ArgumentList @('-NoProfile', '-WindowStyle', 'Hidden', '-ExecutionPolicy', 'Bypass', '-File', "`"$trayScript`"", '-AgentUrl', $url, '-PidFile', "`"$trayPidFile`"") -WindowStyle Hidden | Out-Null
    Write-Host 'Started FocusForge Windows tray icon.'
}

if (-not $NoBrowser) {
    Start-Process "$url/"
}
