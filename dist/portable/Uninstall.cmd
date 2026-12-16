@echo off
setlocal
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -File "%~dp0Setup.ps1" -Action Uninstall
set "result=%errorlevel%"
pause
exit /b %result%
