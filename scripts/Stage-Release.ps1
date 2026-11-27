[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$releaseRoot = Join-Path $root 'artifacts\release'
$stageRoot = Join-Path $releaseRoot 'FocusForge-windows-x64'
if (Test-Path -LiteralPath $stageRoot) { Remove-Item -LiteralPath $stageRoot -Recurse -Force }
New-Item -ItemType Directory -Path $stageRoot -Force | Out-Null

$required = @(
    (Join-Path $root 'artifacts\service'),
    (Join-Path $root 'artifacts\native-host'),
    (Join-Path $root 'artifacts\tray-agent'),
    (Join-Path $root 'apps\browser-extension\dist'),
    (Join-Path $root 'apps\desktop-ui\src-tauri\target\release\focusforge-desktop.exe')
)
foreach ($path in $required) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Required release input is missing: $path" }
}

Copy-Item -LiteralPath $required[0] -Destination (Join-Path $stageRoot 'service') -Recurse
Copy-Item -LiteralPath $required[1] -Destination (Join-Path $stageRoot 'native-host') -Recurse
Copy-Item -LiteralPath $required[2] -Destination (Join-Path $stageRoot 'tray-agent') -Recurse
Copy-Item -LiteralPath $required[3] -Destination (Join-Path $stageRoot 'extension') -Recurse
Copy-Item -LiteralPath $required[4] -Destination (Join-Path $stageRoot 'FocusForge.exe')
Copy-Item -LiteralPath (Join-Path $root 'scripts\Install-Service.ps1') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'scripts\Uninstall-Service.ps1') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'scripts\Register-NativeHost.ps1') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'scripts\Unregister-NativeHost.ps1') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'scripts\Install-BrowserPolicies.ps1') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'scripts\Uninstall-BrowserPolicies.ps1') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'scripts\Restore-DatabaseBackup.ps1') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'README.md') -Destination $stageRoot
Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md') -Destination $stageRoot

$zipPath = Join-Path $releaseRoot 'FocusForge-windows-x64.zip'
if (Test-Path -LiteralPath $zipPath) { Remove-Item -LiteralPath $zipPath -Force }
Compress-Archive -LiteralPath $stageRoot -DestinationPath $zipPath -CompressionLevel Optimal
$hashPath = "$zipPath.sha256"
$hash = (Get-FileHash -LiteralPath $zipPath -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath $hashPath -Value "$hash  $([IO.Path]::GetFileName($zipPath))" -Encoding ascii
Write-Host "Release staged at $zipPath"
Write-Host "SHA-256 written to $hashPath"
