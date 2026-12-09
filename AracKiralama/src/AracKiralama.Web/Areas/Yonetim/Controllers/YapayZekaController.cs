// ============================================================================
// YAPAY ZEKÂ ASİSTANI (Yönetim → Yapay Zekâ Asistanı) — internetsiz, bu bilgisayarda çalışır
//   GET  /Yonetim/YapayZeka                → sayfa (açılınca motor da arka planda açılır)
//   GET  /Yonetim/YapayZeka/Durum          → motor hazır mı? (sayfa 2 saniyede bir sorar)
//   POST /Yonetim/YapayZeka/Baslat         → motoru (seçilen modelle) aç
//   POST /Yonetim/YapayZeka/Durdur         → motoru kapat (belleği boşaltır)
//   POST /Yonetim/YapayZeka/Isit           → sistem mesajını motora önceden okut (ilk soru hızlı başlasın)
//   POST /Yonetim/YapayZeka/Sor            → isteği modele sor (gerekirse veriye bakar, hatalarını düzeltir),
//                                            kartları döndür; "hemen uygula" açıksa ve risk yoksa uygular
//   POST /Yonetim/YapayZeka/Kontrol        → kullanıcının düzenlediği kartları yeniden kontrol et
//   POST /Yonetim/YapayZeka/Onizle         → yazı / ayar değişikliklerini taslak olarak göster
//   POST /Yonetim/YapayZeka/Uygula         → işlemleri uygula, geçmişe yaz
//   POST /Yonetim/YapayZeka/GeriAl/5       → bir kaydı geri al (geçmiş tablosu; sayfa yenilenir)
//   POST /Yonetim/YapayZeka/GeriAlHemen/5  → sohbetteki "Geri al" (JSON, sayfa yenilenmez)
// Akış: Servisler/YapayZeka/ (YapayZekaServisi → PanelIslemleri). Kod modu: KodModu.cs
// ============================================================================
using System.Text;
using System.Text.Json.Nodes;
using AracKiralama.FormModelleri;
using AracKiralama.Servisler;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Areas.Yonetim.Controllers;

[Authorize(Roles = Roller.SuperAdmin)]   // sadece Süper Admin (Yardimcilar/Genel.cs → Roller)
public class YapayZekaController : YonetimController
{
    private readonly VeriTabani _vt;
    private readonly YapayZekaSunucusu _sunucu;
    private readonly YapayZekaServisi _yapayZeka;
    private readonly YapayZekaBaglami _baglam;
    private readonly PanelIslemleri _panel;
    private readonly TaslakServisi _taslaklar;
    private readonly KodModu _kodModu;
    private readonly VeriSorgulari _sorgular;

    public YapayZekaController(VeriTabani vt, YapayZekaSunucusu sunucu, YapayZekaServisi yapayZeka, YapayZekaBaglami baglam,
        PanelIslemleri panel, TaslakServisi taslaklar, KodModu kodModu, VeriSorgulari sorgular)
    {
        _sorgular = sorgular;
        _vt = vt;
        _sunucu = sunucu;
        _yapayZeka = yapayZeka;
        _baglam = baglam;
        _panel = panel;
        _taslaklar = taslaklar;
        _kodModu = kodModu;
    }

    public async Task<IActionResult> Index()
    {
        // Sayfa açılınca motor arka planda açılmaya başlar; kullanıcı yazarken model belleğe yüklenir.
        if (_sunucu.Kurulu && _sunucu.Durum is SunucuDurumu.Kapali or SunucuDurumu.Hata) _ = Task.Run(() => _sunucu.BaslatAsync());

        var (kodAcik, kodNeden) = _kodModu.AcikMi(User);
        return View(new YapayZekaSayfasi
        {
            Durum = _sunucu.Durum, Mesaj = _sunucu.Mesaj, Kurulu = _sunucu.Kurulu, ModelAdi = _sunucu.ModelAdi ?? _sunucu.OtomatikModel()?.Name,
            Modeller = _sunucu.Modeller().Select(m => (m.Name, Math.Round(m.Length / 1024d / 1024 / 1024, 1))).ToList(),
            RamGb = YapayZekaSunucusu.RamGb, EkranKartiGb = YapayZekaSunucusu.EkranKartiGb, KodModuAcik = kodAcik, KodModuNedenKapali = kodNeden,
            // SQL: SELECT * FROM "YapayZekaKayitlari" ORDER BY "Tarih" DESC LIMIT 20
            Gecmis = await _vt.YapayZekaKayitlari.OrderByDescending(k => k.Tarih).Take(20).AsNoTracking().ToListAsync(),
        });
    }

    /// <summary>Motorun durumu (JSON). Sayfadaki durum çubuğu bunu gösterir.</summary>
    [HttpGet]
    public IActionResult Durum() => Json(new
    {
        durum = _sunucu.Durum.ToString(),
        mesaj = _sunucu.Mesaj,
        model = _sunucu.ModelAdi,
        motor = _sunucu.Motor,
        kurulu = _sunucu.Kurulu,
        sonCikti = _sunucu.Durum == SunucuDurumu.Hata ? _sunucu.SonCikti : null,
        // Kurallar önceden okunuyorsa kaç saniyedir (işlemcide 2-3 dakika sürebilir)
        isinma = _sunucu.IsinmaBasladi is DateTime bas ? (int)(DateTime.Now - bas).TotalSeconds : (int?)null,
        tamBaglam = _sunucu.TamBaglam,
    });

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Baslat([FromBody] YapayZekaIstegi? istek)
    {
        _ = Task.Run(() => _sunucu.BaslatAsync(istek?.Model));   // beklemeden döner; sayfa durumu yoklar
        return Durum();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Durdur()
    {
        _sunucu.Durdur();
        return Durum();
    }

    /// <summary>Sistem mesajını motora önceden okutur: kullanıcı yazarken bu iş biter, ilk cevap hızlı başlar.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Isit(CancellationToken iptal)
    {
        if (_sunucu.Durum == SunucuDurumu.Hazir && _sunucu.IsinmaBasladi == null)
        {
            _sunucu.IsinmaBasladi = DateTime.Now;
            try { await _yapayZeka.IsitAsync(await _baglam.PanelSistemiAsync(_sunucu.TamBaglam), iptal); }
            finally { _sunucu.IsinmaBasladi = null; }
        }
        return Json(new { tamam = true });
    }

    /// <summary>Bir istekte en fazla kaç kez veriye bakılır / hatalar düzelttirilir.</summary>
    private const int EnCokSorgu = 3, EnCokDuzeltme = 2;

    /// <summary>
    /// İsteği modele sorar. Adımlar:
    ///   1) Model cevap yazar. "veri_sorgula" istediyse sorgu çalıştırılır, sonuç modele verilir, model cevabı tamamlar.
    ///   2) Kartlar kontrol edilir; hata varsa (örn. olmayan bir kategori adı) hatalar modele gösterilip düzelttirilir (en çok 2 kez).
    ///   3) "Hemen uygula" açıksa ve kartların hepsi hatasız ve risksizse işlemler hemen uygulanır (geri alınabilir).
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sor([FromBody] YapayZekaIstegi istek, CancellationToken iptal)
    {
        if (string.IsNullOrWhiteSpace(istek.Istek)) return Hatali("Ne yapmak istediğinizi yazın.");
        try
        {
            var metin = istek.Istek.Trim();
            var sistem = await _baglam.PanelSistemiAsync(_sunucu.TamBaglam);
            // İşlemciyle çalışırken "dusunce" alanı yazdırılmaz: yazma yavaş, cevap kısalsın (ekran kartında doğruluğu artırdığı için var)
            var sema = PanelIslemleri.Sema(dusunce: _sunucu.TamBaglam);
            var mesajlar = GecmisMesajlari(istek.Gecmis);
            mesajlar.Add(("user", OncekiNot(istek.Gecmis) + metin));

            var sorgular = new List<object>();
            var bekleyenler = new List<JsonObject>();   // sorgudan önce yazılmış değişiklikler (sorgu turunda kaybolmasın)
            double sure = 0;
            YapayZekaCevabi? sonCevap = null;
            (JsonObject Json, List<IslemOnizleme> Kartlar, int Hata)? enIyi = null;
            int sorguTuru = 0, duzeltme = 0;
            while (true)
            {
                var cevap = await _yapayZeka.SorAsync(sistem, mesajlar, sema, 6000, iptal);
                sure += cevap.Sure;
                sonCevap = cevap;
                var json = YapayZekaServisi.JsonOku(cevap.Icerik);
                var islemler = json["islemler"] as JsonArray ?? new JsonArray();

                // 1) Veriye bakmak istedi: sorguları çalıştır, sonuçları modele ver
                var sorguIslemleri = islemler.OfType<JsonObject>().Where(i => i["tur"]?.ToString() == "veri_sorgula").ToList();
                if (sorguIslemleri.Count > 0 && sorguTuru < EnCokSorgu)
                {
                    sorguTuru++;
                    foreach (var i in islemler.OfType<JsonObject>().Where(i => i["tur"]?.ToString() is not ("veri_sorgula" or "cevap_ver" or "yapilamaz")))
                        if (bekleyenler.All(b => b.ToJsonString() != i.ToJsonString())) bekleyenler.Add((JsonObject)i.DeepClone());
                    var sonuclar = new StringBuilder("SORGU SONUÇLARI:\n");
                    foreach (var s in sorguIslemleri.Take(4))
                    {
                        var sonuc = await _sorgular.CalistirAsync(s);
                        sorgular.Add(new { baslik = VeriSorgulari.Baslik(s), sonuc });
                        sonuclar.Append("### ").AppendLine(VeriSorgulari.Baslik(s)).AppendLine(sonuc).AppendLine();
                    }
                    mesajlar.Add(("assistant", cevap.Icerik));
                    mesajlar.Add(("user", sonuclar + "Şimdi bu sonuçlara göre isteği tamamla: soruysa cevap_ver ile kısa ve net cevap yaz (rakamları ve adları SADECE buradan al), "
                        + "istenen bir değişiklik varsa işlemlerini yaz (cevapta \"yapılacak / eklenecek\" de, \"yapıldı\" deme; uygulamayı sistem yapar). "
                        + "Sonuç soruyu cevaplamaya yetmiyorsa vazgeçme: başka bir veri_sorgula dene (örn. gelir + baslangic/bitis); yetiyorsa tekrar sorgulama."
                        + (bekleyenler.Count == 0 ? "" : "\nÖNEMLİ: Önceki cevabındaki şu değişiklikler henüz YAPILMADI; cevabının islemler listesine bunları da (gerekirse düzelterek) ekle: "
                            + new JsonArray(bekleyenler.Select(b => (JsonNode)b.DeepClone()).ToArray()).ToJsonString())));
                    continue;
                }

                // 2) Kartları kontrol et (sorgu hakkı bittiyse kalan veri_sorgula'lar atılır)
                foreach (var s in sorguIslemleri) islemler.Remove(s);
                // Sorgu turundan önce yazılan değişiklikleri model son cevapta unuttuysa geri ekle
                foreach (var b in bekleyenler.Where(b => islemler.OfType<JsonObject>().All(i => i["tur"]?.ToString() != b["tur"]?.ToString())).Reverse())
                    islemler.Insert(0, b.DeepClone());
                if (islemler.Count == 0) islemler.Add(new JsonObject { ["tur"] = "cevap_ver", ["metin"] = json["anladigim"]?.ToString() ?? "Bir cevap üretilemedi; isteği biraz daha açık yazar mısınız?" });
                json["islemler"] = islemler;
                var kartlar = await _panel.DogrulaAsync(islemler, KullaniciId);
                var hatalar = kartlar.Where(k => k.Uygulanabilir).SelectMany(k => k.Hatalar.Select(h => $"- {k.Tur}: {h}")).ToList();
                if (enIyi == null || hatalar.Count < enIyi.Value.Hata) enIyi = (json, kartlar, hatalar.Count);
                if (hatalar.Count == 0 || duzeltme >= EnCokDuzeltme) break;

                duzeltme++;
                mesajlar.Add(("assistant", cevap.Icerik));
                mesajlar.Add(("user", "Cevabında şu hatalar var:\n" + string.Join("\n", hatalar)
                    + "\nSİTENİN DURUMU bölümündeki adları kullanarak düzelt ve cevabın tamamını yeniden yaz. Eksik bir bilgi tahmin edilemiyorsa o işlem yerine cevap_ver ile kullanıcıya sor."));
            }

            var (sonJson, sonKartlar, _) = enIyi!.Value;
            var hamCevap = new JsonObject { ["anladigim"] = sonJson["anladigim"]?.DeepClone(), ["islemler"] = sonJson["islemler"]!.DeepClone() }.ToJsonString();

            // 3) Hemen uygula: hatasız, risksiz ve uygulanacak bir şey varsa
            object? uygulandi = null;
            string? uygulamaHatasi = null;
            var uygulanabilir = sonKartlar.Where(k => k.Uygulanabilir).ToList();
            var secililer = uygulanabilir.Where(k => k.Secili).ToList();
            if (istek.HemenUygula && secililer.Count > 0 && uygulanabilir.All(k => k.Hatalar.Count == 0 && !k.Riskli))
            {
                try
                {
                    var islemler = new JsonArray(secililer.Select(k => { var p = (JsonObject)k.Parametreler.DeepClone(); p["tur"] = k.Tur; return (JsonNode)p; }).ToArray());
                    var kayit = await _panel.UygulaAsync(islemler, metin, sonJson["anladigim"]?.ToString(), User.Identity?.Name ?? "", _sunucu.ModelAdi, Math.Round(sure, 1), KullaniciId);
                    uygulandi = new { kayitId = kayit.Id, ozet = kayit.Ozet, linkler = secililer.Select(k => k.Link).Where(l => l != null).Distinct().ToList() };
                }
                catch (IsKuraliHatasi hata) { uygulamaHatasi = hata.Message; }
            }

            return Json(new
            {
                anladigim = sonJson["anladigim"]?.ToString(),
                kartlar = sonKartlar,
                sure = Math.Round(sure, 1),
                tokenHizi = sonCevap?.TokenHizi,
                okumaHizi = sonCevap?.OkumaHizi,
                istemToken = sonCevap?.IstemToken,
                onbellektenToken = sonCevap?.OnbellektenToken,
                model = _sunucu.ModelAdi,
                duzeltme,
                sorgular,
                hamCevap,
                uygulandi,
                uygulamaHatasi,
            });
        }
        catch (IsKuraliHatasi hata) { return Hatali(hata.Message); }
        catch (HttpRequestException hata) { return Hatali("Yapay zekâ motoruna ulaşılamadı: " + hata.Message); }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested) { return Hatali("İptal edildi."); }
        catch (TaskCanceledException) { return Hatali("Yapay zekâ çok uzun sürdü (zaman aşımı). Daha kısa bir istek deneyin ya da küçük modeli seçin."); }
    }

    /// <summary>Sohbetin önceki turları → model mesajları (en çok son 6 tur; uzun cevaplar kısaltılır).</summary>
    private static List<(string, string)> GecmisMesajlari(List<SohbetTuru>? gecmis)
    {
        var mesajlar = new List<(string, string)>();
        string? oncekiSonuc = null;
        foreach (var tur in (gecmis ?? new()).Where(t => !string.IsNullOrWhiteSpace(t.Istek) && !string.IsNullOrWhiteSpace(t.Cevap)).TakeLast(6))
        {
            mesajlar.Add(("user", Not(oncekiSonuc) + Kisalt(tur.Istek, 2000)));
            mesajlar.Add(("assistant", Kisalt(tur.Cevap, 4000)));
            oncekiSonuc = tur.Sonuc;
        }
        return mesajlar;
    }

    /// <summary>Son turun sonucu (uygulandı mı?) yeni isteğin başına not olarak eklenir.</summary>
    private static string OncekiNot(List<SohbetTuru>? gecmis) => Not(gecmis?.LastOrDefault(t => !string.IsNullOrWhiteSpace(t.Cevap))?.Sonuc);

    private static string Not(string? sonuc) => sonuc switch
    {
        "uygulandi" => "(Önceki işlemler uygulandı.)\n",
        "uygulanmadi" => "(Önceki cevaptaki işlemler UYGULANMADI.)\n",
        "geri_alindi" => "(Önceki işlemler uygulandı ama sonra geri alındı.)\n",
        _ => "",
    };

    private static string Kisalt(string metin, int uzunluk) => metin.Length <= uzunluk ? metin : metin[..uzunluk] + "…";

    /// <summary>Kullanıcının düzenlediği işlemleri yeniden kontrol eder.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Kontrol([FromBody] YapayZekaIstegi istek)
        => Json(new { kartlar = await _panel.DogrulaAsync(istek.Islemler ?? new JsonArray(), KullaniciId) });

    /// <summary>Yazı ve ayar değişikliklerini taslağa koyar; sayfa ?onizleme=1 ile açılınca görünür (gerçek site değişmez).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult Onizle([FromBody] YapayZekaIstegi istek)
    {
        var taslak = new Taslak();
        string? adres = null;
        foreach (var p in (istek.Islemler ?? new JsonArray()).OfType<JsonObject>())
        {
            var tur = p["tur"]?.ToString();
            if (tur == "metin_degistir" && p["anahtar"]?.ToString() is string anahtar) taslak.Metinler[anahtar] = p["yeni_metin"]?.ToString() ?? "";
            else if (tur == "ana_baslik_degistir") foreach (var (a, d) in AnaBaslikDegistir.Parcalar(p)) taslak.Metinler[a] = d;
            else if (tur == "ayar_degistir" && p["ayar"]?.ToString() is string ayar) taslak.Ayarlar[ayar] = p["deger"]?.ToString() ?? "";
            else continue;
            adres ??= PanelIslemleri.Bul(tur)!.Link(p);
        }
        _taslaklar.Kaydet(KullaniciId, taslak);
        return Json(new { adres = (adres ?? "/") + ((adres ?? "/").Contains('?') ? "&" : "?") + "onizleme=1" });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Uygula([FromBody] YapayZekaIstegi istek)
    {
        try
        {
            var kayit = await _panel.UygulaAsync(istek.Islemler ?? new JsonArray(), istek.Istek ?? "", istek.Anladigim,
                User.Identity?.Name ?? "", _sunucu.ModelAdi, istek.Sure, KullaniciId);
            _taslaklar.Sil(KullaniciId);
            var linkler = (istek.Islemler ?? new JsonArray()).OfType<JsonObject>()
                .Select(p => PanelIslemleri.Bul(p["tur"]?.ToString())?.Link(p)).Where(l => l != null).Distinct().ToList();
            return Json(new { kayitId = kayit.Id, ozet = kayit.Ozet, linkler });
        }
        catch (IsKuraliHatasi hata) { return Hatali(hata.Message); }
    }

    // ===================== KOD MODU (deneysel, sadece Admin) =====================

    /// <summary>1) Modelden, istek için hangi dosyaların değişeceğini seçmesini ister.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KodDosyaSec([FromBody] YapayZekaIstegi istek, CancellationToken iptal)
    {
        if (KodModuKapali() is { } kapali) return kapali;
        if (string.IsNullOrWhiteSpace(istek.Istek)) return Hatali("Ne yapmak istediğinizi yazın.");
        return await Dene(async () =>
        {
            var (anladigim, dosyalar, sure) = await _kodModu.DosyaSecAsync(istek.Istek, iptal);
            return Json(new { anladigim, dosyalar, sure, tumDosyalar = _kodModu.ProjeHaritasi().Select(h => h.Yol) });
        }, iptal);
    }

    /// <summary>2) Seçilen dosyalarla değişiklik önerisi ister (OncekiHata doluysa düzeltme ister).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KodOner([FromBody] YapayZekaIstegi istek, CancellationToken iptal)
    {
        if (KodModuKapali() is { } kapali) return kapali;
        if (string.IsNullOrWhiteSpace(istek.Istek) || istek.Dosyalar is not { Count: > 0 }) return Hatali("İstek ve en az bir dosya gerekli.");
        return await Dene(async () =>
        {
            var (anladigim, degisiklikler, sure) = await _kodModu.OnerAsync(istek.Istek, istek.Dosyalar, istek.Degisiklikler, istek.OncekiHata, iptal);
            return Json(new { anladigim, degisiklikler, sure });
        }, iptal);
    }

    /// <summary>3) Değişiklikleri geçici kopyada derleyerek dener (gerçek dosyalar değişmez).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KodDene([FromBody] YapayZekaIstegi istek, CancellationToken iptal)
    {
        if (KodModuKapali() is { } kapali) return kapali;
        var degisiklikler = istek.Degisiklikler ?? new();
        var (basarili, hatalar, sure) = await _kodModu.DeneAsync(degisiklikler, iptal);
        return Json(new { basarili, hatalar, sure, degisiklikler });
    }

    /// <summary>4) Değişiklikleri yedekleyip gerçek dosyalara yazar.</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> KodUygula([FromBody] YapayZekaIstegi istek)
    {
        if (KodModuKapali() is { } kapali) return kapali;
        try
        {
            var (kayit, veritabani) = await _kodModu.UygulaAsync(istek.Degisiklikler ?? new(), istek.Istek ?? "", istek.Anladigim,
                User.Identity?.Name ?? "", _sunucu.ModelAdi, istek.Sure);
            return Json(new { kayitId = kayit.Id, ozet = kayit.Ozet, veritabaniYenilenecek = veritabani, yenidenBaslatilabilir = KodModu.BaslaticidanMi });
        }
        catch (IsKuraliHatasi hata) { return Hatali(hata.Message); }
    }

    /// <summary>5) Uygulamayı yeniden başlatır (sadece BASLAT.bat ile açıldıysa).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public IActionResult YenidenBaslat()
    {
        if (KodModuKapali() is { } kapali) return kapali;
        return _kodModu.YenidenBaslat()
            ? Json(new { tamam = true })
            : Hatali("Uygulama BASLAT.bat ile açılmadığı için kendini yeniden başlatamıyor. Kapatıp yeniden açın (Visual Studio / VS Code'da durdurup tekrar çalıştırın).");
    }

    private IActionResult? KodModuKapali()
    {
        var (acik, neden) = _kodModu.AcikMi(User);
        return acik ? null : Hatali(neden!);
    }

    /// <summary>Yapay zekâ çağrılarındaki ortak hata yakalama.</summary>
    private async Task<IActionResult> Dene(Func<Task<IActionResult>> islem, CancellationToken iptal)
    {
        try { return await islem(); }
        catch (IsKuraliHatasi hata) { return Hatali(hata.Message); }
        catch (HttpRequestException hata) { return Hatali("Yapay zekâ motoruna ulaşılamadı: " + hata.Message); }
        catch (OperationCanceledException) when (iptal.IsCancellationRequested) { return Hatali("İptal edildi."); }
        catch (TaskCanceledException) { return Hatali("Yapay zekâ çok uzun sürdü (zaman aşımı)."); }
    }

    /// <summary>Geçmişteki bir değişikliği geri alır (panel ya da kod).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GeriAl(int id)
    {
        var kayit = await _vt.YapayZekaKayitlari.FindAsync(id);
        if (kayit == null) return NotFound();
        try
        {
            if (kayit.Tur == "Kod") await _kodModu.GeriAlAsync(kayit);
            else await _panel.GeriAlAsync(kayit, KullaniciId);
            Basarili(kayit.Tur == "Kod" ? "Kod değişikliği geri alındı. Uygulama yeniden başlatılınca geçerli olur." : "Değişiklik geri alındı.");
        }
        catch (IsKuraliHatasi hata) { Hata(hata.Message); }
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Sohbetteki "Geri al" düğmesi: sayfayı yenilemeden geri alır (JSON).</summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> GeriAlHemen(int id)
    {
        var kayit = await _vt.YapayZekaKayitlari.FindAsync(id);
        if (kayit == null) return Hatali("Kayıt bulunamadı.");
        try
        {
            if (kayit.Tur == "Kod") await _kodModu.GeriAlAsync(kayit);
            else await _panel.GeriAlAsync(kayit, KullaniciId);
            return Json(new { tamam = true, mesaj = kayit.Tur == "Kod" ? "Kod değişikliği geri alındı. Uygulama yeniden başlatılınca geçerli olur." : "Geri alındı." });
        }
        catch (IsKuraliHatasi hata) { return Hatali(hata.Message); }
    }

    private JsonResult Hatali(string mesaj)
    {
        Response.StatusCode = 400;
        return Json(new { hata = mesaj });
    }
}
