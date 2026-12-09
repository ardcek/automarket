// ============================================================================
// GÜVENLİK AYARLARI (Program.cs buradan çağırır)
// - Hız sınırı       : aynı adresten gelen aşırı istek durdurulur (şifre deneme, spam, sohbeti doldurma)
// - Form güvenliği   : her POST'ta CSRF kontrolü; süresi geçmiş formda çıplak hata yerine anlaşılır mesaj
// - Çerezler         : HttpOnly + Secure + SameSite
// SQL enjeksiyonu: projede kullanıcı girdisiyle SQL yazılmaz; bütün sorgular EF Core LINQ'tir (değerler parametre
//   olarak gider). Bunu tests/.../GuvenlikTestleri.cs her derlemede kontrol eder.
// XSS: Razor bütün değerleri kaçışlar; CSP başlığı (Altyapi.cs) yabancı script'i çalıştırmaz.
// ============================================================================
using System.Globalization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Core.Infrastructure;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.RateLimiting;

namespace AracKiralama.Yardimcilar;

public static class Guvenlik
{
    /// <summary>Giriş, kayıt, şifre sıfırlama: [EnableRateLimiting(Guvenlik.HesapSiniri)]</summary>
    public const string HesapSiniri = "hesap";
    /// <summary>Sohbet mesajı: [EnableRateLimiting(Guvenlik.SohbetSiniri)]</summary>
    public const string SohbetSiniri = "sohbet";

    /// <summary>Uygulama Render'da mı çalışıyor? (Render bu değişkeni kendisi verir.)</summary>
    private static bool Renderda => Environment.GetEnvironmentVariable("RENDER") == "true";

    public static string IstemciIp(HttpContext istek)
    {
        var ip = istek.Connection.RemoteIpAddress;
        if (ip == null) return "bilinmiyor";
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily != System.Net.Sockets.AddressFamily.InterNetworkV6) return ip.ToString();
        // IPv6'da bir ev / telefon milyonlarca adres kullanabilir: sınır /64 ağına uygulanır
        var b = ip.GetAddressBytes();
        Array.Clear(b, 8, 8);
        return new System.Net.IPAddress(b) + "/64";
    }

    /// <summary>
    /// İstek başka bir siteden mi gönderildi? (form anahtarı kullanılamayan yerlerde CSRF kontrolü)
    /// Tarayıcılar "Sec-Fetch-Site" ve "Origin" başlıklarını kendisi yazar, sayfadaki kod değiştiremez.
    /// </summary>
    public static bool AyniSitedenMi(HttpRequest istek)
    {
        var site = istek.Headers["Sec-Fetch-Site"].ToString();
        if (site.Length > 0) return site is "same-origin" or "none";
        var koken = istek.Headers.Origin.ToString();
        if (koken.Length > 0 && koken != "null") return Uri.TryCreate(koken, UriKind.Absolute, out var u) && u.Authority == istek.Host.Value;
        if (Uri.TryCreate(istek.Headers.Referer.ToString(), UriKind.Absolute, out var r)) return r.Authority == istek.Host.Value;
        return false;
    }

    public static void GuvenlikEkle(this WebApplicationBuilder yapici)
    {
        var s = yapici.Services;

        // ---- Sunucu: kimliğini söylemesin, dev istek gövdesi almasın (görsel yükleme sınırı zaten 3 MB) ----
        yapici.WebHost.ConfigureKestrel(k =>
        {
            k.AddServerHeader = false;
            k.Limits.MaxRequestBodySize = 12 * 1024 * 1024;
        });
        s.Configure<FormOptions>(f => { f.MultipartBodyLengthLimit = 12 * 1024 * 1024; f.ValueCountLimit = 2048; });

        // ---- Gerçek ziyaretçi adresi ----
        // Render'ın önünde Cloudflare var. X-Forwarded-For'un son değeri Cloudflare'in kendi adresidir (herkes aynı görünür);
        // gerçek adres CF-Connecting-IP'dedir ve dışarıdan taklit edilemez (Cloudflare taklit isteği reddeder).
        s.Configure<ForwardedHeadersOptions>(f =>
        {
            f.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
            if (Renderda) f.ForwardedForHeaderName = "CF-Connecting-IP";
            f.KnownIPNetworks.Clear();
            f.KnownProxies.Clear();
        });

        // ---- Çerezler ----
        // Render'da her zaman HTTPS; Docker ile http://localhost'ta denerken de giriş yapılabilsin
        var guvenli = Renderda ? CookieSecurePolicy.Always : CookieSecurePolicy.SameAsRequest;
        s.ConfigureApplicationCookie(c => { c.Cookie.HttpOnly = true; c.Cookie.SameSite = SameSiteMode.Lax; c.Cookie.SecurePolicy = guvenli; });
        s.AddAntiforgery(a => { a.Cookie.HttpOnly = true; a.Cookie.SameSite = SameSiteMode.Lax; a.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest; });   // HTTPS'te yine Secure olur
        s.Configure<CookieTempDataProviderOptions>(t => { t.Cookie.HttpOnly = true; t.Cookie.SecurePolicy = guvenli; });
        // USB ile kurulan kopya kendi çerez adlarını kullanır: aynı adreste daha önce açılan geliştirme kopyasının
        // (başka anahtarlarla şifrelenmiş) çerezleri okunmaz, ikisi birbirinin oturumunu ve formlarını bozmaz.
        if (YerelKurulum.Mi)
        {
            s.ConfigureApplicationCookie(c => c.Cookie.Name = ".Rota.Yerel.Oturum");
            s.AddAntiforgery(a => a.Cookie.Name = ".Rota.Yerel.Form");
            s.Configure<CookieTempDataProviderOptions>(t => t.Cookie.Name = ".Rota.Yerel.Bildirim");
        }
        s.AddHsts(h => h.MaxAge = TimeSpan.FromDays(365));

        // ---- CSRF: bütün POST'larda otomatik (unutulan [ValidateAntiForgeryToken] kalmasın) ----
        s.Configure<MvcOptions>(m =>
        {
            m.Filters.Add(new AutoValidateAntiforgeryTokenAttribute());
            m.Filters.Add(new SuresiGecmisFormFiltresi());
        });

        // ---- Hız sınırı ----
        // Sınırlar bilerek geniş: okulda / iş yerinde onlarca kişi aynı internet adresinden girer.
        // Tek hesaba şifre denemeyi ayrıca hesap kilidi durdurur (Program.cs → Lockout).
        s.AddRateLimiter(r =>
        {
            r.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            r.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(istek =>
            {
                var yol = istek.Request.Path.Value ?? "";
                if (yol == "/health" || yol == "/sw.js" || yol.StartsWith("/img/") || yol.StartsWith("/lib/") || yol.StartsWith("/css/") || yol.StartsWith("/js/") || yol.StartsWith("/gorsel/"))
                    return RateLimitPartition.GetNoLimiter("dosya");
                // Siteyi cihaza indirme (wwwroot/sw.js, "X-Onbellek" başlığı): ziyaretçi başına ~60 sayfa bir anda iner.
                // Ayrı bir hesapta sayılır ki aynı okul / iş yeri ağından giren onlarca kişinin gerçek gezinmesini tüketmesin.
                // Sınır dolarsa sadece indirme yarım kalır (eksik sayfalar gezildikçe iner), site çalışmaya devam eder.
                if (HttpMethods.IsGet(istek.Request.Method) && istek.Request.Headers.ContainsKey("X-Onbellek"))
                    return RateLimitPartition.GetSlidingWindowLimiter("o:" + IstemciIp(istek), _ => new SlidingWindowRateLimiterOptions
                    { PermitLimit = 1500, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6 });
                return RateLimitPartition.GetSlidingWindowLimiter(IstemciIp(istek), _ => new SlidingWindowRateLimiterOptions
                { PermitLimit = 900, Window = TimeSpan.FromMinutes(1), SegmentsPerWindow = 6 });
            });
            r.AddPolicy(HesapSiniri, istek => RateLimitPartition.GetSlidingWindowLimiter("h:" + IstemciIp(istek), _ => new SlidingWindowRateLimiterOptions
            { PermitLimit = 60, Window = TimeSpan.FromMinutes(5), SegmentsPerWindow = 5 }));
            r.AddPolicy(SohbetSiniri, istek => RateLimitPartition.GetTokenBucketLimiter("s:" + IstemciIp(istek), _ => new TokenBucketRateLimiterOptions
            { TokenLimit = 40, TokensPerPeriod = 10, ReplenishmentPeriod = TimeSpan.FromSeconds(10), AutoReplenishment = true }));
            r.OnRejected = async (b, iptal) =>
            {
                var cevap = b.HttpContext.Response;
                cevap.Headers.RetryAfter = b.Lease.TryGetMetadata(MetadataName.RetryAfter, out var sure)
                    ? ((int)sure.TotalSeconds).ToString(CultureInfo.InvariantCulture) : "60";
                const string mesaj = "Kısa sürede çok fazla istek gönderildi. Lütfen bir dakika bekleyip tekrar deneyin.";
                if (b.HttpContext.Request.Path.StartsWithSegments("/Sohbet") || b.HttpContext.Request.Path.StartsWithSegments("/api"))
                    await cevap.WriteAsJsonAsync(new { hata = mesaj }, iptal);
                // Diğer sayfalarda gövde yazılmaz → Program.cs'teki durum sayfası (AnaSayfa/Durum?kod=429) gösterilir
            };
        });
    }
}

/// <summary>
/// Form uzun süre açık kaldıysa ya da oturum değiştiyse CSRF kontrolü 400 verir. Kullanıcı çıplak hata sayfası görmesin:
/// geldiği sayfaya anlaşılır bir mesajla döner (kayıt formunda yazdıkları sekmede saklı: genel.js → data-taslak).
/// </summary>
public class SuresiGecmisFormFiltresi : IAlwaysRunResultFilter
{
    public void OnResultExecuting(ResultExecutingContext baglam)
    {
        if (baglam.Result is not IAntiforgeryValidationFailedResult) return;
        var istek = baglam.HttpContext.Request;
        if (!istek.HasFormContentType) return;   // fetch / JSON istekleri 400 almaya devam etsin

        var donus = "/";
        if (Uri.TryCreate(istek.Headers.Referer.ToString(), UriKind.Absolute, out var gelinen) && gelinen.Authority == istek.Host.Value)
            donus = gelinen.PathAndQuery;
        // Yetki aşamasında kesildiği için controller henüz yok: bildirim doğrudan TempData'ya yazılır
        var gecici = baglam.HttpContext.RequestServices.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(baglam.HttpContext);
        gecici["Hata"] = "Sayfa uzun süre açık kaldığı için güvenlik süresi doldu. Lütfen tekrar gönderin.";
        gecici.Save();
        baglam.Result = new LocalRedirectResult(donus);
    }

    public void OnResultExecuted(ResultExecutedContext baglam) { }
}
