param(
    [string]$ClientPath = 'F:\GAME\hxsy\AuraKingdom_Impact',
    [ValidateSet('TW', 'CN', 'US', 'FR', 'DE', 'ES', 'PT', 'TH')][string]$Language = 'TW'
)
$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$sourcePath = (Resolve-Path -LiteralPath $ClientPath).Path
$bridgePath = Join-Path $workspacePath 'work\build\Impact.LocalPlatform\XLSDKWinLibR.dll'
if (-not (Test-Path -LiteralPath $bridgePath)) { throw 'Build the local platform bridge with task launcher:build first.' }
function GetLocalHash([string]$Path) {
    $algorithm = [Security.Cryptography.SHA256]::Create()
    $stream = [IO.File]::OpenRead($Path)
    try { return ([BitConverter]::ToString($algorithm.ComputeHash($stream))).Replace('-', '').ToLowerInvariant() }
    finally { $stream.Dispose(); $algorithm.Dispose() }
}
$bridgeHash = GetLocalHash $bridgePath
$runtimePath = Join-Path $workspacePath ('work\runtime\client-local-' + $bridgeHash.Substring(0, 12))
if (-not (Test-Path -LiteralPath (Join-Path $sourcePath 'game.bin'))) { throw 'game.bin is missing.' }
$clientRuntimePrefix = Join-Path $workspacePath 'work\runtime\client-local-'
# Concurrent clients need separate writable settings/executables. Never copy
# over a live game's files; duplicate-account confirmation belongs to World.
$runningLocalClients = @(Get-CimInstance Win32_Process -Filter "Name='game.bin'" | Where-Object {
    $_.ExecutablePath -and $_.ExecutablePath.StartsWith($clientRuntimePrefix, [StringComparison]::OrdinalIgnoreCase)
})
if ($runningLocalClients.Count -gt 0) {
    $runtimePath += '-session-' + [Guid]::NewGuid().ToString('N').Substring(0, 8)
}
New-Item -ItemType Directory -Path $runtimePath -Force | Out-Null
# Copy executables/configuration: client failure cleanup must never delete the official game.bin.
Get-ChildItem -LiteralPath $sourcePath -File | Where-Object { $_.Extension -ne '.log' -and $_.Name -notmatch '^(?:_?Launcher|Uninstall)\.exe$' } | ForEach-Object {
    Copy-Item -LiteralPath $_.FullName -Destination (Join-Path $runtimePath $_.Name) -Force
}
# Apply the selected language to both client settings after refreshing source files.
$localeEncoding = [Text.Encoding]::GetEncoding(28591)
foreach ($name in @('locate.ini', 'client.ini')) {
    $localePath = Join-Path $runtimePath $name
    $locale = [IO.File]::ReadAllText($localePath, $localeEncoding)
    if ($locale -notmatch '(?m)^Locate=') { throw "Client language setting is missing: $localePath" }
    $locale = [regex]::Replace($locale, '(?m)^Locate=[^\r\n]*', ("Locate=" + $Language.ToUpperInvariant()))
    [IO.File]::WriteAllText($localePath, $locale, $localeEncoding)
}
# Share only large resource directories; all writable SDK/settings directories are private copies.
foreach ($name in @('nfs', 'bgm', 'Movies', 'sound')) {
    $resourcePath = Join-Path $sourcePath $name
    $linkPath = Join-Path $runtimePath $name
    if (-not (Test-Path -LiteralPath $resourcePath)) { continue }
    if (Test-Path -LiteralPath $linkPath) {
        $link = Get-Item -LiteralPath $linkPath
        if (-not ($link.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $link.Target -ne $resourcePath) { throw "Resource junction differs: $linkPath" }
    } else { New-Item -ItemType Junction -Path $linkPath -Target $resourcePath | Out-Null }
}
foreach ($name in @('sysapi', 'xigncode', 'UserSetting')) {
    $directory = Join-Path $sourcePath $name
    $destination = Join-Path $runtimePath $name
    if ((Test-Path -LiteralPath $directory) -and -not (Test-Path -LiteralPath $destination)) { Copy-Item -LiteralPath $directory -Destination $destination -Recurse }
}
foreach ($name in @('AgentLog', 'Temp', 'ScreenCapture')) { New-Item -ItemType Directory -Path (Join-Path $runtimePath $name) -Force | Out-Null }
Copy-Item -LiteralPath $bridgePath -Destination (Join-Path $runtimePath 'sysapi\XLSDKWinLibR.dll') -Force
"Server=127.0.0.1,6546`r`n" | Set-Content -LiteralPath (Join-Path $runtimePath 'connect.ini') -Encoding ASCII
@('[Connect]', 'Stream01=127.0.0.1,6546', 'Stream02=127.0.0.1,6546', 'Stream03=127.0.0.1,6546', 'Stream04=127.0.0.1,6546') | Set-Content -LiteralPath (Join-Path $runtimePath 'connects.ini') -Encoding ASCII
@{ source = $sourcePath; bridgeSha256 = $bridgeHash; gameSha256 = (GetLocalHash (Join-Path $sourcePath 'game.bin')); runtime = $runtimePath } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $runtimePath 'local-client.json') -Encoding UTF8
# Bypass XIGNCODE3 init (ErrorCode e019101c on local/non-ASCII paths) on the private 18.0.1.62 game.bin copy only.
$runtimeGame = Join-Path $runtimePath 'game.bin'
$fs = [IO.File]::Open($runtimeGame, [IO.FileMode]::Open, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)
try {
    $patchOffset = 0x22aef8
    if ($fs.Length -gt ($patchOffset + 5)) {
        $buf = New-Object byte[] 5
        $fs.Seek($patchOffset, [IO.SeekOrigin]::Begin) | Out-Null
        [void]$fs.Read($buf, 0, 5)
        if ($buf[0] -eq 0xe8 -and $buf[1] -eq 0x03 -and $buf[2] -eq 0xb0 -and $buf[3] -eq 0x0c -and $buf[4] -eq 0x00) {
            $fs.Seek($patchOffset, [IO.SeekOrigin]::Begin) | Out-Null
            $fs.Write([byte[]]@(0xb8, 0x01, 0x00, 0x00, 0x00), 0, 5)
        }
    }
} finally {
    $fs.Dispose()
}
Write-Output $runtimePath
