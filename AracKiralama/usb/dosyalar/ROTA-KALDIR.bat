@echo off
rem ==========================================================================
rem ROTA-KALDIR.bat - Rota'yi bu bilgisayardan kaldirir: klasor, veritabani ve kisayollar silinir.
rem ==========================================================================
setlocal
set "KOK=%~dp0"
set "KOK=%KOK:~0,-1%"
echo.
echo Rota bu bilgisayardan KALDIRILACAK:
echo   %KOK%  (program, yapay zeka modelleri, veritabani)
echo   Masaustu ve Baslat menusundeki "Rota Arac Kiralama" kisayolu
echo.
choice /c EH /m "Emin misiniz? (E = evet, H = hayir)"
if errorlevel 2 exit /b 0
set "ROTA_KOK=%KOK%"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Get-Process AracKiralama.Web, llama-server -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($env:ROTA_KOK, [StringComparison]::OrdinalIgnoreCase) } | Stop-Process -Force; foreach ($y in @([Environment]::GetFolderPath('Desktop'), [Environment]::GetFolderPath('Programs'))) { Remove-Item -LiteralPath (Join-Path $y 'Rota Arac Kiralama.lnk'), (Join-Path $y ([string][char]0x52 + 'ota Ara' + [char]0xE7 + ' Kiralama.lnk')) -ErrorAction SilentlyContinue }"
rem Bu dosya da klasorun icinde: silme isi pencere kapandiktan sonra ayri bir islemde yapilir
start "" /min cmd /c "timeout /t 2 /nobreak >nul & rd /s /q "%KOK%""
echo Rota kaldirildi.
endlocal
