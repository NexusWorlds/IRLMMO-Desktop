@echo off
set "EXE=%~dp0Client\bin\Release\net9.0-windows\IRLMMO.Desktop.exe"
if not exist "%EXE%" (
    echo Desktop has not been built. Run Build-Desktop.ps1 first.
    pause
    exit /b 1
)
start "" "%EXE%" --update-preview
