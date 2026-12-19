@echo off
setlocal
powershell.exe -NoLogo -NoProfile -ExecutionPolicy Bypass -File "%~dp0Update-and-test.ps1"
set "result=%errorlevel%"
echo.
if not "%result%"=="0" echo Update incomplete. Please share the first error and the final summary.
pause
exit /b %result%
