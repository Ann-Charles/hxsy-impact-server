# Project-local Task entry point. All additional arguments pass through to Task.
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    & uv run --frozen task @args
    $taskExitCode = $LASTEXITCODE
}
finally {
    Pop-Location
}
exit $taskExitCode
