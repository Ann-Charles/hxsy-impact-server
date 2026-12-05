@echo off
set DOTNET_ROOT=C:\hxsy-tool\dotnet-sdk-8
set PATH=C:\hxsy-tool\dotnet-sdk-8;%PATH%
cd /d "%~dp0"
start "" "work\build\Impact.Launcher\bin\Debug\net8.0-windows\Impact.Launcher.exe" "."
