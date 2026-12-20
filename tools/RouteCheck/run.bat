@echo off
setlocal
chcp 65001 >nul

dotnet build "%~dp0RouteCheck.csproj" -c Release --nologo -v minimal
if errorlevel 1 (
  echo.
  echo RouteCheck: source extraction or build failed. Exit code 4.
  if "%~1"=="" pause
  exit /b 4
)

dotnet "%~dp0bin\Release\net8.0\RouteCheck.dll" %*
set "CODE=%ERRORLEVEL%"
if "%~1"=="" pause
exit /b %CODE%
