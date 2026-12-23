@echo off
setlocal
pushd "%~dp0" || exit /b 1
set "PS7="
for %%I in (pwsh.exe) do set "PS7=%%~$PATH:I"
if not defined PS7 if exist "%ProgramFiles%\PowerShell\7\pwsh.exe" set "PS7=%ProgramFiles%\PowerShell\7\pwsh.exe"
if not defined PS7 for /f "delims=" %%I in ('powershell.exe -NoProfile -Command "Get-AppxPackage OpenAI.CodexPrimaryRuntime* | Sort-Object Version -Descending | ForEach-Object { Join-Path $_.InstallLocation 'dependencies\native\powershell\pwsh.exe' } | Where-Object { Test-Path -LiteralPath $_ } | Select-Object -First 1"') do set "PS7=%%I"
if not defined PS7 (
  echo PowerShell 7 is required. Install PowerShell 7 and retry.
  set "RC=1"
  goto finish
)
"%PS7%" -NoProfile -File "%~dp0Build-Website.ps1" -IncludeFeed -ShowCompletion
set "RC=%ERRORLEVEL%"
:finish
popd
if not "%IRLMMO_NONINTERACTIVE%"=="1" if not "%RC%"=="0" pause
exit /b %RC%

