param(
    [string] $AgentUrl = 'http://127.0.0.1:17420',
    [string] $PidFile = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FocusForge\tray.json'),
    [string] $IconPath = (Join-Path $PSScriptRoot '..\assets\branding\focusforge.ico')
)

Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

$dir = Split-Path -Parent $PidFile
if (-not (Test-Path -LiteralPath $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
@{ pid = $PID; startedAtUtc = [DateTime]::UtcNow.ToString('o') } | ConvertTo-Json | Set-Content -LiteralPath $PidFile -Encoding utf8

function Invoke-Agent([string]$operation, $payload = $null) {
    $body = @{ version = 1; operation = $operation; payload = $payload } | ConvertTo-Json -Compress -Depth 4
    $resp = Invoke-RestMethod -Uri "$AgentUrl/api/request" -Method Post -ContentType 'application/json' -Body $body -TimeoutSec 3
    if (-not $resp.success) {
        $errMsg = if ($resp.error) { $resp.error } else { 'Request failed' }
        throw $errMsg
    }
    return $resp.data
}

$tray = New-Object System.Windows.Forms.NotifyIcon
$tray.Icon = if (Test-Path -LiteralPath $IconPath) { New-Object System.Drawing.Icon($IconPath) } else { [System.Drawing.SystemIcons]::Shield }
$tray.Text = 'FocusForge — Running in background'
$tray.Visible = $true

$menu = New-Object System.Windows.Forms.ContextMenuStrip
$openItem = $menu.Items.Add('Open FocusForge Dashboard')
$startItem = $menu.Items.Add('Start 25-minute focus')
$stopSessionItem = $menu.Items.Add('Stop current session')
$toggleAlwaysItem = $menu.Items.Add('Toggle 24/7 protection')
[void]$menu.Items.Add('-')
$stopAgentItem = $menu.Items.Add('Stop background agent')

$openItem.Add_Click({
    Start-Process "$AgentUrl/"
})

$startItem.Add_Click({
    try {
        [void](Invoke-Agent 'session.start' @{ name = 'Quick Focus'; durationMinutes = 25; locked = $false; preset = 'Deep Work'; focusMinutes = 0; breakMinutes = 0 })
        $tray.ShowBalloonTip(3000, 'Focus session started', 'FocusForge is protecting your focus for 25 minutes.', [System.Windows.Forms.ToolTipIcon]::Info)
    } catch {
        $tray.ShowBalloonTip(3000, 'Could not start session', $_.Exception.Message, [System.Windows.Forms.ToolTipIcon]::Warning)
    }
})

$stopSessionItem.Add_Click({
    try {
        [void](Invoke-Agent 'session.stop')
        $tray.ShowBalloonTip(3000, 'Session stopped', 'The active focus session has ended.', [System.Windows.Forms.ToolTipIcon]::Info)
    } catch {
        $tray.ShowBalloonTip(3000, 'Session remains active', $_.Exception.Message, [System.Windows.Forms.ToolTipIcon]::Warning)
    }
})

$toggleAlwaysItem.Add_Click({
    try {
        $details = Invoke-Agent 'policy.getDetails'
        $next = -not [bool]$details.alwaysOn
        [void](Invoke-Agent 'protection.setAlwaysOn' @{ enabled = $next })
        $stateText = if ($next) { 'enabled' } else { 'disabled' }
        $tray.ShowBalloonTip(3000, '24/7 Protection', "24/7 protection is now $stateText.", [System.Windows.Forms.ToolTipIcon]::Info)
    } catch {
        $tray.ShowBalloonTip(3000, 'Action blocked', $_.Exception.Message, [System.Windows.Forms.ToolTipIcon]::Warning)
    }
})

$stopAgentItem.Add_Click({
    try {
        [void](Invoke-Agent 'agent.stop')
        $tray.Visible = $false
        $tray.Dispose()
        Remove-Item -LiteralPath $PidFile -Force -ErrorAction SilentlyContinue
        [System.Windows.Forms.Application]::ExitThread()
    } catch {
        $tray.ShowBalloonTip(3000, 'Cannot stop agent', $_.Exception.Message, [System.Windows.Forms.ToolTipIcon]::Warning)
    }
})

$tray.ContextMenuStrip = $menu
$tray.Add_DoubleClick({ Start-Process "$AgentUrl/" })

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 4000
$timer.Add_Tick({
    try {
        $health = Invoke-Agent 'health.get'
        $tray.Text = "FocusForge — Active (rules rev $($health.policyRevision))"
    } catch {
        $tray.Visible = $false
        $tray.Dispose()
        Remove-Item -LiteralPath $PidFile -Force -ErrorAction SilentlyContinue
        [System.Windows.Forms.Application]::ExitThread()
    }
})
$timer.Start()

[System.Windows.Forms.Application]::Run()
