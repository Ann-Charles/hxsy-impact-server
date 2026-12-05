param(
    [Parameter(Mandatory = $true)]
    [ValidateNotNullOrEmpty()]
    [string]$OutputDirectory,
    [ValidateRange(1, 1800)]
    [int]$DurationSeconds = 600,
    [ValidateRange(0.1, 600)]
    [double]$IntervalSeconds = 2
)

$ErrorActionPreference = 'Stop'
$workspacePath = [IO.Path]::GetFullPath((Split-Path (Split-Path $PSScriptRoot -Parent) -Parent))
$workPath = [IO.Path]::GetFullPath((Join-Path $workspacePath 'work'))
$workPrefix = $workPath.TrimEnd([char[]]'\/') + [IO.Path]::DirectorySeparatorChar
if ($OutputDirectory -notmatch '^(?:[A-Za-z]:[\\/]|[\\/]{2}[^\\/]+[\\/][^\\/]+(?:[\\/]|$))') {
    throw 'OutputDirectory must be an absolute path inside this workspace work directory.'
}
$outputPath = [IO.Path]::GetFullPath($OutputDirectory)
if (-not $outputPath.StartsWith($workPrefix, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'OutputDirectory must be a subdirectory of this workspace work directory.'
}

function Assert-OutputDirectory {
    # Reject redirects even when their textual paths appear to be inside work/.
    $currentPath = $outputPath
    while ($currentPath) {
        if (Test-Path -LiteralPath $currentPath) {
            $entry = Get-Item -LiteralPath $currentPath -Force
            if (-not $entry.PSIsContainer) {
                throw "Output directory ancestor is not a directory: $currentPath"
            }
            if ($entry.Attributes -band [IO.FileAttributes]::ReparsePoint) {
                throw "Output directory must not traverse a junction or symbolic link: $currentPath"
            }
        }
        $currentPath = Split-Path $currentPath -Parent
    }
}

Assert-OutputDirectory
[IO.Directory]::CreateDirectory($outputPath) | Out-Null
Assert-OutputDirectory

function New-ObservationFile([string]$BaseName) {
    $observationPath = Join-Path $outputPath "$BaseName.jsonl"
    while ($true) {
        Assert-OutputDirectory
        try {
            $stream = [IO.File]::Open(
                $observationPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read
            )
            return @{ Path = $observationPath; Stream = $stream }
        }
        catch [IO.IOException] {
            if (-not (Test-Path -LiteralPath $observationPath)) { throw }
            $stamp = [DateTime]::UtcNow.ToString('yyyyMMddTHHmmssfffZ')
            $observationPath = Join-Path $outputPath ("$BaseName-$stamp-$([Guid]::NewGuid().ToString('N')).jsonl")
        }
    }
}

function Get-ExecutableSample([string]$Path) {
    $sample = @{ clientSha256 = $null; hashStatus = 'path-unavailable' }
    if ([string]::IsNullOrWhiteSpace($Path)) { return $sample }
    $fileStream = $null
    $algorithm = $null
    try {
        $fileStream = [IO.File]::OpenRead($Path)
        $algorithm = [Security.Cryptography.SHA256]::Create()
        $digest = $algorithm.ComputeHash($fileStream)
        $sample.clientSha256 = [BitConverter]::ToString($digest).Replace('-', '').ToLowerInvariant()
        $sample.hashStatus = 'ok'
    }
    catch {
        # A process path can become inaccessible or disappear between CIM sampling and hashing.
        $sample.clientSha256 = $null
        $sample.hashStatus = 'unreadable'
    }
    finally {
        if ($null -ne $algorithm) { $algorithm.Dispose() }
        if ($null -ne $fileStream) { $fileStream.Dispose() }
    }
    return $sample
}

$connectionStream = $null
$connectionWriter = $null
$udpStream = $null
$udpWriter = $null
$errorStream = $null
$errorWriter = $null

function Write-ObservationError([string]$Query, [System.Management.Automation.ErrorRecord]$QueryError) {
    # Exception messages/records can contain command arguments or private source data.
    $record = [ordered]@{
        schemaVersion = 1
        utcTime = [DateTime]::UtcNow.ToString('o')
        query = $Query
        exceptionType = $QueryError.Exception.GetType().FullName
        hResult = [int]$QueryError.Exception.HResult
    }
    $errorWriter.WriteLine(($record | ConvertTo-Json -Compress))
}

try {
    $connectionFile = New-ObservationFile 'connections'
    $connectionPath = $connectionFile.Path
    $connectionStream = $connectionFile.Stream
    $connectionWriter = [IO.StreamWriter]::new($connectionStream, [Text.UTF8Encoding]::new($false))
    $connectionWriter.AutoFlush = $true
    $udpFile = New-ObservationFile 'udp-endpoints'
    $udpPath = $udpFile.Path
    $udpStream = $udpFile.Stream
    $udpWriter = [IO.StreamWriter]::new($udpStream, [Text.UTF8Encoding]::new($false))
    $udpWriter.AutoFlush = $true
    $errorFile = New-ObservationFile 'observation-errors'
    $errorPath = $errorFile.Path
    $errorStream = $errorFile.Stream
    $errorWriter = [IO.StreamWriter]::new($errorStream, [Text.UTF8Encoding]::new($false))
    $errorWriter.AutoFlush = $true
    Write-Output "Connection observations: $connectionPath"
    Write-Output "UDP endpoint observations: $udpPath"
    Write-Output "Observation errors: $errorPath"
    $executableSamples = @{}
    $watch = [Diagnostics.Stopwatch]::StartNew()
    $nextSampleSeconds = 0.0
    while ($watch.Elapsed.TotalSeconds -lt $DurationSeconds) {
        $processPaths = @{}
        $processSamples = @{}
        $remainingSeconds = $DurationSeconds - $watch.Elapsed.TotalSeconds
        $cimTimeoutSeconds = [Math]::Max(1, [Math]::Min(5, [Math]::Ceiling($remainingSeconds)))
        $gameProcesses = @()
        try {
            $gameProcesses = @(Get-CimInstance -ClassName Win32_Process -Filter "Name='game.bin'" -Property ProcessId, ExecutablePath -OperationTimeoutSec $cimTimeoutSeconds -ErrorAction Stop)
        }
        catch {
            # No process identity for this tick; leave both endpoint samples empty and retry next tick.
            Write-ObservationError 'CIM' $_
        }
        foreach ($gameProcess in $gameProcesses) {
            $gameProcessId = [int]$gameProcess.ProcessId
            $knownPath = $null
            if ($null -ne $gameProcess.ExecutablePath) { $knownPath = [string]$gameProcess.ExecutablePath }
            $processPaths[$gameProcessId] = $knownPath
            $sampleKey = "$gameProcessId|$knownPath"
            if (-not $executableSamples.ContainsKey($sampleKey)) {
                $executableSamples[$sampleKey] = Get-ExecutableSample $knownPath
            }
            $processSamples[$gameProcessId] = $executableSamples[$sampleKey]
        }

        if ($processPaths.Count -gt 0) {
            $sampleTime = [DateTime]::UtcNow.ToString('o')
            $tcpConnections = @()
            try {
                $tcpConnections = @(Get-NetTCPConnection -ErrorAction Stop)
            }
            catch {
                Write-ObservationError 'TCP' $_
            }
            foreach ($connection in $tcpConnections) {
                $gameProcessId = [int]$connection.OwningProcess
                if (-not $processPaths.ContainsKey($gameProcessId)) { continue }
                $record = [ordered]@{
                    utcTime = $sampleTime
                    pid = $gameProcessId
                    knownExecutablePath = $processPaths[$gameProcessId]
                    localAddr = [string]$connection.LocalAddress
                    localPort = [int]$connection.LocalPort
                    remoteAddr = [string]$connection.RemoteAddress
                    remotePort = [int]$connection.RemotePort
                    state = [string]$connection.State
                    clientSha256 = $processSamples[$gameProcessId].clientSha256
                    hashStatus = $processSamples[$gameProcessId].hashStatus
                }
                $connectionWriter.WriteLine(($record | ConvertTo-Json -Compress))
            }
            $udpEndpoints = @()
            try {
                $udpEndpoints = @(Get-NetUDPEndpoint -ErrorAction Stop)
            }
            catch {
                Write-ObservationError 'UDP' $_
            }
            foreach ($endpoint in $udpEndpoints) {
                $gameProcessId = [int]$endpoint.OwningProcess
                if (-not $processPaths.ContainsKey($gameProcessId)) { continue }
                # UDP endpoints expose local bindings only, not the peer of an individual datagram.
                $record = [ordered]@{
                    utcTime = $sampleTime
                    pid = $gameProcessId
                    knownExecutablePath = $processPaths[$gameProcessId]
                    localAddr = [string]$endpoint.LocalAddress
                    localPort = [int]$endpoint.LocalPort
                    clientSha256 = $processSamples[$gameProcessId].clientSha256
                    hashStatus = $processSamples[$gameProcessId].hashStatus
                }
                $udpWriter.WriteLine(($record | ConvertTo-Json -Compress))
            }
        }

        $nextSampleSeconds += $IntervalSeconds
        # Skip missed slots if a query took longer than the requested interval.
        while ($nextSampleSeconds -le $watch.Elapsed.TotalSeconds) { $nextSampleSeconds += $IntervalSeconds }
        $sleepSeconds = [Math]::Min($nextSampleSeconds, $DurationSeconds) - $watch.Elapsed.TotalSeconds
        if ($sleepSeconds -gt 0) { Start-Sleep -Milliseconds ([int][Math]::Ceiling($sleepSeconds * 1000)) }
    }
}
finally {
    try {
        if ($connectionWriter) { $connectionWriter.Dispose() }
        elseif ($connectionStream) { $connectionStream.Dispose() }
    }
    finally {
        try {
            if ($udpWriter) { $udpWriter.Dispose() }
            elseif ($udpStream) { $udpStream.Dispose() }
        }
        finally {
            if ($errorWriter) { $errorWriter.Dispose() }
            elseif ($errorStream) { $errorStream.Dispose() }
        }
    }
}
