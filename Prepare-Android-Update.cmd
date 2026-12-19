@echo off
pwsh -NoProfile -ExecutionPolicy Bypass -File "%~dp0New-AndroidContent.ps1"
if errorlevel 1 echo Android update was not prepared. Check the error above.
pause
