// ============================================================================
// SOHBET (müşteri tarafı) — sitenin sağ altındaki asistan penceresi. JSON döner, sayfası yoktur.
//   GET  /Sohbet/Durum            → sohbet var mı, mesajlar
//   GET  /Sohbet/Bekle?surum=..   → yeni mesaj gelene kadar bekler (en çok 25 sn, veritabanına gitmez)
//   GET  /Sohbet/Sorular          → basılan hazır sorular (panelden: Hazır sorular)
//   POST /Sohbet/Mesaj · Temsilci · Yaziyor · Bitir · Yeni · Puan · Oy
// Engelli kişi (Servisler/Sohbet/YasakServisi.cs) soruları okuyabilir ama yazamaz, temsilciye bağlanamaz.
// Güvenlik:
//   • Görüşme numarası alınmaz; kimlik HttpOnly çerezdeki rastgele anahtardır (Servisler/Sohbet/SohbetServisi.cs).
//   • CSRF: POST'lar "X-Sohbet: 1" başlığı ister. Başka site bu başlığı ekleyemez (tarayıcı izin sormadan göndermez).
//   • Hız sınırı: Yardimcilar/Guvenlik.cs → SohbetSiniri.
// Pencere: Views/Shared/_Asistan.cshtml + wwwroot/js/asistan.js + wwwroot/css/asistan.css
// ============================================================================
using System.ComponentModel.DataAnnotations;
using AracKiralama.Modeller;
using AracKiralama.Servisler;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Controllers;

public class SohbetMesajIstegi
{
    [Required, MaxLength(4000)] public string Metin { get; set; } = "";
    [MaxLength(300)] public string? Sayfa { get; set; }
}
public class SohbetTemsilciIstegi
{
    [MaxLength(300)] public string? Soru { get; set; }
    [MaxLength(300)] public string? Sayfa { get; set; }
}
public class SohbetPuanIstegi
{
    public int Puan { get; set; }
    [MaxLength(600)] public string? Not { get; set; }
}

[IgnoreAntiforgeryToken]   // yerine X-Sohbet başlığı (aşağıda)
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SohbetController(SohbetServisi sohbet, SohbetMerkezi merkez, VeriTabani vt, SiteAyarlari ayarlar, YasakServisi yasaklar, DestekSorulari sorular) : TemelController
{
    public const string Cerez = "rota-sohbet";

    public override void OnActionExecuting(ActionExecutingContext baglam)
    {
        if (!ayarlar.AsistanGoster) { baglam.Result = NotFound(); return; }
        if (HttpMethods.IsPost(Request.Method) && Request.Headers["X-Sohbet"] != "1") baglam.Result = StatusCode(400, new { hata = "Geçersiz istek." });
    }

    /// <summary>Bu ziyaretçi sohbetten engelli mi? Yönetim ekibine engel uygulanmaz.</summary>
    private Task<SohbetYasagi?> YasakAsync()
        => User.IsInRole(Roller.Admin) || User.IsInRole(Roller.Personel) ? Task.FromResult<SohbetYasagi?>(null)
            : yasaklar.BulAsync(Guvenlik.IstemciIp(HttpContext), UyeId, SohbetServisi.AnahtarGecerli(Anahtar) ? SohbetServisi.Ozet(Anahtar!) : null);

    private async Task<IActionResult?> EngelCevabiAsync()
        => await YasakAsync() is { } y ? StatusCode(403, new { hata = YasakServisi.Mesaj(y, ayarlar), yasak = true }) : null;

    /// <summary>Konu başlıkları ve soruları. 2 dakika tarayıcıda da saklanır.</summary>
    [HttpGet, ResponseCache(Duration = 120, Location = ResponseCacheLocation.Client, NoStore = false)]
    public async Task<IActionResult> Sorular()
        => Json((await sorular.ListeAsync()).GroupBy(s => s.Grup).Select(g => new
        {
            grup = g.Key, ikon = g.Select(s => s.Ikon).FirstOrDefault(i => !string.IsNullOrEmpty(i)) ?? "bi-question-circle",
            sorular = g.Select(s => new { id = s.Id, soru = s.Soru, cevap = s.Cevap, adres = s.DugmeAdres, adresYazi = s.DugmeYazi, one = s.OneCikan, es = s.Anahtarlar })
        }));

    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Oy(int id, bool evet)
    {
        if (evet) await vt.DestekSorulari.Where(s => s.Id == id).ExecuteUpdateAsync(u => u.SetProperty(s => s.EvetSayisi, s => s.EvetSayisi + 1));
        else await vt.DestekSorulari.Where(s => s.Id == id).ExecuteUpdateAsync(u => u.SetProperty(s => s.HayirSayisi, s => s.HayirSayisi + 1));
        return NoContent();
    }

    /// <summary>Kapanmış görüşmeden sonra baştan başla. Engelli kişinin çerezi silinmez (engel onunla da tanınır).</summary>
    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Yeni()
    {
        if (await EngelCevabiAsync() is { } engel) return engel;
        var g = await sohbet.BulAsync(Anahtar, UyeId);
        if (g is { Durum: not SohbetDurumu.Kapali }) await sohbet.BitirAsync(g);
        Response.Cookies.Delete(Cerez, new CookieOptions { Path = "/" });
        return Json(new { tamam = true });
    }

    private string? Anahtar => Request.Cookies[Cerez];
    private string? UyeId => User.Identity?.IsAuthenticated == true ? KullaniciId : null;

    [HttpGet]
    public async Task<IActionResult> Durum()
    {
        var g = Request.Cookies.ContainsKey(Cerez) ? await sohbet.BulAsync(Anahtar, UyeId) : null;
        var ad = g?.Kullanici?.Ad ?? g?.Ad;
        if (g == null && UyeId != null) ad = await vt.Users.Where(k => k.Id == UyeId).Select(k => k.Ad).FirstOrDefaultAsync();
        if (g == null)
            return Json(new { basladi = false, karsilama = SohbetServisi.Karsilama(ad, ayarlar), dugmeler = AsistanServisi.HizliSorular, adSor = ad == null, ad, yasak = await YasakAsync() is { } y ? YasakServisi.Mesaj(y, ayarlar) : null });
        return Json(await GorunumAsync(g, 0));
    }

    [HttpGet]
    public async Task<IActionResult> Bekle(long surum, int son)
    {
        if (await sohbet.NumaraAsync(Anahtar, UyeId) is not { } id) return NotFound(new { hata = "Sohbet bulunamadı." });
        if (!await merkez.BekleAsync(id, surum, TimeSpan.FromSeconds(25), HttpContext.RequestAborted)) return NoContent();
        var g = await sohbet.BulAsync(Anahtar, UyeId);
        return g == null ? NotFound(new { hata = "Sohbet bulunamadı." }) : Json(await GorunumAsync(g, son));
    }

    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Mesaj([FromBody] SohbetMesajIstegi istek, int son = 0)
    {
        if (!ModelState.IsValid || string.IsNullOrWhiteSpace(istek.Metin)) return StatusCode(400, new { hata = "Mesaj boş." });
        if (await EngelCevabiAsync() is { } engel) return engel;
        var g = await AcikGorusmeAsync();
        await sohbet.MusteriMesajiAsync(g, istek.Metin, istek.Sayfa);
        return Json(await GorunumAsync(g, son));
    }

    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Temsilci([FromBody] SohbetTemsilciIstegi? istek, int son = 0)
    {
        if (await EngelCevabiAsync() is { } engel) return engel;
        if (!ModelState.IsValid) return StatusCode(400, new { hata = "Geçersiz istek." });
        var g = await AcikGorusmeAsync();
        await sohbet.TemsilciIsteAsync(g, istek?.Soru, istek?.Sayfa);
        return Json(await GorunumAsync(g, son));
    }

    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Yaziyor()
    {
        if (await sohbet.NumaraAsync(Anahtar, UyeId) is { } id) merkez.Yaziyor(id, temsilci: false);
        return NoContent();
    }

    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Bitir(int son = 0)
    {
        var g = await sohbet.BulAsync(Anahtar, UyeId);
        if (g == null) return NotFound(new { hata = "Sohbet bulunamadı." });
        await sohbet.BitirAsync(g);
        return Json(await GorunumAsync(g, son));
    }

    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Puan([FromBody] SohbetPuanIstegi istek)
    {
        var g = await sohbet.BulAsync(Anahtar, UyeId);
        if (g == null || g.Durum != SohbetDurumu.Kapali || !ModelState.IsValid) return StatusCode(400, new { hata = "Puan verilemedi." });
        await sohbet.PuanlaAsync(g, istek.Puan, istek.Not);
        return Json(new { tamam = true });
    }

    /// <summary>Süren görüşme; yoksa ya da kapanmışsa yenisi (adını tekrar sormadan).</summary>
    private async Task<SohbetGorusmesi> AcikGorusmeAsync()
    {
        var g = await sohbet.BulAsync(Anahtar, UyeId);
        if (g == null || g.Durum == SohbetDurumu.Kapali) g = await BaslatAsync(g?.Ad);
        g.SonIp = Guvenlik.IstemciIp(HttpContext);   // işlemle birlikte kaydedilir (engelleme için)
        return g;
    }

    private async Task<SohbetGorusmesi> BaslatAsync(string? bilinenAd)
    {
        var anahtar = SohbetServisi.YeniAnahtar();
        var g = await sohbet.BaslatAsync(anahtar, UyeId, bilinenAd);
        Response.Cookies.Append(Cerez, anahtar, new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax, IsEssential = true, MaxAge = TimeSpan.FromDays(30), Path = "/"
        });
        return g;
    }

    private async Task<object> GorunumAsync(SohbetGorusmesi g, int son)
    {
        var surum = merkez.Surum(g.Id);   // mesajlardan ÖNCE okunur: arada yeni mesaj gelirse bir sonraki beklemede yakalanır
        var mesajlar = await vt.SohbetMesajlari.Where(m => m.GorusmeId == g.Id && m.Id > son && m.Gonderen != SohbetGonderen.Not)
            .OrderBy(m => m.Id).AsNoTracking().ToListAsync();
        return new
        {
            basladi = true,
            surum,
            durum = g.Durum.ToString().ToLowerInvariant(),
            temsilci = g.Ustlenen?.Ad ?? (g.UstlenenId == null ? null : await vt.Users.Where(k => k.Id == g.UstlenenId).Select(k => k.Ad).FirstOrDefaultAsync()),
            no = g.Id,
            puan = g.Puan,
            ad = g.Kullanici?.Ad ?? g.Ad,
            yasak = await YasakAsync() is { } y ? YasakServisi.Mesaj(y, ayarlar) : null,
            yaziyor = merkez.YaziyorMu(g.Id, temsilci: true),
            mesajlar = mesajlar.Select(SohbetServisi.Gorunum)
        };
    }
}
