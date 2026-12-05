param([switch]$AutoLaunch)
$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$launcherPath = Join-Path $workspacePath 'work\build\Impact.Launcher\bin\Debug\net8.0-windows\Impact.Launcher.exe'
if (-not (Test-Path -LiteralPath $launcherPath)) { throw 'Build with task launcher:build first.' }
if (Get-CimInstance Win32_Process -Filter "Name='Impact.Launcher.exe'" | Where-Object ExecutablePath -eq $launcherPath) { Write-Output 'Local launcher is already open.'; exit 0 }
$launcherArguments = @("`"$workspacePath`"")
if ($AutoLaunch) { $launcherArguments += '--launch' }
Start-Process -FilePath $launcherPath -ArgumentList $launcherArguments -WorkingDirectory $workspacePath | Out-Null
