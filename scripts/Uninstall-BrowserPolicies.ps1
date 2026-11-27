#Requires -RunAsAdministrator
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$policyValueName = '1000'
foreach ($policyPath in @(
    'HKLM:\Software\Policies\Google\Chrome\ExtensionInstallForcelist',
    'HKLM:\Software\Policies\Microsoft\Edge\ExtensionInstallForcelist'
)) {
    if (Test-Path -LiteralPath $policyPath) {
        Remove-ItemProperty -LiteralPath $policyPath -Name $policyValueName -ErrorAction SilentlyContinue
    }
}

Write-Host 'Removed FocusForge Chrome and Edge force-install policies.'
