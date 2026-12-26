@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0run-reverse-validation.ps1"
exit /b %errorlevel%
