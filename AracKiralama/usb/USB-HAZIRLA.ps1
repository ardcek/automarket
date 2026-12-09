# ============================================================================
# USB-HAZIRLA.ps1 — Rota'nın tek tıkla kurulan USB paketini hazırlar (bir kez, geliştirici bilgisayarında).
#
#   USB-HAZIRLA.bat                 → hedef olarak takılı USB'yi sorar
#   USB-HAZIRLA.bat -Hedef E:\      → doğrudan E:\ sürücüsüne
#   USB-HAZIRLA.bat -Hedef C:\RotaUSB   → önce bir klasöre (sonra içini USB'ye kopyalayın)
#   -SadeceKucuk                    → sadece küçük model (4B): paket ~4 GB, FAT32 USB'ye de sığar
#
# USB'de oluşan düzen:
#   ROTA-KUR.bat          ← laboratuvarda çift tıklanacak TEK dosya
#   OKU-BENI.txt
#   rota\kur.ps1          ← kurulumun kendisi (ROTA-KUR.bat çalıştırır)
#   rota\program.tar      ← hazır derlenmiş uygulama (.NET içinde), kaynak kod, yapay zekâ motoru, başlatıcılar
#   rota\araclar.tar      ← sadece "kod modu" için: taşınabilir .NET SDK + NuGet paketleri
#   rota\modeller\*.gguf  ← yapay zekâ modelleri (kurulumda bilgisayara göre seçilir)
#
# Neden böyle: laboratuvar bilgisayarında DERLEME YAPILMAZ (eski kurulumda "Derleme başarısız" buradan çıkıyordu),
# .NET kurmak gerekmez (uygulama .NET'i içinde taşır), zip açmak gerekmez (tar tek parça okunur, hızlıdır).
# Yapay zekâ motorunun ihtiyaç duyduğu Visual C++ dosyaları da motorun yanına konur (bilgisayarda yüklü olmasa da açılır).
#
# Gerekenler (bu bilgisayarda): .NET 10 SDK, git, yapay zekâ dosyaları (varsayılan %USERPROFILE%\rota-yapay-zeka:
# motor\cpu, motor\vulkan, modeller\*.gguf, araclar\dotnet). Hepsi yapay-zeka\HAZIRLA.ps1 ile bir kez indirilmişti.
# ============================================================================
param(
    [string]$Hedef,
    [string]$YapayZeka = (Join-Path $env:USERPROFILE "rota-yapay-zeka"),
    [switch]$SadeceKucuk
)
$ErrorActionPreference = "Stop"
$Host.UI.RawUI.WindowTitle = "Rota - USB hazırlama"
$kok = Split-Path -Parent $PSScriptRoot                         # AracKiralama
$repo = Split-Path -Parent $kok                                 # automarket
$web = Join-Path $kok "src\AracKiralama.Web"
$dosyalar = Join-Path $PSScriptRoot "dosyalar"
$gecici = Join-Path $env:TEMP "rota-usb-hazirlama"

# Windows'un kendi tar'ı (bsdtar): başka bir tar (Git Bash'inki gibi) "C:" yolunu uzak sunucu sanıyor
$tar = Join-Path $env:WINDIR "System32\tar.exe"

function Adim($yazi) { Write-Host ""; Write-Host "==> $yazi" -ForegroundColor Cyan }
function Dur($yazi) { Write-Host ""; Write-Host "HATA: $yazi" -ForegroundColor Red; exit 1 }

# ---- 0) Hedef ----
if (-not $Hedef) {
    $usbler = @(Get-CimInstance Win32_LogicalDisk -Filter "DriveType=2" | Where-Object { $_.Size })
    if ($usbler.Count -eq 0) { Dur "Takılı USB bulunamadı. USB'yi takın ya da -Hedef C:\RotaUSB gibi bir klasör verin." }
    Write-Host "Takılı USB'ler:"
    for ($i = 0; $i -lt $usbler.Count; $i++) {
        $u = $usbler[$i]
        Write-Host ("  {0}) {1}  {2}  {3:N1} GB boş / {4:N1} GB  ({5})" -f ($i + 1), $u.DeviceID, $u.VolumeName, ($u.FreeSpace / 1GB), ($u.Size / 1GB), $u.FileSystem)
    }
    $secim = if ($usbler.Count -eq 1) { "1" } else { Read-Host "Hangisi? (1-$($usbler.Count))" }
    $Hedef = $usbler[[int]$secim - 1].DeviceID + "\"
    if ((Read-Host "Paket $Hedef sürücüsüne yazılacak (oradaki eski Rota paketinin üzerine). Devam? (E/H)") -notmatch "^[EeYy]") { exit 0 }
}
New-Item -ItemType Directory -Force -Path $Hedef | Out-Null
$Hedef = (Resolve-Path $Hedef).Path

# Dosya sistemi: FAT32 4 GB'tan büyük dosyayı almaz (9B modeli 5,6 GB)
$surucu = Get-CimInstance Win32_LogicalDisk -Filter "DeviceID='$((Split-Path -Qualifier $Hedef))'"
if ($surucu.FileSystem -eq "FAT32" -and -not $SadeceKucuk) {
    Dur "$($surucu.DeviceID) FAT32 biçiminde; 4 GB'tan büyük model dosyasını alamaz. USB'yi exFAT ya da NTFS biçimlendirin (Bu Bilgisayar → sağ tık → Biçimlendir) ya da -SadeceKucuk kullanın."
}

# ---- 1) Yapay zekâ dosyaları var mı? ----
Adim "Yapay zekâ dosyaları: $YapayZeka"
$modeller = @(Get-ChildItem (Join-Path $YapayZeka "modeller") -Filter *.gguf -ErrorAction SilentlyContinue | Where-Object { $_.Name -notlike "mmproj*" } | Sort-Object Length)
if ($SadeceKucuk) { $modeller = @($modeller | Select-Object -First 1) }
foreach ($gerekli in @("motor\cpu\llama-server.exe", "motor\vulkan\llama-server.exe", "araclar\dotnet\dotnet.exe")) {
    if (-not (Test-Path (Join-Path $YapayZeka $gerekli))) { Dur "$gerekli bulunamadı. Önce yapay-zeka\HAZIRLA.bat çalıştırılmalı (internetle, bir kez)." }
}
if ($modeller.Count -eq 0) { Dur "modeller klasöründe .gguf yok." }
$modeller | ForEach-Object { Write-Host ("   {0}  {1:N1} GB" -f $_.Name, ($_.Length / 1GB)) }
$gereken = ($modeller | Measure-Object Length -Sum).Sum + 2.5GB
if ($surucu.FreeSpace + (Get-ChildItem (Join-Path $Hedef "rota") -Recurse -File -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum -lt $gereken) {
    Dur ("Hedefte yer yetmiyor: {0:N1} GB gerekiyor." -f ($gereken / 1GB))
}

# ---- 2) Uygulamayı hazır derle (.NET içinde, laboratuvarda derleme yok) ----
Remove-Item -Recurse -Force $gecici -ErrorAction SilentlyContinue
$sahne = Join-Path $gecici "sahne"
New-Item -ItemType Directory -Force -Path $sahne | Out-Null
Adim "Uygulama derleniyor (self-contained, ReadyToRun) — 1-2 dakika"
& dotnet publish $web -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o (Join-Path $sahne "uygulama") -nologo -v:q
if ($LASTEXITCODE -ne 0) { Dur "dotnet publish başarısız." }
# Yerel çalıştırmada gereksiz / kafa karıştıran dosyalar
Remove-Item -Force (Join-Path $sahne "uygulama\appsettings.Production.json") -ErrorAction SilentlyContinue

# ---- 3) Kaynak kod (Visual Studio / VS Code ile açmak ve kod modu için) ----
Adim "Kaynak kod kopyalanıyor (git'teki dosyalar + henüz eklenmemiş yeni dosyalar)"
Push-Location $repo
[Console]::OutputEncoding = [Text.Encoding]::UTF8   # Türkçe harfli dosya adları bozulmasın
$liste = & git -c core.quotepath=false ls-files -co --exclude-standard -- AracKiralama
Pop-Location
if (-not $liste) { Dur "git ls-files boş döndü." }
$kaynak = Join-Path $sahne "kaynak"
foreach ($goreli in $liste) {
    $goreli = $goreli -replace "/", "\"
    if ($goreli -like "AracKiralama\usb\*") { continue }   # USB betikleri kurulan bilgisayarda gereksiz
    if (-not (Test-Path -LiteralPath (Join-Path $repo $goreli))) { continue }   # git'te kayıtlı ama klasörden silinmiş dosya
    $hedefDosya = Join-Path $kaynak $goreli
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $hedefDosya) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repo $goreli) -Destination $hedefDosya -Force
}
Write-Host "   $($liste.Count) dosya"

# ---- 4) Yapay zekâ motoru + Visual C++ dosyaları ----
Adim "Yapay zekâ motoru (işlemci + ekran kartı/Vulkan) ve Visual C++ dosyaları"
foreach ($m in @("cpu", "vulkan")) {
    $hedefMotor = Join-Path $sahne "yapay-zeka\motor\$m"
    New-Item -ItemType Directory -Force -Path $hedefMotor | Out-Null
    Copy-Item -Path (Join-Path $YapayZeka "motor\$m\*") -Destination $hedefMotor -Recurse -Force
    # llama-server Visual C++ 2015-2022 çalışma dosyalarını ister; bilgisayarda yoksa motor hiç açılmaz.
    # Uygulamanın yanına konan kopyalar (app-local) Microsoft'un izin verdiği dağıtım yoludur.
    foreach ($dll in @("vcruntime140.dll", "vcruntime140_1.dll", "msvcp140.dll", "msvcp140_1.dll", "msvcp140_2.dll", "concrt140.dll")) {
        $sys = Join-Path $env:WINDIR "System32\$dll"
        if (Test-Path $sys) { Copy-Item $sys $hedefMotor -Force }
    }
}
Copy-Item (Join-Path $YapayZeka "motor\surum.txt") (Join-Path $sahne "yapay-zeka\motor") -ErrorAction SilentlyContinue

# ---- 5) Başlatıcılar ve okuma dosyası ----
foreach ($d in @("ROTA.bat", "rota.ps1", "ROTA-KOD-MODU.bat", "ROTA-KALDIR.bat", "OKU-BENI.txt")) { Copy-Item (Join-Path $dosyalar $d) $sahne -Force }
Push-Location $repo
$commit = (& git rev-parse --short HEAD) + $(if (& git status --porcelain -- AracKiralama) { " (+ kaydedilmemiş değişiklikler)" } else { "" })
Pop-Location
$surum = "Rota Araç Kiralama · paket $(Get-Date -Format 'yyyy-MM-dd HH:mm') · kod $commit"
Set-Content -Path (Join-Path $sahne "surum.txt") -Value $surum -Encoding UTF8

# ---- 6) USB'ye yaz ----
$rota = Join-Path $Hedef "rota"
New-Item -ItemType Directory -Force -Path (Join-Path $rota "modeller") | Out-Null
Adim "program.tar yazılıyor"
Remove-Item -Force (Join-Path $rota "program.tar") -ErrorAction SilentlyContinue
& $tar -cf (Join-Path $rota "program.tar") -C $sahne .
if ($LASTEXITCODE -ne 0) { Dur "program.tar oluşturulamadı." }

Adim "araclar.tar (kod modu için .NET SDK + NuGet paketleri) yazılıyor"
# NuGet paketleri: projenin şu anki paketleriyle tazelenir (yeni eklenen paket eksik kalmasın)
$nuget = Join-Path $gecici "araclar\nuget"
New-Item -ItemType Directory -Force -Path $nuget | Out-Null
Copy-Item -Path (Join-Path $YapayZeka "araclar\nuget\*") -Destination $nuget -Recurse -Force -ErrorAction SilentlyContinue
& dotnet restore (Join-Path $web "AracKiralama.Web.csproj") --packages $nuget -v:q
if ($LASTEXITCODE -ne 0) { Dur "NuGet paketleri toplanamadı (dotnet restore)." }
$araclarSurum = "sdk $(& (Join-Path $YapayZeka 'araclar\dotnet\dotnet.exe') --version) · $(Get-Date -Format 'yyyy-MM-dd')"
Set-Content -Path (Join-Path $gecici "araclar\surum.txt") -Value $araclarSurum -Encoding UTF8
Set-Content -Path (Join-Path $rota "araclar-surum.txt") -Value $araclarSurum -Encoding UTF8   # kurulum bunu okuyup "zaten kurulu mu" diye bakar
$araclarTar = Join-Path $rota "araclar.tar"
Remove-Item -Force $araclarTar -ErrorAction SilentlyContinue
# İki ayrı kökten tek tar: önce SDK (yapay-zeka kitinden), sonra tazelenmiş NuGet ve sürüm dosyası
& $tar -cf $araclarTar -C $YapayZeka "araclar/dotnet" -C $gecici "araclar/nuget" "araclar/surum.txt"
if ($LASTEXITCODE -ne 0) { Dur "araclar.tar oluşturulamadı." }

Adim "Modeller kopyalanıyor (aynısı varsa atlanır)"
foreach ($m in $modeller) {
    $hedefModel = Join-Path $rota "modeller\$($m.Name)"
    if ((Test-Path $hedefModel) -and (Get-Item $hedefModel).Length -eq $m.Length) { Write-Host "   $($m.Name): zaten var"; continue }
    Write-Host ("   {0} ({1:N1} GB)…" -f $m.Name, ($m.Length / 1GB))
    & robocopy (Split-Path $m.FullName) (Join-Path $rota "modeller") $m.Name /J /NJH /NJS /NDL /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { Dur "$($m.Name) kopyalanamadı." }
}
# Pakette olmayan eski modelleri sil (örn. -SadeceKucuk ile yeniden hazırlandıysa)
Get-ChildItem (Join-Path $rota "modeller") -Filter *.gguf | Where-Object { $modeller.Name -notcontains $_.Name } | Remove-Item -Force

Copy-Item (Join-Path $dosyalar "kur.ps1") $rota -Force
Copy-Item (Join-Path $dosyalar "ROTA-KUR.bat") $Hedef -Force
Copy-Item (Join-Path $dosyalar "OKU-BENI.txt") $Hedef -Force
Set-Content -Path (Join-Path $rota "surum.txt") -Value $surum -Encoding UTF8

# Eski kurulum dosyaları (KUR.bat / zip'li paket) karışıklık çıkarmasın diye haber ver
$eskiler = @("KUR.bat", "TESHIS.bat", "KURULUM-OKU.txt", "automarket.zip") + @(Get-ChildItem $Hedef -Filter "Rota-*.zip" -ErrorAction SilentlyContinue | ForEach-Object Name) |
    Where-Object { Test-Path (Join-Path $Hedef $_) }
Remove-Item -Recurse -Force $gecici -ErrorAction SilentlyContinue

Adim "HAZIR: $Hedef"
Get-ChildItem $rota -Recurse -File | ForEach-Object { Write-Host ("   {0,-45} {1,8:N2} GB" -f $_.FullName.Substring($Hedef.Length), ($_.Length / 1GB)) }
Write-Host ""
Write-Host "Laboratuvarda: USB'yi takın → ROTA-KUR.bat'a çift tıklayın. Başka bir şey gerekmez." -ForegroundColor Green
if ($eskiler) { Write-Host "Not: USB'de eski kurulumdan kalan dosyalar var ($($eskiler -join ', ')). Artık gerekmiyorlar; silebilirsiniz." -ForegroundColor Yellow }
