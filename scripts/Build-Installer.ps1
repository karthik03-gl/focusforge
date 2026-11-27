[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[a-p]{32}$')]
    [string] $ChromeExtensionId,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[a-p]{32}$')]
    [string] $EdgeExtensionId
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$dotnet = Join-Path $root '.dotnet\dotnet.exe'
if (-not (Test-Path -LiteralPath $dotnet)) { $dotnet = 'dotnet' }

& $dotnet publish (Join-Path $root 'apps\windows-service\FocusForge.Service.csproj') -c Release -o (Join-Path $root 'artifacts\service')
& $dotnet publish (Join-Path $root 'apps\native-messaging-host\FocusForge.NativeHost.csproj') -c Release -o (Join-Path $root 'artifacts\native-host')
& $dotnet publish (Join-Path $root 'apps\tray-agent\FocusForge.TrayAgent.csproj') -c Release -o (Join-Path $root 'artifacts\tray-agent')
& npm.cmd run build:extension --prefix $root
& npm.cmd --workspace '@focusforge/desktop-ui' run tauri build --prefix $root -- --no-bundle

$dashboard = Join-Path $root 'apps\desktop-ui\src-tauri\target\release\focusforge-desktop.exe'
$service = Join-Path $root 'artifacts\service\FocusForge.Service.exe'
$nativeHost = Join-Path $root 'artifacts\native-host\FocusForge.NativeHost.exe'
$tray = Join-Path $root 'artifacts\tray-agent\FocusForge.TrayAgent.exe'
$extension = Join-Path $root 'apps\browser-extension\dist'
foreach ($path in @($dashboard, $service, $nativeHost, $tray, $extension)) {
    if (-not (Test-Path -LiteralPath $path)) { throw "Installer input is missing: $path" }
}

$generated = Join-Path $root 'artifacts\installer-input'
New-Item -ItemType Directory -Path $generated -Force | Out-Null
$manifestPath = Join-Path $generated 'native-host-manifest.json'
$hostPath = 'C:\\Program Files\\FocusForge\\FocusForge.NativeHost.exe'
$manifest = @{
    name = 'com.focusforge.native'
    description = 'FocusForge browser integration'
    path = $hostPath
    type = 'stdio'
    allowed_origins = @(
        "chrome-extension://$ChromeExtensionId/",
        "chrome-extension://$EdgeExtensionId/"
    ) | Select-Object -Unique
} | ConvertTo-Json -Depth 3
Set-Content -LiteralPath $manifestPath -Value $manifest -Encoding utf8NoBOM

& $dotnet build (Join-Path $root 'installer\windows\FocusForge.Installer.wixproj') -c Release `
    -p:DashboardExe=$dashboard -p:ServiceExe=$service -p:NativeHostExe=$nativeHost `
    -p:NativeHostManifest=$manifestPath -p:TrayExe=$tray -p:ExtensionDir=$extension `
    -p:ChromeExtensionId=$ChromeExtensionId -p:EdgeExtensionId=$EdgeExtensionId

$msi = Get-ChildItem -Path (Join-Path $root 'installer\windows\bin\Release') -Filter 'FocusForge-Setup-x64.msi' -Recurse | Select-Object -First 1
if (-not $msi) { throw 'WiX did not produce FocusForge-Setup-x64.msi.' }
New-Item -ItemType Directory -Path (Join-Path $root 'artifacts\release') -Force | Out-Null
Copy-Item -LiteralPath $msi.FullName -Destination (Join-Path $root 'artifacts\release\FocusForge-Setup-x64.msi') -Force
$releaseMsi = Join-Path $root 'artifacts\release\FocusForge-Setup-x64.msi'
$msiHash = (Get-FileHash -LiteralPath $releaseMsi -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$releaseMsi.sha256" -Value "$msiHash  FocusForge-Setup-x64.msi" -Encoding ascii
Write-Host "Built $($msi.FullName)"
