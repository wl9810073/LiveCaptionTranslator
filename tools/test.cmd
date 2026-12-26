@echo off
setlocal
set "ROOT=%~dp0.."
call "%~dp0build.cmd"
if errorlevel 1 exit /b %ERRORLEVEL%

where dotnet >nul 2>nul
if errorlevel 1 (
  echo dotnet runtime was not found on PATH. Install the .NET 8 Desktop Runtime.
  exit /b 1
)
dotnet "%ROOT%\tests\LiveCaptionTranslator.Tests\bin\Debug\net8.0-windows\LiveCaptionTranslator.Tests.dll" %*
exit /b %ERRORLEVEL%
