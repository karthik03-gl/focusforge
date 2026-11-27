$registryPaths = @(
    'HKCU:\Software\Google\Chrome\NativeMessagingHosts\com.focusforge.native',
    'HKCU:\Software\Microsoft\Edge\NativeMessagingHosts\com.focusforge.native'
)
foreach ($registryPath in $registryPaths) {
    if (Test-Path -LiteralPath $registryPath) {
        Remove-Item -LiteralPath $registryPath -Recurse -Force
    }
}
$manifestPath = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'FocusForge\NativeMessaging\com.focusforge.native.json'
if (Test-Path -LiteralPath $manifestPath) {
    Remove-Item -LiteralPath $manifestPath -Force
}
Write-Host 'Unregistered FocusForge native messaging.'
