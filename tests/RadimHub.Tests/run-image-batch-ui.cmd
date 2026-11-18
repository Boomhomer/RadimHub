@echo off
setlocal
cd /d "%~dp0..\.."
call tests\RadimHub.Tests\run-image-workspace.cmd
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release --no-build -- --d2
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --image-batch-ui --screenshots TestResults/image-batch-ui/screenshots
if errorlevel 1 exit /b 1
exit /b 0
