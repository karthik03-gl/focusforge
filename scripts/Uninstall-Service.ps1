#Requires -RunAsAdministrator
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$serviceName = 'FocusForgeService'
$service = Get-Service -Name $serviceName -ErrorAction SilentlyContinue
if (-not $service) {
    Write-Output "$serviceName is not installed."
    return
}

if ($service.Status -ne 'Stopped') {
    Stop-Service -Name $serviceName -Force
    $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(20))
}

$serviceInfo = Get-CimInstance Win32_Service -Filter "Name='$serviceName'" -ErrorAction SilentlyContinue
if ($serviceInfo -and $serviceInfo.PathName) {
    $executablePath = if ($serviceInfo.PathName -match '^"([^"]+)"') {
        $Matches[1]
    } else {
        ($serviceInfo.PathName -split '\s+')[0]
    }
    if (Test-Path -LiteralPath $executablePath -PathType Leaf) {
        & $executablePath --cleanup-hosts
    }
}

sc.exe delete $serviceName
if ($LASTEXITCODE -ne 0) { throw 'Windows could not remove the service registration.' }
Write-Output "$serviceName was removed. Local FocusForge data was preserved."
