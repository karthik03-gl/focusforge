#Requires -RunAsAdministrator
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
$policyValueName = '1000'
$chromePolicy = 'HKLM:\Software\Policies\Google\Chrome\ExtensionInstallForcelist'
$edgePolicy = 'HKLM:\Software\Policies\Microsoft\Edge\ExtensionInstallForcelist'

New-Item -Path $chromePolicy -Force | Out-Null
New-ItemProperty -Path $chromePolicy -Name $policyValueName -PropertyType String -Force `
    -Value "$ChromeExtensionId;https://clients2.google.com/service/update2/crx" | Out-Null

New-Item -Path $edgePolicy -Force | Out-Null
New-ItemProperty -Path $edgePolicy -Name $policyValueName -PropertyType String -Force `
    -Value "$EdgeExtensionId;https://edge.microsoft.com/extensionwebstorebase/v1/crx" | Out-Null

Write-Host 'Installed FocusForge Chrome and Edge force-install policies.'
Write-Host 'Restart the browsers or reload policies from chrome://policy and edge://policy.'
