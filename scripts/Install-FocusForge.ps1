[CmdletBinding()]
param(
    [switch] $NoStart,
    [switch] $NoBrowser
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

$launchShortcut = $shell.CreateShortcut((Join-Path $programsDir 'FocusForge.lnk'))
$launchShortcut.TargetPath = 'powershell.exe'
$launchShortcut.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$startScript`""
$launchShortcut.WorkingDirectory = $root
$launchShortcut.Description = 'Start FocusForge and open the dashboard'
$launchShortcut.Save()

$stopScript = Join-Path $PSScriptRoot 'Stop-FocusForge.ps1'
$stopShortcut = $shell.CreateShortcut((Join-Path $programsDir 'Stop FocusForge.lnk'))
$stopShortcut.TargetPath = 'powershell.exe'
$stopShortcut.Arguments = "-NoProfile -WindowStyle Hidden -ExecutionPolicy Bypass -File `"$stopScript`""
$stopShortcut.WorkingDirectory = $root
$stopShortcut.Description = 'Stop the FocusForge background agent'
$stopShortcut.Save()

Write-Host 'Installed FocusForge for the current user (Startup + Start Menu shortcuts).'
Write-Host "Shortcuts: $programsDir"

if (-not $NoStart) {
    & $startScript -NoBrowser:$NoBrowser
}
