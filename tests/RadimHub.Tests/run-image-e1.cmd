@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0..\.."
if not exist TestResults\image-converter-e1 mkdir TestResults\image-converter-e1
dotnet build RadimHub.slnx -c Release --no-restore > TestResults\image-converter-e1\build.log 2>&1
if errorlevel 1 exit /b 1
rem Prior A-D3b suites are reused at unchanged production sources, not rerun.
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release --no-build -- --e1 > TestResults\image-converter-e1\soak.log 2>&1
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --image-final-captures --screenshots TestResults/image-converter-e1/screenshots > TestResults\image-converter-e1\screenshots.log 2>&1
if errorlevel 1 exit /b 1
exit /b 0
