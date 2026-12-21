@echo off
rem TEZGAH SOLIDWORKS eklentisi kurulumu. Sag tik, "Yonetici olarak calistir".
rem Kullanim: kur.bat          (gomulu interop, varsayilan)
rem           kur.bat copy     (yedek: interop DLL'leri SOLIDWORKS kurulumundan yanina kopyalanir)
setlocal
cd /d "%~dp0"
net session >nul 2>&1
if errorlevel 1 (
  echo Bu dosyayi yonetici olarak calistirin: sag tik, Yonetici olarak calistir.
  pause
  exit /b 1
)
tasklist /fi "imagename eq SLDWORKS.exe" | find /i "SLDWORKS.exe" >nul
if not errorlevel 1 (
  echo Once SOLIDWORKS'u kapatin, sonra tekrar calistirin.
  pause
  exit /b 1
)
set MODE=%~1
if "%MODE%"=="" set MODE=embed
set REGASM=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\RegAsm.exe
if not exist "%REGASM%" (
  echo RegAsm bulunamadi: %REGASM%
  pause
  exit /b 1
)
if not exist "paket\%MODE%\Tezgah.dll" (
  echo Paket yok: %CD%\paket\%MODE%\Tezgah.dll
  echo.
  if exist "src\Tezgah\Tezgah.csproj" (
    echo Bu klasor KAYNAK KOD. GitHub Releases sayfasinda "Source code" degil,
    echo "Assets" altindaki Tezgah-x.y.z-beta.zip dosyasini indirin.
  ) else (
    echo Zip'in icinden calistirmis olabilirsiniz: zip'e sag tik, "Tumunu ayikla",
    echo sonra cikan Tezgah klasorundeki kur.bat'i yonetici olarak calistirin.
  )
  echo https://github.com/serdevir91/tezgah/releases/latest
  pause
  exit /b 1
)
if /i "%MODE%"=="copy" if not exist "paket\copy\SolidWorks.Interop.sldworks.dll" (
  rem Interop DLL'leri pakette yok (Dassault'nun dosyalari dagitilmaz): SOLIDWORKS kurulumundan kopyala
  powershell -NoProfile -ExecutionPolicy Bypass -Command "$d=$null; foreach($k in (Get-ChildItem 'HKLM:\SOFTWARE\SolidWorks' -ErrorAction SilentlyContinue | Where-Object { $_.PSChildName -like 'SOLIDWORKS 20*' } | Sort-Object PSChildName -Descending)){ $f=(Get-ItemProperty -LiteralPath ($k.PSPath+'\Setup') -ErrorAction SilentlyContinue).'SolidWorks Folder'; if($f -and (Test-Path (Join-Path $f 'api\redist\SolidWorks.Interop.sldworks.dll'))){ $d=$f; break } }; if(-not $d){ $d='C:\Program Files\SOLIDWORKS Corp\SOLIDWORKS' }; $r=Join-Path $d 'api\redist'; foreach($n in 'sldworks','swconst','swpublished'){ Copy-Item -LiteralPath (Join-Path $r ('SolidWorks.Interop.'+$n+'.dll')) -Destination 'paket\copy\' -ErrorAction Stop }; Write-Host ('Interop DLL kaynagi: '+$r)"
  if not exist "paket\copy\SolidWorks.Interop.sldworks.dll" (
    echo SOLIDWORKS api\redist klasorunde interop DLL'leri bulunamadi.
    echo Bu uc dosyayi paket\copy klasorune elle kopyalayin:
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
  echo Kayit basarisiz. Yukaridaki hatanin ekran goruntusunu gonderin.
  pause
  exit /b 1
)
echo.
echo Tamam: %MODE% kuruldu. SOLIDWORKS'u acin; TEZGAH sekmesi gorunmeli.
echo Gorunmezse: Araclar, Eklentiler listesinde TEZGAH isaretli mi bakin.
pause
