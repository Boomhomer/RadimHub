@echo off
setlocal
cd /d "%~dp0..\.."
call tests\RadimHub.Tests\run-image-batch-retry.cmd
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --image-redesign --screenshots TestResults/image-redesign/screenshots
if errorlevel 1 exit /b 1
exit /b 0
