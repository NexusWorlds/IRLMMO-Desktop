@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Run-Checks.ps1"
set "result=%errorlevel%"
echo.
if not "%result%"=="0" echo Checks incomplete or failed. Please share the summary and first error.
pause
exit /b %result%
