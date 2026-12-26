@echo off
setlocal
cd /d "%~dp0..\.."
chcp 65001 >nul

if not exist "tools\TerrainHintCheck\TerrainHintCheck.csproj" exit /b 4

rem Never run a stale previous-success binary if this build fails.
if exist "tools\TerrainHintCheck\bin\Release\net8.0\TerrainHintCheck.dll" del /q "tools\TerrainHintCheck\bin\Release\net8.0\TerrainHintCheck.dll"

dotnet build "tools\TerrainHintCheck\TerrainHintCheck.csproj" -c Release --no-incremental --nologo -v minimal -p:UseSharedCompilation=false -p:NuGetAudit=false
if errorlevel 1 exit /b 4

if not exist "tools\TerrainHintCheck\bin\Release\net8.0\TerrainHintCheck.dll" exit /b 4

dotnet "tools\TerrainHintCheck\bin\Release\net8.0\TerrainHintCheck.dll" %*
exit /b %errorlevel%
