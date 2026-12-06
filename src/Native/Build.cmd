@echo off
set "taskVS="
for /f "usebackq tokens=*" %%I in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "taskVS=%%I"
if not defined taskVS exit /b 2
call "%taskVS%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
set "taskOutput=%~1"
if not defined taskOutput set "taskOutput=%~dp0..\..\outputs\Onimusha-InGame-Test-v3.14\native\OnimushaHapticsLoader.dll"
if exist "%~dp0..\..\runtime\current\native" set "taskOutput=%~dp0..\..\runtime\current\native\OnimushaHapticsLoader.dll"
cl.exe /nologo /LD /MT /O2 /W4 /WX /EHsc /std:c++17 /DUNICODE /D_UNICODE "%~dp0Loader.cpp" /Fo"%~dp0Loader.obj" /link /IMPLIB:"%~dp0Loader.lib" /OUT:"%taskOutput%"
exit /b %errorlevel%
