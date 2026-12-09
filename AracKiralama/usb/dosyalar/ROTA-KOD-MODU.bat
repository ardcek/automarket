@echo off
rem ==========================================================================
rem ROTA-KOD-MODU.bat - Rota'yi KAYNAK KODDAN acar: Yapay Zeka Asistani'nin "Kod modu" sadece boyle calisir
rem (kod degisince proje yeniden derlenir). Normal kullanim icin masaustundeki kisayol (ROTA.bat) yeter.
rem Ilk acilista proje derlenir (1-2 dakika). Ayni veritabanini kullanir (veri\).
rem Once acik olan normal Rota penceresini kapatin.
rem ==========================================================================
setlocal
set "KOK=%~dp0"
if not exist "%KOK%yapay-zeka\araclar\dotnet\dotnet.exe" (
    echo Kod modu araclari kurulu degil. USB'deki ROTA-KUR.bat'i yeniden calistirin.
    pause
    exit /b 1
)
set "DATA_DIR=%KOK%veri"
set "YapayZeka__Klasor=%KOK%yapay-zeka"
set "ConnectionStrings__PostgreSql= "
set "ROTA_YEREL=1"
call "%KOK%kaynak\AracKiralama\yapay-zeka\BASLAT.bat"
endlocal
