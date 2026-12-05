param([string]$BuildRoot, [ValidateRange(1,64)][int]$MaxBuildProcesses = 2)
$ErrorActionPreference = 'Stop'
$serviceWorkspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
if (-not $BuildRoot) { $BuildRoot = Join-Path $serviceWorkspacePath 'work\build\' }
$serviceBuildRoot = [IO.Path]::GetFullPath($BuildRoot).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
$serviceAllowedRoot = [IO.Path]::GetFullPath((Join-Path $serviceWorkspacePath 'work\build\')).TrimEnd('\', '/') + [IO.Path]::DirectorySeparatorChar
if (-not $serviceBuildRoot.StartsWith($serviceAllowedRoot, [StringComparison]::OrdinalIgnoreCase)) {
    throw 'Service build output must remain under work/build/.'
}
$serviceFilter = Join-Path $serviceWorkspacePath 'Hxsy.ServiceFoundation.slnf'
# One production dependency graph. The filter never includes tests or the launcher.
$serviceScratchPath = Join-Path $serviceWorkspacePath 'work\cache\nuget-scratch\services'
$serviceTemporaryPath = Join-Path $serviceWorkspacePath 'work\tmp\service-build'
New-Item -ItemType Directory -Force -Path $serviceScratchPath, $serviceTemporaryPath | Out-Null
$servicePreviousEnvironment = @{}
foreach ($serviceEnvironmentName in @('NUGET_SCRATCH', 'TEMP', 'TMP', 'MSBUILDDISABLENODEREUSE', 'DOTNET_PROCESSOR_COUNT')) {
    $servicePreviousEnvironment[$serviceEnvironmentName] = [Environment]::GetEnvironmentVariable($serviceEnvironmentName, 'Process')
}
try {
    # Use the same process-scoped isolation as the GM build. Existing global
    # NuGet locks and a reused MSBuild node must not select a protected temp path.
    $env:NUGET_SCRATCH = $serviceScratchPath
    $env:TEMP = $serviceTemporaryPath
    $env:TMP = $serviceTemporaryPath
    $env:MSBUILDDISABLENODEREUSE = '1'
    # Limit build-time worker selection on a shared desktop. This process-only
    # setting is restored below and does not constrain the running services.
    $env:DOTNET_PROCESSOR_COUNT = $MaxBuildProcesses.ToString([Globalization.CultureInfo]::InvariantCulture)
    & dotnet restore $serviceFilter --locked-mode --disable-parallel "-p:HxsyBuildRoot=$serviceBuildRoot"
    if ($LASTEXITCODE -ne 0) { throw 'Service foundation dependency restore failed.' }
    & dotnet build $serviceFilter --no-restore --disable-build-servers "-m:$MaxBuildProcesses" "-p:BuildInParallel=false" "-p:HxsyBuildRoot=$serviceBuildRoot"
    if ($LASTEXITCODE -ne 0) { throw 'Service foundation production build failed.' }
}
finally {
    foreach ($serviceEnvironmentName in $servicePreviousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($serviceEnvironmentName, $servicePreviousEnvironment[$serviceEnvironmentName], 'Process')
    }
}
& (Join-Path $serviceWorkspacePath '.venv/Scripts/python.exe') -X utf8 (Join-Path $PSScriptRoot 'workspace_storage.py') --check
if ($LASTEXITCODE -ne 0) { throw 'Workspace storage exceeds its 70 GB budget or could not be completely scanned.' }
