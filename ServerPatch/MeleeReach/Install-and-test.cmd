@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Install-MeleeReach.ps1"
if errorlevel 1 goto failed
echo.
echo Rebuilding and restarting the game API briefly disconnects players.
choice /C YN /N /M "Deploy the tested fix now? [Y/N] "
if not "%errorlevel%"=="1" goto done
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Deploy-MeleeReach.ps1"
if errorlevel 1 goto failed
goto done
:failed
echo STOP. Check the error above.
:done
pause
