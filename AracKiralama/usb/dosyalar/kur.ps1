# ============================================================================
# kur.ps1 — Rota Araç Kiralama'yı USB'den bu bilgisayara kurar. USB'deki ROTA-KUR.bat çalıştırır.
# İnternet, .NET, Visual Studio, yönetici izni GEREKMEZ.
#
#   1) Program dosyalarını C:\Rota'ya açar (C:\ yazılamıyorsa %LOCALAPPDATA%\Rota) — ~15 sn
#   2) Masaüstüne ve Başlat menüsüne "Rota Araç Kiralama" kısayolu koyar
#   3) Siteyi HEMEN açar (tarayıcı kendiliğinden açılır)
#   4) Bu sırada yapay zekâ modellerini kopyalar (bilgisayarın belleğine göre seçilir); bitince asistan kendiliğinden çalışır
#   5) Kod modu araçlarını (.NET SDK) açar
# Tekrar çalıştırılırsa: program güncellenir, veritabanı (veri\) korunur, aynı modeller yeniden kopyalanmaz.
# Sorun çıkarsa USB'ye rota-teshis-<bilgisayar>.txt yazılır.
# ============================================================================
$ErrorActionPreference = "Stop"
$ProgressPreference = "SilentlyContinue"   # tar / Expand gibi işlemlerde PowerShell'in kendi ilerleme çubuğu yavaşlatmasın
try { $Host.UI.RawUI.WindowTitle = "Rota Araç Kiralama - Kurulum" } catch { }
$USB = $env:ROTA_USB.TrimEnd("\")
$paket = Join-Path $USB "rota"
$kayit = New-Object System.Collections.Generic.List[string]

function Yaz($yazi, $renk = "Gray") { Write-Host $yazi -ForegroundColor $renk; $kayit.Add($yazi) }
function Adim($yazi) { Write-Host ""; Yaz "==> $yazi" "Cyan" }

function Teshis($hata) {
    # Sorun olunca ne olduğunu USB'ye (yazılamıyorsa masaüstüne) yazar: ekipten biri bakabilsin
    $bilgi = @(
        "Rota kurulum teşhisi · $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss') · $env:COMPUTERNAME",
        "HATA: $hata",
        "Windows: $([Environment]::OSVersion.VersionString) · 64 bit: $([Environment]::Is64BitOperatingSystem)",
        "RAM: $([math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB, 1)) GB",
        "Diskler: " + ((Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' | ForEach-Object { "$($_.DeviceID) $([math]::Round($_.FreeSpace / 1GB, 1)) GB boş" }) -join ", "),
        "Ekran kartları: " + ((Get-CimInstance Win32_VideoController | ForEach-Object Name) -join ", "),
        "USB: $USB", "",
        "--- Kurulum çıktısı ---") + $kayit
    foreach ($yer in @($USB, [Environment]::GetFolderPath("Desktop"))) {
        try { $dosya = Join-Path $yer "rota-teshis-$env:COMPUTERNAME.txt"; Set-Content -Path $dosya -Value $bilgi -Encoding UTF8; return $dosya } catch { }
    }
}

try {
    Write-Host ""
    Write-Host "  ╔══════════════════════════════════════════╗" -ForegroundColor Blue
    Write-Host "  ║        ROTA ARAÇ KİRALAMA · KURULUM      ║" -ForegroundColor Blue
    Write-Host "  ╚══════════════════════════════════════════╝" -ForegroundColor Blue
    if (Test-Path (Join-Path $paket "surum.txt")) { Yaz ("  " + (Get-Content (Join-Path $paket "surum.txt") -Raw -Encoding UTF8).Trim()) "DarkGray" }

    # ---- 0) Ön kontroller ----
    # Windows'un kendi tar'ı (Windows 10 1803 ve sonrasında hazır gelir); başka bir tar "C:" yolunu uzak sunucu sanabiliyor
    $tar = Join-Path $env:WINDIR "System32\tar.exe"
    if (-not (Test-Path $tar)) { throw "Windows'un tar.exe'si yok (Windows 10 çok eski). Windows güncellemesi gerekiyor." }
    if (-not [Environment]::Is64BitOperatingSystem) { throw "Bu bilgisayar 32 bit Windows. Rota 64 bit Windows 10 / 11 ister." }
    if ([Environment]::OSVersion.Version.Major -lt 10) { throw "Windows 10 ya da 11 gerekiyor." }
    foreach ($d in @("program.tar")) { if (-not (Test-Path (Join-Path $paket $d))) { throw "USB'de rota\$d yok. USB'yi USB-HAZIRLA.bat ile yeniden hazırlayın." } }
    $ramGb = [math]::Round((Get-CimInstance Win32_ComputerSystem).TotalPhysicalMemory / 1GB, 1)

    # ---- 1) Nereye? C:\Rota (bütün kullanıcılar aynı kurulumu kullanır, profil şişmez); olmazsa kullanıcının yerel klasörü ----
    $hedef = $env:ROTA_HEDEF
    if (-not $hedef) {
        foreach ($aday in @("C:\Rota", (Join-Path $env:LOCALAPPDATA "Rota"))) {
            try {
                New-Item -ItemType Directory -Force -Path $aday | Out-Null
                $deneme = Join-Path $aday ".yazma-denemesi"
                Set-Content -Path $deneme -Value "x"; Remove-Item $deneme -Force
                $hedef = $aday; break
            } catch { }
        }
    }
    if (-not $hedef) { throw "C:\Rota'ya da kullanıcı klasörüne de yazılamadı (bilgisayar kilitli olabilir)." }
    New-Item -ItemType Directory -Force -Path $hedef | Out-Null
    Adim "Kurulum yeri: $hedef   ·   Bellek: $ramGb GB"

    # ---- 2) Hangi modeller? Her durumda küçük model (önce o: 2,6 GB, çabuk biter, ekran kartı olmayan bilgisayarın modeli),
    #         bellek 14 GB ve üzeriyse orta model (9B), 30 GB ve üzeriyse en büyük model (35B, 22 GB) de.
    #         35B'yi uygulama zaten sadece 32 GB RAM + 8 GB ekran kartında seçer: daha küçük bilgisayara 22 GB boşuna yazılmasın.
    #         Bilgisayarın bir diskinde \YerelAsistan\modeller içinde aynı model varsa kopyalanmaz (uygulama orayı kendisi tarar).
    $usbModeller = @(Get-ChildItem (Join-Path $paket "modeller") -Filter *.gguf -ErrorAction SilentlyContinue | Sort-Object Length -Descending)
    $yerelAsistan = @(Get-CimInstance Win32_LogicalDisk -Filter 'DriveType=3' -ErrorAction SilentlyContinue | ForEach-Object { Join-Path ($_.DeviceID + "\") "YerelAsistan\modeller" })
    $secilen = @($usbModeller | Where-Object { $_.Length -lt 4GB -or ($ramGb -ge 14 -and $_.Length -lt 12GB) -or $ramGb -ge 30 } | Where-Object {
        $ad = $_.Name; $boy = $_.Length
        $var = $yerelAsistan | Where-Object { (Test-Path (Join-Path $_ $ad)) -and (Get-Item (Join-Path $_ $ad)).Length -eq $boy } | Select-Object -First 1
        if ($var) { Yaz "  $ad bu bilgisayarda zaten var ($var), kopyalanmayacak." "Green"; $false } else { $true } })
    $disk = Get-PSDrive -Name $hedef.Substring(0, 1)
    $mevcut = @{}
    Get-ChildItem (Join-Path $hedef "yapay-zeka\modeller") -Filter *.gguf -ErrorAction SilentlyContinue | ForEach-Object { $mevcut[$_.Name] = $_.Length }
    $yer = $disk.Free - 1.5GB   # program, araçlar ve veritabanı için pay
    $sigan = @()
    foreach ($m in ($secilen | Sort-Object Length)) {   # önce küçük model yere sığsın
        $gerek = if ($mevcut[$m.Name] -eq $m.Length) { 0 } else { $m.Length }
        if ($gerek -le $yer) { $sigan += $m; $yer -= $gerek } else { Yaz ("  ! {0} için diskte yer yok ({1:N1} GB gerekli), atlanıyor." -f $m.Name, ($m.Length / 1GB)) "Yellow" }
    }
    $secilen = @($sigan | Sort-Object Length)
    if ($usbModeller.Count -gt 0 -and $secilen.Count -eq 0) { Yaz "  ! Diskte yapay zekâ modeli için yer yok: site çalışır, asistan çalışmaz." "Yellow" }

    # ---- 3) Açık bir Rota varsa kapat (dosyaları değiştirebilmek için; sadece bu klasörden çalışanlar) ----
    $acik = @(Get-Process -Name "AracKiralama.Web", "llama-server" -ErrorAction SilentlyContinue | Where-Object { $_.Path -and $_.Path.StartsWith($hedef, [StringComparison]::OrdinalIgnoreCase) })
    if ($acik.Count -gt 0) { Yaz "  Açık olan Rota kapatılıyor (güncellemek için)…"; $acik | Stop-Process -Force; Start-Sleep -Seconds 2 }

    # ---- 4) Program dosyaları ----
    Adim "Program dosyaları açılıyor…"
    $sayac = [Diagnostics.Stopwatch]::StartNew()
    foreach ($eski in @("uygulama", "kaynak", "yapay-zeka\motor")) { Remove-Item -Recurse -Force (Join-Path $hedef $eski) -ErrorAction SilentlyContinue }
    & $tar -xf (Join-Path $paket "program.tar") -C $hedef
    if ($LASTEXITCODE -ne 0 -or -not (Test-Path (Join-Path $hedef "uygulama\AracKiralama.Web.exe"))) { throw "Program dosyaları açılamadı (tar çıkış kodu $LASTEXITCODE). Diskte yer var mı?" }
    New-Item -ItemType Directory -Force -Path (Join-Path $hedef "veri"), (Join-Path $hedef "yapay-zeka\modeller") | Out-Null
    Yaz ("  Tamam ({0:N0} sn)" -f $sayac.Elapsed.TotalSeconds) "Green"

    # ---- 5) Kısayollar ----
    $kabuk = New-Object -ComObject WScript.Shell
    $kisayolYerleri = @(if ($env:ROTA_KISAYOL) { $env:ROTA_KISAYOL } else { [Environment]::GetFolderPath("Desktop"); [Environment]::GetFolderPath("Programs") })
    foreach ($yer in $kisayolYerleri) {
        try {
            $k = $kabuk.CreateShortcut((Join-Path $yer "Rota Araç Kiralama.lnk"))
            $k.TargetPath = Join-Path $hedef "ROTA.bat"
            $k.WorkingDirectory = $hedef
            $k.IconLocation = (Join-Path $hedef "uygulama\wwwroot\favicon.ico") + ",0"
            $k.WindowStyle = 7   # küçültülmüş pencere
            $k.Description = "Rota Araç Kiralama sitesini ve yapay zekâ asistanını açar"
            $k.Save()
        } catch { Yaz "  ! Kısayol oluşturulamadı: $yer" "Yellow" }
    }
    Yaz "  Masaüstüne 'Rota Araç Kiralama' kısayolu kondu." "Green"

    # ---- 6) Siteyi hemen aç (modeller kopyalanırken site kullanılabilir) ----
    if (-not $env:ROTA_BASLATMA) {
        Adim "Site açılıyor (tarayıcı birkaç saniye içinde açılır)…"
        Start-Process -FilePath (Join-Path $hedef "ROTA.bat") -WorkingDirectory $hedef -WindowStyle Minimized
    }

    # ---- 7) Yapay zekâ modelleri ----
    if ($secilen.Count -gt 0) { Adim "Yapay zekâ modelleri kopyalanıyor (site bu sırada kullanılabilir; bitince asistan kendiliğinden açılır)" }
    foreach ($m in $secilen) {
        $hedefModel = Join-Path $hedef "yapay-zeka\modeller\$($m.Name)"
        if ((Test-Path $hedefModel) -and (Get-Item $hedefModel).Length -eq $m.Length) { Yaz "  $($m.Name): zaten var" "Green"; continue }
        # Eski kurulumda (rota-yapay-zeka, C:\Rota\AracKiralama) aynı model varsa kopyalamak yerine SABİT BAĞLANTI (hardlink) kur:
        # aynı diskte anında biter, ek yer tutmaz ve eski yer de bozulmaz (asla taşınmaz: geliştirici bilgisayarında
        # BASLAT.bat ve USB-HAZIRLA modelleri hâlâ eski yerinde arar).
        $eski = @((Join-Path $env:USERPROFILE "rota-yapay-zeka\modeller\$($m.Name)"), "C:\rota-yapay-zeka\modeller\$($m.Name)", "C:\Rota\AracKiralama\yapay-zeka\modeller\$($m.Name)") |
            Where-Object { (Test-Path $_) -and (Get-Item $_).Length -eq $m.Length -and (Split-Path -Qualifier $_) -eq (Split-Path -Qualifier $hedefModel) } | Select-Object -First 1
        if ($eski) {
            try {
                Remove-Item -LiteralPath $hedefModel -Force -ErrorAction SilentlyContinue
                New-Item -ItemType HardLink -Path $hedefModel -Target $eski -ErrorAction Stop | Out-Null
                Yaz "  $($m.Name): eski kurulumdaki dosya kullanıldı (kopyalamadan)" "Green"; continue
            } catch { Yaz "  $($m.Name): eski dosyaya bağlanılamadı, kopyalanacak" "DarkGray" }
        }

        # Kopyala: önce .kopyalaniyor adıyla (uygulama yarım dosyayı model sanmasın), bitince adını düzelt
        $yarim = $hedefModel -replace "\.gguf$", ".kopyalaniyor"
        $okuyucu = [IO.File]::OpenRead($m.FullName)
        $yazici = [IO.File]::Create($yarim)
        try {
            $tampon = New-Object byte[] (8MB)
            $toplam = 0L; $sure = [Diagnostics.Stopwatch]::StartNew(); $sonYazma = 0
            while (($okunan = $okuyucu.Read($tampon, 0, $tampon.Length)) -gt 0) {
                $yazici.Write($tampon, 0, $okunan)
                $toplam += $okunan
                if ($sure.ElapsedMilliseconds - $sonYazma -gt 500) {
                    $sonYazma = $sure.ElapsedMilliseconds
                    $hiz = $toplam / [math]::Max(0.1, $sure.Elapsed.TotalSeconds)
                    $kalan = ($m.Length - $toplam) / [math]::Max(1, $hiz)
                    Write-Host ("`r  {0}: %{1,3:N0}  {2:N1} / {3:N1} GB  ·  {4:N0} MB/sn  ·  ~{5:N0} sn kaldı   " -f $m.Name, (100 * $toplam / $m.Length), ($toplam / 1GB), ($m.Length / 1GB), ($hiz / 1MB), $kalan) -NoNewline
                }
            }
        } finally { $okuyucu.Dispose(); $yazici.Dispose() }
        Write-Host ""
        if ((Get-Item $yarim).Length -ne $m.Length) { throw "$($m.Name) eksik kopyalandı (USB çıkarıldı mı?)." }
        Move-Item -LiteralPath $yarim -Destination $hedefModel -Force
        Yaz ("  {0}: kopyalandı ({1:N0} sn)" -f $m.Name, $sure.Elapsed.TotalSeconds) "Green"
    }
    # USB paketinde artık olmayan modeller silinir (yer açılsın); seçilmeyen ama USB'de olanlar kalır
    Get-ChildItem (Join-Path $hedef "yapay-zeka\modeller") -Filter *.kopyalaniyor -ErrorAction SilentlyContinue | Remove-Item -Force

    # ---- 8) Kod modu araçları (.NET SDK + paketler): sadece kod modunda gerekir ----
    $araclarTar = Join-Path $paket "araclar.tar"
    if (Test-Path $araclarTar) {
        $usbSurum = Get-Content (Join-Path $paket "araclar-surum.txt") -Raw -Encoding UTF8 -ErrorAction SilentlyContinue
        $kuruluSurum = (Get-Content (Join-Path $hedef "yapay-zeka\araclar\surum.txt") -Raw -Encoding UTF8 -ErrorAction SilentlyContinue) -replace "\s+$", ""
        if ($usbSurum -and $kuruluSurum -and $usbSurum.Trim() -eq $kuruluSurum.Trim()) { Yaz "  Kod modu araçları zaten kurulu." "Green" }
        else {
            Adim "Kod modu araçları açılıyor (.NET SDK + paketler, 1-2 dakika)…"
            Remove-Item -Recurse -Force (Join-Path $hedef "yapay-zeka\araclar") -ErrorAction SilentlyContinue
            & $tar -xf $araclarTar -C (Join-Path $hedef "yapay-zeka")
            if ($LASTEXITCODE -ne 0) { Yaz "  ! Kod modu araçları açılamadı; site ve asistan yine çalışır (sadece kod modu çalışmaz)." "Yellow" }
            else { Yaz "  Tamam" "Green" }
        }
    }

    Write-Host ""
    Yaz "  ╔══════════════════════════════════════════════════════════════╗" "Green"
    Yaz "  ║  KURULUM TAMAM                                               ║" "Green"
    Yaz "  ║  Bundan sonra: masaüstündeki 'Rota Araç Kiralama' simgesi.    ║" "Green"
    Yaz "  ║  Giriş: giriş sayfasındaki hazır hesaplardan birine tıklayın. ║" "Green"
    Yaz "  ╚══════════════════════════════════════════════════════════════╝" "Green"
    Yaz "  Kurulum yeri: $hedef"
    if (-not $env:ROTA_SESSIZ) { Write-Host ""; Write-Host "  Bu pencere 30 saniye sonra kapanır (USB'yi şimdi çıkarabilirsiniz)."; Start-Sleep -Seconds 30 }
    exit 0
}
catch {
    Write-Host ""
    Yaz "  KURULUM TAMAMLANAMADI: $($_.Exception.Message)" "Red"
    $dosya = Teshis $_.Exception.Message
    if ($dosya) { Yaz "  Ayrıntılar şu dosyaya yazıldı: $dosya (ekipten birine gösterin)" "Yellow" }
    if (-not $env:ROTA_SESSIZ) { Write-Host ""; Read-Host "  Kapatmak için Enter" | Out-Null }
    exit 1
}
