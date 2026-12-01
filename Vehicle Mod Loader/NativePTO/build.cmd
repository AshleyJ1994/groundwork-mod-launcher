@echo off
setlocal
if not defined VCToolsInstallDir call "%ProgramFiles(x86)%\Microsoft Visual Studio\18\BuildTools\VC\Auxiliary\Build\vcvars64.bat" >nul
if errorlevel 1 exit /b %errorlevel%
if not exist "%~dp0build" mkdir "%~dp0build"
pushd "%~dp0build"
cl.exe /nologo /LD /MT /O2 /W4 /WX /DTIPPER_STANDALONE /Fe:GroundworkTipperPTO.dll "%~dp0tipper_pto.c" "%~dp0tipper_pto_panel.c" user32.lib gdi32.lib
set "result=%errorlevel%"
popd
exit /b %result%
