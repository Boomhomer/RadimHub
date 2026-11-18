@echo off
setlocal
set "W=%~dp0"
set "TEMP=%W%temp"
set "TMP=%TEMP%"
if not exist "%TEMP%" mkdir "%TEMP%"
call "C:\Program Files\Microsoft Visual Studio\18\Community\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64 || exit /b 1
cd /d "%W%native\src\ImageMagick" || exit /b 1
msbuild ProjectFiles\x64\CORE_heif\CORE_heif.vcxproj /t:Rebuild /p:BuildProjectReferences=false "/p:SolutionDir=%CD%/" /p:CL_MPCount=2 /p:Configuration=Release,Platform=x64 /v:normal > "%W%heif.log" 2>&1 || exit /b 1
cd /d "%W%native"
msbuild Magick.Native.sln /t:Rebuild /m:1 /p:CL_MPCount=2 /p:Configuration=ReleaseQ8,Platform=x64 /v:normal > "%W%relink.log" 2>&1
exit /b %errorlevel%
