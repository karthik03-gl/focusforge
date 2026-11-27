[CmdletBinding()]
param(
    [int] $Port = 17420,
    [string] $DataDirectory = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FocusForge'),
    [switch] $Force
)

$ErrorActionPreference = 'Stop'
$url = "http://127.0.0.1:$Port"

$stoppedViaApi = $false
if (-not $Force) {
    try {
        $resp = Invoke-RestMethod -Uri "$url/api/request" -Method Post -ContentType 'application/json' -Body '{"version":1,"operation":"agent.stop"}' -TimeoutSec 3
        if ($resp.success) {
            $stoppedViaApi = $true
            Start-Sleep -Milliseconds 500
            Write-Host 'Stopped FocusForge background agent cleanly.'
        } else {
            throw $resp.error
        }
    } catch {
        if ($_.Exception.Message -like '*Locked Mode*') { throw }
    }
}

$agentFile = Join-Path $DataDirectory 'agent.json'
if (-not $stoppedViaApi -and (Test-Path -LiteralPath $agentFile)) {
    try {
        $info = Get-Content -LiteralPath $agentFile -Raw | ConvertFrom-Json
        if ($info.pid) {
            Stop-Process -Id ([int]$info.pid) -Force -ErrorAction SilentlyContinue
            Write-Host "Stopped FocusForge background agent process (PID $($info.pid))."
        }
    } catch {}
    Remove-Item -LiteralPath $agentFile -Force -ErrorAction SilentlyContinue
}

$trayFile = Join-Path $DataDirectory 'tray.json'
if (Test-Path -LiteralPath $trayFile) {
    try {
        $trayInfo = Get-Content -LiteralPath $trayFile -Raw | ConvertFrom-Json
        if ($trayInfo.pid) {
            Stop-Process -Id ([int]$trayInfo.pid) -Force -ErrorAction SilentlyContinue
            Write-Host "Stopped FocusForge tray icon (PID $($trayInfo.pid))."
        }
    } catch {}
    Remove-Item -LiteralPath $trayFile -Force -ErrorAction SilentlyContinue
}
