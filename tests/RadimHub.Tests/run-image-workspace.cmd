@echo off
setlocal
cd /d "%~dp0..\.."
call tests\RadimHub.ImageBatch.Tests\run-phase-c4.cmd
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --image-workspace --screenshots TestResults/image-workspace/screenshots
if errorlevel 1 exit /b 1
exit /b 0
