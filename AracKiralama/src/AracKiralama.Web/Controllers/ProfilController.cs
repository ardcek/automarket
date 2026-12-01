// ============================================================================
// PROFİL ("Hesabım"): rezervasyonlarım, profil/ehliyet bilgileri, iptal, sözleşme
//   /Profil  ·  /Profil/Duzenle  ·  /Profil/Sifre  ·  /Profil/IptalEt/5 (POST)  ·  /Profil/Sozlesme/5
// ============================================================================
using AracKiralama.FormModelleri;
using AracKiralama.Modeller;
using AracKiralama.Servisler;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Controllers;

[Authorize]
public class ProfilController : TemelController
{
    private readonly VeriTabani _vt;
    private readonly UserManager<Kullanici> _kullanicilar;
    private readonly RezervasyonServisi _rezervasyonlar;
    private readonly SozlesmeServisi _sozlesme;
    private readonly MusteriBilgisiServisi _musteriBilgileri;

    public ProfilController(VeriTabani vt, UserManager<Kullanici> kullanicilar, RezervasyonServisi rezervasyonlar, SozlesmeServisi sozlesme,
        MusteriBilgisiServisi musteriBilgileri)
    {
        _vt = vt;
        _kullanicilar = kullanicilar;
        _rezervasyonlar = rezervasyonlar;
        _sozlesme = sozlesme;
        _musteriBilgileri = musteriBilgileri;
    }

    public async Task<IActionResult> Index()
    {
        var kullanici = await _kullanicilar.GetUserAsync(User);
        if (kullanici == null) return Challenge();

        var hepsi = await _vt.Rezervasyonlar.Where(r => r.MusteriId == kullanici.Id)
            .Include(r => r.Arac).ThenInclude(a => a!.Marka).Include(r => r.AlisSube).Include(r => r.IadeSube)
            .OrderByDescending(r => r.BaslangicTarihi).AsNoTracking().ToListAsync();

        var aktifDurumlar = new[] { RezervasyonDurumu.OnayBekliyor, RezervasyonDurumu.Onaylandi, RezervasyonDurumu.Kirada };
        return View(new ProfilSayfasi
        {
            Kullanici = kullanici,
            Aktifler = hepsi.Where(r => aktifDurumlar.Contains(r.Durum)).OrderBy(r => r.BaslangicTarihi).ToList(),
            Gecmis = hepsi.Where(r => !aktifDurumlar.Contains(r.Durum)).ToList(),
        });
    }

    [HttpGet]
    public async Task<IActionResult> Duzenle(string? donusAdresi)
    {
        var k = await _kullanicilar.GetUserAsync(User);
        if (k == null) return Challenge();
        return View(new ProfilFormu
        {
            Ad = k.Ad, Soyad = k.Soyad, Eposta = k.Email, Telefon = k.PhoneNumber, TcNo = k.TcNo,
            DogumTarihi = k.DogumTarihi, EhliyetNo = k.EhliyetNo, EhliyetTarihi = k.EhliyetTarihi, DonusAdresi = donusAdresi,
            // Panelden eklenen bilgiler (Meslek vb.) ve müşterinin kayıtlı cevapları
            Alanlar = await _musteriBilgileri.AlanlarAsync(),
            Alan = (await _musteriBilgileri.DegerlerAsync(k.Id)).ToDictionary(d => d.Key, d => (string?)d.Value),
        });
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Duzenle(ProfilFormu form)
    {
        if (form.DogumTarihi > DateTime.Today.AddYears(-18)) ModelState.AddModelError(nameof(form.DogumTarihi), "18 yaşından küçükler kayıt olamaz.");
        if (form.EhliyetTarihi > DateTime.Today) ModelState.AddModelError(nameof(form.EhliyetTarihi), "Ehliyet tarihi gelecekte olamaz.");

        var k = await _kullanicilar.GetUserAsync(User);
        if (k == null) return Challenge();
        form.Alanlar = await _musteriBilgileri.AlanlarAsync();
        foreach (var hata in MusteriBilgisiServisi.Hatalar(form.Alanlar, form.Alan)) ModelState.AddModelError("", hata);
        if (!ModelState.IsValid) { form.Eposta = k.Email; return View(form); }

        k.Ad = form.Ad.Trim();
        k.Soyad = form.Soyad.Trim();
        k.PhoneNumber = form.Telefon;
        k.TcNo = string.IsNullOrWhiteSpace(form.TcNo) ? null : form.TcNo;
        k.DogumTarihi = form.DogumTarihi;
        k.EhliyetNo = form.EhliyetNo;
        k.EhliyetTarihi = form.EhliyetTarihi;
        await _kullanicilar.UpdateAsync(k);
        await _musteriBilgileri.KaydetAsync(k.Id, form.Alanlar, form.Alan);   // Meslek vb. cevaplar

        Basarili("Profil bilgileriniz güncellendi.");
        if (!string.IsNullOrEmpty(form.DonusAdresi) && Url.IsLocalUrl(form.DonusAdresi)) return Redirect(form.DonusAdresi);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> IptalEt(int id)
    {
        try
        {
            await _rezervasyonlar.IptalEtAsync(id, KullaniciId, personelMi: false);
            var ucret = await _vt.Rezervasyonlar.Where(r => r.Id == id).Select(r => r.IptalUcreti).FirstAsync();
            Basarili(ucret > 0 ? $"Rezervasyonunuz iptal edildi. Alış saatine az kaldığı için {Bicim.Para(ucret)} iptal ücreti uygulanır." : "Rezervasyonunuz ücretsiz olarak iptal edildi.");
        }
        catch (IsKuraliHatasi hata)
        {
            Hata(hata.Message);
        }
        return RedirectToAction(nameof(Index));
    }

    // ---- KVKK m.11: kişinin kendisi hakkında tutulan verilerin kopyası (JSON dosyası) ----
    [HttpGet]
    public async Task<IActionResult> Verilerim()
    {
        var k = await _kullanicilar.GetUserAsync(User);
        if (k == null) return Challenge();
        var veri = new
        {
            olusturulma = DateTime.Now,
            kimlik = new { k.Ad, k.Soyad, k.TcNo, k.DogumTarihi },
            iletisim = new { eposta = k.Email, telefon = k.PhoneNumber },
            surucuBelgesi = new { k.EhliyetNo, k.EhliyetTarihi },
            uyelik = new { k.KayitTarihi, k.SonGiris },
            digerBilgiler = await _vt.MusteriAlanDegerleri.Where(d => d.KullaniciId == k.Id).Select(d => new { soru = d.Alan!.Ad, cevap = d.Deger }).ToListAsync(),
            beyanlar = (await _vt.OnayKayitlari.Where(o => o.KullaniciId == k.Id).AsNoTracking().ToListAsync()).Select(o => new { tur = o.Tur.Ad(), o.Verildi, o.MetinSurumu, o.Tarih, o.Ip }),
            rezervasyonlar = (await _vt.Rezervasyonlar.Where(r => r.MusteriId == k.Id).Include(r => r.Arac).ThenInclude(a => a!.Marka).Include(r => r.Odemeler).AsNoTracking().ToListAsync())
                .Select(r => new { r.Kod, arac = r.Arac!.TamAd, r.BaslangicTarihi, r.BitisTarihi, durum = r.Durum.Ad(), r.TeslimKm, r.IadeKm, r.ToplamTutar, odemeler = r.Odemeler.Select(o => new { o.Tarih, o.Tutar, tur = o.Tur.Ad(), yontem = o.Yontem.Ad() }) }),
            canliDestek = (await _vt.SohbetMesajlari.Where(m => m.Gorusme!.KullaniciId == k.Id && m.Gonderen != SohbetGonderen.Not).OrderBy(m => m.Id).AsNoTracking().ToListAsync())
                .Select(m => new { kim = m.Gonderen.ToString(), m.Metin, m.Tarih }),
        };
        var secenek = new System.Text.Json.JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        return File(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(veri, secenek), "application/json", $"verilerim-{DateTime.Today:yyyy-MM-dd}.json");
    }

    // ---- Şifremi değiştir: /Profil/Sifre ----
    [HttpGet]
    public IActionResult Sifre() => View(new SifreDegistirFormu());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sifre(SifreDegistirFormu form, [FromServices] SignInManager<Kullanici> giris)
    {
        if (!ModelState.IsValid) return View(form);
        var k = await _kullanicilar.GetUserAsync(User);
        if (k == null) return Challenge();

        var sonuc = await _kullanicilar.ChangePasswordAsync(k, form.MevcutSifre, form.YeniSifre);
        if (!sonuc.Succeeded)
        {
            foreach (var h in sonuc.Errors)
                ModelState.AddModelError(h.Code == "PasswordMismatch" ? nameof(form.MevcutSifre) : nameof(form.YeniSifre),
                    h.Code == "PasswordMismatch" ? "Şu anki şifreniz hatalı." : h.Description);
            return View(form);
        }
        await giris.RefreshSignInAsync(k);   // oturum açık kalsın
        Basarili("Şifreniz değiştirildi.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Müşteri sadece KENDİ rezervasyonunun sözleşmesini açabilir.</summary>
    public async Task<IActionResult> Sozlesme(int id)
    {
        var rezervasyon = await _vt.Rezervasyonlar.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id && r.MusteriId == KullaniciId);
        if (rezervasyon == null) return NotFound();
        var pdf = await _sozlesme.OlusturAsync(id);
        return pdf == null ? NotFound() : PdfGoster(pdf, $"Sozlesme-{rezervasyon.Kod}.pdf");
    }
}
