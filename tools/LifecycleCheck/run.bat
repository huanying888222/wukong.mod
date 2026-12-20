@echo off
setlocal
cd /d "%~dp0..\.."

if not exist "tools\LifecycleCheck\LifecycleCheck.csproj" exit /b 4

set "HARMONY=%LIFECYCLECHECK_HARMONY_DLL%"
if not defined HARMONY set "HARMONY=%USERPROFILE%\.nuget\packages\lib.harmony\2.3.3\lib\net8.0\0Harmony.dll"
if not exist "%HARMONY%" (
  echo Lib.Harmony 2.3.3 net8.0 not found: %HARMONY%
  exit /b 4
)

rem Delete the old DLL first: never run a previous successful build if the build fails.
if exist "tools\LifecycleCheck\bin\Release\net8.0\LifecycleCheck.dll" del /q "tools\LifecycleCheck\bin\Release\net8.0\LifecycleCheck.dll"

dotnet build "tools\LifecycleCheck\LifecycleCheck.csproj" -c Release --nologo -v minimal -p:HarmonyDll="%HARMONY%"
if errorlevel 1 exit /b 4

if not exist "tools\LifecycleCheck\bin\Release\net8.0\LifecycleCheck.dll" exit /b 4

dotnet "tools\LifecycleCheck\bin\Release\net8.0\LifecycleCheck.dll" %*
exit /b %errorlevel%
