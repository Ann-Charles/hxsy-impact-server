param([ValidateSet('start', 'stop', 'status')][string]$Mode = 'status')
$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$gmBuild = Join-Path $workspacePath 'work\build\Impact.Gm\bin\Debug\net8.0'
$runtimeRoot = Join-Path $workspacePath 'work\runtime\gm\'
$statePath = Join-Path $workspacePath 'work\runtime\gm.local.json'
$savedState = $null
if (Test-Path -LiteralPath $statePath) {
    $savedState = Get-Content -LiteralPath $statePath -Raw | ConvertFrom-Json
}
$ownedProcess = $null
if ($savedState) {
    $savedDll = [IO.Path]::GetFullPath($savedState.dll)
    if (-not $savedDll.StartsWith($runtimeRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Saved GM path is outside its runtime directory.' }
    $candidateProcess = Get-CimInstance Win32_Process -Filter "ProcessId=$([int]$savedState.pid)"
    # PowerShell versions deserialize JSON timestamps as either strings or DateTime.
    $savedCreationUtc = ([DateTimeOffset]$savedState.creationUtc).UtcDateTime
    if ($candidateProcess -and $candidateProcess.Name -eq 'dotnet.exe' -and
        $candidateProcess.CommandLine.Contains("`"$savedDll`"") -and
        $candidateProcess.CreationDate.ToUniversalTime() -eq $savedCreationUtc) {
        $ownedProcess = $candidateProcess
    }
}
if ($Mode -eq 'status') {
    if ($ownedProcess) {
        Write-Output "GM framework running (PID $($ownedProcess.ProcessId)): http://127.0.0.1:6580"
        Write-Output "Log: $($savedState.stdout)"
    } else { Write-Output 'GM framework is stopped.' }
    exit 0
}
if ($Mode -eq 'stop') {
    if ($ownedProcess) {
        Stop-Process -Id $ownedProcess.ProcessId
        Write-Output 'GM framework stopped.'
    } else { Write-Output 'No task-owned GM process to stop.' }
    if (Test-Path -LiteralPath $statePath) { Remove-Item -LiteralPath $statePath }
    exit 0
}
if ($ownedProcess) { Write-Output 'GM framework is already running: http://127.0.0.1:6580'; exit 0 }
if (-not (Test-Path -LiteralPath (Join-Path $gmBuild 'Impact.Gm.dll'))) { throw 'Build with task gm:build first.' }
# Browser management is a typed Archive consumer as well. Reuse the prepared
# production build; no migration, fallback PG connection or repeated regression.
$archiveBuild = Join-Path $workspacePath 'work\build\Impact.PersistenceHost\bin\Debug\net8.0'
if (Test-Path -LiteralPath (Join-Path $workspacePath 'work/runtime/services/fleet.local.json')) {
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'local_services.ps1') -Mode start -Target archive
} else {
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'local_archive.ps1') -Mode start -UseBuildDirectory $archiveBuild
}
if ($LASTEXITCODE -ne 0) { throw 'Archive is not authenticated and ready; GM startup is stopped.' }
$logDirectory = Join-Path $workspacePath ('work\logs\' + (Get-Date -Format 'yyyyMMdd'))
$runtimeDirectory = Join-Path $runtimeRoot ([Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $logDirectory, $runtimeDirectory | Out-Null
Get-ChildItem -LiteralPath $gmBuild | ForEach-Object { Copy-Item -LiteralPath $_.FullName -Destination $runtimeDirectory -Recurse }
$runtimeDll = Join-Path $runtimeDirectory 'Impact.Gm.dll'
$stamp = Get-Date -Format 'HHmmss-fff'
$stdoutPath = Join-Path $logDirectory "gm-$stamp.stdout.log"
$stderrPath = Join-Path $logDirectory "gm-$stamp.stderr.log"
$dotnetPath = (Get-Command dotnet).Source
$gmProcess = Start-Process -FilePath $dotnetPath -ArgumentList @("`"$runtimeDll`"") -WorkingDirectory $workspacePath -WindowStyle Hidden -RedirectStandardOutput $stdoutPath -RedirectStandardError $stderrPath -PassThru
$processInfo = Get-CimInstance Win32_Process -Filter "ProcessId=$($gmProcess.Id)"
if (-not $processInfo) { throw "GM failed to start. See $stderrPath" }
@{ pid = $gmProcess.Id; dll = $runtimeDll; creationUtc = $processInfo.CreationDate.ToUniversalTime().ToString('o'); stdout = $stdoutPath; stderr = $stderrPath } |
    ConvertTo-Json | Set-Content -LiteralPath $statePath -Encoding UTF8
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    $gmProcess.Refresh()
    if ($gmProcess.HasExited) { throw "GM exited during startup. See $stderrPath" }
    try {
        # Status also probes the optional game host for up to two seconds.
        # GM must be able to start when that host is offline.
        $status = Invoke-RestMethod -Uri 'http://127.0.0.1:6580/api/gm/status' -TimeoutSec 5
        $listener = Get-NetTCPConnection -LocalPort 6580 -State Listen -ErrorAction SilentlyContinue | Where-Object OwningProcess -eq $gmProcess.Id
        if ($status.mode -in @('placeholder', 'local-resources') -and $listener) {
            Write-Output 'GM framework ready: http://127.0.0.1:6580'
            exit 0
        }
    } catch { }
    Start-Sleep -Milliseconds 200
}
if (-not $gmProcess.HasExited) { Stop-Process -Id $gmProcess.Id }
throw "GM startup timed out. See $stderrPath"
