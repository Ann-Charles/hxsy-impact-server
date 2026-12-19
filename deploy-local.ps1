<#
  hxsy local deploy script (Windows / PowerShell 7)
  Usage:
    .\deploy-local.ps1
    .\deploy-local.ps1 -ClientPath "F:\GAME\hxsy\AuraKingdom_Impact"
    .\deploy-local.ps1 -Configure
    .\deploy-local.ps1 -LanAddress 192.168.1.10
    .\deploy-local.ps1 -Down
  PostgreSQL binaries and data are under work/postgres.
  The local .NET SDK is under work/sdk.
#>
[CmdletBinding()]
param(
    [string]$ClientPath = '',
    [string]$LanAddress = '',
    [switch]$Configure,
    [switch]$SkipBuild,
    [switch]$Down
)

$ErrorActionPreference = 'Stop'
$ws = $PSScriptRoot
$env:PYTHONUTF8 = '1'
$env:PYTHONIOENCODING = 'utf-8'
Set-Location $ws

$pgBin = Join-Path $ws 'work/postgres/pgsql/bin'
$pgData = Join-Path $ws 'work/postgres/data'
$pgLog = Join-Path $ws 'work/postgres/pg.log'
$sdk8 = Join-Path $ws 'work/sdk'
if (Test-Path "$sdk8\dotnet.exe") {
    $env:DOTNET_ROOT = $sdk8
    $env:PATH = "$sdk8;" + $env:PATH
    $dotnet = "$sdk8\dotnet.exe"
}
else {
    $dotnet = 'dotnet'
}

$manager = 'work\build\Impact.Service.Manager\bin\Debug\net8.0\Impact.Service.Manager.dll'

$dataManifest = Join-Path $ws 'work/runtime/Data/manifest.json'

function Test-Port([int]$Port) {
    [bool](Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
}

function Start-Postgres {
    if (-not (Test-Path "$pgBin\pg_ctl.exe")) { throw "missing $pgBin\pg_ctl.exe" }
    & "$pgBin\pg_ctl.exe" status -D $pgData *> $null
    if ($LASTEXITCODE -eq 0) { Write-Host '[pg] local instance already running'; return }
    if (Test-Port 5432) { throw 'Port 5432 is occupied by another process.' }
    Start-Process -FilePath "$pgBin\pg_ctl.exe" -ArgumentList @('start', '-D', $pgData, '-l', $pgLog, '-o', '"-h 127.0.0.1 -p 5432"') -WindowStyle Hidden | Out-Null
    for ($i = 0; $i -lt 40; $i++) {
        Start-Sleep -Milliseconds 500
        if (Test-Port 5432) { Write-Host '[pg] listening on 5432'; return }
    }
    throw "PostgreSQL did not listen on 5432 within 20s, see $pgLog"
}

function Stop-Postgres {
    if (-not (Test-Path "$pgBin\pg_ctl.exe")) { return }
    & "$pgBin\pg_ctl.exe" status -D $pgData *> $null
    if ($LASTEXITCODE -ne 0) { return }
    & "$pgBin\pg_ctl.exe" stop -D $pgData -m fast | Out-Null
}

if ($Down) {
    if (Test-Path $manager) { & $dotnet $manager down all --workspace $ws 2>&1 | Select-Object -Last 3 }
    Get-Process | Where-Object { $_.ProcessName -match '^Impact\.' } | ForEach-Object {
        Stop-Process -Id $_.Id -Force -ErrorAction SilentlyContinue
    }
    Stop-Postgres
    Write-Host '[done] fleet stopped'
    exit 0
}

# 1. PostgreSQL
Start-Postgres

# 2. build the 22 projects
if (-not $SkipBuild) {
    Write-Host '[build] Hxsy.ServiceFoundation.slnf'
    & $dotnet build Hxsy.ServiceFoundation.slnf -c Debug -p:TreatWarningsAsErrors=false --nologo 2>&1 |
        Where-Object { $_ -match 'error|warning|Build succeeded' } | Select-Object -Last 6
    if ($LASTEXITCODE -ne 0) { throw 'dotnet build failed' }
}

# 3. File-backed static resources for Game, Map and Archive
if (-not (Test-Path -LiteralPath $dataManifest -PathType Leaf)) {
    if (-not $ClientPath) { throw "Missing $dataManifest. Supply -ClientPath with the matching Impact installation." }
    & python scripts/dev/prepare_server_data.py --install $ClientPath
    if ($LASTEXITCODE -ne 0) { throw 'Server Data preparation failed.' }
}

# 4. service configuration
& $dotnet $manager config-init --workspace $ws | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Service configuration initialization failed.' }
& $dotnet $manager recover-crashed all --workspace $ws
if ($LASTEXITCODE -ne 0) { throw 'Stop the running fleet before deploying a new build.' }
$selectFleet = $Configure -or -not (Test-Path 'work\runtime\services\fleet.local.json')
& "$ws\scripts\dev\configure_services.ps1" -RefreshBuildPins -SelectFleet:$selectFleet
if ($LASTEXITCODE -ne 0) { throw 'configure_services.ps1 failed' }

# 4b. gateway listen address (remote client)
if ($LanAddress) {
    $gwCfg = 'work\runtime\services\gateway\application.local.json'
    $json = Get-Content $gwCfg -Raw | ConvertFrom-Json
    if ($json.listenAddress -ne $LanAddress) {
        $json.listenAddress = $LanAddress
        $json | ConvertTo-Json -Depth 8 | Set-Content $gwCfg -Encoding UTF8
        Write-Host "[gw] listenAddress -> $LanAddress (takes effect after deploy)"
    }
}

# 5. deploy snapshots and start
Write-Host '[deploy] Impact.Service.Manager deploy all'
& $dotnet $manager deploy all --workspace $ws 2>&1 | Select-Object -Last 4
if ($LASTEXITCODE -ne 0) { throw 'deploy failed' }

# manager must leave the current tool job, otherwise CREATE_BREAKAWAY_FROM_JOB is denied (Win32=5)
$cmd = "`"$dotnet`" `"$ws\$manager`" up all --workspace `"$ws`""
$r = Invoke-CimMethod -ClassName Win32_Process -MethodName Create -Arguments @{ CommandLine = $cmd; CurrentDirectory = $ws }
if ($r.ReturnValue -ne 0) { throw "Win32_Process.Create failed ReturnValue=$($r.ReturnValue)" }
Write-Host "[up] manager pid=$($r.ProcessId)"

# 6. wait for client facing ports
$ports = @{ 'Gateway auth' = 6545; 'Gateway login' = 6546; 'Gateway world' = 6547; 'Gateway zone' = 6548 }
for ($i = 0; $i -lt 60; $i++) {
    Start-Sleep -Seconds 1
    if (@($ports.Values | Where-Object { -not (Test-Port $_) }).Count -eq 0) { break }
}
Write-Host '[ports]'
foreach ($k in $ports.Keys) {
    $state = if (Test-Port $ports[$k]) { 'LISTEN' } else { 'down' }
    Write-Host ("  {0,-16} {1}  {2}" -f $k, $ports[$k], $state)
}
Write-Host '[status]'
& $dotnet $manager status all --workspace $ws 2>&1 | Select-Object -Last 12
