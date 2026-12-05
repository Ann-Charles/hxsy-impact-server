param(
    [ValidateSet('build', 'deploy', 'restart-current', 'start', 'restart', 'stop', 'status')][string]$Mode = 'status',
    [string]$UseBuildDirectory,
    [string]$ConfigurationPath,
    [switch]$AsJson
)
$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$buildRoot = Join-Path $workspacePath 'work\build\'
$buildDirectory = Join-Path $buildRoot 'Impact.PersistenceHost\bin\Debug\net8.0'
$runtimeRoot = Join-Path $workspacePath 'work\runtime\archive\'
$statePath = Join-Path $workspacePath 'work\runtime\local-archive.json'
if (-not $ConfigurationPath) { $ConfigurationPath = Join-Path $workspacePath 'work\runtime\persistence-host.local.json' }
$ConfigurationPath = [IO.Path]::GetFullPath($ConfigurationPath)

function Get-ArtifactHash([string]$Path) { (Get-FileHash -LiteralPath $Path -Algorithm SHA256).Hash }
function Assert-CompleteArchive([string]$Directory) {
    foreach ($required in @('Impact.PersistenceHost.dll', 'Impact.PersistenceHost.deps.json', 'Impact.PersistenceHost.runtimeconfig.json', 'Impact.Server.Compatibility.dll', 'Impact.Persistence.Contracts.dll', 'Impact.Service.Contracts.dll', 'Impact.Service.Transport.dll', 'Impact.Client.Protocol.dll')) {
        if (-not (Test-Path -LiteralPath (Join-Path $Directory $required) -PathType Leaf)) { throw "Archive artifact is incomplete: $required" }
    }
    $dependencies = Get-Content -LiteralPath (Join-Path $Directory 'Impact.PersistenceHost.deps.json') -Raw | ConvertFrom-Json
    foreach ($target in $dependencies.targets.PSObject.Properties) {
        foreach ($library in $target.Value.PSObject.Properties) {
            foreach ($assets in @($library.Value.runtime, $library.Value.native, $library.Value.runtimeTargets, $library.Value.resources)) {
                if ($assets) {
                    foreach ($asset in $assets.PSObject.Properties) {
                        $relative = if ($asset.Name.StartsWith('runtimes/')) { $asset.Name } elseif ($asset.Value.locale) { Join-Path $asset.Value.locale (Split-Path $asset.Name -Leaf) } else { Split-Path $asset.Name -Leaf }
                        if (-not (Test-Path -LiteralPath (Join-Path $Directory $relative) -PathType Leaf)) { throw "Archive dependency is missing: $relative" }
                    }
                }
            }
        }
    }
}
function Build-Archive {
    $project = Join-Path $workspacePath 'src\server\Hosts\Impact.PersistenceHost\Impact.PersistenceHost.csproj'
    & dotnet build $project "-p:HxsyBuildRoot=$buildRoot"
    if ($LASTEXITCODE -ne 0) { throw 'Archive production build failed.' }
    Assert-CompleteArchive $buildDirectory
}
function Invoke-ReadyProbe([string]$Directory) {
    $probeOutput = & dotnet (Join-Path $Directory 'Impact.PersistenceHost.dll') '--health' $workspacePath 2>&1
    if ($LASTEXITCODE -ne 0 -or -not ($probeOutput | Select-String -SimpleMatch 'ARCHIVE_READY authenticated=true persistence=true')) {
        throw 'Archive authenticated readiness failed; inspect its logs and the Game/Archive ignored configurations.'
    }
}
function Assert-GameStopped {
    # Do not stop/adopt arbitrary listeners. Any live game listener means the
    # caller must finish Game's own final-save shutdown before stopping Archive.
    if (Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in @(6545, 6546, 6547, 6548) }) {
        throw 'Game must finish its final-save shutdown before Archive is stopped or replaced.'
    }
}
function Stop-OwnedArchive {
    if (-not $running) { return }
    Assert-GameStopped
    $current = Get-CimInstance Win32_Process -Filter "ProcessId=$($running.ProcessId)"
    if (-not $current) { return }
    if ($current.CreationDate -ne $running.CreationDate -or -not $current.CommandLine.Contains("`"$activeDll`"")) { throw 'Archive ownership changed; it will not be stopped.' }
    $signal = $null
    try { $signal = [Threading.EventWaitHandle]::OpenExisting("Local\ImpactArchiveShutdown-$($current.ProcessId)") }
    catch [Threading.WaitHandleCannotBeOpenedException] { throw 'Archive has no graceful shutdown signal; no forced stop is performed.' }
    try { $signal.Set() | Out-Null } finally { $signal.Dispose() }
    $process = Get-Process -Id $current.ProcessId
    try {
        if (-not $process.WaitForExit(120000)) { throw 'Archive has not finished its accepted PG/output drain; no forced stop is performed.' }
        if ($process.ExitCode -ne 0) { throw 'Archive exited with an incomplete drain; inspect its logs before restarting.' }
    } finally { $process.Dispose() }
}

$algorithm = [Security.Cryptography.SHA256]::Create()
try { $mutexKey = [BitConverter]::ToString($algorithm.ComputeHash([Text.Encoding]::UTF8.GetBytes($workspacePath.ToLowerInvariant()))).Replace('-', '').Substring(0, 16) }
finally { $algorithm.Dispose() }
$operationMutex = [Threading.Mutex]::new($false, "Local\ImpactArchiveOperation-$mutexKey")
$ownsMutex = $false
if ($Mode -ne 'status') {
    try { $ownsMutex = $operationMutex.WaitOne(0) } catch [Threading.AbandonedMutexException] { $ownsMutex = $true }
    if (-not $ownsMutex) { $operationMutex.Dispose(); throw 'Another Archive operation is running.' }
}
try {
    if ($Mode -eq 'build') { Build-Archive; exit 0 }
    if ($UseBuildDirectory) {
        $buildDirectory = [IO.Path]::GetFullPath($UseBuildDirectory)
        $allowedRoot = [IO.Path]::GetFullPath((Join-Path $workspacePath 'work\build\'))
        if (-not $buildDirectory.StartsWith($allowedRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Archive existing build must stay under work/build/.' }
    }
    $state = $null; $running = $null; $activeDll = $null
    if (Test-Path -LiteralPath $statePath) {
        $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
        $activeDll = [IO.Path]::GetFullPath($state.dll)
        if (-not $activeDll.StartsWith($runtimeRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Saved Archive path is outside its runtime directory.' }
        # An unelevated launcher may not see an elevated process command line.
        # This branch is reuse-only: require both saved-PID listeners plus real
        # service authentication, and never stop or adopt another process.
        if ($Mode -eq 'start' -and @($state.ports).Count -eq 2) {
            $ownedPorts = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object {
                $_.OwningProcess -eq [int]$state.processId -and $_.LocalPort -in @($state.ports)
            })
            if (@($ownedPorts.LocalPort | Sort-Object -Unique).Count -eq 2) {
                Invoke-ReadyProbe (Split-Path $activeDll -Parent)
                Write-Output "Archive already authenticated and ready: PID=$($state.processId)"
                exit 0
            }
        }
        $candidate = Get-CimInstance Win32_Process -Filter "ProcessId=$([int]$state.processId)"
        if ($candidate -and $candidate.CommandLine -and $candidate.CommandLine.Contains("`"$activeDll`"") -and $candidate.CreationDate.ToUniversalTime() -eq ([DateTimeOffset]$state.creationUtc).UtcDateTime) { $running = $candidate }
    }
    if ($Mode -eq 'status') {
        $ready = $false
        if ($running) { try { Invoke-ReadyProbe (Split-Path $activeDll -Parent); $ready = $true } catch { } }
        if ($AsJson) { @{ running = [bool]$running; ready = $ready; pid = $(if ($running) { $running.ProcessId } else { $null }); dll = $activeDll; sha256 = $(if ($state) { $state.sha256 } else { $null }) } | ConvertTo-Json -Compress }
        else { Write-Output "Archive running=$([bool]$running) authenticatedReady=$ready" }
        exit 0
    }
    if ($Mode -eq 'stop') { Stop-OwnedArchive; Write-Output 'Task-owned Archive is stopped after Game.'; exit 0 }
    if ($running -and $Mode -eq 'start') { Invoke-ReadyProbe (Split-Path $activeDll -Parent); Write-Output "Archive already ready: PID=$($running.ProcessId)"; exit 0 }
    if (-not (Test-Path -LiteralPath $ConfigurationPath -PathType Leaf)) { throw 'Provide work/runtime/persistence-host.local.json before starting Archive.' }
    if (-not (Test-Path -LiteralPath (Join-Path $workspacePath 'work\runtime\game-archive.local.json') -PathType Leaf)) { throw 'Provide work/runtime/game-archive.local.json for authenticated readiness; no PG fallback.' }
    if ($Mode -eq 'restart-current') {
        if (-not $state -or -not $state.dll) { throw 'No saved Archive snapshot; build and deploy first.' }
        $buildDirectory = Split-Path $activeDll -Parent
    } elseif ($Mode -ne 'deploy' -and -not $UseBuildDirectory) { Build-Archive }
    Assert-CompleteArchive $buildDirectory
    if ($running) { Stop-OwnedArchive }
    $configuration = Get-Content -LiteralPath $ConfigurationPath -Raw | ConvertFrom-Json
    $configuredPorts = @([int]$configuration.ControlPort, [int]$configuration.DataPort)
    if ($configuredPorts[0] -lt 1 -or $configuredPorts[1] -lt 1 -or $configuredPorts[0] -eq $configuredPorts[1]) { throw 'Archive ports are invalid.' }
    if (Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in $configuredPorts }) { throw 'Archive endpoint is already owned; no process will be adopted or stopped.' }
    $logDirectory = Join-Path $workspacePath ('work\logs\' + (Get-Date -Format 'yyyyMMdd'))
    $runtimeDirectory = Join-Path $runtimeRoot ([Guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $logDirectory, $runtimeDirectory | Out-Null
    Get-ChildItem -LiteralPath $buildDirectory | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $runtimeDirectory -Recurse }
    foreach ($sourceFile in (Get-ChildItem -LiteralPath $buildDirectory -Recurse -File)) {
        $relative = $sourceFile.FullName.Substring($buildDirectory.Length + 1)
        if ((Get-ArtifactHash $sourceFile.FullName) -ne (Get-ArtifactHash (Join-Path $runtimeDirectory $relative))) { throw "Copied Archive dependency differs: $relative" }
    }
    $runtimeDll = Join-Path $runtimeDirectory 'Impact.PersistenceHost.dll'
    $stamp = Get-Date -Format 'HHmmss-fff'
    $stdout = Join-Path $logDirectory "local-archive-$stamp.out.log"; $stderr = Join-Path $logDirectory "local-archive-$stamp.err.log"
    $process = Start-Process -FilePath 'dotnet' -ArgumentList @("`"$runtimeDll`"", '--config', "`"$ConfigurationPath`"") -WorkingDirectory $workspacePath -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
    $native = Get-CimInstance Win32_Process -Filter "ProcessId=$($process.Id)"
    if (-not $native) { throw "Archive failed to start; see $stderr" }
    @{ processId = $process.Id; creationUtc = $native.CreationDate.ToUniversalTime().ToString('o'); dll = $runtimeDll; sha256 = (Get-ArtifactHash $runtimeDll); configuration = $ConfigurationPath; ports = $configuredPorts; stdout = $stdout; stderr = $stderr } | ConvertTo-Json | Set-Content -LiteralPath $statePath -Encoding UTF8
    $deadline = [DateTime]::UtcNow.AddSeconds(60)
    do {
        $process.Refresh(); if ($process.HasExited) { throw "Archive exited during startup; see $stderr" }
        $listeners = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.OwningProcess -eq $process.Id -and $_.LocalPort -in $configuredPorts })
        if (@($listeners.LocalPort | Sort-Object -Unique).Count -eq 2) { Invoke-ReadyProbe $runtimeDirectory; Write-Output "ARCHIVE READY PID=$($process.Id)"; exit 0 }
        Start-Sleep -Milliseconds 300
    } while ([DateTime]::UtcNow -lt $deadline)
    throw "Archive readiness timed out; see $stderr"
} finally {
    if ($ownsMutex) { $operationMutex.ReleaseMutex() }
    $operationMutex.Dispose()
}
