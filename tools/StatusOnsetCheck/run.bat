@echo off
setlocal
python -X utf8 "%~dp0run.py" %*
exit /b %ERRORLEVEL%
