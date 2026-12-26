@echo off
setlocal
python -X utf8 "%~dp0reverse_validation.py" %*
exit /b %ERRORLEVEL%
