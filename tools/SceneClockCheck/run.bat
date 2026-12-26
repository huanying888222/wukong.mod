@echo off
setlocal
python -X utf8 "%~dp0check.py" %*
exit /b %ERRORLEVEL%
