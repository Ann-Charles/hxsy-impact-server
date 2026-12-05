param([Parameter(Mandatory)][ValidateSet('build', 'deploy', 'restart', 'start', 'stop')][string]$Action,
    [Parameter(Mandatory)][Guid]$OperationId,
    [ValidateSet('all', 'gateway', 'login', 'game', 'map', 'archive')][string]$Target = 'all')
$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$directory = Join-Path $workspacePath 'work\logs\server-management'
$id = $OperationId.ToString('N')
$metadata = Join-Path $directory "$id.json"
$log = Join-Path $directory "$id.log"
$started = [DateTime]::UtcNow.ToString('o')
function Save-Job([string]$Status, [int]$ExitCode, [string]$Message) {
    $temporary = "$metadata.tmp"
    @{ id = $OperationId.ToString(); action = $Action; target = $Target; status = $Status; startedUtc = $started
       completedUtc = $(if ($Status -ne 'running') { [DateTime]::UtcNow.ToString('o') } else { $null })
       exitCode = $ExitCode; message = $Message } | ConvertTo-Json | Set-Content -LiteralPath $temporary -Encoding UTF8
    Move-Item -LiteralPath $temporary -Destination $metadata -Force
}
New-Item -ItemType Directory -Force -Path $directory | Out-Null
Save-Job 'running' 0 '操作执行中'
try {
    $mode = if ($Action -eq 'restart') { 'restart-current' } else { $Action }
    # The worker owns the output file independently of the GM process or browser.
    & powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'local_services.ps1') -Mode $mode -Target $Target 2>&1 |
        Out-File -LiteralPath $log -Encoding UTF8
    $result = $LASTEXITCODE
    if ($result -ne 0) { throw "服务端操作失败（退出码$result），请查看操作日志和运行状态。" }
    Save-Job 'succeeded' 0 $(if ($Action -eq 'build') { '编译完成，可部署此构建。' } else { '管理器已完成所选服务操作，请查看各服务状态。' })
} catch {
    $_.Exception.Message | Out-File -LiteralPath $log -Encoding UTF8 -Append
    Save-Job 'failed' 1 $_.Exception.Message
    exit 1
}
