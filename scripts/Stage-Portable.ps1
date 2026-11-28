[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$releaseRoot = Join-Path $root 'artifacts\release'
$stageRoot = Join-Path $releaseRoot 'FocusForge-Portable-win-x64'
if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Path $stageRoot -Force | Out-Null

$required = @(
    (Join-Path $root 'apps\local-agent'),
    (Join-Path $root 'apps\desktop-ui\dist'),
    (Join-Path $root 'apps\browser-extension\dist')
)
foreach ($path in $required) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Required portable input is missing: $path" }
}

Copy-Item -LiteralPath $required[0] -Destination (Join-Path $stageRoot 'apps\local-agent') -Recurse
Copy-Item -LiteralPath $required[1] -Destination (Join-Path $stageRoot 'apps\desktop-ui\dist') -Recurse
Copy-Item -LiteralPath $required[2] -Destination (Join-Path $stageRoot 'extension') -Recurse
New-Item -ItemType Directory -Path (Join-Path $stageRoot 'assets\branding') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $root 'assets\branding\focusforge.ico') -Destination (Join-Path $stageRoot 'assets\branding\focusforge.ico')
New-Item -ItemType Directory -Path (Join-Path $stageRoot 'scripts') -Force | Out-Null
foreach ($scriptName in @(
    'Start-FocusForge.ps1',
    'Stop-FocusForge.ps1',
    'Tray-Agent.ps1',
    'Install-FocusForge.ps1',
    'Uninstall-FocusForge.ps1'
)) {
    Copy-Item -LiteralPath (Join-Path $root "scripts\$scriptName") -Destination (Join-Path $stageRoot "scripts\$scriptName")
}
Copy-Item -LiteralPath (Join-Path $root 'docs\installation\portable-windows.md') -Destination (Join-Path $stageRoot 'README.md')
Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Destination $stageRoot

Set-Content -LiteralPath (Join-Path $stageRoot 'Start-FocusForge.cmd') -Value "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"%~dp0scripts\Start-FocusForge.ps1`"`r`n" -Encoding ascii
Set-Content -LiteralPath (Join-Path $stageRoot 'Stop-FocusForge.cmd') -Value "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"%~dp0scripts\Stop-FocusForge.ps1`"`r`n" -Encoding ascii
Set-Content -LiteralPath (Join-Path $stageRoot 'Install-FocusForge.cmd') -Value "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"%~dp0scripts\Install-FocusForge.ps1`"`r`n" -Encoding ascii
Set-Content -LiteralPath (Join-Path $stageRoot 'Uninstall-FocusForge.cmd') -Value "@echo off`r`npowershell.exe -NoProfile -ExecutionPolicy Bypass -File `"%~dp0scripts\Uninstall-FocusForge.ps1`"`r`n" -Encoding ascii

$zipPath = Join-Path $releaseRoot 'FocusForge-Portable-win-x64.zip'
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Compress-Archive -LiteralPath $stageRoot -DestinationPath $zipPath -CompressionLevel Optimal
$hashPath = "$zipPath.sha256"
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath $hashPath -Value "$hash  $([IO.Path]::GetFileName($zipPath))" -Encoding ascii
Write-Host "Portable bundle staged at $zipPath"
Write-Host "SHA-256 written to $hashPath"
