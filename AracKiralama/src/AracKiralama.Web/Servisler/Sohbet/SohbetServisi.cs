// ============================================================================
// SOHBET SERVİSİ: görüşme ve mesaj kayıtları (müşteri tarafı + temsilci tarafı ortak kurallar)
// Akış: Asistan → (anlaşılamadı x2 ya da "temsilci") → Bekliyor → Canlı (bir temsilci üstlendi) → Kapalı
// Güvenlik: görüşme, çerezdeki 32 baytlık rastgele anahtarla bulunur; veritabanında sadece SHA-256 özeti durur.
//   Müşteri uçları görüşme numarası ALMAZ, yani başkasının sohbetini açmak mümkün değildir.
//   Kart ve T.C. kimlik numaraları kaydedilmeden maskelenir. 180 gün sonra silinir (GecikmeKontrolu).
// ============================================================================
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using AracKiralama.Modeller;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

/// <summary>Asistan mesajının altındaki düğme: adres varsa sayfaya gider, mesaj varsa onu yazar.</summary>
public record SohbetDugmesi(string Yazi, string? Adres = null, string? Mesaj = null);

public class SohbetServisi(VeriTabani vt, SohbetMerkezi merkez, AsistanServisi asistan, SiteAyarlari ayarlar, YasakServisi yasaklar)
{
    public const int EnUzunMesaj = 1000, SaklamaGunu = 180;

    // ------------------------------------------------------------------ ANAHTAR
    public static string YeniAnahtar() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
    public static string Ozet(string anahtar) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(anahtar)));
    public static bool AnahtarGecerli(string? a) => a is { Length: 64 } && a.All(char.IsAsciiHexDigit);

    /// <summary>
    /// Çerezdeki anahtarın görüşmesi. Üyeye ait sohbet, o üye giriş yapmamışken (ya da başkası girmişken) GÖSTERİLMEZ:
    /// ortak bilgisayarda önceki kişinin yazışması görünmesin.
    /// </summary>
    public async Task<SohbetGorusmesi?> BulAsync(string? anahtar, string? kullaniciId)
    {
        if (!AnahtarGecerli(anahtar)) return null;
        var ozet = Ozet(anahtar!);
        var g = await vt.SohbetGorusmeleri.Include(x => x.Kullanici).Include(x => x.Ustlenen).FirstOrDefaultAsync(x => x.AnahtarOzeti == ozet);
        if (g == null || (g.KullaniciId != null && g.KullaniciId != kullaniciId)) return null;
        if (g.KullaniciId == null && kullaniciId != null)   // sohbet sırasında giriş yaptı: görüşme hesabına bağlanır
        {
            g.KullaniciId = kullaniciId;
            g.Kullanici = await vt.Users.FindAsync(kullaniciId);
            await vt.SaveChangesAsync();
            merkez.Degisti(g.Id);
        }
        merkez.Hatirlat(ozet, g.Id, g.KullaniciId);
        return g;
    }

    /// <summary>Sadece numara (bekleme ucu için): önce bellekten, bilinmiyorsa veritabanından.</summary>
    public async Task<int?> NumaraAsync(string? anahtar, string? kullaniciId)
    {
        if (!AnahtarGecerli(anahtar)) return null;
        if (merkez.Hatirla(Ozet(anahtar!)) is { } k) return k.KullaniciId == null || k.KullaniciId == kullaniciId ? k.Id : null;
        return (await BulAsync(anahtar, kullaniciId))?.Id;
    }

    // ------------------------------------------------------------------ MÜŞTERİ
    public async Task<SohbetGorusmesi> BaslatAsync(string anahtar, string? kullaniciId, string? bilinenAd = null)
    {
        var g = new SohbetGorusmesi { AnahtarOzeti = Ozet(anahtar), KullaniciId = kullaniciId, Ad = bilinenAd };
        if (kullaniciId != null) g.Kullanici = await vt.Users.FindAsync(kullaniciId);
        if (g.Kullanici == null) g.KullaniciId = null;
        vt.SohbetGorusmeleri.Add(g);
        MesajEkle(g, SohbetGonderen.Asistan, Karsilama(g.Kullanici?.Ad ?? bilinenAd, ayarlar));
        g.AdSoruldu = g.Kullanici == null && bilinenAd == null;
        await vt.SaveChangesAsync();
        merkez.Hatirlat(g.AnahtarOzeti, g.Id, g.KullaniciId);
        return g;
    }

    /// <summary>İlk mesaj: üyeyse adıyla, değilse adını sorarak. (Pencere açılınca da aynı metin gösterilir.)</summary>
    public static string Karsilama(string? ad, SiteAyarlari a) => string.IsNullOrWhiteSpace(ad)
        ? $"Merhabalar! {a.DestekMarkasi} ile iletişime geçtiğiniz için teşekkürler. Ben sanal asistan {a.AsistanAdi}. İsminizi öğrenebilir miyim? Dilerseniz doğrudan sorunuzu da yazabilirsiniz."
        : $"Merhaba {ad.Trim()}! {a.DestekMarkasi} ile iletişime geçtiğiniz için teşekkürler. Ben sanal asistan {a.AsistanAdi}. Size nasıl yardımcı olabilirim?";

    public async Task MusteriMesajiAsync(SohbetGorusmesi g, string metin, string? sayfa)
    {
        metin = Maskele(metin.Trim());
        if (metin.Length > EnUzunMesaj) metin = metin[..EnUzunMesaj];
        g.SonSayfa = sayfa is { Length: > 0 } && sayfa[0] == '/' ? sayfa[..Math.Min(120, sayfa.Length)] : g.SonSayfa;
        MesajEkle(g, SohbetGonderen.Musteri, metin);
        merkez.YazmayiBirakti(g.Id, temsilci: false);

        if (g.Durum == SohbetDurumu.Asistan)
        {
            var cevap = await asistan.CevapAsync(g, metin);
            if (cevap.YeniAd != null) g.Ad = cevap.YeniAd;
            else g.Konu ??= metin[..Math.Min(120, metin.Length)];
            g.AnlasilmayanSayisi = cevap.Anlasilmadi ? g.AnlasilmayanSayisi + 1 : 0;

            if (cevap.TemsilciIstendi || g.AnlasilmayanSayisi >= 2)
            {
                if (!cevap.Anlasilmadi && cevap.Metin.Length > 0) MesajEkle(g, SohbetGonderen.Asistan, cevap.Metin, dugmeler: cevap.Dugmeler);
                TemsilciyeAktar(g, cevap.Anlasilmadi ? "Bu konuda size en doğru cevabı bir temsilcimiz versin." : null);
                g.OkunmamisTemsilci++;
            }
            else MesajEkle(g, SohbetGonderen.Asistan, cevap.Metin, dugmeler: cevap.Dugmeler);
        }
        else
        {
            // Doğrudan temsilciye bağlanan ziyaretçi adını söylerse (karşılamada sorulmuştu) görüşmeye yazılır
            if (g.AdSoruldu && g.Ad == null && g.Kullanici == null && AsistanServisi.AdBul(metin, AsistanServisi.Sadelestir(metin).Split(' ')) is { } ad) g.Ad = ad;
            g.OkunmamisTemsilci++;
        }
        await KaydetAsync(g);
    }

    /// <summary>Müşteri "Temsilciye bağlan"a bastı.</summary>
    public async Task TemsilciIsteAsync(SohbetGorusmesi g, string? soru = null, string? sayfa = null)
    {
        if (g.Durum != SohbetDurumu.Asistan) return;
        if (sayfa is { Length: > 0 } && sayfa[0] == '/') g.SonSayfa = sayfa[..Math.Min(120, sayfa.Length)];
        if (!string.IsNullOrWhiteSpace(soru))   // hazır sorunun cevabı yetmedi: temsilci neyi sorduğunu görsün
        {
            var temiz = Maskele(soru.Trim());
            g.Konu ??= temiz[..Math.Min(120, temiz.Length)];
            MesajEkle(g, SohbetGonderen.Musteri, $"\"{temiz[..Math.Min(160, temiz.Length)]}\" konusunda yardım istiyorum.");
            g.OkunmamisTemsilci++;
        }
        TemsilciyeAktar(g, null);
        await KaydetAsync(g);
    }

    private void TemsilciyeAktar(SohbetGorusmesi g, string? once)
    {
        g.Durum = SohbetDurumu.Bekliyor;
        g.BeklemeBasladi = DateTime.Now;
        g.AnlasilmayanSayisi = 0;
        var ad = g.Kullanici?.Ad ?? g.Ad;
        var hitap = string.IsNullOrWhiteSpace(ad) ? "" : $" {ad.Trim()}";
        // Mesai dışında "hemen bağlıyorum" denmez: söz verilip tutulmamış olmasın
        MesajEkle(g, SohbetGonderen.Asistan, (once == null ? "" : once + " ") + (MesaiIcinde(ayarlar, DateTime.Now)
            ? $"Sizi bir temsilcimize bağlıyorum{hitap}, lütfen bekleyin. Bu sırada sorunuzu ayrıntılı yazabilirsiniz; pencereyi kapatsanız da cevabınız burada sizi bekler."
            : $"Temsilcilerimiz her gün {ayarlar.DestekBaslangicSaati:00}:00 – {ayarlar.DestekBitisSaati:00}:00 arasında çevrim içi. Mesajınızı bırakın; ilk fırsatta buradan yanıtlayacağız. Acil durumda: {ayarlar.Telefon}"));
    }

    public static bool MesaiIcinde(SiteAyarlari a, DateTime t) => t.Hour >= a.DestekBaslangicSaati && t.Hour < a.DestekBitisSaati;

    public async Task BitirAsync(SohbetGorusmesi g)
    {
        if (g.Durum == SohbetDurumu.Kapali) return;
        g.Durum = SohbetDurumu.Kapali;
        g.KapanisTarihi = DateTime.Now;
        MesajEkle(g, SohbetGonderen.Sistem, "Görüşme müşteri tarafından bitirildi.");
        await KaydetAsync(g);
    }

    public async Task PuanlaAsync(SohbetGorusmesi g, int puan, string? not)
    {
        g.Puan = Math.Clamp(puan, 1, 5);
        g.PuanNotu = string.IsNullOrWhiteSpace(not) ? null : Maskele(not.Trim())[..Math.Min(300, not.Trim().Length)];
        await vt.SaveChangesAsync();
        merkez.Degisti(g.Id);
    }

    // ------------------------------------------------------------------ TEMSİLCİ (Yönetim → Canlı Destek)
    /// <summary>Görüşmeyi üstlenir. İki kişi aynı anda basarsa sadece biri alır (tek SQL güncellemesi karar verir).</summary>
    public async Task<bool> UstlenAsync(int id, Kullanici temsilci)
    {
        var alinan = await vt.SohbetGorusmeleri.Where(g => g.Id == id && g.UstlenenId == null && g.Durum != SohbetDurumu.Kapali)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.UstlenenId, temsilci.Id).SetProperty(g => g.Durum, SohbetDurumu.Canli));
        if (alinan == 0) return await vt.SohbetGorusmeleri.AnyAsync(g => g.Id == id && g.UstlenenId == temsilci.Id);
        var g = await vt.SohbetGorusmeleri.Include(x => x.Kullanici).FirstAsync(x => x.Id == id);
        MesajEkle(g, SohbetGonderen.Sistem, $"{temsilci.Ad} görüşmeye katıldı. Artık bir temsilciyle konuşuyorsunuz.");
        await KaydetAsync(g);
        return true;
    }

    public async Task TemsilciMesajiAsync(SohbetGorusmesi g, Kullanici temsilci, string metin, bool not)
    {
        metin = Maskele(metin.Trim());
        if (metin.Length > 1500) metin = metin[..1500];
        if (!not)
        {
            if (g.UstlenenId != temsilci.Id)   // cevap yazan görüşmeyi üstlenmiş olur
            {
                MesajEkle(g, SohbetGonderen.Sistem, $"{temsilci.Ad} görüşmeye katıldı. Artık bir temsilciyle konuşuyorsunuz.");
                g.UstlenenId = temsilci.Id;
            }
            g.Durum = SohbetDurumu.Canli;
            g.KapanisTarihi = null;
            merkez.YazmayiBirakti(g.Id, temsilci: true);
        }
        MesajEkle(g, not ? SohbetGonderen.Not : SohbetGonderen.Temsilci, metin, temsilci.Ad);
        await KaydetAsync(g);
    }

    public async Task BirakAsync(SohbetGorusmesi g, Kullanici temsilci)
    {
        g.UstlenenId = null;
        g.Durum = SohbetDurumu.Bekliyor;
        g.BeklemeBasladi = DateTime.Now;
        MesajEkle(g, SohbetGonderen.Not, $"{temsilci.Ad} görüşmeyi başka bir temsilciye bıraktı.", temsilci.Ad);
        await KaydetAsync(g);
    }

    public async Task KapatAsync(SohbetGorusmesi g, Kullanici temsilci)
    {
        g.Durum = SohbetDurumu.Kapali;
        g.KapanisTarihi = DateTime.Now;
        g.OkunmamisTemsilci = 0;
        MesajEkle(g, SohbetGonderen.Sistem, $"Görüşme {temsilci.Ad} tarafından sonlandırıldı. Yeni bir sorunuz olursa yeni görüşme başlatabilirsiniz.");
        await KaydetAsync(g);
    }

    /// <summary>
    /// Görüşmeyi kapatır ve kişiyi sohbetten engeller. Hata varsa sebebini, yoksa ne engellendiğini döndürür.
    /// ipDahil: aynı internet bağlantısından gelen HERKES engellenir (okul, iş yeri, mobil operatör paylaşımlı olabilir).
    /// </summary>
    public async Task<(bool Tamam, string Mesaj)> EngelleAsync(SohbetGorusmesi g, Kullanici kim, string sure, string sebep, string? not, bool ipDahil)
    {
        if (!YasakServisi.SureGecerli(sure) || !YasakServisi.Sebepler.Contains(sebep)) return (false, "Süre ya da sebep geçersiz.");
        if (g.KullaniciId != null)
        {
            var yonetim = new[] { Roller.SuperAdmin, Roller.Admin, Roller.Personel };
            if (await (from ur in vt.UserRoles join r in vt.Roles on ur.RoleId equals r.Id where ur.UserId == g.KullaniciId && yonetim.Contains(r.Name!) select ur).AnyAsync())
                return (false, "Yönetim ekibinden biri engellenemez.");
        }
        var ip = ipDahil && YasakServisi.IpEngellenebilir(g.SonIp) ? g.SonIp : null;
        var sonMesaj = await vt.SohbetMesajlari.Where(m => m.GorusmeId == g.Id && m.Gonderen == SohbetGonderen.Musteri).OrderByDescending(m => m.Id).Select(m => m.Metin).FirstOrDefaultAsync();
        var y = new SohbetYasagi
        {
            Ip = ip, AnahtarOzeti = g.AnahtarOzeti, KullaniciId = g.KullaniciId, KisiAdi = g.GorunenAd, Sebep = sebep, GorusmeId = g.Id,
            Not = string.IsNullOrWhiteSpace(not) ? null : not.Trim()[..Math.Min(300, not.Trim().Length)], SonMesaj = sonMesaj?[..Math.Min(300, sonMesaj.Length)],
            Bitis = YasakServisi.Bitis(sure, DateTime.Now), EngelleyenAdi = kim.TamAd
        };
        vt.SohbetYasaklari.Add(y);
        g.Durum = SohbetDurumu.Kapali;
        g.KapanisTarihi = DateTime.Now;
        g.OkunmamisTemsilci = 0;
        MesajEkle(g, SohbetGonderen.Sistem, "Görüşme, kurallara aykırı davranış nedeniyle sonlandırıldı.");
        MesajEkle(g, SohbetGonderen.Not, $"{kim.Ad} bu kişiyi engelledi: {YasakServisi.Sureler.First(x => x.Kod == sure).Ad}, {sebep}. {(ip != null ? "IP + " : "")}{(g.KullaniciId != null ? "hesap + " : "")}tarayıcı.", kim.Ad);
        await vt.SaveChangesAsync();
        yasaklar.Yenile();          // önce liste yenilensin, sonra müşteriye haber gitsin
        merkez.Degisti(g.Id);
        return (true, $"{g.GorunenAd} engellendi ({YasakServisi.Sureler.First(x => x.Kod == sure).Ad})." + (ipDahil && ip == null ? " IP adresi engellenemedi (paylaşımlı / belirsiz adres); hesabı ve tarayıcısı engellendi." : ""));
    }

    /// <summary>Engeli kaldırır (kayıt silinmez, kim kaldırdığı görünür).</summary>
    public async Task<bool> EngelKaldirAsync(int yasakId, Kullanici kim)
    {
        var y = await vt.SohbetYasaklari.FindAsync(yasakId);
        if (y == null || y.KaldirilmaTarihi != null) return false;
        y.KaldirilmaTarihi = DateTime.Now;
        y.KaldiranAdi = kim.TamAd;
        await vt.SaveChangesAsync();
        yasaklar.Yenile();
        if (y.GorusmeId is { } id) merkez.Degisti(id);
        return true;
    }

    /// <summary>180 günden eski görüşmeleri siler (mesajları da gider). GecikmeKontrolu günde bir çağırır.</summary>
    public static async Task<int> EskileriSilAsync(VeriTabani vt, CancellationToken iptal)
    {
        var sinir = DateTime.Now.AddDays(-SaklamaGunu);
        // Süresi 180 gün önce dolmuş / kaldırılmış engeller de silinir (sınırsız ve geçerli olanlar kalır)
        await vt.SohbetYasaklari.Where(y => (y.Bitis != null && y.Bitis < sinir) || (y.KaldirilmaTarihi != null && y.KaldirilmaTarihi < sinir)).ExecuteDeleteAsync(iptal);
        return await vt.SohbetGorusmeleri.Where(g => g.SonMesajTarihi < sinir).ExecuteDeleteAsync(iptal);
    }

    // ------------------------------------------------------------------ ORTAK
    private void MesajEkle(SohbetGorusmesi g, SohbetGonderen kim, string metin, string? ad = null, List<SohbetDugmesi>? dugmeler = null)
    {
        string? json = dugmeler is { Count: > 0 } ? JsonSerializer.Serialize(dugmeler, Web) : null;
        if (json?.Length > 1500) json = null;
        vt.SohbetMesajlari.Add(new SohbetMesaji { Gorusme = g, Gonderen = kim, GonderenAdi = ad, Metin = metin.Length > 2000 ? metin[..2000] : metin, Dugmeler = json, Tarih = DateTime.Now });
        g.SonMesajTarihi = DateTime.Now;
    }

    private async Task KaydetAsync(SohbetGorusmesi g)
    {
        await vt.SaveChangesAsync();
        merkez.Degisti(g.Id);
    }

    public static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>Tarayıcıya giden mesaj. Müşteriye giderken Not'lar sorguda ELENİR (ekranda gizlenmez).</summary>
    public static object Gorunum(SohbetMesaji m) => new
    {
        id = m.Id,
        kim = m.Gonderen.ToString().ToLowerInvariant(),
        ad = m.GonderenAdi,
        metin = m.Metin,
        saat = m.Tarih.ToString("HH:mm"),
        gun = m.Tarih.ToString("d MMMM", Bicim.Tr),
        dugmeler = m.Dugmeler == null ? null : JsonSerializer.Deserialize<List<SohbetDugmesi>>(m.Dugmeler, Web)
    };

    private static readonly Regex UzunSayi = new(@"(?<!\d)(?:\d[ \-]?){10,18}\d(?!\d)", RegexOptions.Compiled);

    /// <summary>Kart numarası (Luhn) ve geçerli T.C. kimlik numaralarını maskeler: "•••••••••46".</summary>
    public static string Maskele(string metin) => UzunSayi.Replace(metin, e =>
    {
        var r = new string(e.Value.Where(char.IsAsciiDigit).ToArray());
        var gizle = (r.Length == 11 && TcKimlikNo.GecerliMi(r)) || (r.Length >= 13 && Luhn(r));
        return gizle ? new string('•', r.Length - 2) + r[^2..] : e.Value;
    });

    private static bool Luhn(string r)
    {
        var toplam = 0;
        for (var i = 0; i < r.Length; i++)
        {
            var h = r[r.Length - 1 - i] - '0';
            if (i % 2 == 1) { h *= 2; if (h > 9) h -= 9; }
            toplam += h;
        }
        return toplam % 10 == 0;
    }
}
