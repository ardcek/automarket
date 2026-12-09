# ============================================================================
# rota.ps1 — Rota Araç Kiralama'yı açar (ROTA.bat / masaüstü kısayolu çalıştırır).
#   • Hazır derlenmiş uygulama çalışır: derleme yok, .NET kurulumu gerekmez (uygulama .NET'i içinde taşır)
#   • Boş bir port bulur (5046 doluysa 5047…), tarayıcıyı site hazır olunca açar
#   • Veritabanı: <kurulum>\veri\arackiralama.db (güncellemede korunur). Canlı siteye (Neon) ASLA bağlanmaz.
#   • Yapay zekâ: <kurulum>\yapay-zeka (motor + modeller); her diskteki \YerelAsistan da taranır
#   • Zaten açıksa yeniden açmaz, sadece tarayıcıyı açar
# Kapatmak: bu pencereyi kapatın (yapay zekâ motoru da kendiliğinden kapanır).
# ============================================================================
$ErrorActionPreference = "Stop"
try { $Host.UI.RawUI.WindowTitle = "Rota Araç Kiralama - açık (kapatmak için bu pencereyi kapatın)" } catch { }
$kok = $env:ROTA_KOK.TrimEnd("\")
$uygulama = Join-Path $kok "uygulama"
$exe = Join-Path $uygulama "AracKiralama.Web.exe"
$kayitlar = Join-Path $kok "kayitlar"
$portDosyasi = Join-Path $kayitlar "port.txt"
New-Item -ItemType Directory -Force -Path $kayitlar, (Join-Path $kok "veri") | Out-Null

if (-not (Test-Path $exe)) {
    Write-Host "Program dosyaları bulunamadı: $exe" -ForegroundColor Red
    Write-Host "USB'deki ROTA-KUR.bat ile yeniden kurun."
    Read-Host "Kapatmak için Enter" | Out-Null
    exit 1
}

function Bos([int]$port) {
    # "localhost" hem 127.0.0.1 hem ::1 demektir; ikisi de boş olmalı (IPv6 yoksa sadece IPv4)
    try { $d = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::Loopback, $port); $d.Start(); $d.Stop() } catch { return $false }
    try { $d = New-Object Net.Sockets.TcpListener ([Net.IPAddress]::IPv6Loopback, $port); $d.Start(); $d.Stop() }
    catch [Net.Sockets.SocketException] { if ($_.Exception.SocketErrorCode -eq "AddressAlreadyInUse") { return $false } }
    catch { }
    return $true
}
function Saglikli([int]$port) {
    try { return (Invoke-WebRequest -UseBasicParsing -TimeoutSec 2 "http://localhost:$port/health").StatusCode -eq 200 } catch { return $false }
}

# ---- Zaten açık mı? Öyleyse sadece tarayıcıyı aç ----
$acik = @(Get-Process -Name "AracKiralama.Web" -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe })
if ($acik.Count -gt 0 -and (Test-Path $portDosyasi)) {
    $eskiPort = [int](Get-Content $portDosyasi -Raw).Trim()
    if (Saglikli $eskiPort) {
        Write-Host "Rota zaten açık: http://localhost:$eskiPort/ (tarayıcıda açılıyor)"
        if (-not $env:ROTA_TARAYICI_ACMA) { Start-Process "http://localhost:$eskiPort/" }
        exit 0
    }
}

# ---- Boş portlar: site 5046'dan, yapay zekâ motoru 8089'dan başlayarak ----
$port = 5046..5099 | Where-Object { Bos $_ } | Select-Object -First 1
$yzPort = 8089..8199 | Where-Object { Bos $_ } | Select-Object -First 1
if (-not $port) { $port = 5046 }
if (-not $yzPort) { $yzPort = 8089 }
Set-Content -Path $portDosyasi -Value $port

# ---- Ortam: yerel, örnek verilerle; canlı veritabanına bağlanmaz ----
$env:ASPNETCORE_ENVIRONMENT = "Development"
$env:ASPNETCORE_URLS = "http://localhost:$port"
$env:DATA_DIR = Join-Path $kok "veri"
$env:YapayZeka__Klasor = Join-Path $kok "yapay-zeka"
$env:YapayZeka__Port = "$yzPort"
$env:ConnectionStrings__PostgreSql = " "          # boşluk = "yok" (Neon'a hiç bağlanma)
$env:ROTA_YEREL = "1"                              # USB kurulumu: giriş sayfasında örnek hesaplar, ayrı çerez adları
$env:DOTNET_CLI_TELEMETRY_OPTOUT = "1"
$env:DOTNET_NOLOGO = "1"

# Tarayıcıyı site cevap verince aç (arka planda; en çok 2 dakika bekler)
$adres = "http://localhost:$port/"
$bekleyici = "for (`$i = 0; `$i -lt 240; `$i++) { try { `$null = Invoke-WebRequest -UseBasicParsing -TimeoutSec 2 '${adres}health'; break } catch { Start-Sleep -Milliseconds 500 } }; Start-Process '$adres'"
if (-not $env:ROTA_TARAYICI_ACMA) { Start-Process powershell -WindowStyle Hidden -ArgumentList @("-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", $bekleyici) }

Write-Host ""
Write-Host "  ROTA ARAÇ KİRALAMA" -ForegroundColor Blue
Write-Host "  Site:   $adres" -ForegroundColor Green
Write-Host "  Panel:  ${adres}Yonetim   (admin@rota.com / Rota123!)"
Write-Host "  Kapatmak için bu pencereyi kapatın. Tarayıcı kendiliğinden açılır." -ForegroundColor DarkGray
if (Test-Path (Join-Path $kok "surum.txt")) { Write-Host ("  " + (Get-Content (Join-Path $kok "surum.txt") -Raw -Encoding UTF8).Trim()) -ForegroundColor DarkGray }
Write-Host ""

Set-Location $uygulama   # uygulama wwwroot ve appsettings.json'u bulunduğu klasörde arar
& $exe
$kod = $LASTEXITCODE
if ($kod -ne 0) {
    Write-Host ""
    Write-Host "Rota beklenmedik şekilde kapandı (kod $kod). Yukarıdaki kırmızı satırları okuyun." -ForegroundColor Red
    Write-Host "Yeniden denemek için masaüstündeki 'Rota Araç Kiralama' simgesine çift tıklayın; sorun sürerse USB'den ROTA-KUR.bat ile yeniden kurun."
    Read-Host "Kapatmak için Enter" | Out-Null
}
exit $kod
