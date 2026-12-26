@echo off
setlocal
chcp 65001 >nul
set "ROOT=%~dp0.."
call "%~dp0build.cmd"
if errorlevel 1 exit /b %ERRORLEVEL%

rem The locally installed SDK bundles WindowsDesktop 8.0.34, which currently
rem fails to enumerate Live Captions' XAML children on this machine. The system
rem dotnet runtime (8.0.21 / 10.0.1) reads them correctly, so run with that.
where dotnet >nul 2>nul
if errorlevel 1 (
  echo dotnet runtime was not found on PATH. Install the .NET 8 Desktop Runtime.
  exit /b 1
)
dotnet "%ROOT%\src\LiveCaptionTranslator.Probe\bin\Debug\net8.0-windows\LiveCaptionTranslator.Probe.dll" %*
exit /b %ERRORLEVEL%
