#Requires -RunAsAdministrator
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidateScript({ Test-Path -LiteralPath $_ -PathType Leaf })]
    [string]$ServiceExecutable
)

$ErrorActionPreference = 'Stop'
$serviceName = 'FocusForgeService'
$resolvedExecutable = (Resolve-Path -LiteralPath $ServiceExecutable).Path

if (Get-Service -Name $serviceName -ErrorAction SilentlyContinue) {
    throw "$serviceName already exists. Remove the development service before reinstalling it."
}

sc.exe create $serviceName "binPath= `"$resolvedExecutable`"" start= delayed-auto DisplayName= "FocusForge Protection Service"
if ($LASTEXITCODE -ne 0) { throw 'Windows could not create the service.' }

sc.exe description $serviceName "Applies locally configured FocusForge application-blocking policies."
if ($LASTEXITCODE -ne 0) { throw 'Windows could not set the service description.' }

sc.exe failure $serviceName reset= 86400 actions= restart/5000/restart/15000/restart/60000
if ($LASTEXITCODE -ne 0) { throw 'Windows could not configure service recovery.' }

Start-Service -Name $serviceName
Get-Service -Name $serviceName

