param([switch]$Apply, [switch]$Json, [string]$Workspace)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version 2.0
if (-not $Workspace) { $Workspace = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent }
$snapshotWorkspace = [IO.Path]::GetFullPath($Workspace).TrimEnd('\', '/')
$snapshotRuntime = Join-Path $snapshotWorkspace 'work/runtime/services'
# Match ServiceKind order so another fleet management operation cannot deadlock.
$snapshotRoles = @('gateway', 'login', 'game', 'map', 'archive')
$snapshotProjects = @{ gateway='Impact.GatewayHost'; login='Impact.LoginHost'; game='Impact.GameHost'; map='Impact.MapHost'; archive='Impact.PersistenceHost' }
$snapshotLeases = New-Object 'System.Collections.Generic.List[System.IDisposable]'
$snapshotConfigurations = @{}
$snapshotPlans = New-Object 'System.Collections.Generic.List[object]'

function Assert-SnapshotOrdinaryPath([string]$Path) {
    $resolved = [IO.Path]::GetFullPath($Path)
    for ($part = $resolved; $part; $part = [IO.Path]::GetDirectoryName($part)) {
        if ([IO.File]::Exists($part) -or [IO.Directory]::Exists($part)) {
            if (([IO.File]::GetAttributes($part) -band [IO.FileAttributes]::ReparsePoint) -ne 0) {
                throw '路径或其祖先含目录链接，拒绝清理。'
            }
        }
    }
    return $resolved
}

function Assert-SnapshotChild([string]$Root, [string]$Path) {
    $resolvedRoot = Assert-SnapshotOrdinaryPath $Root
    $resolved = Assert-SnapshotOrdinaryPath $Path
    if (-not [IO.Path]::GetDirectoryName($resolved).Equals($resolvedRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw '快照不是指定快照目录的直属子目录。'
    }
    return $resolved
}

function Get-SnapshotTree([string]$Root, [string]$Path) {
    $resolved = Assert-SnapshotChild $Root $Path
    if (-not [IO.Directory]::Exists($resolved)) { throw '快照目录不存在。' }
    $pending = New-Object 'System.Collections.Generic.Stack[string]'
    $pending.Push($resolved)
    [long]$bytes = 0; [long]$files = 0
    while ($pending.Count -gt 0) {
        foreach ($entry in [IO.Directory]::EnumerateFileSystemEntries($pending.Pop())) {
            $attributes = [IO.File]::GetAttributes($entry)
            if (($attributes -band [IO.FileAttributes]::ReparsePoint) -ne 0) { throw '快照中含目录或文件链接，拒绝清理。' }
            if (($attributes -band [IO.FileAttributes]::Directory) -ne 0) { $pending.Push($entry) }
            else { $bytes += (New-Object IO.FileInfo $entry).Length; $files++ }
        }
    }
    return [pscustomobject]@{ Path=$resolved; Bytes=$bytes; Files=$files }
}

function Read-SnapshotConfiguration([string]$Role) {
    $path = Assert-SnapshotOrdinaryPath (Join-Path $snapshotRuntime "$Role/host.local.json")
    if (-not [IO.File]::Exists($path)) { return $null }
    $value = Get-Content -LiteralPath $path -Raw | ConvertFrom-Json
    $configuredWorkspacePath = if ([IO.Path]::IsPathRooted([string]$value.workspace)) { [string]$value.workspace }
        else { Join-Path ([IO.Path]::GetDirectoryName($path)) ([string]$value.workspace) }
    $configuredWorkspace = [IO.Path]::GetFullPath($configuredWorkspacePath).TrimEnd('\', '/')
    if (-not $configuredWorkspace.Equals($snapshotWorkspace, [StringComparison]::OrdinalIgnoreCase) -or
        -not ([string]$value.kind).Equals($Role, [StringComparison]::OrdinalIgnoreCase)) { throw '配置不属于此工作区和服务。' }
    $identity = [Guid]::Parse([string]$value.deploymentId)
    if ($identity -eq [Guid]::Empty) { throw '服务部署身份为空。' }
    $state = Assert-SnapshotOrdinaryPath (Join-Path $snapshotRuntime ".leases/$Role/$($identity.ToString('N')).state.json")
    return [pscustomobject]@{ Role=$Role; Configuration=$path; Identity=$identity; State=$state; Lock=($state+'.management.lock') }
}

function Test-SnapshotComplete([string]$Directory, [string]$Project) {
    try {
        foreach ($suffix in '.dll', '.deps.json', '.runtimeconfig.json') {
            if (-not [IO.File]::Exists((Join-Path $Directory ($Project+$suffix)))) { return $false }
        }
        $deps = Get-Content -LiteralPath (Join-Path $Directory ($Project+'.deps.json')) -Raw | ConvertFrom-Json
        foreach ($target in $deps.targets.PSObject.Properties) {
            foreach ($library in $target.Value.PSObject.Properties) {
                foreach ($section in 'runtime', 'native', 'runtimeTargets', 'resources') {
                    $assetsProperty = $library.Value.PSObject.Properties[$section]
                    if ($null -eq $assetsProperty) { continue }
                    foreach ($asset in $assetsProperty.Value.PSObject.Properties) {
                        $locale = $asset.Value.PSObject.Properties['locale']
                        $relative = if ($asset.Name.StartsWith('runtimes/', [StringComparison]::Ordinal)) { $asset.Name }
                            elseif ($null -ne $locale) { Join-Path ([string]$locale.Value) ([IO.Path]::GetFileName($asset.Name)) }
                            else { [IO.Path]::GetFileName($asset.Name) }
                        $dependency = [IO.Path]::GetFullPath((Join-Path $Directory $relative))
                        if (-not $dependency.StartsWith($Directory.TrimEnd('\', '/')+[IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
                            -not [IO.File]::Exists($dependency)) { return $false }
                    }
                }
            }
        }
        return $true
    }
    catch { return $false }
}

function New-SnapshotPlan([string]$Role) {
    return [ordered]@{ Role=$Role; Root=(Join-Path $snapshotRuntime "$Role/snapshots"); Current=$null; Previous=$null;
        Retained=@(); Candidates=@(); SkipReason=$null; FailureType=$null; FailureLine=$null; Deleted=@(); Failed=@() }
}

function Save-SnapshotRecord([string]$Path, $Value) {
    $null = Assert-SnapshotOrdinaryPath $Path
    $stream = [IO.File]::Open($Path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::Read)
    try {
        $writer = New-Object IO.StreamWriter($stream, (New-Object Text.UTF8Encoding($false)))
        try { $writer.WriteLine(($Value | ConvertTo-Json -Depth 16)) }
        finally { $writer.Dispose() }
    }
    finally { $stream.Dispose() }
}

try {
    $null = Assert-SnapshotOrdinaryPath $snapshotWorkspace
    if (-not [IO.File]::Exists((Join-Path $snapshotWorkspace 'AGENTS.md'))) { throw '未选中项目工作区。' }
    # Take every selected management lease before reading deployment pointers or
    # live processes. Keep leases until the plan and all deletions are recorded.
    foreach ($role in $snapshotRoles) {
        $plan = New-SnapshotPlan $role; $snapshotPlans.Add($plan)
        try {
            $configuration = Read-SnapshotConfiguration $role
            if ($null -eq $configuration) { $plan.SkipReason='该服务未配置，已跳过。'; continue }
            $snapshotConfigurations[$role] = $configuration
        }
        catch { $plan.SkipReason='服务配置或管理路径不明确，已跳过。'; $plan.FailureType=$_.Exception.GetType().Name; $plan.FailureLine=$_.InvocationInfo.ScriptLineNumber }
    }
    foreach ($role in $snapshotRoles) {
        if (-not $snapshotConfigurations.ContainsKey($role)) { continue }
        $configuration = $snapshotConfigurations[$role]
        $null = Assert-SnapshotOrdinaryPath $configuration.Lock
        try { $snapshotLeases.Add([IO.File]::Open($configuration.Lock, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::ReadWrite, [IO.FileShare]::None)) }
        catch { throw '存在其他服务管理操作或管理锁不可用，未执行快照清理。' }
    }
    try { $snapshotProcesses = @(Get-CimInstance Win32_Process -ErrorAction Stop) }
    catch { throw '无法核对存活服务进程，未执行快照清理。' }
    foreach ($plan in $snapshotPlans) {
        $role = $plan.Role
        if ($plan.SkipReason) { continue }
        try {
            $original = $snapshotConfigurations[$role]
            $configuration = Read-SnapshotConfiguration $role
            if ($null -eq $configuration -or $configuration.Identity -ne $original.Identity) { throw '配置在获取锁后发生变化。' }
            $root = Assert-SnapshotOrdinaryPath $plan.Root
            $pointerPath = Assert-SnapshotOrdinaryPath ($configuration.State+'.deployment.json')
            $pointer = Get-Content -LiteralPath $pointerPath -Raw | ConvertFrom-Json
            $project = $snapshotProjects[$role]
            if ([Guid]::Parse([string]$pointer.DeploymentId) -ne $configuration.Identity -or $pointer.Project -ne $project) { throw '部署指针身份不符。' }
            if (-not [IO.Path]::IsPathRooted([string]$pointer.Directory)) { throw '部署指针不是绝对路径。' }
            $current = Assert-SnapshotChild $root ([string]$pointer.Directory)
            $null = Get-SnapshotTree $root $current
            if (-not (Test-SnapshotComplete $current $project)) { throw '当前部署不完整。' }
            $currentHash = (Get-FileHash -LiteralPath (Join-Path $current ($project+'.dll')) -Algorithm SHA256).Hash.ToLowerInvariant()
            if ($currentHash -ne $pointer.BuildHash) { throw '当前部署主程序哈希不符。' }
            $plan.Current = $current
            $retained = New-Object 'System.Collections.Generic.List[string]'
            $retained.Add($current)
            $observed = $null
            if ([IO.File]::Exists($configuration.State)) {
                $observed = Get-Content -LiteralPath $configuration.State -Raw | ConvertFrom-Json
                $observedKind = [string]$observed.Identity.Kind
                $expectedKindNumber = ([Array]::IndexOf($snapshotRoles, $role)+1).ToString()
                if ([Guid]::Parse([string]$observed.Identity.DeploymentId) -ne $configuration.Identity -or
                    (-not $observedKind.Equals($role, [StringComparison]::OrdinalIgnoreCase) -and $observedKind -ne $expectedKindNumber)) { throw '运行状态身份不符。' }
            }
            $rolePattern = [regex]::Escape($root.TrimEnd('\', '/')) + '[\\/](?<snapshot>[^\\/"\s]+)'
            foreach ($process in $snapshotProcesses) {
                $command = ([string]$process.CommandLine).Replace('/', '\')
                $carrier = ([string]$process.Name).Equals('dotnet.exe', [StringComparison]::OrdinalIgnoreCase)
                $ownHost = ([string]$process.Name).Equals(($project+'.exe'), [StringComparison]::OrdinalIgnoreCase)
                if ([string]::IsNullOrWhiteSpace($command)) {
                    if ($carrier -or $ownHost) { throw '存活服务进程的命令行不可读取。' }
                    continue
                }
                $references = [regex]::Matches($command, $rolePattern, [Text.RegularExpressions.RegexOptions]::IgnoreCase)
                foreach ($reference in $references) {
                    $referenced = Assert-SnapshotChild $root (Join-Path $root $reference.Groups['snapshot'].Value)
                    if (-not [IO.Directory]::Exists($referenced)) { throw '存活进程引用的快照不存在。' }
                    if (-not $retained.Contains($referenced)) { $retained.Add($referenced) }
                }
                if ($null -ne $observed -and [int]$process.ProcessId -eq [int]$observed.ProcessId) {
                    $originalProcess = Get-Process -Id ([int]$process.ProcessId) -ErrorAction SilentlyContinue
                    if ($null -ne $originalProcess) {
                        try {
                            if ($originalProcess.StartTime.ToUniversalTime().Ticks -eq [long]$observed.ProcessStartUtcTicks -and $references.Count -eq 0) {
                                throw '运行状态对应的存活进程无法定位到快照。'
                            }
                        }
                        finally { $originalProcess.Dispose() }
                    }
                }
            }
            $directories = @([IO.Directory]::EnumerateDirectories($root) | Sort-Object -Descending)
            foreach ($directory in $directories) {
                $path = Assert-SnapshotChild $root $directory
                # Unknown directories remain for manual inspection.
                if ([IO.Path]::GetFileName($path) -notmatch '^\d{8}-\d{13}-[a-fA-F0-9]{12}$') {
                    if (-not $retained.Contains($path)) { $retained.Add($path) }
                    continue
                }
                if ($path -ne $current -and -not $plan.Previous -and (Test-SnapshotComplete $path $project)) {
                    $null = Get-SnapshotTree $root $path
                    $plan.Previous = $path
                    if (-not $retained.Contains($path)) { $retained.Add($path) }
                }
            }
            $candidates = @()
            foreach ($directory in $directories) {
                if ($directory -in $retained) { continue }
                $candidates += Get-SnapshotTree $root $directory
            }
            $plan.Retained = @($retained.ToArray())
            $plan.Candidates = @($candidates)
        }
        catch {
            $plan.Candidates=@(); $plan.SkipReason='配置、部署、进程引用或快照路径无法安全核实，保留该服务全部快照。'
            $plan.FailureType=$_.Exception.GetType().Name; $plan.FailureLine=$_.InvocationInfo.ScriptLineNumber
        }
    }
    $recordRoot = Assert-SnapshotOrdinaryPath (Join-Path $snapshotWorkspace 'work/tmp/storage-maintenance')
    $null = [IO.Directory]::CreateDirectory($recordRoot)
    $recordName = 'service-snapshots-'+[DateTimeOffset]::UtcNow.ToString('yyyyMMdd-HHmmssfffffff')+'-'+[Guid]::NewGuid().ToString('N')
    $recordPath = Join-Path $recordRoot ($recordName+'.plan.json')
    [long]$plannedBytes=0; [long]$plannedDirectories=0
    foreach ($plan in $snapshotPlans) { foreach ($candidate in $plan.Candidates) { $plannedBytes += $candidate.Bytes; $plannedDirectories++ } }
    $record = [ordered]@{ SchemaVersion=1; GeneratedUtc=[DateTimeOffset]::UtcNow.ToString('O'); Apply=[bool]$Apply; Workspace=$snapshotWorkspace;
        PlanPath=$recordPath; PlannedDirectories=$plannedDirectories; PlannedBytes=$plannedBytes; Roles=@($snapshotPlans.ToArray()) }
    Save-SnapshotRecord $recordPath $record
    if ($Apply) {
        foreach ($plan in $snapshotPlans) {
            if ($plan.SkipReason) { continue }
            foreach ($candidate in $plan.Candidates) {
                try {
                    # Repeat containment and full link checks immediately before
                    # the literal-path removal, while all management leases hold.
                    $fresh = Get-SnapshotTree $plan.Root $candidate.Path
                    if ($fresh.Bytes -ne $candidate.Bytes -or $fresh.Files -ne $candidate.Files) { throw '快照内容在计划后发生变化。' }
                    if ($candidate.Path -in $plan.Retained) { throw '快照仍在保留清单中。' }
                    Remove-Item -LiteralPath $fresh.Path -Recurse -Force -ErrorAction Stop
                    if ([IO.Directory]::Exists($fresh.Path)) { throw '快照目录未完全删除。' }
                    $plan.Deleted += $candidate
                }
                catch { $plan.Failed += [pscustomobject]@{ Path=$candidate.Path; ErrorType=$_.Exception.GetType().Name; Reason='删除未完成；保留原计划和此失败记录。' } }
            }
        }
    }
    [long]$deletedBytes=0; [long]$deletedDirectories=0; [long]$failedDirectories=0
    foreach ($plan in $snapshotPlans) {
        foreach ($deleted in $plan.Deleted) { $deletedBytes += $deleted.Bytes; $deletedDirectories++ }
        $failedDirectories += $plan.Failed.Count
    }
    $record['DeletedDirectories']=$deletedDirectories; $record['DeletedBytes']=$deletedBytes; $record['FailedDirectories']=$failedDirectories
    if ($Apply) {
        $record['ResultPath']=Join-Path $recordRoot ($recordName+'.result.json')
        Save-SnapshotRecord $record.ResultPath $record
    }
    if ($Json) { $record | ConvertTo-Json -Depth 16 }
    else {
        if ($Apply) { Write-Output ("已删除 {0} 份旧服务快照，释放 {1:N2} GB；失败 {2} 份。" -f $deletedDirectories, ($deletedBytes/1000000000.0), $failedDirectories) }
        else { Write-Output ("预览：可清理 {0} 份旧服务快照，共 {1:N2} GB；尚未删除。" -f $plannedDirectories, ($plannedBytes/1000000000.0)) }
        foreach ($plan in $snapshotPlans) {
            if ($plan.SkipReason) { Write-Output ("{0}：{1}" -f $plan.Role, $plan.SkipReason) }
            else { Write-Output ("{0}：保留 {1} 份，计划清理 {2} 份。" -f $plan.Role, $plan.Retained.Count, $plan.Candidates.Count) }
        }
        Write-Output ("计划：{0}" -f $recordPath)
        if ($Apply) { Write-Output ("结果：{0}" -f $record.ResultPath) }
    }
    if ($failedDirectories -gt 0) { throw '部分服务快照未清理完成，详见结果记录。' }
}
finally { for ($index=$snapshotLeases.Count-1; $index -ge 0; $index--) { $snapshotLeases[$index].Dispose() } }
