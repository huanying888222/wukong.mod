@echo off
setlocal
cd /d "%~dp0"
dotnet build GuideSpeechCheck.csproj -c Release --nologo -v:minimal
if errorlevel 1 exit /b 4
dotnet "%~dp0bin\Release\net8.0\GuideSpeechCheck.dll"
if errorlevel 1 exit /b %errorlevel%
"%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe" -NoProfile -NonInteractive -ExecutionPolicy Bypass -File "%~dp0Tests\run-bridge-tests.ps1"
exit /b %errorlevel%
