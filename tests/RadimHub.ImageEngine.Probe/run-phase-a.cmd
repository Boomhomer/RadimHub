@echo off
setlocal
pushd "%~dp0..\.."
if errorlevel 1 exit /b 1

dotnet restore tests/RadimHub.ImageEngine.Probe --locked-mode
if errorlevel 1 goto failed
dotnet run --project tests/RadimHub.ImageEngine.Probe --configuration Release --no-restore
if errorlevel 1 goto failed
dotnet build RadimHub.slnx --configuration Release --nologo
if errorlevel 1 goto failed
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build
if errorlevel 1 goto failed

set "probe_publish=TestResults\image-engine-phase-a\publish-%RANDOM%-%RANDOM%"
if exist "%probe_publish%" goto failed
dotnet publish tests/RadimHub.ImageEngine.Probe --configuration Release --runtime win-x64 --self-contained true -o "%probe_publish%" --nologo
if errorlevel 1 goto failed
rem Only the published executable may supply .NET and codecs in this invocation.
set "PATH=%SystemRoot%\System32"
"%probe_publish%\RadimHub.ImageEngine.Probe.exe"
if errorlevel 1 goto failed
popd
exit /b 0

:failed
popd
exit /b 1
