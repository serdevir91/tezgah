@echo off
rem Installs the TEZGAH SOLIDWORKS add-in. Right-click, "Run as administrator".
rem Usage: kur.bat          (embedded interop, default)
rem        kur.bat copy     (fallback: interop DLLs are copied next to it from the SOLIDWORKS install)
setlocal
cd /d "%~dp0"
net session >nul 2>&1
if errorlevel 1 (
  echo Run this file as administrator: right-click, Run as administrator.
  pause
  exit /b 1
)
tasklist /fi "imagename eq SLDWORKS.exe" | find /i "SLDWORKS.exe" >nul
if not errorlevel 1 (
  echo Close SOLIDWORKS first, then run this again.
  pause
  exit /b 1
)
set MODE=%~1
if "%MODE%"=="" set MODE=embed
set REGASM=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe
if not exist "%REGASM%" (
  echo RegAsm not found: %REGASM%
  pause
  exit /b 1
)
if not exist "paket\%MODE%\Tezgah.dll" (
  echo Package missing: %CD%\paket\%MODE%\Tezgah.dll
  echo.
  if exist "src\Tezgah\Tezgah.csproj" (
    echo This folder is the SOURCE CODE. On the GitHub Releases page download not "Source code"
    echo but the Tezgah-x.y.z-beta.zip file under "Assets".
  ) else (
    echo You may have run it from inside the zip: right-click the zip, "Extract All",
    echo then run kur.bat in the extracted Tezgah folder as administrator.
  )
  echo https://github.com/serdevir91/tezgah/releases/latest
  pause
  exit /b 1
)
if /i "%MODE%"=="copy" if not exist "paket\copy\SolidWorks.Interop.sldworks.dll" (
  rem Interop DLLs are not in the package (Dassault files are not redistributed): copy them from the SOLIDWORKS install
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$d=$null; foreach($k in (Get-ChildItem 'HKLM:\SOFTWARE\SolidWorks' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like 'SOLIDWORKS 20*' } | Sort-Object PSChildName -Descending)){ $f=(Get-ItemProperty -LiteralPath ($k.PSPath+'\Setup') -ErrorAction SilentlyContinue).'SolidWorks Folder'; if($f -and (Test-Path (Join-Path $f 'api\redist\SolidWorks.Interop.sldworks.dll'))){ $d=$f; break } }; if(-not $d){ $d='C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS' }; $r=Join-Path $d 'api\redist'; foreach($n in 'sldworks','swconst','swpublished'){ Copy-Item -LiteralPath (Join-Path $r ('SolidWorks.Interop.'+$n+'.dll')) -Destination 'paket\copy\' -ErrorAction Stop }; Write-Host ('Interop DLL source: '+$r)"
  if not exist "paket\copy\SolidWorks.Interop.sldworks.dll" (
    echo Interop DLLs not found in the SOLIDWORKS api\redist folder.
    echo Copy these three files into the paket\copy folder by hand:
    echo   SolidWorks.Interop.sldworks.dll, SolidWorks.Interop.swconst.dll, SolidWorks.Interop.swpublished.dll
    pause
    exit /b 1
  )
)
powershell -NoProfile -Command "Get-ChildItem -Recurse -LiteralPath 'paket' | Unblock-File" >nul 2>&1
for %%m in (embed copy) do (
  if exist "paket\%%m\Tezgah.dll" "%REGASM%" /u "paket\%%m\Tezgah.dll" >nul 2>&1
)
"%REGASM%" /codebase "paket\%MODE%\Tezgah.dll"
if errorlevel 1 (
  echo Registration failed. Send a screenshot of the error above.
  pause
  exit /b 1
)
echo.
echo Done: %MODE% installed. Open SOLIDWORKS; the TEZGAH tab should appear.
echo If it does not: check that TEZGAH is ticked in Tools, Add-Ins.
pause
