[CmdletBinding()]
param(
    [switch] $RemoveData
)

$ErrorActionPreference = 'Stop'
$stopScript = Join-Path $PSScriptRoot 'Stop-FocusForge.ps1'
if (Test-Path -LiteralPath $stopScript) {
    & $stopScript -Force
}

$runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
if (Test-Path -LiteralPath $runKey) {
    Remove-ItemProperty -Path $runKey -Name 'FocusForgeAgent' -ErrorAction SilentlyContinue
}

$programsDir = Join-Path ([Environment]::GetFolderPath('Programs')) 'FocusForge'
if (Test-Path -LiteralPath $programsDir) {
    Remove-Item -LiteralPath $programsDir -Recurse -Force
}

$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) 'FocusForge.lnk'
if (Test-Path -LiteralPath $desktopShortcut) {
    Remove-Item -LiteralPath $desktopShortcut -Force
}

if ($RemoveData) {
    $dataDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FocusForge'
    if (Test-Path -LiteralPath $dataDir) {
        Remove-Item -LiteralPath $dataDir -Recurse -Force
    }
    Write-Host 'Removed FocusForge startup registration, shortcuts, and local data.'
} else {
    Write-Host 'Removed FocusForge startup registration and shortcuts. Local data was preserved.'
}
