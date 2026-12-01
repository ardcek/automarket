// ============================================================================
// SOHBET (müşteri tarafı) — sitenin sağ altındaki asistan penceresi. JSON döner, sayfası yoktur.
//   GET  /Sohbet/Durum            → sohbet var mı, mesajlar
//   GET  /Sohbet/Bekle?surum=..   → yeni mesaj gelene kadar bekler (en çok 25 sn, veritabanına gitmez)
//   POST /Sohbet/Mesaj · Temsilci · Yaziyor · Bitir · Puan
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
public class SohbetPuanIstegi
{
    public int Puan { get; set; }
    [MaxLength(600)] public string? Not { get; set; }
}

[IgnoreAntiforgeryToken]   // yerine X-Sohbet başlığı (aşağıda)
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public class SohbetController(SohbetServisi sohbet, SohbetMerkezi merkez, VeriTabani vt, SiteAyarlari ayarlar) : TemelController
{
    public const string Cerez = "rota-sohbet";

    public override void OnActionExecuting(ActionExecutingContext baglam)
    {
        if (!ayarlar.AsistanGoster) { baglam.Result = NotFound(); return; }
        if (HttpMethods.IsPost(Request.Method) && Request.Headers["X-Sohbet"] != "1") baglam.Result = StatusCode(400, new { hata = "Geçersiz istek." });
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
            return Json(new { basladi = false, karsilama = SohbetServisi.Karsilama(ad, ayarlar), dugmeler = AsistanServisi.HizliSorular, adSor = ad == null });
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
        var g = await sohbet.BulAsync(Anahtar, UyeId) ?? await BaslatAsync();
        await sohbet.MusteriMesajiAsync(g, istek.Metin, istek.Sayfa);
        return Json(await GorunumAsync(g, son));
    }

    [HttpPost, EnableRateLimiting(Guvenlik.SohbetSiniri)]
    public async Task<IActionResult> Temsilci(int son = 0)
    {
        var g = await sohbet.BulAsync(Anahtar, UyeId) ?? await BaslatAsync();
        await sohbet.TemsilciIsteAsync(g);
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

    private async Task<SohbetGorusmesi> BaslatAsync()
    {
        var anahtar = SohbetServisi.YeniAnahtar();
        var g = await sohbet.BaslatAsync(anahtar, UyeId);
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
            puan = g.Puan,
            yaziyor = merkez.YaziyorMu(g.Id, temsilci: true),
            mesajlar = mesajlar.Select(SohbetServisi.Gorunum)
        };
    }
}
