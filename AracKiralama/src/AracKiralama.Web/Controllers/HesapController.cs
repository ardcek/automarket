// ============================================================================
// HESAP: giriş, kayıt, çıkış
//   /Hesap/Giris  ·  /Hesap/Kayit  ·  /Hesap/Cikis (POST)
// Şifre kontrolü ve çerez (oturum) işlemleri ASP.NET Identity tarafından yapılır.
// ============================================================================
using AracKiralama.FormModelleri;
using AracKiralama.Modeller;
using AracKiralama.Servisler;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AracKiralama.Controllers;

public class HesapController : TemelController
{
    private readonly SignInManager<Kullanici> _girisYonetici;
    private readonly UserManager<Kullanici> _kullanicilar;
    private readonly SiteAyarlari _ayarlar;
    private readonly IcerikServisi _icerik;
    private readonly MusteriBilgisiServisi _musteriBilgileri;

    /// <summary>Var olmayan hesapta harcanacak süre için hazır bir hash (hiçbir şifreye uymaz).</summary>
    private static readonly string BosHash = new PasswordHasher<Kullanici>().HashPassword(new Kullanici(), Guid.NewGuid().ToString());

    public HesapController(SignInManager<Kullanici> girisYonetici, UserManager<Kullanici> kullanicilar, SiteAyarlari ayarlar, IcerikServisi icerik,
        MusteriBilgisiServisi musteriBilgileri)
    {
        _girisYonetici = girisYonetici;
        _kullanicilar = kullanicilar;
        _ayarlar = ayarlar;
        _icerik = icerik;
        _musteriBilgileri = musteriBilgileri;
    }

    [HttpGet]
    public IActionResult Giris(string? donusAdresi)
        => User.Identity?.IsAuthenticated == true ? Yonlendir(donusAdresi) : View(new GirisFormu { DonusAdresi = donusAdresi });

    /// <summary>Zaten giriş yapmış kişi giriş / kayıt sayfasını açarsa: gitmek istediği yere ya da ana sayfaya.</summary>
    private IActionResult Yonlendir(string? adres)
        => !string.IsNullOrEmpty(adres) && Url.IsLocalUrl(adres) ? LocalRedirect(adres) : RedirectToAction("Index", "AnaSayfa");

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(Guvenlik.HesapSiniri)]
    public async Task<IActionResult> Giris(GirisFormu form)
    {
        if (!ModelState.IsValid) return View(form);
        form.Eposta = form.Eposta.Trim();

        // Sunum modu: üye girişi kapalıyken yalnızca admin ve personel girebilir (yönetim paneli için).
        // Müşteriye (ya da sistemde olmayan bir e-postaya) aynı "yakında açılacak" uyarısı gösterilir.
        if (!_ayarlar.UyeGirisiAcik && !await PersonelMiAsync(form.Eposta))
        {
            ModelState.AddModelError("", _icerik.Metin("hesap.giris-kapali"));
            return View(form);
        }

        const string yanlis = "E-posta veya şifre hatalı.";
        var kullanici = await _kullanicilar.FindByEmailAsync(form.Eposta);
        if (kullanici == null)
        {
            // Olmayan hesapta da aynı süre harcansın: cevap süresinden "bu e-posta kayıtlı mı" anlaşılmasın
            _kullanicilar.PasswordHasher.VerifyHashedPassword(new Kullanici(), BosHash, form.Sifre);
            // USB kurulumunda gizlenecek bir şey yok: hesabın bu kurulumda olmadığını açıkça söyle
            ModelState.AddModelError("", YerelKurulum.Mi
                ? $"\"{form.Eposta}\" bu bilgisayardaki kurulumda kayıtlı değil. Bu kurulum örnek verilerle gelir; aşağıdaki hesaplardan biriyle girin (şifre: Rota123!)."
                : yanlis);
            return View(form);
        }
        if (kullanici.Dondurulmus)   // Yönetim → Müşteriler → kişi → "Hesabı dondur". Şifreyi bilmeyen bunu öğrenemez.
        {
            ModelState.AddModelError("", await _kullanicilar.CheckPasswordAsync(kullanici, form.Sifre)
                ? "Bu hesap dondurulmuş. Bilgi için bizimle iletişime geçin." : yanlis);
            return View(form);
        }
        var sonuc = await _girisYonetici.PasswordSignInAsync(kullanici, form.Sifre, form.BeniHatirla, lockoutOnFailure: true);
        if (!sonuc.Succeeded)
        {
            ModelState.AddModelError("", sonuc.IsLockedOut
                ? "Üst üste çok fazla yanlış deneme yapıldı. Güvenliğiniz için 10 dakika sonra tekrar deneyin ya da \"Şifremi unuttum\"u kullanın." : yanlis);
            return View(form);
        }

        kullanici.SonGiris = DateTime.Now;
        await _kullanicilar.UpdateAsync(kullanici);

        // Admin geçici şifre verdiyse önce yeni şifre belirlenir (Yardimcilar/SifreKontrolu.cs)
        if (kullanici.SifreDegistirmeli) return RedirectToAction(nameof(YeniSifre));
        Basarili($"Hoş geldiniz, {kullanici.Ad}!");

        if (!string.IsNullOrEmpty(form.DonusAdresi) && Url.IsLocalUrl(form.DonusAdresi)) return Redirect(form.DonusAdresi);

        // Süper admin, admin ve personel doğrudan yönetim paneline gider
        return await YonetimdeMiAsync(kullanici) ? RedirectToAction("Index", "Panel", new { area = "Yonetim" }) : RedirectToAction("Index", "AnaSayfa");
    }

    [HttpGet]
    public async Task<IActionResult> Kayit(string? donusAdresi)
        => User.Identity?.IsAuthenticated == true ? Yonlendir(donusAdresi)
            : View(new KayitFormu { DonusAdresi = donusAdresi, Alanlar = await _musteriBilgileri.AlanlarAsync(sadeceKayit: true) });

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(Guvenlik.HesapSiniri)]
    public async Task<IActionResult> Kayit(KayitFormu form, [FromServices] VeriTabani vt, [FromServices] ILogger<HesapController> log)
    {
        // Panelden eklenen sorular (Meslek vb.): ekranda tekrar gösterilmek ve kontrol edilmek için okunur
        form.Alanlar = await _musteriBilgileri.AlanlarAsync(sadeceKayit: true);

        // Sunum modu: kayıt kapalıyken form görünür ama gönderilince kayıt yapılmaz.
        if (!_ayarlar.UyeKaydiAcik)
        {
            ModelState.AddModelError("", _icerik.Metin("hesap.kayit-kapali"));
            return View(form);
        }
        foreach (var hata in MusteriBilgisiServisi.Hatalar(form.Alanlar, form.Alan)) ModelState.AddModelError("", hata);
        if (!ModelState.IsValid) return View(form);

        var eposta = form.Eposta.Trim().ToLowerInvariant();   // "Ayse@Ornek.com " ile "ayse@ornek.com" aynı hesap sayılsın
        var kullanici = new Kullanici { UserName = eposta, Email = eposta, Ad = form.Ad.Trim(), Soyad = form.Soyad.Trim(), PhoneNumber = form.Telefon?.Trim() };
        try
        {
            // Hepsi ya da hiçbiri: hesap, rol, panel soruları ve onay kayıtları tek işlemde yazılır.
            // Ortada bağlantı koparsa yarım hesap kalmaz; kişi aynı e-postayla rahatça tekrar dener.
            await using var islem = await vt.Database.BeginTransactionAsync();
            var sonuc = await _kullanicilar.CreateAsync(kullanici, form.Sifre);
            if (sonuc.Succeeded) sonuc = await _kullanicilar.AddToRoleAsync(kullanici, Roller.Musteri);
            if (!sonuc.Succeeded)
            {
                // Hata, ilgili kutunun altında görünsün (e-posta zaten kayıtlı → e-posta kutusu, şifre kuralları → şifre kutusu)
                foreach (var hata in sonuc.Errors.DistinctBy(e => e.Description))
                {
                    if (hata.Code == "DuplicateUserName") continue;   // e-posta = kullanıcı adı; aynı hata iki kez yazılmasın
                    var alan = hata.Code.StartsWith("Password") ? nameof(form.Sifre) : hata.Code.Contains("Email") ? nameof(form.Eposta) : "";
                    ModelState.AddModelError(alan, hata.Description);
                }
                return View(form);
            }

            // Cevaplar MusteriAlanDegerleri tablosuna yazılır (INSERT)
            await _musteriBilgileri.KaydetAsync(kullanici.Id, form.Alanlar, form.Alan);
            var ip = Guvenlik.IstemciIp(HttpContext);
            foreach (var tur in new[] { OnayTuru.AydinlatmaOkundu, OnayTuru.KosulKabul })
                vt.OnayKayitlari.Add(new OnayKaydi { KullaniciId = kullanici.Id, Tur = tur, Verildi = true, MetinSurumu = KvkkMetinleri.Surum, Ip = ip });
            await vt.SaveChangesAsync();
            await islem.CommitAsync();
        }
        catch (Exception hata) when (hata is DbUpdateException or System.Data.Common.DbException or TimeoutException)
        {
            // Aynı anda iki kayıt (çift tıklama / iki sekme) ya da veritabanına ulaşılamadı
            log.LogError(hata, "Kayıt tamamlanamadı.");
            vt.ChangeTracker.Clear();
            var varMi = false;
            try { varMi = await _kullanicilar.FindByEmailAsync(eposta) != null; } catch (Exception) { /* veritabanı hâlâ yok */ }
            if (varMi) ModelState.AddModelError(nameof(form.Eposta), $"'{eposta}' adresiyle kayıtlı bir hesap zaten var. Giriş yapmayı deneyin.");
            else ModelState.AddModelError("", "Şu anda kaydınızı tamamlayamadık. Yazdıklarınız duruyor; birkaç saniye sonra tekrar deneyin.");
            return View(form);
        }
        await _girisYonetici.SignInAsync(kullanici, isPersistent: false);   // kalıcı çerez sadece girişte "Beni hatırla" seçilirse (Çerez Politikası)

        // Rezervasyon için doğum tarihi / ehliyet bilgisi gerekli → profili tamamlamaya yönlendir
        Basarili("Hesabınız oluşturuldu! Rezervasyon yapabilmek için ehliyet bilgilerinizi tamamlayın.");
        return RedirectToAction("Duzenle", "Profil", new { donusAdresi = form.DonusAdresi });
    }

    // Çıkış düğmesi cihazda saklanan sayfalarda da durur (wwwroot/sw.js); tarayıcı kapanıp açılınca o sayfalardaki form
    // anahtarı eskir. Çıkışta bu yüzden form anahtarı yerine "istek bu siteden mi geldi" kontrolü yapılır (CSRF koruması sürer).
    [HttpPost, IgnoreAntiforgeryToken, Authorize]
    public async Task<IActionResult> Cikis()
    {
        if (!Guvenlik.AyniSitedenMi(Request)) return BadRequest();
        await _girisYonetici.SignOutAsync();
        Basarili("Çıkış yaptınız.");
        return RedirectToAction("Index", "AnaSayfa");
    }

    public IActionResult ErisimEngellendi() => View();

    // =====================================================================
    // ŞİFRE İŞLEMLERİ
    //   /Hesap/SifremiUnuttum → e-posta yazılır, 2 saat geçerli link gönderilir (Servisler/EpostaServisi.cs)
    //   /Hesap/SifreSifirla   → linkten gelinir, yeni şifre belirlenir
    //   /Hesap/YeniSifre      → admin geçici şifre verdiyse ilk girişte zorunlu
    // =====================================================================

    [HttpGet]
    public IActionResult SifremiUnuttum([FromServices] EpostaServisi eposta, [FromServices] IWebHostEnvironment ortam)
    {
        // E-posta ayarı yoksa (canlıda Brevo anahtarı girilmemişse) "link gönderildi" diye yanıltmak yerine
        // kişiye şifresini nasıl sıfırlatacağı yazılır: firmayı arar, admin "Geçici şifre ver" ile yardım eder.
        ViewBag.EpostaKapali = !eposta.Ayarli && !ortam.IsDevelopment();
        return View(new SifremiUnuttumFormu());
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(Guvenlik.HesapSiniri)]
    public async Task<IActionResult> SifremiUnuttum(SifremiUnuttumFormu form, [FromServices] EpostaServisi eposta,
        [FromServices] IWebHostEnvironment ortam, [FromServices] ILogger<HesapController> log, [FromServices] IMemoryCache bellek, [FromServices] IConfiguration ayar)
    {
        ViewBag.EpostaKapali = !eposta.Ayarli && !ortam.IsDevelopment();
        if (ViewBag.EpostaKapali) return RedirectToAction(nameof(SifremiUnuttum));
        if (!ModelState.IsValid) return View(form);

        // Güvenlik: e-posta kayıtlı olsa da olmasa da AYNI mesaj gösterilir (kimin üye olduğu öğrenilemesin)
        const string mesaj = "Bu e-posta adresi kayıtlıysa şifre sıfırlama linki gönderildi. Gelen kutunuzu (ve gereksiz klasörünü) kontrol edin; link 2 saat geçerlidir.";
        var kullanici = await _kullanicilar.FindByEmailAsync(form.Eposta.Trim());
        // Aynı adrese 1 dakikada en fazla bir e-posta (biri art arda basıp kişinin gelen kutusunu doldurmasın)
        var bekleme = $"sifirlama:{form.Eposta.Trim().ToLowerInvariant()}";
        if (kullanici != null && !bellek.TryGetValue(bekleme, out _))
        {
            bellek.Set(bekleme, true, TimeSpan.FromMinutes(1));
            var kod = await _kullanicilar.GeneratePasswordResetTokenAsync(kullanici);
            // Canlıda adres ayardan gelir (appsettings.Production.json → SiteAdresi): isteğin "Host" başlığı taklit edilip
            // e-postadaki bağlantı başka bir siteye yönlendirilemesin.
            var link = ayar["SiteAdresi"] is { Length: > 0 } site
                ? site.TrimEnd('/') + Url.Action(nameof(SifreSifirla), "Hesap", new { eposta = kullanici.Email, kod })
                : Url.Action(nameof(SifreSifirla), "Hesap", new { eposta = kullanici.Email, kod }, Request.Scheme)!;
            var gonderildi = await eposta.SifirlamaLinkiGonderAsync(kullanici.Email!, kullanici.Ad, link, _ayarlar.FirmaAdi);
            if (!gonderildi)
            {
                log.LogWarning("Şifre sıfırlama e-postası gönderilemedi: {Eposta}", kullanici.Email);
                // Bilgisayarda (Development) e-posta ayarı yoksa link ekranda gösterilir; canlıda asla gösterilmez
                if (ortam.IsDevelopment()) TempData["SifirlamaLinki"] = link;
            }
        }
        Basarili(mesaj);
        return RedirectToAction(nameof(SifremiUnuttum));
    }

    [HttpGet]
    public IActionResult SifreSifirla(string? eposta, string? kod)
    {
        if (string.IsNullOrEmpty(eposta) || string.IsNullOrEmpty(kod)) { Hata("Bağlantı eksik. Lütfen e-postadaki bağlantıyı yeniden açın."); return RedirectToAction(nameof(SifremiUnuttum)); }
        return View(new SifreSifirlaFormu { Eposta = eposta, Kod = kod });
    }

    [HttpPost, ValidateAntiForgeryToken, EnableRateLimiting(Guvenlik.HesapSiniri)]
    public async Task<IActionResult> SifreSifirla(SifreSifirlaFormu form)
    {
        if (!ModelState.IsValid) return View(form);
        var kullanici = await _kullanicilar.FindByEmailAsync(form.Eposta);
        var sonuc = kullanici == null ? IdentityResult.Failed() : await _kullanicilar.ResetPasswordAsync(kullanici, form.Kod, form.Sifre);
        if (!sonuc.Succeeded)
        {
            // Süresi dolmuş / kullanılmış link ya da şifre kuralı hatası
            var sifreHatalari = sonuc.Errors.Where(h => h.Code.StartsWith("Password")).ToList();
            if (sifreHatalari.Count > 0) { foreach (var h in sifreHatalari) ModelState.AddModelError(nameof(form.Sifre), h.Description); return View(form); }
            Hata("Bu bağlantının süresi dolmuş ya da daha önce kullanılmış. Yeni bir bağlantı isteyin.");
            return RedirectToAction(nameof(SifremiUnuttum));
        }
        kullanici!.SifreDegistirmeli = false;
        await _kullanicilar.UpdateAsync(kullanici);
        Basarili("Şifreniz değiştirildi. Yeni şifrenizle giriş yapabilirsiniz.");
        return RedirectToAction(nameof(Giris));
    }

    [HttpGet, Authorize]
    public IActionResult YeniSifre() => View(new YeniSifreFormu());

    [HttpPost, ValidateAntiForgeryToken, Authorize]
    public async Task<IActionResult> YeniSifre(YeniSifreFormu form)
    {
        if (!ModelState.IsValid) return View(form);
        var kullanici = await _kullanicilar.GetUserAsync(User);
        if (kullanici == null) return Challenge();

        var kod = await _kullanicilar.GeneratePasswordResetTokenAsync(kullanici);
        var sonuc = await _kullanicilar.ResetPasswordAsync(kullanici, kod, form.Sifre);
        if (!sonuc.Succeeded) { foreach (var h in sonuc.Errors) ModelState.AddModelError(nameof(form.Sifre), h.Description); return View(form); }

        kullanici.SifreDegistirmeli = false;
        await _kullanicilar.UpdateAsync(kullanici);
        await _girisYonetici.RefreshSignInAsync(kullanici);   // "şifresini değiştirmeli" bilgisi çerezden de silinsin
        Basarili($"Şifreniz kaydedildi. Hoş geldiniz, {kullanici.Ad}!");
        return await YonetimdeMiAsync(kullanici) ? RedirectToAction("Index", "Panel", new { area = "Yonetim" }) : RedirectToAction("Index", "AnaSayfa");
    }

    /// <summary>Bu e-posta yönetim paneline girebilen birine mi ait? (Sunum modunda giriş izni için)</summary>
    private async Task<bool> PersonelMiAsync(string eposta)
    {
        var kullanici = await _kullanicilar.FindByEmailAsync(eposta);
        return kullanici != null && await YonetimdeMiAsync(kullanici);
    }

    /// <summary>Süper admin, admin ya da personel mi? (veritabanındaki rollerine bakar)</summary>
    private async Task<bool> YonetimdeMiAsync(Kullanici kullanici)
        => (await _kullanicilar.GetRolesAsync(kullanici)).Any(r => r is Roller.SuperAdmin or Roller.Admin or Roller.Personel);
}
