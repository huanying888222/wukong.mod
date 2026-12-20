@echo off
setlocal
cd /d "%~dp0..\.."

if not exist "tools\SpeechCheck\SpeechCheck.csproj" exit /b 4

rem Delete the old DLL first: never run a previous successful build if the build fails.
if exist "tools\SpeechCheck\bin\Release\net8.0\SpeechCheck.dll" del /q "tools\SpeechCheck\bin\Release\net8.0\SpeechCheck.dll"

dotnet build "tools\SpeechCheck\SpeechCheck.csproj" -c Release --nologo -v minimal
if errorlevel 1 exit /b 4

if not exist "tools\SpeechCheck\bin\Release\net8.0\SpeechCheck.dll" exit /b 4

dotnet "tools\SpeechCheck\bin\Release\net8.0\SpeechCheck.dll" %*
exit /b %errorlevel%
