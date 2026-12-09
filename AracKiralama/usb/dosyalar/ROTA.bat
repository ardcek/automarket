@echo off
rem ==========================================================================
rem ROTA.bat - Rota Arac Kiralama'yi acar (masaustundeki kisayol bunu calistirir).
rem Kapatmak: bu pencereyi kapatin. Ayrintilar: rota.ps1
rem ==========================================================================
title Rota Arac Kiralama
set "ROTA_KOK=%~dp0"
powershell -NoProfile -ExecutionPolicy Bypass -Command "Invoke-Expression ([IO.File]::ReadAllText((Join-Path $env:ROTA_KOK 'rota.ps1'), [Text.Encoding]::UTF8))"
exit /b %ERRORLEVEL%
