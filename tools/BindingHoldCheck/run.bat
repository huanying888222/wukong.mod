@echo off
setlocal
set "PYTHONUTF8=1"
set "NuGetAudit=false"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0run.ps1" %*
exit /b %errorlevel%
