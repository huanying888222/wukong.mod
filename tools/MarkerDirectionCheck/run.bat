@echo off
setlocal
set "PYTHONUTF8=1"
python -X utf8 "%~dp0run.py" %*
exit /b %ERRORLEVEL%
