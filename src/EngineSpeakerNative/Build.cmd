@echo off
set "taskVS="
for /f "usebackq tokens=*" %%I in (`"%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe" -latest -products * -requires Microsoft.VisualStudio.Component.VC.Tools.x86.x64 -property installationPath`) do set "taskVS=%%I"
if not defined taskVS exit /b 2
call "%taskVS%\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b 1
set "taskOutput=%~dp0..\..\outputs\Onimusha-InGame-Test-v3.14\native\OnimushaEngineSpeaker.dll"
if not "%~1"=="" set "taskOutput=%~1"
cl.exe /nologo /LD /MT /O2 /W4 /EHsc /std:c++17 /DUNICODE /D_UNICODE "%~dp0EngineSpeaker.cpp" /Fo"%~dp0EngineSpeaker.obj" /link ole32.lib propsys.lib bcrypt.lib uuid.lib /IMPLIB:"%~dp0EngineSpeaker.lib" /OUT:"%taskOutput%"
if errorlevel 1 exit /b 1
cl.exe /nologo /MT /O2 /W4 /EHsc /std:c++17 "%~dp0EngineRouteTests.cpp" /Fo"%~dp0EngineRouteTests.obj" /Fe"%~dp0EngineRouteTests.exe"
if errorlevel 1 exit /b 1
"%~dp0EngineRouteTests.exe"
if errorlevel 1 exit /b 1
cl.exe /nologo /MT /O2 /W4 /EHsc /std:c++17 "%~dp0NativeAbiTests.cpp" /Fo"%~dp0NativeAbiTests.obj" /Fe"%~dp0NativeAbiTests.exe"
if errorlevel 1 exit /b 1
"%~dp0NativeAbiTests.exe"
if errorlevel 1 exit /b 1
cl.exe /nologo /MT /O2 /W4 /EHsc /std:c++17 "%~dp0EngineListenerTests.cpp" /Fo"%~dp0EngineListenerTests.obj" /Fe"%~dp0EngineListenerTests.exe"
if errorlevel 1 exit /b 1
"%~dp0EngineListenerTests.exe"
if errorlevel 1 exit /b 1
cl.exe /nologo /MT /O2 /W4 /EHsc /std:c++17 "%~dp0EngineVoiceObserverTests.cpp" /Fo"%~dp0EngineVoiceObserverTests.obj" /Fe"%~dp0EngineVoiceObserverTests.exe"
if errorlevel 1 exit /b 1
"%~dp0EngineVoiceObserverTests.exe"
if errorlevel 1 exit /b 1
cl.exe /nologo /MT /O2 /W4 /EHsc /std:c++17 "%~dp0ExistingSpeakerListenerTests.cpp" /Fo"%~dp0ExistingSpeakerListenerTests.obj" /Fe"%~dp0ExistingSpeakerListenerTests.exe"
if errorlevel 1 exit /b 1
"%~dp0ExistingSpeakerListenerTests.exe"
exit /b %errorlevel%
