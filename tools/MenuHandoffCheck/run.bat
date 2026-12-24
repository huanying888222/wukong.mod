@echo off
setlocal
python -X utf8 "%~dp0menu_check.py"
exit /b %ERRORLEVEL%
