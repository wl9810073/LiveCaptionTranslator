@echo off
setlocal
set "ROOT=%~dp0.."
set "TEMP=%ROOT%\.tmp"
set "TMP=%TEMP%"
if not exist "%TEMP%" mkdir "%TEMP%"
set "DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1"
set "DOTNET_CLI_TELEMETRY_OPTOUT=1"
rem Build helpers must not stay alive after app.cmd has compiled and launched the app.
set "MSBUILDDISABLENODEREUSE=1"
set "UseSharedCompilation=false"

if exist "%ROOT%\.dotnet-sdk\dotnet.exe" (
  set "DOTNET_CLI_HOME=%ROOT%\.dotnet-home"
  set "NUGET_PACKAGES=%ROOT%\.nuget-packages"
  set "DOTNET_EXE=%ROOT%\.dotnet-sdk\dotnet.exe"
) else (
  rem Public clones: fall back to the system .NET 8 SDK on PATH.
  where dotnet >nul 2>nul
  if errorlevel 1 (
    echo .NET 8 SDK not found. Install the .NET 8 SDK or Visual Studio 2022.
    exit /b 1
  )
  set "DOTNET_EXE=dotnet"
)

"%DOTNET_EXE%" build "%ROOT%\LiveCaptionTranslator.sln" -v minimal %*
exit /b %ERRORLEVEL%
