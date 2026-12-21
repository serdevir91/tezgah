@echo off
rem Uninstalls the TEZGAH add-in. Right-click, "Run as administrator". SOLIDWORKS must be closed.
setlocal
cd /d "%~dp0"
set REGASM=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe
for %%m in (embed copy) do (
  if exist "paket\%%m\Tezgah.dll" "%REGASM%" /u "paket\%%m\Tezgah.dll"
)
echo Uninstalled.
pause
