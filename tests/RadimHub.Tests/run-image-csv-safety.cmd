@echo off
setlocal
chcp 65001 >nul
cd /d "%~dp0..\.."
if not exist TestResults\image-converter-e1a mkdir TestResults\image-converter-e1a
dotnet build RadimHub.slnx -c Release --no-restore > TestResults\image-converter-e1a\build.log 2>&1
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release --no-build -- --csv-safety > TestResults\image-converter-e1a\csv-safety.log 2>&1
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.ImageBatch.Tests -c Release --no-build -- --d2 > TestResults\image-converter-e1a\d2-engine.log 2>&1
if errorlevel 1 exit /b 1
dotnet run --project tests/RadimHub.Tests -c Release --no-build -- --image-batch-ui > TestResults\image-converter-e1a\batch-ui.log 2>&1
if errorlevel 1 exit /b 1
rem Optional Excel comparison is separate; it requires a private Excel instance.
exit /b 0
