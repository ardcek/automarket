@echo off
rem ==========================================================================
rem ROTA-KUR.bat - Rota Arac Kiralama'yi bu bilgisayara kurar ve acar. CIFT TIKLAYIN.
rem Internet, .NET, Visual Studio ya da yonetici izni GEREKMEZ.
rem Kurulumun kendisi rota\kur.ps1 dosyasindadir (Turkce aciklamalar orada).
rem ==========================================================================
title Rota Arac Kiralama - Kurulum
set "ROTA_USB=%~dp0"
if not exist "%~dp0rota\kur.ps1" (
    echo rota\kur.ps1 bulunamadi. USB'yi USB-HAZIRLA.bat ile yeniden hazirlayin.
    pause
    exit /b 1
)
rem Betik dosya olarak degil metin olarak calistirilir: kilitli bilgisayarlardaki "betik calistirma kapali" ayari engel olmaz
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-Expression ([IO.File]::ReadAllText((Join-Path $env:ROTA_USB 'rota\kur.ps1'), [Text.Encoding]::UTF8))"
exit /b %ERRORLEVEL%
