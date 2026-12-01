// ============================================================================
// VİTRİN ARAÇLARI: giriş / kayıt sayfalarının fotoğraf tarafında dönen araçlar
// Filodaki en gösterişli, fotoğrafı olan araçlar; her ziyarette farklı sırayla gelir.
// Liste 10 dakika bellekte tutulur (her giriş sayfası açılışında veritabanına gidilmez).
// Görünüm: Views/Shared/_GirisAraclari.cshtml + vitrin.css → "Giriş fotoğrafları" + efektler.js → data-slayt
// ============================================================================
using AracKiralama.Modeller;
using AracKiralama.Veri;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AracKiralama.Servisler;

public record VitrinAraci(int Id, string Ad, string Gorsel, decimal GunlukFiyat);

public class VitrinAraclari(IServiceScopeFactory kapsamOlusturucu, IMemoryCache bellek, ILogger<VitrinAraclari> log)
{
    public async Task<List<VitrinAraci>> GetirAsync(int adet = 6)
    {
        try
        {
            var hepsi = await bellek.GetOrCreateAsync("vitrin-araclari", async kayit =>
            {
                kayit.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
                using var kapsam = kapsamOlusturucu.CreateScope();
                var vt = kapsam.ServiceProvider.GetRequiredService<VeriTabani>();
                var araclar = await vt.Araclar.Where(a => a.Durum != AracDurumu.Pasif && a.GorselAdresi != null && a.GorselAdresi != "" && a.Kategori!.Ad != "Ticari")
                    .OrderByDescending(a => a.GunlukFiyat).Select(a => new { a.Id, Marka = a.Marka!.Ad, a.Model, a.GorselAdresi, a.GunlukFiyat }).Take(60).ToListAsync();
                return araclar.DistinctBy(a => a.GorselAdresi).Take(14)
                    .Select(a => new VitrinAraci(a.Id, $"{a.Marka} {a.Model}", a.GorselAdresi!, a.GunlukFiyat)).ToList();
            });
            return hepsi!.OrderBy(_ => Random.Shared.Next()).Take(adet).ToList();
        }
        catch (Exception hata)   // süs uğruna giriş sayfası bozulmasın
        {
            log.LogWarning("Vitrin araçları okunamadı: {Mesaj}", hata.Message);
            return [];
        }
    }
}
