@echo off
setlocal
set "ROOT=%~dp0.."
call "%~dp0build.cmd" -c Release >nul
if errorlevel 1 (
  echo Release build failed. Run tools\build.cmd -c Release to see details.
  exit /b 1
)

set "OUT=%ROOT%\release"
set "BIN=%ROOT%\src\LiveCaptionTranslator.App\bin\Release\net8.0-windows"
if exist "%OUT%" (
  rmdir /s /q "%OUT%"
  if exist "%OUT%" (
    echo Cannot clear "%OUT%" - is the translator still running?
    exit /b 1
  )
)
mkdir "%OUT%" || exit /b 1
for %%F in (LiveCaptionTranslator.dll LiveCaptionTranslator.Core.dll LiveCaptionTranslator.deps.json LiveCaptionTranslator.runtimeconfig.json) do (
  copy /y "%BIN%\%%F" "%OUT%\" >nul || exit /b 1
)
xcopy /e /i /q "%~dp0release-files\*" "%OUT%\" >nul || exit /b 1
echo Released to "%OUT%"
exit /b 0
