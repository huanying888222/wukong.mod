@echo off
powershell.exe -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%~dp0run-reverse-validation.ps1" %*
exit /b %ERRORLEVEL%
