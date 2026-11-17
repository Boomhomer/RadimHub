@echo off
setlocal
pushd "%~dp0..\.."
if errorlevel 1 exit /b 1
dotnet restore RadimHub.slnx --locked-mode
if errorlevel 1 goto failed
dotnet build RadimHub.slnx --configuration Release --no-restore --nologo
if errorlevel 1 goto failed
dotnet run --project tests/RadimHub.ImageProcessing.Tests --configuration Release --no-build
if errorlevel 1 goto failed
dotnet run --project tests/RadimHub.Tests --configuration Release --no-build
if errorlevel 1 goto failed
set "b_publish=TestResults\image-processing\publish-%RANDOM%-%RANDOM%"
set "b_replacement=TestResults\image-processing\replacement-%RANDOM%-%RANDOM%"
if exist "%b_publish%" goto failed
if exist "%b_replacement%" goto failed
dotnet publish tests/RadimHub.ImageProcessing.Tests --configuration Release --runtime win-x64 --self-contained true -o "%b_publish%" --nologo
if errorlevel 1 goto failed
dotnet run --project tests/RadimHub.ImageProcessing.Tests --configuration Release --no-build -- --replacement "%b_publish%" "%b_replacement%"
if errorlevel 1 goto failed
set "PATH=%SystemRoot%\System32"
"%b_publish%\RadimHub.ImageProcessing.Tests.exe"
if errorlevel 1 goto failed
popd
exit /b 0
:failed
popd
exit /b 1
