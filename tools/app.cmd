@echo off
setlocal
set "ROOT=%~dp0.."
call "%~dp0build.cmd" >nul
if errorlevel 1 (
  echo Build failed. Run tools\build.cmd to see the details.
  if not defined LCT_NO_PAUSE pause
  exit /b 1
)
wscript.exe //nologo "%~dp0launch-hidden.vbs"
exit /b 0
