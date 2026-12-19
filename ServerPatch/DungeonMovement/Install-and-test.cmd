@echo off
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-DungeonMovement.ps1" -Test
if errorlevel 1 echo STOP. Review the error before deployment.
pause
