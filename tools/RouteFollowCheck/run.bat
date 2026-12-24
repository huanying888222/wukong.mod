@echo off
setlocal
cd /d "%~dp0..\.."
chcp 65001 >nul

if not exist "tools\RouteFollowCheck\RouteFollowCheck.csproj" exit /b 4

rem Never run a previous successful DLL when this build fails.
if exist "tools\RouteFollowCheck\bin\Release\net8.0\RouteFollowCheck.dll" del /q "tools\RouteFollowCheck\bin\Release\net8.0\RouteFollowCheck.dll"

dotnet build "tools\RouteFollowCheck\RouteFollowCheck.csproj" -c Release --no-incremental --nologo -v minimal -p:UseSharedCompilation=false
if errorlevel 1 exit /b 4

if not exist "tools\RouteFollowCheck\bin\Release\net8.0\RouteFollowCheck.dll" exit /b 4

dotnet "tools\RouteFollowCheck\bin\Release\net8.0\RouteFollowCheck.dll" %*
exit /b %errorlevel%
