@echo off
rem TEZGAH eklentisini kaldirir. Sag tik, "Yonetici olarak calistir". SOLIDWORKS kapali olmali.
setlocal
cd /d "%~dp0"
set REGASM=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe
for %%m in (embed copy) do (
  if exist "paket\%%m\Tezgah.dll" "%REGASM%" /u "paket\%%m\Tezgah.dll"
)
echo Kaldirildi.
pause
