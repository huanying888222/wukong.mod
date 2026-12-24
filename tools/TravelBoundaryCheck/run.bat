@echo off
setlocal
python -X utf8 "%~dp0check.py" %*
if errorlevel 4 exit /b 4
if errorlevel 3 exit /b 3
if errorlevel 1 exit /b 4
exit /b 0
