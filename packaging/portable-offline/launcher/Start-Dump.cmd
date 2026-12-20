@echo off
setlocal
cd /d "%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start.ps1" -Dump %*
exit /b %ERRORLEVEL%
