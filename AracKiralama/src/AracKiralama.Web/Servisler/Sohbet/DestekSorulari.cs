// ============================================================================
// HAZIR SORULAR: yardım penceresinde basılan soru-cevaplar (panelden yönetilir).
// Cevaplardaki yer tutucular güncel bilgiyle dolar. Dolu hâli 5 dakika bellekte tutulur: müşteri soruları gezerken
// veritabanına gidilmez. Panelden kaydedilince Yenile() çağrılır.
//   Ayarlardan : {iptal-saati} {tek-yon} {yakit-ucreti} {telefon} ... (IcerikServisi.YerTutuculariDoldur)
//   Kayıtlardan: {depozito-listesi} {yas-listesi} {ekstra-listesi} {sube-listesi} {kampanya-listesi} {arac-sayisi} {en-dusuk-fiyat}
// ============================================================================
using AracKiralama.Modeller;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AracKiralama.Servisler;

public class DestekSorulari(VeriTabani vt, IcerikServisi icerik, IMemoryCache bellek)
{
    private const string Anahtar = "destek-sorulari";
    public static readonly string[] YerTutucular = ["{depozito-listesi}", "{yas-listesi}", "{ekstra-listesi}", "{sube-listesi}", "{kampanya-listesi}", "{arac-sayisi}", "{en-dusuk-fiyat}",
        "{iptal-saati}", "{tek-yon}", "{yakit-ucreti}", "{gecikme-tolerans}", "{gecikme-carpani}", "{haftalik-gun}", "{haftalik-indirim}", "{aylik-gun}", "{aylik-indirim}", "{en-uzun}", "{telefon}", "{eposta}", "{saatler}"];

    public void Yenile() => bellek.Remove(Anahtar);

    /// <summary>Yayındaki sorular, yer tutucuları doldurulmuş.</summary>
    public async Task<List<DestekSorusu>> ListeAsync()
        => (await bellek.GetOrCreateAsync(Anahtar, async k =>
        {
            k.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            var liste = await vt.DestekSorulari.AsNoTracking().Where(s => s.Aktif).OrderBy(s => s.Sira).ThenBy(s => s.Id).ToListAsync();
            var listeler = await ListelerAsync(liste);
            foreach (var s in liste)
            {
                s.Cevap = icerik.YerTutuculariDoldur(s.Cevap).Replace("{saatler}", icerik.Ayarlar.CalismaSaatleri);
                foreach (var (ad, deger) in listeler) s.Cevap = s.Cevap.Replace(ad, deger);
            }
            return liste;
        }))!;

    private async Task<Dictionary<string, string>> ListelerAsync(List<DestekSorusu> sorular)
    {
        bool Var(string ad) => sorular.Any(s => s.Cevap.Contains(ad));
        static string Madde(IEnumerable<string> s) => string.Join("\n", s.Select(x => "• " + x));
        var d = new Dictionary<string, string>();
        if (Var("{depozito-listesi}") || Var("{yas-listesi}"))
        {
            var k = await vt.Kategoriler.AsNoTracking().OrderBy(x => x.Sira).ToListAsync();
            d["{depozito-listesi}"] = Madde(k.Select(x => $"{x.Ad}: {Bicim.Para(x.VarsayilanDepozito)}"));
            d["{yas-listesi}"] = Madde(k.Select(x => $"{x.Ad}: {x.MinYas} yaş, {x.MinEhliyetYili} yıllık ehliyet"));
        }
        if (Var("{ekstra-listesi}"))
            d["{ekstra-listesi}"] = Madde((await vt.Ekstralar.AsNoTracking().Where(e => e.Aktif).ToListAsync()).OrderBy(e => e.GunlukFiyat).Select(e => $"{e.Ad}: günlük {Bicim.Para(e.GunlukFiyat)}"));
        if (Var("{sube-listesi}"))
            d["{sube-listesi}"] = Madde((await vt.Subeler.AsNoTracking().OrderBy(s => s.Sehir).ToListAsync()).Select(s => $"{s.Ad} ({s.Sehir}): {s.Telefon}"));
        if (Var("{kampanya-listesi}"))
        {
            var bugun = DateTime.Today;
            var k = (await vt.Kampanyalar.AsNoTracking().Where(x => x.Aktif).ToListAsync())
                .Where(x => (x.BaslangicTarihi == null || x.BaslangicTarihi <= bugun) && (x.BitisTarihi == null || x.BitisTarihi >= bugun)).OrderByDescending(x => x.IndirimOrani).Take(6).ToList();
            d["{kampanya-listesi}"] = k.Count == 0 ? "Şu anda yayında özel bir kampanya yok." : Madde(k.Select(x => $"{x.Ad}: {Bicim.Yuzde(x.IndirimOrani)}"));
        }
        if (Var("{arac-sayisi}") || Var("{en-dusuk-fiyat}"))
        {
            var f = await vt.Araclar.Where(a => a.Durum != AracDurumu.Pasif).Select(a => a.GunlukFiyat).ToListAsync();
            d["{arac-sayisi}"] = f.Count.ToString();
            d["{en-dusuk-fiyat}"] = f.Count == 0 ? "-" : Bicim.Para(f.Min());
        }
        return d;
    }

    /// <summary>
    /// Yazılan soruya en yakın hazır sorular (en iyisi başta). Puan 0-1: 1 = sorunun bütün önemli kelimeleri geçti.
    /// Tek harf hatası ve Türkçe ekler tolere edilir (AsistanServisi.Yakin).
    /// </summary>
    public async Task<List<(DestekSorusu Soru, double Puan)>> AraAsync(string[] kelimeler)
    {
        var aranan = kelimeler.Where(k => k.Length >= 3 && !AsistanServisi.Dolgu.Contains(k)).Distinct().ToList();
        if (aranan.Count == 0) return [];
        var sonuc = new List<(DestekSorusu, double)>();
        foreach (var s in await ListeAsync())
        {
            var soru = AsistanServisi.Sadelestir(s.Soru).Split(' ').Where(k => k.Length >= 3 && !AsistanServisi.Dolgu.Contains(k)).ToArray();
            var es = AsistanServisi.Sadelestir(s.Anahtarlar ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var isabet = aranan.Count(a => soru.Any(k => AsistanServisi.Yakin(a, k)) || es.Any(k => AsistanServisi.Yakin(a, k)));
            if (isabet > 0) sonuc.Add((s, isabet / (double)aranan.Count + isabet * .01));
        }
        return sonuc.OrderByDescending(x => x.Item2).Take(4).ToList();
    }
}
