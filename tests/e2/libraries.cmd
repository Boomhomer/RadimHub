@echo off
setlocal
chcp 65001 >nul
if "%~2"=="" exit /b 2
for /f "usebackq delims=" %%p in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "VSROOT=%%p"
if not defined VSROOT exit /b 1
call "%VSROOT%\Common7\Tools\VsDevCmd.bat" -host_arch=x64 -arch=x64 || exit /b 1
python -X utf8 "%~dp0libraries.py" "%~1" lib.exe "%~f2"
