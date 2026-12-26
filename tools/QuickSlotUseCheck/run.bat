@echo off
setlocal
set "PYTHONUTF8=1"
set "NuGetAudit=false"
python -X utf8 "%~dp0run.py" %*
exit /b %ERRORLEVEL%
