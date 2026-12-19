param(
    [ValidateSet('build', 'deploy', 'restart-current', 'start', 'restart', 'stop', 'status')][string]$Mode = 'status',
    [ValidateSet('all', 'gateway', 'login', 'game', 'map', 'archive')][string]$Target = 'all',
    [string]$UseBuildDirectory, [string]$UseArchiveBuildDirectory, [switch]$AsJson, [switch]$Graceful
)
$ErrorActionPreference = 'Stop'
$serviceWorkspace = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$serviceManager = Join-Path $serviceWorkspace 'work/build/Impact.Service.Manager/bin/Debug/net8.0/Impact.Service.Manager.dll'
$serviceMarker = Join-Path $serviceWorkspace 'work/runtime/services/fleet.local.json'
if (-not (Test-Path -LiteralPath $serviceMarker -PathType Leaf)) { throw 'The five-service deployment has not been selected.' }
$selectedFleet = Get-Content -LiteralPath $serviceMarker -Raw | ConvertFrom-Json
if ($selectedFleet.architecture -ne 'five-service' -or -not (Test-Path -LiteralPath $serviceManager -PathType Leaf)) {
    throw 'The selected five-service deployment or its manager is unavailable; no legacy fallback.'
}
function Invoke-ServiceManager([string]$Action, [string]$Role = $Target) {
    & dotnet $serviceManager $Action $Role --workspace $serviceWorkspace
    if ($LASTEXITCODE -ne 0) { throw "Five-service $Action $Role did not complete; original ownership is retained." }
}
function Stop-ServiceForUpdate {
    if (-not $Graceful) { Invoke-ServiceManager 'dev-stop'; return }
    if ($Target -eq 'all') { Invoke-ServiceManager 'down' }
    else { Invoke-ServiceManager 'stop' }
}
function Assert-WorkspaceStorage {
    $storagePython = @('.venv/Scripts/python.exe', 'work/tools/ida-mcp-venv/Scripts/python.exe') |
        ForEach-Object { Join-Path $serviceWorkspace $_ } |
        Where-Object { Test-Path -LiteralPath $_ -PathType Leaf } | Select-Object -First 1
    if (-not $storagePython) {
        $storagePython = (Get-Command python.exe -ErrorAction Stop).Source
    }
    & $storagePython -X utf8 (Join-Path $PSScriptRoot 'workspace_storage.py') --check
    if ($LASTEXITCODE -ne 0) { throw 'Workspace storage exceeds its 70 GB budget or could not be completely scanned.' }
}
if ($Mode -eq 'status') {
    $text = & dotnet $serviceManager inspect all --workspace $serviceWorkspace
    if ($LASTEXITCODE -ne 0) { throw 'The five-service manager could not inspect the fleet.' }
    $fleet = ($text -join "`n") | ConvertFrom-Json
    $gateway = $fleet.services | Where-Object { $_.role -eq 'gateway' }
    $listeners = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in @(6545,6546,6547,6548) })
    $status = @{
        architecture = 'five-service'; services = @($fleet.services); busy = $false
        running = [bool]$gateway.running; ready = [bool]$gateway.ready; authenticated = [bool]$gateway.authenticated
        fleetReady = @($fleet.services | Where-Object { -not $_.ready }).Count -eq 0
        pid = $gateway.pid; dll = $gateway.dll; sha256 = $gateway.sha256
        buildAvailable = @($fleet.services | Where-Object { -not $_.buildAvailable }).Count -eq 0
        buildDirectory = $gateway.buildDirectory; buildSha256 = $gateway.buildSha256
        stdout = $gateway.stdout; stderr = $gateway.stderr
        ports = @(6545,6546,6547,6548 | ForEach-Object { $port = $_; @{
            port = $port; listening = [bool]($listeners | Where-Object { $_.LocalPort -eq $port -and $gateway.pid -and $_.OwningProcess -eq $gateway.pid })
        } })
    }
    $status | ConvertTo-Json -Depth 16 -Compress:$AsJson
    exit 0
}
if ($Mode -eq 'build') {
    Write-Output 'STEP=build'
    if ($Target -eq 'all') { & (Join-Path $PSScriptRoot 'build_service_foundation.ps1'); exit $LASTEXITCODE }
    Invoke-ServiceManager 'build'; Assert-WorkspaceStorage; exit 0
}
if ($UseBuildDirectory -and [IO.Path]::GetFullPath($UseBuildDirectory).TrimEnd('\','/') -ne
    [IO.Path]::GetFullPath((Join-Path $serviceWorkspace 'work/build/Impact.Server/bin/Debug/net8.0')).TrimEnd('\','/')) {
    throw 'Use the five-service manager to deploy an explicitly selected alternative build.'
}
if ($UseArchiveBuildDirectory -and [IO.Path]::GetFullPath($UseArchiveBuildDirectory).TrimEnd('\','/') -ne
    [IO.Path]::GetFullPath((Join-Path $serviceWorkspace 'work/build/Impact.PersistenceHost/bin/Debug/net8.0')).TrimEnd('\','/')) {
    throw 'Archive must belong to the selected complete service build.'
}
switch ($Mode) {
    'start' { Write-Output 'STEP=start'; if ($Target -eq 'all') { Invoke-ServiceManager 'up' } else { Invoke-ServiceManager 'start' }; break }
    'stop' { Write-Output 'STEP=stop'; if ($Target -eq 'all') { Invoke-ServiceManager 'down' } else { Invoke-ServiceManager 'stop' }; break }
    'restart-current' {
        Write-Output 'STEP=stop'
        Stop-ServiceForUpdate
        Write-Output 'STEP=start'
        if ($Target -eq 'all') { Invoke-ServiceManager 'up' }
        else { Invoke-ServiceManager 'start' }
        break
    }
    default {
        if ($Target -ne 'all') { throw 'Complete deployment selects all services so dependency build pins remain consistent.' }
        if ($Mode -eq 'restart' -and -not $UseBuildDirectory) {
            Write-Output 'STEP=build'
            & (Join-Path $PSScriptRoot 'build_service_foundation.ps1')
            if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
        }
        Write-Output 'STEP=stop'; Stop-ServiceForUpdate
        Write-Output 'STEP=copy'
        & (Join-Path $PSScriptRoot 'configure_services.ps1') -RefreshBuildPins
        if ($LASTEXITCODE -ne 0) { throw 'Five-service build pin configuration did not complete.' }
        Invoke-ServiceManager 'deploy'
        & (Join-Path $PSScriptRoot 'prune_service_snapshots.ps1') -Apply
        Assert-WorkspaceStorage
        Write-Output 'STEP=start'; Invoke-ServiceManager 'up'
    }
}
Write-Output 'STEP=health'
exit 0
