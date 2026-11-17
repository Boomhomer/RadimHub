@echo off
setlocal
cd /d "%~dp0..\.."
call tests\RadimHub.ImageBatch.Tests\run-phase-c.cmd
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release --no-build -- --c4
if errorlevel 1 exit /b 1
exit /b 0
