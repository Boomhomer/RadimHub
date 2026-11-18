@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0..\.." || exit /b 1
if "%~1"=="" exit /b 2
if exist "%~1" exit /b 2
mkdir "%~1" || exit /b 1
dotnet publish src\RadimHub.Shell --artifacts-path "%~f1\build" -c Release -r win-x64 --self-contained false -p:DebugSymbols=false -p:DebugType=None -p:CopyOutputSymbolsToPublishDirectory=false -o "%~1\app" > "%~1\publish.log" 2>&1 || exit /b 1
dotnet build tests\RadimHub.Tests --artifacts-path "%~f1\build" -c Release > "%~1\test-build.log" 2>&1 || exit /b 1
dotnet build tests\e2\Probe --artifacts-path "%~f1\build" -c Release >> "%~1\test-build.log" 2>&1
exit /b %errorlevel%
