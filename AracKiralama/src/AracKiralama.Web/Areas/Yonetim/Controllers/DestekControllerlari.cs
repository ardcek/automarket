// ============================================================================
// CANLI DESTEK ve HAZIR YANITLAR (Admin, Personel ve Süper Admin kullanır)
//   /Yonetim/Destek         → gelen kutusu + yazışma (tek sayfa; veriler JSON ile gelir: wwwroot/js/destek.js)
//   /Yonetim/HazirYanitlar  → temsilcinin tek tıkla yazdığı metinler
// Asistanın cevaplayamadığı ya da "temsilci" isteyen ziyaretçiler burada "Bekliyor" olarak görünür.
// ============================================================================
using System.ComponentModel.DataAnnotations;
using AracKiralama.Controllers;
using AracKiralama.Modeller;
using AracKiralama.Servisler;
using AracKiralama.Veri;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Areas.Yonetim.Controllers;

public class DestekMesajIstegi
{
    [Required, MaxLength(4000)] public string Metin { get; set; } = "";
    public bool Not { get; set; }
}

public class EngelIstegi
{
    public string Sure { get; set; } = "";
    public string Sebep { get; set; } = "";
    [MaxLength(300)] public string? Not { get; set; }
    public bool IpDahil { get; set; } = true;
}

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class DestekController(VeriTabani vt, SohbetServisi sohbet, SohbetMerkezi merkez, YasakServisi yasaklar) : YonetimController
{
    public async Task<IActionResult> Index(int? id)
    {
        ViewBag.Acilacak = id;
        ViewBag.Ben = await BenAsync();
        ViewBag.HazirYanitlar = await vt.HazirYanitlar.Where(h => h.Aktif).OrderBy(h => h.Grup).ThenBy(h => h.Sira).ThenBy(h => h.Baslik).AsNoTracking().ToListAsync();
        return View();
    }

    private async Task<Kullanici> BenAsync() => await vt.Users.FirstAsync(k => k.Id == KullaniciId);

    /// <summary>Menüdeki rozet ve yeni görüşme uyarısı: değişiklik olana kadar bekler (veritabanına gitmez).</summary>
    [HttpGet]
    public async Task<IActionResult> Bekle(long surum)
    {
        if (!await merkez.BekleAsync(SohbetMerkezi.Panel, surum, TimeSpan.FromSeconds(25), HttpContext.RequestAborted)) return NoContent();
        var yeni = merkez.Surum(SohbetMerkezi.Panel);
        return Json(new
        {
            surum = yeni,
            bekleyen = await vt.SohbetGorusmeleri.CountAsync(g => g.Durum == SohbetDurumu.Bekliyor),
            benim = await vt.SohbetGorusmeleri.CountAsync(g => g.Durum == SohbetDurumu.Canli && g.UstlenenId == KullaniciId && g.OkunmamisTemsilci > 0)
        });
    }

    /// <summary>Gelen kutusu. durum: acik (bekleyen + görüşülen) · asistan · kapali</summary>
    [HttpGet]
    public async Task<IActionResult> Liste(string durum = "acik", string? arama = null)
    {
        var s = vt.SohbetGorusmeleri.AsNoTracking();
        s = durum switch
        {
            "asistan" => s.Where(g => g.Durum == SohbetDurumu.Asistan),
            "kapali" => s.Where(g => g.Durum == SohbetDurumu.Kapali),
            _ => s.Where(g => g.Durum == SohbetDurumu.Bekliyor || g.Durum == SohbetDurumu.Canli)
        };
        if (!string.IsNullOrWhiteSpace(arama))
        {
            var a = arama.Trim().ToLower();
            s = s.Where(g => (g.Ad != null && g.Ad.ToLower().Contains(a)) || (g.Konu != null && g.Konu.ToLower().Contains(a)) || (g.Kullanici != null && (g.Kullanici.Ad + " " + g.Kullanici.Soyad).ToLower().Contains(a)));
        }
        var liste = await s.Include(g => g.Kullanici).Include(g => g.Ustlenen).OrderByDescending(g => g.SonMesajTarihi).Take(80).ToListAsync();
        var idler = liste.Select(g => g.Id).ToList();
        var sonlar = (await vt.SohbetMesajlari.Where(m => idler.Contains(m.GorusmeId) && m.Gonderen != SohbetGonderen.Not && m.Gonderen != SohbetGonderen.Sistem)
                .GroupBy(m => m.GorusmeId).Select(x => x.Max(m => m.Id)).ToListAsync()) is { Count: > 0 } sonIdler
            ? await vt.SohbetMesajlari.Where(m => sonIdler.Contains(m.Id)).AsNoTracking().ToDictionaryAsync(m => m.GorusmeId) : new();
        return Json(liste
            .OrderByDescending(g => g.Durum == SohbetDurumu.Bekliyor).ThenByDescending(g => g.OkunmamisTemsilci > 0).ThenByDescending(g => g.SonMesajTarihi)
            .Select(g => new
            {
                id = g.Id, ad = g.GorunenAd, uye = g.KullaniciId != null, durum = g.Durum.ToString().ToLowerInvariant(), konu = g.Konu,
                temsilci = g.Ustlenen?.Ad, benim = g.UstlenenId == KullaniciId, okunmamis = g.OkunmamisTemsilci, puan = g.Puan,
                son = sonlar.TryGetValue(g.Id, out var m) ? (m.Gonderen == SohbetGonderen.Musteri ? "" : m.Gonderen == SohbetGonderen.Temsilci ? $"{m.GonderenAdi}: " : "Asistan: ") + m.Metin[..Math.Min(90, m.Metin.Length)] : "",
                tarih = g.SonMesajTarihi.Date == DateTime.Today ? g.SonMesajTarihi.ToString("HH:mm") : g.SonMesajTarihi.ToString("dd.MM"),
                bekleme = g.Durum == SohbetDurumu.Bekliyor && g.BeklemeBasladi != null ? (int)(DateTime.Now - g.BeklemeBasladi.Value).TotalMinutes : 0
            }));
    }

    [HttpGet]
    public async Task<IActionResult> Gorusme(int id, int son = 0)
    {
        var surum = merkez.Surum(id);
        var g = await vt.SohbetGorusmeleri.Include(x => x.Kullanici).Include(x => x.Ustlenen).FirstOrDefaultAsync(x => x.Id == id);
        if (g == null) return NotFound();
        if (g.OkunmamisTemsilci > 0 && (g.UstlenenId == null || g.UstlenenId == KullaniciId))
        {
            g.OkunmamisTemsilci = 0;
            await vt.SaveChangesAsync();
        }
        var mesajlar = await vt.SohbetMesajlari.Where(m => m.GorusmeId == id && m.Id > son).OrderBy(m => m.Id).AsNoTracking().ToListAsync();
        var yasak = await yasaklar.BulAsync(g.SonIp, g.KullaniciId, g.AnahtarOzeti);
        var oncekiYasak = await vt.SohbetYasaklari.CountAsync(y => y.AnahtarOzeti == g.AnahtarOzeti || (g.KullaniciId != null && y.KullaniciId == g.KullaniciId) || (g.SonIp != null && y.Ip == g.SonIp));
        var kiralama = g.KullaniciId == null ? 0 : await vt.Rezervasyonlar.CountAsync(r => r.MusteriId == g.KullaniciId && r.Durum == RezervasyonDurumu.Tamamlandi);
        return Json(new
        {
            id = g.Id, surum, ad = g.GorunenAd, isim = g.Kullanici?.Ad ?? g.Ad, uye = g.KullaniciId, eposta = g.Kullanici?.Email, telefon = g.Kullanici?.PhoneNumber, kiralama,
            durum = g.Durum.ToString().ToLowerInvariant(), temsilci = g.Ustlenen?.Ad, benim = g.UstlenenId == KullaniciId, sayfa = g.SonSayfa,
            ip = g.SonIp, ipEngellenebilir = YasakServisi.IpEngellenebilir(g.SonIp), ipBenim = g.SonIp != null && g.SonIp == Yardimcilar.Guvenlik.IstemciIp(HttpContext),
            yasak = yasak == null ? null : $"{yasak.SureYazisi} · {yasak.Sebep}", yasakId = yasak?.Id, oncekiYasak,
            baslangic = g.BaslangicTarihi.ToString("dd.MM.yyyy HH:mm"), puan = g.Puan, puanNotu = g.PuanNotu,
            yaziyor = merkez.YaziyorMu(id, temsilci: false), mesajlar = mesajlar.Select(SohbetServisi.Gorunum)
        });
    }

    /// <summary>Açık olan görüşmede yeni mesaj bekler.</summary>
    [HttpGet]
    public async Task<IActionResult> GorusmeBekle(int id, long surum, int son)
        => await merkez.BekleAsync(id, surum, TimeSpan.FromSeconds(25), HttpContext.RequestAborted) ? await Gorusme(id, son) : NoContent();

    [HttpPost]
    public async Task<IActionResult> Ustlen(int id)
        => await sohbet.UstlenAsync(id, await BenAsync()) ? Json(new { tamam = true }) : Conflict(new { hata = "Bu görüşmeyi az önce başka bir temsilci üstlendi." });

    [HttpPost]
    public async Task<IActionResult> Mesaj(int id, [FromBody] DestekMesajIstegi istek, int son = 0)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(istek.Metin)) return BadRequest(new { hata = "Mesaj boş." });
        if (await BulAsync(id) is not { } g) return NotFound();
        if (!istek.Not && g.UstlenenId != null && g.UstlenenId != KullaniciId)
            return Conflict(new { hata = "Bu görüşmeyi başka bir temsilci yürütüyor. Önce o bırakmalı; not ekleyebilirsiniz." });
        if (!istek.Not && await yasaklar.BulAsync(g.SonIp, g.KullaniciId, g.AnahtarOzeti) != null)
            return Conflict(new { hata = "Bu kişi engelli. Yazışmak için önce engeli kaldırın; not ekleyebilirsiniz." });
        await sohbet.TemsilciMesajiAsync(g, await BenAsync(), istek.Metin, istek.Not);
        return await Gorusme(id, son);
    }

    [HttpPost]
    public IActionResult Yaziyor(int id) { merkez.Yaziyor(id, temsilci: true); return NoContent(); }

    [HttpPost]
    public async Task<IActionResult> Birak(int id)
    {
        if (await BulAsync(id) is not { } g) return NotFound();
        await sohbet.BirakAsync(g, await BenAsync());
        return Json(new { tamam = true });
    }

    [HttpPost]
    public async Task<IActionResult> Kapat(int id)
    {
        if (await BulAsync(id) is not { } g) return NotFound();
        await sohbet.KapatAsync(g, await BenAsync());
        return Json(new { tamam = true });
    }

    // ---------------------------------------------------------------- ENGELLEME (Admin, Personel ve Süper Admin)
    [HttpPost]
    public async Task<IActionResult> Engelle(int id, [FromBody] EngelIstegi istek)
    {
        if (!ModelState.IsValid) return BadRequest(new { hata = "Not en fazla 300 karakter olabilir." });
        if (await BulAsync(id) is not { } g) return NotFound();
        var (tamam, mesaj) = await sohbet.EngelleAsync(g, await BenAsync(), istek.Sure, istek.Sebep, istek.Not, istek.IpDahil);
        return tamam ? Json(new { mesaj }) : BadRequest(new { hata = mesaj });
    }

    [HttpPost]
    public async Task<IActionResult> EngelKaldir(int id)
        => await sohbet.EngelKaldirAsync(id, await BenAsync()) ? Json(new { mesaj = "Engel kaldırıldı." }) : NotFound(new { hata = "Engel bulunamadı." });

    /// <summary>Engelliler listesi: geçerli olanlar üstte, son 50 geçmiş altta.</summary>
    [HttpGet]
    public async Task<IActionResult> Yasaklar()
    {
        var simdi = DateTime.Now;
        var liste = await vt.SohbetYasaklari.AsNoTracking().OrderByDescending(y => y.Baslangic).Take(150).ToListAsync();
        return Json(liste.OrderByDescending(y => y.Gecerli(simdi)).ThenByDescending(y => y.Baslangic).Select(y => new
        {
            id = y.Id, ad = y.KisiAdi, ip = y.Ip, uye = y.KullaniciId, sebep = y.Sebep, not = y.Not, sonMesaj = y.SonMesaj, gorusme = y.GorusmeId, gecerli = y.Gecerli(simdi),
            sure = y.KaldirilmaTarihi != null ? $"Kaldırıldı: {y.KaldiranAdi}" : y.Gecerli(simdi) ? y.SureYazisi : "Süresi doldu", engelleyen = y.EngelleyenAdi, tarih = y.Baslangic.ToString("dd.MM.yyyy HH:mm")
        }));
    }

    private Task<SohbetGorusmesi?> BulAsync(int id) => vt.SohbetGorusmeleri.Include(g => g.Kullanici).FirstOrDefaultAsync(g => g.Id == id);

    /// <summary>Marka, telefon gibi hazır yanıt yer tutucuları (destek.js doldurur).</summary>
    public static Dictionary<string, string> YerTutucular(SiteAyarlari a) => new()
    {
        ["marka"] = a.DestekMarkasi, ["firma"] = a.FirmaAdi, ["telefon"] = a.Telefon, ["eposta"] = a.Eposta, ["saatler"] = a.CalismaSaatleri
    };
}

public class HazirYanitlarController(VeriTabani vt) : YonetimController
{
    public async Task<IActionResult> Index() => View(await vt.HazirYanitlar.OrderBy(h => h.Grup).ThenBy(h => h.Sira).ThenBy(h => h.Baslik).AsNoTracking().ToListAsync());

    public IActionResult Ekle() => View("Form", new HazirYanit { Sira = 50 });

    public async Task<IActionResult> Duzenle(int id) => await vt.HazirYanitlar.FindAsync(id) is { } h ? View("Form", h) : NotFound();

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Kaydet(HazirYanit form)
    {
        if (!ModelState.IsValid) return View("Form", form);
        var kayit = form.Id == 0 ? vt.HazirYanitlar.Add(new HazirYanit()).Entity : await vt.HazirYanitlar.FindAsync(form.Id);
        if (kayit == null) return NotFound();
        (kayit.Grup, kayit.Baslik, kayit.Metin, kayit.Sira, kayit.Aktif) = (form.Grup.Trim(), form.Baslik.Trim(), form.Metin.Trim(), form.Sira, form.Aktif);
        await vt.SaveChangesAsync();
        Basarili("Hazır yanıt kaydedildi.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sil(int id)
    {
        await vt.HazirYanitlar.Where(h => h.Id == id).ExecuteDeleteAsync();
        Basarili("Hazır yanıt silindi.");
        return RedirectToAction(nameof(Index));
    }
}

/// <summary>Yardım penceresinde basılan hazır sorular (Yönetim → Canlı Destek → Hazır sorular).</summary>
public class DestekSorulariController(VeriTabani vt, DestekSorulari sorular) : YonetimController
{
    public async Task<IActionResult> Index() => View(await vt.DestekSorulari.OrderBy(s => s.Sira).ThenBy(s => s.Id).AsNoTracking().ToListAsync());

    public async Task<IActionResult> Ekle(string? grup) => View("Form", await FormAsync(new DestekSorusu { Grup = grup ?? "", Sira = 500 }));

    public async Task<IActionResult> Duzenle(int id) => await vt.DestekSorulari.FindAsync(id) is { } s ? View("Form", await FormAsync(s)) : NotFound();

    private async Task<DestekSorusu> FormAsync(DestekSorusu s)
    {
        ViewBag.Gruplar = await vt.DestekSorulari.Select(x => x.Grup).Distinct().OrderBy(x => x).ToListAsync();
        return s;
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Kaydet(DestekSorusu form)
    {
        if (!ModelState.IsValid) return View("Form", await FormAsync(form));
        var k = form.Id == 0 ? vt.DestekSorulari.Add(new DestekSorusu()).Entity : await vt.DestekSorulari.FindAsync(form.Id);
        if (k == null) return NotFound();
        (k.Grup, k.Ikon, k.Soru, k.Cevap) = (form.Grup.Trim(), form.Ikon?.Trim(), form.Soru.Trim(), form.Cevap.Replace("\r", "").Trim());
        (k.DugmeYazi, k.DugmeAdres, k.Anahtarlar, k.OneCikan, k.Sira, k.Aktif) = (form.DugmeYazi?.Trim(), form.DugmeAdres?.Trim(), form.Anahtarlar?.Trim(), form.OneCikan, form.Sira, form.Aktif);
        await vt.SaveChangesAsync();
        sorular.Yenile();
        Basarili("Soru kaydedildi. Yardım penceresinde en geç 2 dakika içinde görünür.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Sil(int id)
    {
        await vt.DestekSorulari.Where(s => s.Id == id).ExecuteDeleteAsync();
        sorular.Yenile();
        Basarili("Soru silindi.");
        return RedirectToAction(nameof(Index));
    }
}
