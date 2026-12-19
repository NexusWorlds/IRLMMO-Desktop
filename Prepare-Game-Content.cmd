@echo off
pwsh -NoProfile -ExecutionPolicy Bypass -File "%~dp0New-GameContent.ps1"
if errorlevel 1 echo Game content was not prepared. Check the error above.
pause
