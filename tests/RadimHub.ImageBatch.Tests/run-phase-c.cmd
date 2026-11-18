@echo off
setlocal
cd /d "%~dp0..\.."
dotnet restore RadimHub.slnx --locked-mode
if errorlevel 1 exit /b 1
dotnet build RadimHub.slnx -c Release --no-restore
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release --no-build
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.ImageProcessing.Tests -c Release --no-build
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --ui
if errorlevel 1 exit /b 1
exit /b 0
