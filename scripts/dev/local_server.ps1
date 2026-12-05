param([ValidateSet('build', 'deploy', 'restart-current', 'start', 'restart', 'stop', 'status')][string]$Mode = 'status', [string]$UseBuildDirectory, [string]$UseArchiveBuildDirectory, [switch]$AsJson)
$ErrorActionPreference = 'Stop'
function Get-ServerArtifactHash([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    $algorithm = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($algorithm.ComputeHash($stream)).Replace('-', '') }
    finally { $algorithm.Dispose(); $stream.Dispose() }
}
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (Test-Path -LiteralPath (Join-Path $workspacePath 'work/runtime/services/fleet.local.json') -PathType Leaf) {
    # Existing launcher/GM commands retain one public entry after the explicit
    # five-service cutover; they never start a second legacy game authority.
    & (Join-Path $PSScriptRoot 'local_services.ps1') @PSBoundParameters
    exit $LASTEXITCODE
}
$serverDll = Join-Path $workspacePath 'work\build\Impact.Server\bin\Debug\net8.0\Impact.Server.dll'
$publicServerDll = $serverDll
$archiveScript = Join-Path $PSScriptRoot 'local_archive.ps1'
function Invoke-Archive([string]$ArchiveMode) {
    $archiveArguments = @('-NoProfile', '-File', $archiveScript, '-Mode', $ArchiveMode)
    if ($ArchiveMode -eq 'start') {
        $archiveBuild = if ($UseArchiveBuildDirectory) { $UseArchiveBuildDirectory } else { Join-Path $workspacePath 'work\build\Impact.PersistenceHost\bin\Debug\net8.0' }
        $archiveArguments += @('-UseBuildDirectory', $archiveBuild)
    }
    & powershell @archiveArguments
    if ($LASTEXITCODE -ne 0) { throw "Archive $ArchiveMode failed; Game will not use a local PG fallback." }
}
function Build-Server {
    Write-Output 'STEP=build'
    # Hosts are siblings: Archive no longer builds or references the Game exe.
    # Use one explicit production graph rather than relying on that old edge.
    & (Join-Path $PSScriptRoot 'build_service_foundation.ps1')
    Assert-CompleteBuild (Split-Path $publicServerDll -Parent)
}
function Assert-CompleteBuild([string]$Directory) {
    foreach ($required in @('Impact.Server.dll', 'Impact.Server.deps.json', 'Impact.Server.runtimeconfig.json')) {
        if (-not (Test-Path -LiteralPath (Join-Path $Directory $required) -PathType Leaf)) { throw "Server artifact is incomplete: $required" }
    }
    $dependencies = Get-Content -LiteralPath (Join-Path $Directory 'Impact.Server.deps.json') -Raw | ConvertFrom-Json
    foreach ($target in $dependencies.targets.PSObject.Properties) {
        foreach ($library in $target.Value.PSObject.Properties) {
            foreach ($assets in @($library.Value.runtime, $library.Value.native, $library.Value.runtimeTargets, $library.Value.resources)) {
                if ($assets) {
                    foreach ($asset in $assets.PSObject.Properties) {
                        # Build output flattens managed runtime assets; RID-specific assets retain their directories.
                        $relative = if ($asset.Name.StartsWith('runtimes/')) { $asset.Name } elseif ($asset.Value.locale) { Join-Path $asset.Value.locale (Split-Path $asset.Name -Leaf) } else { Split-Path $asset.Name -Leaf }
                        if (-not (Test-Path -LiteralPath (Join-Path $Directory $relative) -PathType Leaf)) { throw "Server dependency is missing: $relative" }
                    }
                }
            }
        }
    }
}
# Stable across source and documentation edits.
$mutexAlgorithm = [Security.Cryptography.SHA256]::Create()
try { $mutexHash = [BitConverter]::ToString($mutexAlgorithm.ComputeHash([Text.Encoding]::UTF8.GetBytes($workspacePath.ToLowerInvariant()))).Replace('-', '').Substring(0, 16) }
finally { $mutexAlgorithm.Dispose() }
$operationMutex = [System.Threading.Mutex]::new($false, "Local\ImpactServerOperation-$mutexHash")
$ownsMutex = $false
if ($Mode -ne 'status') {
    try { $ownsMutex = $operationMutex.WaitOne(0) }
    catch [Threading.AbandonedMutexException] { $ownsMutex = $true }
    if (-not $ownsMutex) { $operationMutex.Dispose(); throw 'Another server operation is running; wait for it to finish.' }
}
try {
if ($Mode -eq 'build') { Build-Server; exit 0 }
if ($UseBuildDirectory) {
    $buildDirectory = [IO.Path]::GetFullPath($UseBuildDirectory)
    $allowedBuildRoot = [IO.Path]::GetFullPath((Join-Path $workspacePath 'work\build\'))
    if (-not $buildDirectory.StartsWith($allowedBuildRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Existing build must be under work/build/.' }
    $serverDll = Join-Path $buildDirectory 'Impact.Server.dll'
    Assert-CompleteBuild $buildDirectory
}
$statePath = Join-Path $workspacePath 'work\runtime\local-server.json'
$running = $null
if (Test-Path -LiteralPath $statePath) {
    $state = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
    # An unelevated launcher can lack Win32_Process visibility for a server
    # started by an elevated shell. Reuse only a healthy listener set matching
    # the saved PID; this read-only path never stops or adopts another process.
    if ($Mode -eq 'start' -and $state.processId) {
        $ownedListeners = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue |
            Where-Object { $_.OwningProcess -eq $state.processId -and $_.LocalPort -in @(6545, 6546, 6547, 6548) })
        if (@($ownedListeners.LocalPort | Sort-Object -Unique).Count -eq 4) {
            try {
                if ((Invoke-RestMethod 'http://127.0.0.1:6545/health' -TimeoutSec 3).status -eq 'ready') {
                    Invoke-Archive 'start'
                    Write-Output "Local server already ready: PID=$($state.processId), ports=6545..6548; existing runtime reused."
                    exit 0
                }
            } catch { }
        }
    }
    $candidate = Get-CimInstance Win32_Process -Filter "ProcessId=$($state.processId)"
    if ($candidate) {
        $activeDll = if ($state.dll) { [IO.Path]::GetFullPath($state.dll) } else { $serverDll }
        $runtimeRoot = Join-Path $workspacePath 'work\runtime\server\'
        if ($activeDll -ne $serverDll -and -not $activeDll.StartsWith($runtimeRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Saved server path is outside the runtime directory.' }
        if ($candidate.CommandLine -notlike "*`"$activeDll`"*") { throw 'Saved PID belongs to a different process; it will not be stopped.' }
        $running = $candidate
    }
}
function Stop-OwnedServer {
    if (-not $running) { return }
    $current = Get-CimInstance Win32_Process -Filter "ProcessId=$($running.ProcessId)"
    if (-not $current) { return }
    if ($current.CommandLine -notlike "*`"$activeDll`"*" -or $current.CreationDate -ne $running.CreationDate) { throw 'Server ownership changed; it will not be stopped.' }
    $ownedProcess = Get-Process -Id $current.ProcessId
    try {
        $stopSignal = $null
        try { $stopSignal = [Threading.EventWaitHandle]::OpenExisting("Local\ImpactServerShutdown-$($current.ProcessId)") }
        catch [Threading.WaitHandleCannotBeOpenedException] { }
        if ($stopSignal) {
            try { $stopSignal.Set() | Out-Null }
            finally { $stopSignal.Dispose() }
            Write-Output 'Graceful shutdown requested; waiting for session saves and background work to drain.'
            if (-not $ownedProcess.WaitForExit(120000)) { throw 'Server has not finished draining; deployment stopped without forcing termination.' }
            if ($ownedProcess.ExitCode -ne 0) { throw 'Game exited with an incomplete final-save drain; Archive remains running for receipt resolution.' }
        } else {
            # Compatibility with runtimes created before the stop signal was added.
            Write-Output 'Legacy runtime has no graceful stop signal; using the existing owned-process stop.'
            Stop-Process -Id $current.ProcessId
            if (-not $ownedProcess.WaitForExit(15000)) { throw 'Legacy runtime did not exit.' }
        }
    } finally { $ownedProcess.Dispose() }
}
if ($Mode -eq 'stop') {
    if ($running) { Stop-OwnedServer; Write-Output 'Task-owned local server stopped.' }
    else { Write-Output 'Local server is not running.' }
    Invoke-Archive 'stop'
    exit 0
}
if ($Mode -eq 'status' -and $AsJson) {
    $listeners = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in @(6545, 6546, 6547, 6548) })
    $ready = $false
    if ($running) {
        try { $ready = (Invoke-RestMethod 'http://127.0.0.1:6545/health' -TimeoutSec 1).status -eq 'ready' }
        catch { }
    }
    $completeBuild = $true
    try { Assert-CompleteBuild (Split-Path $publicServerDll -Parent) } catch { $completeBuild = $false }
    $busy = $false
    try { $ownsMutex = $operationMutex.WaitOne(0); $busy = -not $ownsMutex }
    catch [Threading.AbandonedMutexException] { $ownsMutex = $true }
    @{
        running = [bool]$running; pid = $(if ($running) { $running.ProcessId } else { $null }); ready = $ready; busy = $busy
        dll = $(if ($state) { $state.dll } else { $null }); sha256 = $(if ($state) { $state.sha256 } else { $null })
        stdout = $(if ($state) { $state.stdout } else { $null }); stderr = $(if ($state) { $state.stderr } else { $null })
        buildAvailable = $completeBuild; buildDirectory = (Split-Path $publicServerDll -Parent)
        buildSha256 = $(if ($completeBuild) { Get-ServerArtifactHash $publicServerDll } else { $null })
        ports = @(@(6545, 6546, 6547, 6548) | ForEach-Object { $port = $_; @{ port = $port; listening = [bool]($listeners | Where-Object { $_.LocalPort -eq $port -and $running -and $_.OwningProcess -eq $running.ProcessId }) } })
    } | ConvertTo-Json -Depth 4 -Compress
    exit 0
}
if ($running -and $Mode -notin @('restart', 'deploy', 'restart-current')) {
    if ($Mode -eq 'start') { Invoke-Archive 'start' }
    Write-Output "Local server PID=$($running.ProcessId), stdout=$($state.stdout)"
    exit 0
}
if ($Mode -eq 'status') { Write-Output 'Local server is not running.'; exit 0 }
# A DLL's existence does not mean it includes the current workspace changes.
# Direct starts must refresh the same public build used by Task starts, too.
if ($Mode -eq 'restart-current') {
    if (-not $state -or -not $state.dll) { throw 'No saved server runtime to restart. Build and deploy first.' }
    $serverDll = [IO.Path]::GetFullPath($state.dll)
    if (-not $serverDll.StartsWith((Join-Path $workspacePath 'work\runtime\server\'), [StringComparison]::OrdinalIgnoreCase)) { throw 'Saved runtime is outside work/runtime/server/.' }
} elseif ($Mode -notin @('deploy') -and -not $UseBuildDirectory) { Build-Server }
Assert-CompleteBuild (Split-Path $serverDll -Parent)
Write-Output 'STEP=stop'
if ($running) { Stop-OwnedServer; Write-Output 'Task-owned local server stopped after build was ready.' }
if (Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in @(6545, 6546, 6547, 6548) }) { throw 'A server port is occupied; no unowned process will be stopped.' }
Write-Output 'STEP=archive-ready'
Invoke-Archive 'start'
$logDirectory = Join-Path $workspacePath ('work\logs\' + (Get-Date -Format 'yyyyMMdd'))
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
New-Item -ItemType Directory -Path (Split-Path $statePath -Parent) -Force | Out-Null
$stamp = Get-Date -Format 'HHmmss-fff'
$stdout = Join-Path $logDirectory "local-server-$stamp.out.log"
$stderr = Join-Path $logDirectory "local-server-$stamp.err.log"
$runtimeDirectory = Join-Path $workspacePath ('work\runtime\server\' + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $runtimeDirectory -Force | Out-Null
Write-Output 'STEP=copy'
Get-ChildItem -LiteralPath (Split-Path $serverDll -Parent) | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $runtimeDirectory -Recurse }
$runtimeDll = Join-Path $runtimeDirectory 'Impact.Server.dll'
$buildHash = Get-ServerArtifactHash $serverDll
$runtimeHash = Get-ServerArtifactHash $runtimeDll
if ($buildHash -ne $runtimeHash) { throw 'Runtime snapshot differs from the refreshed server build.' }
foreach ($sourceFile in (Get-ChildItem -LiteralPath (Split-Path $serverDll -Parent) -Recurse -File)) {
    $relative = $sourceFile.FullName.Substring((Split-Path $serverDll -Parent).Length + 1)
    if ((Get-ServerArtifactHash $sourceFile.FullName) -ne (Get-ServerArtifactHash (Join-Path $runtimeDirectory $relative))) { throw "Copied dependency differs: $relative" }
}
# Run a private snapshot so rebuilding the workspace never locks the running server's DLL.
Write-Output 'STEP=start'
$process = Start-Process -FilePath 'dotnet' -ArgumentList @("`"$runtimeDll`"", "`"$workspacePath`"") -WorkingDirectory $workspacePath -WindowStyle Hidden -RedirectStandardOutput $stdout -RedirectStandardError $stderr -PassThru
@{ processId = $process.Id; dll = $runtimeDll; sha256 = $runtimeHash; stdout = $stdout; stderr = $stderr } | ConvertTo-Json | Set-Content -LiteralPath $statePath -Encoding UTF8
Write-Output "Local server started: PID=$($process.Id), SHA256=$runtimeHash, stdout=$stdout"
Write-Output 'STEP=health'
$deadline = [DateTime]::UtcNow.AddSeconds(90)
do {
    $process.Refresh()
    if ($process.HasExited) { throw "Server exited during startup. See $stderr" }
    $ports = @(Get-NetTCPConnection -State Listen -ErrorAction SilentlyContinue | Where-Object { $_.LocalPort -in @(6545, 6546, 6547, 6548) -and $_.OwningProcess -eq $process.Id })
    if ($ports.Count -eq 4) {
        try {
            if ((Invoke-RestMethod 'http://127.0.0.1:6545/health' -TimeoutSec 1).status -eq 'ready') {
                Write-Output "READY PID=$($process.Id), ports=6545..6548, health=ready"
                exit 0
            }
        } catch { }
    }
    Start-Sleep -Milliseconds 300
} while ([DateTime]::UtcNow -lt $deadline)
throw "Server started but readiness timed out; confirm its state and logs: $stderr"
} finally {
    if ($ownsMutex) { $operationMutex.ReleaseMutex() }
    $operationMutex.Dispose()
}
