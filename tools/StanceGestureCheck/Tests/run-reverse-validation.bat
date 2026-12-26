@echo off
setlocal
set "PYTHONUTF8=1"
set "PYTHONIOENCODING=utf-8"
python -X utf8 "%~dp0run_reverse.py" %*
exit /b %ERRORLEVEL%
