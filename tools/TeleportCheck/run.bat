@echo off
setlocal
cd /d "%~dp0..\.."

if not exist "tools\TeleportCheck\TeleportCheck.csproj" exit /b 4

rem Delete the old DLL first: never run a previous successful build if the build fails.
if exist "tools\TeleportCheck\bin\Release\net8.0\TeleportCheck.dll" del /q "tools\TeleportCheck\bin\Release\net8.0\TeleportCheck.dll"

dotnet build "tools\TeleportCheck\TeleportCheck.csproj" -c Release --nologo -v minimal
if errorlevel 1 exit /b 4

if not exist "tools\TeleportCheck\bin\Release\net8.0\TeleportCheck.dll" exit /b 4

dotnet "tools\TeleportCheck\bin\Release\net8.0\TeleportCheck.dll" %*
exit /b %errorlevel%
