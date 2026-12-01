// ============================================================================
// SOHBET ENGELLERİ: rahatsızlık veren kişi yeniden yazamaz, temsilciye bağlanamaz.
// Kişi üç izle tanınır: IP adresi + üyeyse hesabı + tarayıcısındaki sohbet anahtarı. Biri tutarsa engellidir.
// Geçerli engeller bellekte tutulur (her mesajda veritabanına gidilmez); panelden değişince yenilenir.
// GÜVENLİK: özel ağ / Cloudflare adresi IP olarak ENGELLENMEZ (yanlış okunmuş bir adres herkesi engellemesin);
//   bu durumda sadece kişinin tarayıcısı ve hesabı engellenir. Yönetim ekibi engellenemez.
// ============================================================================
using System.Net;
using AracKiralama.Modeller;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

public class YasakServisi(IServiceScopeFactory kapsamOlusturucu, ILogger<YasakServisi> log)
{
    private volatile List<SohbetYasagi>? _gecerliler;

    public void Yenile() => _gecerliler = null;

    public async Task<SohbetYasagi?> BulAsync(string? ip, string? kullaniciId, string? anahtarOzeti)
    {
        var liste = _gecerliler;
        if (liste == null)
        {
            try
            {
                using var kapsam = kapsamOlusturucu.CreateScope();
                var simdi = DateTime.Now;
                _gecerliler = liste = await kapsam.ServiceProvider.GetRequiredService<VeriTabani>().SohbetYasaklari.AsNoTracking()
                    .Where(y => y.KaldirilmaTarihi == null && (y.Bitis == null || y.Bitis > simdi)).ToListAsync();
            }
            catch (Exception hata) { log.LogError(hata, "Sohbet engelleri okunamadı."); return null; }
        }
        var t = DateTime.Now;
        return liste.Where(y => y.Gecerli(t)
                && ((y.Ip != null && y.Ip == ip) || (y.KullaniciId != null && y.KullaniciId == kullaniciId) || (y.AnahtarOzeti != null && y.AnahtarOzeti == anahtarOzeti)))
            .OrderByDescending(y => y.Bitis ?? DateTime.MaxValue).FirstOrDefault();
    }

    /// <summary>Panelde seçilebilen süreler: kod → (ad, bitiş). "sinirsiz" → bitiş yok.</summary>
    public static readonly (string Kod, string Ad)[] Sureler = [("1", "1 gün"), ("3", "3 gün"), ("7", "7 gün"), ("30", "1 ay"), ("sinirsiz", "Sınırsız")];
    public static readonly string[] Sebepler = ["Hakaret / küfür", "Tehdit", "Taciz", "Spam / reklam", "Dolandırıcılık girişimi", "Diğer"];

    public static bool SureGecerli(string? kod) => Sureler.Any(s => s.Kod == kod);

    public static DateTime? Bitis(string kod, DateTime simdi) => kod switch
    {
        "sinirsiz" => null,
        "30" => simdi.AddMonths(1),
        _ => simdi.AddDays(int.Parse(kod))
    };

    /// <summary>Müşteriye gösterilen açıklama.</summary>
    public static string Mesaj(SohbetYasagi y, SiteAyarlari a)
        => (y.Bitis == null ? "Canlı destek kullanımınız kalıcı olarak kısıtlandı." : $"Canlı destek kullanımınız {y.Bitis.Value.ToString("d MMMM yyyy HH:mm", Bicim.Tr)} tarihine kadar kısıtlandı.")
           + $" Sebep: {y.Sebep}. Acil bir durum ya da itiraz için: {a.Telefon}, {a.Eposta}";

    /// <summary>Bu adres tek bir kişiye / ağa ait, herkese açık bir internet adresi mi?</summary>
    public static bool IpEngellenebilir(string? ip)
    {
        if (string.IsNullOrEmpty(ip)) return false;
        if (!IPAddress.TryParse(ip.Split('/')[0], out var a)) return false;
        if (IPAddress.IsLoopback(a) || a.IsIPv6LinkLocal || a.IsIPv6SiteLocal || a.Equals(IPAddress.Any) || a.Equals(IPAddress.IPv6Any)) return false;
        if (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 && (a.GetAddressBytes()[0] & 0xFE) == 0xFC) return false;   // fc00::/7
        return !OzelAglar.Any(g => g.Contains(a));
    }

    // Özel ağlar + Cloudflare'in kendi adresleri (cloudflare.com/ips)
    private static readonly IPNetwork[] OzelAglar = new[]
    {
        "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10", "169.254.0.0/16", "127.0.0.0/8", "0.0.0.0/8",
        "173.245.48.0/20", "103.21.244.0/22", "103.22.200.0/22", "103.31.4.0/22", "141.101.64.0/18", "108.162.192.0/18", "190.93.240.0/20", "188.114.96.0/20",
        "197.234.240.0/22", "198.41.128.0/17", "162.158.0.0/15", "104.16.0.0/13", "104.24.0.0/14", "172.64.0.0/13", "131.0.72.0/22",
        "2400:cb00::/32", "2606:4700::/32", "2803:f800::/32", "2405:b500::/32", "2405:8100::/32", "2a06:98c0::/29", "2c0f:f248::/32"
    }.Select(x => IPNetwork.Parse(x)).ToArray();
}
