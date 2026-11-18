@echo off
setlocal
if "%~1"=="" exit /b 2
set "W=%~f1"
set "TEMP=%W%\temp"
set "TMP=%TEMP%"
if not exist "%TEMP%\" mkdir "%TEMP%"
call "C:\Program Files\Microsoft Visual Studio\18\Community\Common7\Tools\VsDevCmd.bat" -arch=x64 -host_arch=x64 || exit /b 1
cd /d "%W%\native\src\ImageMagick\Configure" || exit /b 1
start "" /wait Configure.Release.x64.exe /noWizard /VS2026 /static /Q8 /opencl /noDpc /noHdri /noOpenMP /x64 /linkRuntime > "%W%\configure.log" 2>&1
cd ..
if not exist IM7.Static.x64.sln exit /b 1
echo ^<Project^>^<ItemDefinitionGroup Condition="'$(MSBuildProjectName)' == 'CORE_MagickCore'"^>^<ClCompile^>^<PreprocessorDefinitions^>%%(PreprocessorDefinitions);MAGICKCORE_LIBRARY_NAME="Magick.Native-Q8-x64.dll"^</PreprocessorDefinitions^>^</ClCompile^>^</ItemDefinitionGroup^>^</Project^> > Directory.Build.targets
msbuild IM7.Static.x64.sln /m:3 /p:CL_MPCount=3 /p:Configuration=Release,Platform=x64 /v:normal > "%W%\static.log" 2>&1 || exit /b 1
cd /d "%W%\native"
msbuild Magick.Native.sln /m:2 /p:CL_MPCount=3 /p:Configuration=ReleaseQ8,Platform=x64 /v:normal > "%W%\wrapper.log" 2>&1
exit /b %errorlevel%
