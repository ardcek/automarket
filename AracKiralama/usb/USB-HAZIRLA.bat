@echo off
rem ==========================================================================
rem USB-HAZIRLA.bat - Rota'nin tek tikla kurulan USB paketini hazirlar (gelistirici bilgisayarinda, bir kez).
rem   USB-HAZIRLA.bat                     takili USB'yi sorar
rem   USB-HAZIRLA.bat -Hedef E:\          dogrudan E:\ surucusune
rem   USB-HAZIRLA.bat -SadeceKucuk        sadece kucuk model (FAT32 USB'ye de sigar)
rem Ayrintilar: USB-HAZIRLA.ps1
rem ==========================================================================
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0USB-HAZIRLA.ps1" %*
pause
