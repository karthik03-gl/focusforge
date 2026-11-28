[CmdletBinding()]
param(
    [switch] $NoStart,
    [switch] $NoBrowser,
    [switch] $NoDesktopShortcut
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$startScript = Join-Path $PSScriptRoot 'Start-FocusForge.ps1'

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
New-Item -Path $runKey -Force | Out-Null
$startupCommand = "powershell.exe -NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$startScript`" -NoBrowser"
Set-ItemProperty -Path $runKey -Name 'FocusForgeAgent' -Value $startupCommand

$programsDir = Join-Path ([Environment]::GetFolderPath('Programs')) 'FocusForge'
New-Item -ItemType Directory -Path $programsDir -Force | Out-Null
$shell = New-Object -ComObject WScript.Shell
$iconPath = Join-Path $root 'assets\branding\focusforge.ico'

$launchShortcut = $shell.CreateShortcut((Join-Path $programsDir 'FocusForge.lnk'))
$launchShortcut.TargetPath = 'powershell.exe'
$launchShortcut.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$startScript`""
$launchShortcut.WorkingDirectory = $root
$launchShortcut.Description = 'Start FocusForge and open the dashboard'
if (Test-Path -LiteralPath $iconPath) { $launchShortcut.IconLocation = "$iconPath,0" }
$launchShortcut.Save()

if (-not $NoDesktopShortcut) {
    $desktopShortcut = $shell.CreateShortcut((Join-Path ([Environment]::GetFolderPath('Desktop')) 'FocusForge.lnk'))
    $desktopShortcut.TargetPath = 'powershell.exe'
    $desktopShortcut.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$startScript`""
    $desktopShortcut.WorkingDirectory = $root
    $desktopShortcut.Description = 'Open FocusForge'
    if (Test-Path -LiteralPath $iconPath) { $desktopShortcut.IconLocation = "$iconPath,0" }
    $desktopShortcut.Save()
}

$stopScript = Join-Path $PSScriptRoot 'Stop-FocusForge.ps1'
$stopShortcut = $shell.CreateShortcut((Join-Path $programsDir 'Stop FocusForge.lnk'))
$stopShortcut.TargetPath = 'powershell.exe'
$stopShortcut.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$stopScript`""
$stopShortcut.WorkingDirectory = $root
$stopShortcut.Description = 'Stop the FocusForge background agent'
if (Test-Path -LiteralPath $iconPath) { $stopShortcut.IconLocation = "$iconPath,0" }
$stopShortcut.Save()

Write-Host 'Installed FocusForge for the current user (Windows Startup + Start Menu + Desktop shortcut).'
Write-Host "Shortcuts: $programsDir"

if (-not $NoStart) {
    & $startScript -NoBrowser:$NoBrowser
}
