param([Parameter(Mandatory)][ValidateSet('local_server.ps1', 'prepare_local_client.ps1', 'client_endpoint.ps1')][string]$TargetScript,
    [Parameter(Mandatory)][string]$ArgumentsJson, [Parameter(Mandatory)][string]$LogPrefix)
$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$logRoot = [IO.Path]::GetFullPath((Join-Path $workspacePath 'work\logs\'))
$prefix = [IO.Path]::GetFullPath($LogPrefix)
if (-not $prefix.StartsWith($logRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Launcher logs must stay in work/logs/.' }
New-Item -ItemType Directory -Path (Split-Path $prefix -Parent) -Force | Out-Null
try {
    $parameters = @{}
    $values = $ArgumentsJson | ConvertFrom-Json
    foreach ($property in $values.PSObject.Properties) { $parameters[$property.Name] = [string]$property.Value }
    # Child servers have independent logs. The launcher waits only for this shell,
    # never for EOF on pipes inherited by a long-lived server.
    & (Join-Path $PSScriptRoot $TargetScript) @parameters 1> "$prefix.out.log" 2> "$prefix.err.log"
    if ($LASTEXITCODE -and $LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    if ($TargetScript -ne 'local_server.ps1') { Get-Content -LiteralPath "$prefix.out.log" -Raw }
} catch {
    ($_ | Out-String) | Out-File -LiteralPath "$prefix.err.log" -Encoding utf8 -Append
    exit 1
}
