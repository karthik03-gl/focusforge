#Requires -RunAsAdministrator
[CmdletBinding(SupportsShouldProcess)]
param(
    [Parameter(Mandatory = $true)]
    [ValidateScript({ Test-Path -LiteralPath $_ -PathType Leaf })]
    [string] $BackupFile,

    [string] $DataDirectory = (Join-Path $env:ProgramData 'FocusForge')
)

$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $BackupFile).Path
$targetDirectory = [IO.Path]::GetFullPath($DataDirectory)
$target = Join-Path $targetDirectory 'focusforge.db'
$header = [byte[]]::new(16)
$stream = [IO.File]::OpenRead($source)
try { if ($stream.Read($header, 0, 16) -ne 16) { throw 'Backup is too short to be a SQLite database.' } }
finally { $stream.Dispose() }
if ([Text.Encoding]::ASCII.GetString($header) -ne "SQLite format 3`0") {
    throw 'The selected file is not a valid SQLite database.'
}

if (-not $PSCmdlet.ShouldProcess($target, "Restore FocusForge database from $source")) { return }
$service = Get-Service -Name 'FocusForgeService' -ErrorAction SilentlyContinue
if ($service -and $service.Status -ne 'Stopped') {
    Stop-Service -Name 'FocusForgeService' -Force
    $service.WaitForStatus('Stopped', [TimeSpan]::FromSeconds(20))
}
New-Item -ItemType Directory -Path $targetDirectory -Force | Out-Null
if (Test-Path -LiteralPath $target) {
    $recovery = Join-Path $targetDirectory ("focusforge.pre-restore-{0:yyyyMMdd-HHmmss}.db" -f (Get-Date))
    Copy-Item -LiteralPath $target -Destination $recovery
    Write-Host "Preserved the previous database at $recovery"
}
Copy-Item -LiteralPath $source -Destination $target -Force
foreach ($sidecar in @("$target-wal", "$target-shm")) {
    if (Test-Path -LiteralPath $sidecar) { Remove-Item -LiteralPath $sidecar -Force }
}
if ($service) { Start-Service -Name 'FocusForgeService' }
Write-Host "Restored FocusForge database from $source"
