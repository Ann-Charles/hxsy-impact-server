param([switch]$RefreshBuildPins, [switch]$SelectFleet)
$ErrorActionPreference = 'Stop'
$fleetWorkspace = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$fleetRuntime = Join-Path $fleetWorkspace 'work/runtime'
$fleetManager = Join-Path $fleetWorkspace 'work/build/Impact.Service.Manager/bin/Debug/net8.0/Impact.Service.Manager.dll'
& dotnet $fleetManager config-init --workspace $fleetWorkspace
if ($LASTEXITCODE -ne 0) { throw 'Five-service host configuration initialization failed.' }
function Read-FleetJson([string]$Path) { Get-Content -LiteralPath $Path -Raw | ConvertFrom-Json }
function Save-FleetJson([string]$Path, $Value) {
    [IO.Directory]::CreateDirectory((Split-Path $Path -Parent)) | Out-Null
    [IO.File]::WriteAllText($Path, ($Value | ConvertTo-Json -Depth 20) + "`n", [Text.UTF8Encoding]::new($false))
}
function Install-FleetDefault([string]$Template, [string]$Destination) {
    if (Test-Path -LiteralPath $Destination -PathType Leaf) { return }
    [IO.Directory]::CreateDirectory((Split-Path $Destination -Parent)) | Out-Null
    [IO.File]::Copy($Template, $Destination, $false)
}
function Ensure-FleetKey([string]$Path) {
    if (Test-Path -LiteralPath $Path -PathType Leaf) { return }
    [IO.Directory]::CreateDirectory((Split-Path $Path -Parent)) | Out-Null
    $material = New-Object byte[] 32; $generator = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generator.GetBytes($material); [IO.File]::WriteAllText($Path, [Convert]::ToBase64String($material), [Text.UTF8Encoding]::new($false)) }
    finally { [Array]::Clear($material, 0, $material.Length); $generator.Dispose() }
}
$fleetHosts = @{}; $fleetBuilds = @{}
foreach ($role in @('archive','login','game','map','gateway')) {
    $hostFile = Join-Path $fleetRuntime "services/$role/host.local.json"
    $hostValue = Read-FleetJson $hostFile; $fleetHosts[$role] = $hostValue
    if ($RefreshBuildPins) {
        $deployment = ([Guid]$hostValue.deploymentId).ToString('N')
        $stateFile = Join-Path $fleetRuntime "services/.leases/$role/$deployment.state.json"
        if (Test-Path -LiteralPath $stateFile -PathType Leaf) {
            $state = Read-FleetJson $stateFile
            $observedProcess = Get-Process -Id $state.processId -ErrorAction SilentlyContinue
            if ($observedProcess -and $observedProcess.StartTime.ToUniversalTime().Ticks -eq $state.processStartUtcTicks) {
                throw 'Stop the selected five-service fleet before updating authenticated build pins; development direct stop is supported.'
            }
            if (-not $state.safelyStopped) {
                $retirementManager = Join-Path $fleetWorkspace 'work/build/Impact.Service.Manager/bin/Debug/net8.0/Impact.Service.Manager.dll'
                & dotnet $retirementManager validate-stopped $role --workspace $fleetWorkspace
                if ($LASTEXITCODE -ne 0) { throw 'The previous service shutdown remains unresolved; build pins are retained.' }
            }
        }
    }
    $project = if ($role -eq 'archive') { 'Impact.PersistenceHost' } else { 'Impact.' + (Get-Culture).TextInfo.ToTitleCase($role) + 'Host' }
    $entry = Join-Path $fleetWorkspace "work/build/$project/bin/Debug/net8.0/$project.dll"
    if (-not (Test-Path -LiteralPath $entry -PathType Leaf)) { throw 'A complete production build is required before configuring application peers.' }
    $fleetBuilds[$role] = (Get-FileHash -LiteralPath $entry -Algorithm SHA256).Hash.ToLowerInvariant()
}
foreach ($link in @('gateway-login','gateway-game','gateway-map','game-login','game-map','login-archive')) {
    Ensure-FleetKey (Join-Path $fleetRuntime "services/.keys/$link-service.local.key")
}
function Peer([string]$Role) { @{ kind=(Get-Culture).TextInfo.ToTitleCase($Role); deploymentId=$fleetHosts[$Role].deploymentId; buildHash=$fleetBuilds[$Role] } }
if (-not $RefreshBuildPins) {
    # Existing files are deliberately retained in this mode. Do not report a
    # current build configuration when retained authentication pins differ.
    foreach ($binding in @(
        @{ role='archive'; property='allowedLoginPeers'; peer='login' },
        @{ role='game'; property='allowedMaps'; peer='map' },
        @{ role='game'; property='allowedGateways'; peer='gateway' },
        @{ role='map'; property='allowedGames'; peer='game' },
        @{ role='map'; property='allowedGateways'; peer='gateway' }
    )) {
        $existingPath = Join-Path $fleetRuntime "services/$($binding.role)/application.local.json"
        if (-not (Test-Path -LiteralPath $existingPath -PathType Leaf)) { continue }
        $existingValue = Read-FleetJson $existingPath
        foreach ($existingPeer in $existingValue.($binding.property)) {
            if ($existingPeer.buildHash -and $existingPeer.buildHash -ne $fleetBuilds[$binding.peer]) {
                throw "Retained $($binding.role) authentication pins differ from the current $($binding.peer) build. Complete normal fleet shutdown, then rerun services:config:applications -- -RefreshBuildPins before deployment/start."
            }
        }
    }
    $existingNative = Join-Path $fleetRuntime 'persistence-host.local.json'
    if (Test-Path -LiteralPath $existingNative -PathType Leaf) {
        $existingValue = Read-FleetJson $existingNative
        if ($existingValue.allowedGameBuilds.Count -gt 0 -and $fleetBuilds.game -notin $existingValue.allowedGameBuilds) {
            throw 'Retained Archive native authentication pins differ from the current Game build. Complete normal fleet shutdown, then rerun services:config:applications -- -RefreshBuildPins before deployment/start.'
        }
    }
}
foreach ($role in @('archive','login','game','map','gateway')) {
    $destination = Join-Path $fleetRuntime "services/$role/application.local.json"
    if ((Test-Path -LiteralPath $destination -PathType Leaf) -and -not $RefreshBuildPins) { continue }
    $template = if ($role -eq 'archive') { 'archive-accounts' } else { "$role-application" }
    $value = if (Test-Path -LiteralPath $destination -PathType Leaf) { Read-FleetJson $destination } else { Read-FleetJson (Join-Path $fleetWorkspace "config/services/$template.example.json") }
    switch ($role) {
        'archive' { $value.allowedLoginPeers = @((Peer 'login')) }
        'login' {
            $value.allowedGatewayDeployments = @($fleetHosts.gateway.deploymentId); $value.allowedGameDeployments = @($fleetHosts.game.deploymentId)
            $value.archiveDeploymentId = $fleetHosts.archive.deploymentId
        }
        'game' {
            $value.allowedGateways = @((Peer 'gateway')); $value.allowedMaps = @((Peer 'map'))
            $value.loginDeploymentId = $fleetHosts.login.deploymentId; $value.mapDeploymentId = $fleetHosts.map.deploymentId
            $value.archiveDeploymentId = $fleetHosts.archive.deploymentId
        }
        'map' {
            $value.allowedGames = @((Peer 'game')); $value.allowedGateways = @((Peer 'gateway'))
            $value.gameDeploymentId = $fleetHosts.game.deploymentId
        }
        'gateway' {
            $value.login.deploymentId = $fleetHosts.login.deploymentId
            $value.compatibilityBackend.deploymentId = $fleetHosts.game.deploymentId
            $value.map.deploymentId = $fleetHosts.map.deploymentId
        }
    }
    Save-FleetJson $destination $value
}
$nativeFile = Join-Path $fleetRuntime 'persistence-host.local.json'
$nativeExists = Test-Path -LiteralPath $nativeFile -PathType Leaf
$native = if ($nativeExists) { Read-FleetJson $nativeFile } else { Read-FleetJson (Join-Path $fleetWorkspace 'config/persistence-host.example.json') }
if (-not $nativeExists -or $RefreshBuildPins) {
    $native.workspace = $fleetWorkspace; $native.allowedGameInstanceIds = @($fleetHosts.game.deploymentId); $native.allowedGameBuilds = @($fleetBuilds.game)
    $nativeKey = if ([IO.Path]::IsPathRooted($native.authenticationKeyFile)) { $native.authenticationKeyFile } else { Join-Path $fleetRuntime $native.authenticationKeyFile }
    Ensure-FleetKey ([IO.Path]::GetFullPath($nativeKey))
    Save-FleetJson $nativeFile $native
}
$gameArchiveFile = Join-Path $fleetRuntime 'game-archive.local.json'
$gameArchiveExists = Test-Path -LiteralPath $gameArchiveFile -PathType Leaf
if (-not $gameArchiveExists -or $RefreshBuildPins) {
    $gameArchive = if ($gameArchiveExists) { Read-FleetJson $gameArchiveFile } else { Read-FleetJson (Join-Path $fleetWorkspace 'config/game-archive.example.json') }
    $gameArchive.gameInstanceId = $fleetHosts.game.deploymentId; $gameArchive.gameBuild = $fleetBuilds.game
    Save-FleetJson $gameArchiveFile $gameArchive
}
Install-FleetDefault (Join-Path $fleetWorkspace 'config/scene-activities.example.json') (Join-Path $fleetRuntime 'scene-activities.local.json')
if ($SelectFleet) {
    Install-FleetDefault (Join-Path $fleetWorkspace 'config/services/fleet.example.json') (Join-Path $fleetRuntime 'services/fleet.local.json')
}
Write-Output 'Five-service application identities and build pins prepared; existing keys and PG target configuration retained.'
