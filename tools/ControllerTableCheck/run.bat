@echo off
setlocal
set "PYTHONUTF8=1"
set "NuGetAudit=false"
set "ROOT=%~dp0"
dotnet run -c Release --project "%ROOT%ControllerTableCheck.csproj" -p:NuGetAudit=false -p:UseSharedCompilation=false -- --mod-root "%ROOT%..\..\csharp\WkAccess" --report-dir "%ROOT%reports\final" %*
exit /b %ERRORLEVEL%
