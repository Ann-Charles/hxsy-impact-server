param(
    [ValidateRange(30, 1800)][int]$DurationSeconds = 600,
    [string]$ClientPath = 'F:\GAME\hxsy\AuraKingdom_Impact',
    [int[]]$InterfaceIds = @(),
    [string[]]$AdditionalGameAddresses = @(),
    [ValidateSet('Targeted', 'Mall', 'Full')][string]$Scope = 'Targeted',
    [string]$Purpose = 'Official new-character creation and first-scene initialization reference'
)
$ErrorActionPreference = 'Stop'

function Get-CaptureFileSha256([string]$Path) {
    $fileStream = [IO.File]::OpenRead($Path)
    $algorithm = $null
    try {
        $algorithm = [Security.Cryptography.SHA256]::Create()
        $digest = $algorithm.ComputeHash($fileStream)
        return [BitConverter]::ToString($digest).Replace('-', '').ToLowerInvariant()
    }
    finally {
        if ($null -ne $algorithm) { $algorithm.Dispose() }
        $fileStream.Dispose()
    }
}

$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$sourcePath = (Resolve-Path -LiteralPath $ClientPath).Path
$gamePath = Join-Path $sourcePath 'game.bin'
$endpointLine = Get-Content -LiteralPath (Join-Path $sourcePath 'connect.ini') -TotalCount 1
if ($endpointLine -notmatch '^Server=([0-9.]+),([0-9]+)$') { throw 'Cannot identify the official game endpoint.' }
$gameAddress = [Net.IPAddress]::Parse($Matches[1])
if ($gameAddress.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or [Net.IPAddress]::IsLoopback($gameAddress)) {
    throw 'The client must use an official IPv4 endpoint, not the local server.'
}
$captureProgram = Join-Path $env:ProgramFiles 'Wireshark\dumpcap.exe'
if (-not (Test-Path -LiteralPath $captureProgram)) { throw 'Wireshark dumpcap is not installed.' }
$inventory = @(& $captureProgram -D)
if ($LASTEXITCODE -ne 0) { throw 'Cannot enumerate capture interfaces.' }
if (-not $InterfaceIds.Count) {
    $activeGuids = @(Get-NetAdapter | Where-Object Status -eq 'Up' | ForEach-Object { $_.InterfaceGuid.ToString().Trim('{}') })
    $InterfaceIds = @($inventory | ForEach-Object {
        if ($_ -match '^(\d+)\. .*\{([^}]+)\}') {
            if ($activeGuids -contains $Matches[2]) { [int]$Matches[1] }
        }
    })
}
if (-not $InterfaceIds.Count) { throw 'No active capture interface found. Specify -InterfaceIds from dumpcap -D.' }
foreach ($id in $InterfaceIds) {
    if (-not ($inventory | Where-Object { $_ -match ('^' + $id + '\. ') })) { throw "Capture interface $id is unavailable." }
}
$capturePrefix = if ($Scope -eq 'Mall') { 'official-mall-' } else { 'official-initialization-' }
$captureDirectory = Join-Path $workspacePath ('work\captures\' + (Get-Date -Format 'yyyyMMdd') + '\' + $capturePrefix + (Get-Date -Format 'HHmmss-fff'))
New-Item -ItemType Directory -Path $captureDirectory | Out-Null
$packetPath = Join-Path $captureDirectory 'game.pcapng'
$gameHosts = @($gameAddress.ToString())
foreach ($candidate in $AdditionalGameAddresses) {
    $address = [Net.IPAddress]::Parse($candidate)
    if ($address.AddressFamily -ne [Net.Sockets.AddressFamily]::InterNetwork -or [Net.IPAddress]::IsLoopback($address)) {
        throw 'Additional game addresses must be remote IPv4 addresses.'
    }
    $gameHosts += $address.ToString()
}
$hostFilter = (@($gameHosts | Select-Object -Unique | ForEach-Object { 'host ' + $_ }) -join ' or ')
if ($Scope -eq 'Full') {
    $filter = '(tcp or udp) and not net 127.0.0.0/8'
    $sizeLimitKiB = $null
    $captureCaveat = 'Full TCP/UDP capture includes unrelated remote traffic; raw data remains private under ignored work/captures.'
}
elseif ($Scope -eq 'Mall') {
    $filter = "tcp and ($hostFilter) and not net 127.0.0.0/8"
    $sizeLimitKiB = 131072
    $captureCaveat = 'Only specified official game hosts are captured. All encrypted bytes on those connections are needed for continuous decryption; mall-only messages are selected after decoding and fragment reassembly. Check connections.jsonl for redirects outside these hosts.'
}
else {
    $filter = "tcp and ($hostFilter or portrange 6540-6600) and not net 127.0.0.0/8"
    $sizeLimitKiB = 131072
    $captureCaveat = 'A redirect outside this host and port range must be checked against connections.jsonl.'
}
$captureStopwatch = [Diagnostics.Stopwatch]::StartNew()
$manifest = [ordered]@{
    startedUtc = [DateTimeOffset]::UtcNow.ToString('o')
    endedUtc = $null
    elapsedSeconds = $null
    clientPath = $sourcePath
    clientSha256 = Get-CaptureFileSha256 $gamePath
    purpose = $Purpose
    scope = $Scope
    durationSeconds = $DurationSeconds
    sizeLimitKiB = $sizeLimitKiB
    captureFilter = $filter
    gameHosts = $gameHosts
    interfaceIds = $InterfaceIds
    interfaceInventory = $inventory
    snaplen = 0
    caveat = $captureCaveat
    payload = 'Encrypted game transport; packet capture alone does not reveal initialization fields.'
    status = 'prepared'
    dumpcapExitCode = $null
    packetFileSha256 = $null
    packetFileBytes = 0
}
$manifestPath = Join-Path $captureDirectory 'manifest.json'
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
@{ directory = $captureDirectory; packetFile = $packetPath } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $workspacePath 'work\runtime\official-capture.json') -Encoding UTF8
Write-Output "Capture directory: $captureDirectory"
Write-Output "Capture interfaces: $($InterfaceIds -join ', ')"
Write-Output "Capture scope: $Scope; duration: $DurationSeconds seconds"
# Global options precede every -i, so each interface has the same filter and full snaplen.
$captureArguments = @('-q', '-f', $filter, '-s', '0', '-p', '-a', "duration:$DurationSeconds")
if ($null -ne $sizeLimitKiB) { $captureArguments += @('-a', "filesize:$sizeLimitKiB") }
$captureArguments += @('-w', $packetPath)
foreach ($id in $InterfaceIds) { $captureArguments += @('-i', "$id") }
try {
    & $captureProgram @captureArguments
    $captureExitCode = $LASTEXITCODE
    $manifest['dumpcapExitCode'] = $captureExitCode
    if ($captureExitCode -ne 0) { throw "dumpcap failed with exit code $captureExitCode." }
    $manifest['status'] = 'completed'
}
catch {
    $manifest['status'] = 'failed'
    $manifest['failure'] = $_.Exception.Message
    throw
}
finally {
    $captureStopwatch.Stop()
    if ($manifest['status'] -eq 'prepared') {
        $manifest['status'] = 'interrupted'
        $manifest['stopReason'] = 'Capture pipeline interrupted before native exit code was observed; preserving and hashing the PCAP.'
    }
    $manifest['endedUtc'] = [DateTimeOffset]::UtcNow.ToString('o')
    $manifest['elapsedSeconds'] = [Math]::Round($captureStopwatch.Elapsed.TotalSeconds, 3)
    try {
        if (Test-Path -LiteralPath $packetPath) {
            $manifest['packetFileBytes'] = (Get-Item -LiteralPath $packetPath).Length
            $manifest['packetFileSha256'] = Get-CaptureFileSha256 $packetPath
        }
    }
    catch {
        $manifest['status'] = 'failed'
        $manifest['hashFailure'] = $_.Exception.Message
        throw
    }
    finally {
        $manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    }
}
