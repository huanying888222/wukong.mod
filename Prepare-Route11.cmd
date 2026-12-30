@echo off
setlocal
powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File "%~dp0test-build\route11\Prepare-TestBuild.ps1" -Destination "%~dp0WkAccess-route11"
if errorlevel 1 (
  echo Preparation failed. Check the error above. Do not install incomplete output.
  pause
  exit /b 1
)
echo Ready. Copy the b1 folder from WkAccess-route11 only after closing the game.
pause
