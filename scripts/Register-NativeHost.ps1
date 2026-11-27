[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[a-p]{32}$')]
    [string] $ExtensionId,

    [string] $HostExecutablePath = (Join-Path $PSScriptRoot '..\artifacts\native-host\FocusForge.NativeHost.exe')
)

$resolvedHost = (Resolve-Path -LiteralPath $HostExecutablePath -ErrorAction Stop).Path
$manifestDirectory = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FocusForge\NativeMessaging'
New-Item -ItemType Directory -Path $manifestDirectory -Force | Out-Null
$manifestPath = Join-Path $manifestDirectory 'com.focusforge.native.json'
$escapedHost = $resolvedHost.Replace('\', '\\')
$templatePath = Join-Path $PSScriptRoot '..\apps\native-messaging-host\manifest.template.json'
$manifest = (Get-Content -LiteralPath $templatePath -Raw).
    Replace('__HOST_PATH__', $escapedHost).
    Replace('__EXTENSION_ID__', $ExtensionId)
Set-Content -LiteralPath $manifestPath -Value $manifest -Encoding utf8NoBOM

$registryPaths = @(
    'HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.focusforge.native',
    'HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\com.focusforge.native'
)
foreach ($registryPath in $registryPaths) {
    New-Item -Path $registryPath -Force | Out-Null
    Set-Item -Path $registryPath -Value $manifestPath
}

Write-Host "Registered FocusForge native messaging for Chrome and Edge."
Write-Host "Manifest: $manifestPath"
