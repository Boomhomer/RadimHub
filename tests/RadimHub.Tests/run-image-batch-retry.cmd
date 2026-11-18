@echo off
setlocal
cd /d "%~dp0..\.."
call tests\RadimHub.Tests\run-image-batch-ui.cmd
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release --no-build -- --d2d
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --image-batch-retry
if errorlevel 1 exit /b 1
exit /b 0
