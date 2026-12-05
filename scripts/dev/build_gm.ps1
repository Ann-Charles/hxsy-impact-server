$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$projectPath = Join-Path $workspacePath 'src\tools\Impact.Gm\Impact.Gm.csproj'
$scratchPath = Join-Path $workspacePath 'work\cache\nuget-scratch'
$temporaryPath = Join-Path $workspacePath 'work\tmp\gm-build'
New-Item -ItemType Directory -Force -Path $scratchPath, $temporaryPath | Out-Null
# Assign in the build process so inherited TEMP/TMP cannot override Task's defaults.
# Existing user caches, locks and machine execution policies are left intact.
$previousEnvironment = @{}
foreach ($name in @('NUGET_SCRATCH', 'TEMP', 'TMP')) {
    $previousEnvironment[$name] = [Environment]::GetEnvironmentVariable($name, 'Process')
}
try {
    $env:NUGET_SCRATCH = $scratchPath
    $env:TEMP = $temporaryPath
    $env:TMP = $temporaryPath
    & dotnet restore $projectPath --locked-mode
    if ($LASTEXITCODE -ne 0) { throw 'GM dependency restore failed.' }
    & dotnet build $projectPath --no-restore --disable-build-servers
    if ($LASTEXITCODE -ne 0) { throw 'GM build failed.' }
}
finally {
    foreach ($name in $previousEnvironment.Keys) {
        [Environment]::SetEnvironmentVariable($name, $previousEnvironment[$name], 'Process')
    }
}
