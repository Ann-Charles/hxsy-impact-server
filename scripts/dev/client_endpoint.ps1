param(
    [ValidateSet('local', 'restore', 'status')][string]$Mode = 'status',
    [string]$ClientPath = 'F:\GAME\hxsy\AuraKingdom_Impact'
)
$ErrorActionPreference = 'Stop'
function Get-EndpointHash([string]$Path) {
    $stream = [IO.File]::OpenRead($Path)
    $hasher = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($hasher.ComputeHash($stream)).Replace('-', '') }
    finally { $hasher.Dispose(); $stream.Dispose() }
}
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$clientDirectory = (Resolve-Path -LiteralPath $ClientPath).Path
$backupDirectory = Join-Path $workspacePath 'work\runtime\client-endpoint'
$manifestPath = Join-Path $backupDirectory 'manifest.json'
$files = @('connect.ini', 'connects.ini')
if ($Mode -eq 'status') {
    foreach ($name in $files) {
        $targetPath = Join-Path $clientDirectory $name
        Write-Output "$name :"
        Get-Content -LiteralPath $targetPath
    }
    exit 0
}
if ($Mode -eq 'local') {
    if (-not (Test-Path -LiteralPath $manifestPath)) {
        New-Item -ItemType Directory -Path $backupDirectory -Force | Out-Null
        $originalHashes = @{}
        foreach ($name in $files) {
            $targetPath = Join-Path $clientDirectory $name
            Copy-Item -LiteralPath $targetPath -Destination (Join-Path $backupDirectory $name)
            $originalHashes[$name] = Get-EndpointHash $targetPath
        }
        @{ client = $clientDirectory; hashes = $originalHashes } | ConvertTo-Json | Set-Content -LiteralPath $manifestPath -Encoding UTF8
    }
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.client -ne $clientDirectory) { throw 'The endpoint backup belongs to another client directory.' }
    [IO.File]::WriteAllText((Join-Path $clientDirectory 'connect.ini'), "Server=127.0.0.1,6546`r`n", [Text.Encoding]::ASCII)
    $streams = 1..4 | ForEach-Object { 'Stream{0:D2}=127.0.0.1,6546' -f $_ }
    [IO.File]::WriteAllText((Join-Path $clientDirectory 'connects.ini'), (($streams -join "`r`n") + "`r`n"), [Text.Encoding]::ASCII)
    Write-Output 'Client endpoints now target local login 127.0.0.1:6546. Original files are under work/runtime/client-endpoint/.'
} else {
    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    if ($manifest.client -ne $clientDirectory) { throw 'The endpoint backup belongs to another client directory.' }
    foreach ($name in $files) {
        $backupPath = Join-Path $backupDirectory $name
        if ((Get-EndpointHash $backupPath) -ne $manifest.hashes.$name) { throw 'Endpoint backup hash mismatch.' }
        Copy-Item -LiteralPath $backupPath -Destination (Join-Path $clientDirectory $name) -Force
    }
    Write-Output 'Original client endpoints restored.'
}
