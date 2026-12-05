$ErrorActionPreference = 'Stop'
$workspacePath = Split-Path (Split-Path $PSScriptRoot -Parent) -Parent
$compiler = Get-Command gcc -ErrorAction Stop
$target = (& $compiler.Source -dumpmachine).Trim()
if ($target -ne 'x86_64-w64-mingw32') { throw "An x64 MinGW compiler is required; found $target." }
$buildPath = Join-Path $workspacePath 'work\build\Impact.LocalPlatform'
New-Item -ItemType Directory -Path $buildPath -Force | Out-Null
& $compiler.Source -shared -O2 -Wall -Wextra -Werror -static-libgcc '-Wl,--no-insert-timestamp' -o (Join-Path $buildPath 'XLSDKWinLibR.dll') (Join-Path $workspacePath 'src\launcher\Impact.LocalPlatform\local_platform.c') -lbcrypt
if ($LASTEXITCODE -ne 0) { throw 'Local platform bridge compilation failed.' }
Write-Output 'Local x64 platform bridge built.'
