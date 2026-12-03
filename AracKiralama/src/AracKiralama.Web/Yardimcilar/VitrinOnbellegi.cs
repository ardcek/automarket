// ============================================================================
// VİTRİN ÖNBELLEĞİ (sunucu tarafı): herkese açık sayfalar bir kez üretilir, sonraki ziyaretçilere bellekten gider.
//
// Neden? Açılış ekranı sitenin tamamını (~150 sayfa) ziyaretçinin cihazına indirir (wwwroot/sw.js). Render'ın ücretsiz
// sunucusu bir sayfayı ~0,1 sn'de üretiyor: 150 sayfa her ziyaretçi için baştan üretilseydi açılış ~30 sn sürerdi.
// Bellekteki sayfa ise milisaniyeler içinde gider.
//
// Kurallar:
//   • Sadece GİRİŞ YAPMAMIŞ ziyaretçinin gördüğü herkese açık sayfalar: /, /Araclar (filtreler dahil), /Araclar/Detay/{id},
//     /Sayfa/{adres}. Giriş yapan kişinin sayfası (adı, kampanyası) hiçbir zaman saklanmaz, başkasına gösterilmez.
//   • Ekranda bildirim bekleyen ziyaretçi (TempData çerezi) her zaman taze sayfa alır; çerez koyan ya da hata veren
//     cevaplar saklanmaz.
//   • En fazla 6 saat (ve gece yarısını geçmeden: "yarın 10:00" gibi tarihler eskimesin) saklanır.
//   • Panelde bir şey değişince (Admin / Personel bir form gönderdi) ya da rezervasyon yapılınca hepsi silinir.
//   • Uygulama açılınca, silindikten 30 sn sonra ve süre dolunca sayfalar arkada yeniden üretilir (VitrinIsitici):
//     ilk ziyaretçi de beklemez.
// ============================================================================
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.OutputCaching;

namespace AracKiralama.Yardimcilar;

public sealed partial class VitrinOnbellegi : IOutputCachePolicy
{
    public const string Etiket = "vitrin";

    /// <summary>Saklanabilecek sayfalar (wwwroot/sw.js → SAYFA_YOLU ile aynı kural).</summary>
    [GeneratedRegex(@"^/($|araclar/?$|araclar/(index|detay/\d+)$|sayfa/[a-z0-9-]+$)", RegexOptions.IgnoreCase)]
    public static partial Regex Yol();

    /// <summary>Saklama süresi: 6 saat, ama gece yarısını geçmez.</summary>
    public static TimeSpan Sure()
    {
        var geceyarisinaKalan = DateTime.Today.AddDays(1).AddMinutes(1) - DateTime.Now;
        return geceyarisinaKalan < TimeSpan.FromHours(6) ? geceyarisinaKalan : TimeSpan.FromHours(6);
    }

    /// <summary>Bu istek bellekten cevaplanabilir / belleğe yazılabilir mi?</summary>
    public static bool Uygun(HttpContext istek) =>
        (HttpMethods.IsGet(istek.Request.Method) || HttpMethods.IsHead(istek.Request.Method))
        && istek.User.Identity?.IsAuthenticated != true
        && !istek.Request.Cookies.Keys.Any(k => k.Contains("TempData", StringComparison.OrdinalIgnoreCase))
        && Yol().IsMatch(istek.Request.Path.Value ?? "");

    ValueTask IOutputCachePolicy.CacheRequestAsync(OutputCacheContext baglam, CancellationToken iptal)
    {
        var uygun = Uygun(baglam.HttpContext);
        baglam.EnableOutputCaching = uygun;
        baglam.AllowCacheLookup = uygun;
        baglam.AllowCacheStorage = uygun;
        baglam.AllowLocking = true;   // aynı sayfayı aynı anda isteyen 10 kişi için sayfa bir kez üretilir
        if (uygun)
        {
            baglam.CacheVaryByRules.QueryKeys = "*";      // her filtre ayrı sayfa
            baglam.CacheVaryByRules.VaryByHost = false;   // arka plandaki ısıtıcı (127.0.0.1) ile ziyaretçi aynı kopyayı paylaşır
            baglam.ResponseExpirationTimeSpan = Sure();
            baglam.Tags.Add(Etiket);
        }
        return ValueTask.CompletedTask;
    }

    ValueTask IOutputCachePolicy.ServeFromCacheAsync(OutputCacheContext baglam, CancellationToken iptal) => ValueTask.CompletedTask;

    ValueTask IOutputCachePolicy.ServeResponseAsync(OutputCacheContext baglam, CancellationToken iptal)
    {
        var cevap = baglam.HttpContext.Response;
        if (cevap.StatusCode != StatusCodes.Status200OK || !CerezlerZararsiz(cevap.Headers.SetCookie)
            || cevap.Headers.CacheControl.ToString().Contains("no-store", StringComparison.OrdinalIgnoreCase))
            baglam.AllowCacheStorage = false;
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Çerez koyan cevap saklanmaz (başkasına o çerez gitmesin). Tek istisna: ASP.NET her sayfada bildirim (TempData)
    /// çerezini "sil" diye gönderir; boş ve süresi geçmiş bu silme komutu kimseye bir şey taşımaz.
    /// </summary>
    public static bool CerezlerZararsiz(Microsoft.Extensions.Primitives.StringValues cerezler) =>
        cerezler.All(c => c != null && c.StartsWith(".AspNetCore.Mvc.CookieTempDataProvider=;", StringComparison.Ordinal)
                          && c.Contains("expires=Thu, 01 Jan 1970", StringComparison.OrdinalIgnoreCase));
}

public static class VitrinOnbellegiKurulum
{
    public static void VitrinOnbellegiEkle(this IServiceCollection s)
    {
        s.AddOutputCache(o => o.AddBasePolicy(new VitrinOnbellegi()));
        s.AddSingleton<VitrinIsitici>();
        s.AddHostedService(x => x.GetRequiredService<VitrinIsitici>());
    }

    /// <summary>UseAuthentication'dan SONRA: giriş yapan kişi bellekten sayfa almasın diye kimlik bilinmeli.</summary>
    public static void UseVitrinOnbellegi(this WebApplication app)
    {
        app.UseOutputCache();
        // Veri değiştiren istekten sonra (panelde kaydetme, rezervasyon) saklanan sayfalar silinir, arkada yeniden üretilir
        app.Use(async (istek, sonraki) =>
        {
            await sonraki();
            var r = istek.Request;
            if (HttpMethods.IsGet(r.Method) || HttpMethods.IsHead(r.Method) || HttpMethods.IsOptions(r.Method)) return;
            if (istek.Response.StatusCode >= 400) return;
            var yol = r.Path;
            if (yol.StartsWithSegments("/Sohbet") || yol.StartsWithSegments("/api") || yol.StartsWithSegments("/Hesap")
                || yol.StartsWithSegments("/Yonetim/Destek")) return;   // sohbet mesajları sayfaları değiştirmez
            var personel = istek.User.IsInRole(Roller.Admin) || istek.User.IsInRole(Roller.Personel) || istek.User.IsInRole(Roller.SuperAdmin);
            if (!personel && !yol.StartsWithSegments("/Rezervasyon")) return;
            await istek.RequestServices.GetRequiredService<IOutputCacheStore>().EvictByTagAsync(VitrinOnbellegi.Etiket, default);
            istek.RequestServices.GetRequiredService<VitrinIsitici>().Planla();
        });
    }
}

/// <summary>
/// Herkese açık sayfaları arkada önceden üretip belleğe koyar (uygulama açılınca, sayfalar silinince, süre dolunca).
/// Sunucu kendi kendine, giriş yapmamış bir ziyaretçi gibi istek atar; sırayla, acele etmeden (siteyi yormaz).
/// </summary>
public sealed partial class VitrinIsitici(IServer sunucu, IHostApplicationLifetime omur, ILogger<VitrinIsitici> log) : BackgroundService
{
    private readonly SemaphoreSlim _isaret = new(0, 1);

    /// <summary>Sayfalar silindi: 30 sn içinde (o arada başka değişiklik de gelebilir) yeniden üret.</summary>
    public void Planla() { try { _isaret.Release(); } catch (SemaphoreFullException) { } }

    [GeneratedRegex(@"href=""(/[^""]*)""", RegexOptions.IgnoreCase)]
    private static partial Regex Baglanti();

    protected override async Task ExecuteAsync(CancellationToken durdur)
    {
        try { await Task.Delay(Timeout.Infinite, omur.ApplicationStarted); } catch (OperationCanceledException) { }
        try { await Task.Delay(TimeSpan.FromSeconds(15), durdur); } catch (OperationCanceledException) { return; }

        while (!durdur.IsCancellationRequested)
        {
            await IsitAsync(durdur);
            try
            {
                // Süre dolunca ya da sayfalar silinince yeniden
                if (await _isaret.WaitAsync(VitrinOnbellegi.Sure() + TimeSpan.FromMinutes(1), durdur))
                    await Task.Delay(TimeSpan.FromSeconds(30), durdur);
            }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task IsitAsync(CancellationToken durdur)
    {
        var adres = sunucu.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault(a => a.StartsWith("http://"));
        if (adres == null) return;   // sadece https dinleniyorsa ısıtma yapılmaz (sayfalar ilk ziyarette belleğe girer)
        var kok = new Uri(Regex.Replace(adres, @"//(\[::\]|\+|\*|0\.0\.0\.0)", "//127.0.0.1"));
        using var http = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false }) { BaseAddress = kok, Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.Add("X-Onbellek", "1");
        var saat = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            var liste = await http.GetFromJsonAsync<Liste>("/onbellek-listesi", durdur);
            var sira = new Queue<string>(liste?.Sayfalar ?? []);
            var gorulen = new HashSet<string>(sira, StringComparer.OrdinalIgnoreCase);
            var sayi = 0;
            while (sira.TryDequeue(out var yol) && !durdur.IsCancellationRequested)
            {
                using var cevap = await http.GetAsync(yol, durdur);
                sayi++;
                if (!cevap.IsSuccessStatusCode) continue;
                // Sayfadaki tek filtreli araç listeleri (marka, kategori, şube): sw.js'teki kuralla aynı
                foreach (Match m in Baglanti().Matches(await cevap.Content.ReadAsStringAsync(durdur)))
                {
                    var hedef = System.Net.WebUtility.HtmlDecode(m.Groups[1].Value);
                    if (gorulen.Count < 160 && TakipEdilir(hedef) && gorulen.Add(hedef)) sira.Enqueue(hedef);
                }
            }
            log.LogInformation("Vitrin önbelleği hazırlandı: {Sayi} sayfa, {Sure} sn.", sayi, saat.Elapsed.TotalSeconds.ToString("0.0"));
        }
        catch (OperationCanceledException) when (durdur.IsCancellationRequested) { }
        catch (Exception hata) { log.LogWarning(hata, "Vitrin önbelleği hazırlanamadı (sayfalar ilk ziyarette belleğe girer)."); }
    }

    /// <summary>Sayfa bağlantısı önceden üretilsin mi? Sorgusuz sayfalar ve tek filtreli araç listeleri.</summary>
    public static bool TakipEdilir(string adres)
    {
        var parca = adres.Split('#')[0].Split('?', 2);
        if (!VitrinOnbellegi.Yol().IsMatch(parca[0])) return false;
        if (parca.Length == 1 || parca[1] == "") return true;
        if (!parca[0].Equals("/Araclar", StringComparison.OrdinalIgnoreCase)) return false;
        return parca[1].Split('&').Select(p => p.Split('=')[0]).Count(k => !k.Equals("Sayfa", StringComparison.OrdinalIgnoreCase) && !k.Equals("Siralama", StringComparison.OrdinalIgnoreCase)) <= 1;
    }

    private sealed record Liste(List<string> Sayfalar);
}
