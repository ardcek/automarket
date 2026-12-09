// ============================================================================
// VERİ SORGULARI (Yapay Zekâ Asistanı → "veri_sorgula"): modelin "bu ay ciro ne?",
// "en çok kiralanan araç hangisi?", "bekleyen talepler", "yarın hangi araçlar boş?" gibi
// sorularına GERÇEK verilerden cevap verebilmesi için hazır sorgular.
// Model SQL yazmaz; sadece hangi sorguyu hangi süzgeçle istediğini söyler (güvenli ve hatasız).
// Sonuç kısa bir metin tablosudur; YapayZekaController bunu modele geri verir.
// Rakamlar panelin kendi hesaplarıyla aynıdır (gelir = tamamlanan kiralamalar, RaporServisi).
// ============================================================================
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using AracKiralama.Modeller;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

public class VeriSorgulari
{
    private const int EnCokKarakter = 7000;   // modele gönderilecek sonucun üst sınırı

    private readonly VeriTabani _vt;
    private readonly RaporServisi _rapor;

    public VeriSorgulari(VeriTabani vt, RaporServisi rapor)
    {
        _vt = vt;
        _rapor = rapor;
    }

    /// <summary>Kartta görünen kısa ad: "Gelir raporu · 01.11.2026 – 30.11.2026".</summary>
    public static string Baslik(JsonObject p)
    {
        var ad = PanelIslemi.Yazi(p, "sorgu") switch
        {
            "ozet" => "Genel durum", "gelir" => "Gelir raporu", "aylik_gelir" => "Aylık gelir", "rezervasyonlar" => "Rezervasyonlar", "araclar" => "Araçlar",
            "musteriler" => "Müşteriler", "odemeler" => "Ödemeler", "bakimlar" => "Bakımlar", "kampanya_kullanimi" => "Kampanya kullanımı", var x => x ?? "?",
        };
        var parcalar = new List<string> { ad };
        if (PanelIslemi.Yazi(p, "baslangic") != null || PanelIslemi.Yazi(p, "bitis") != null) parcalar.Add($"{PanelIslemi.Yazi(p, "baslangic") ?? "…"} – {PanelIslemi.Yazi(p, "bitis") ?? "…"}");
        foreach (var alan in new[] { "durum", "arama", "kategori", "marka", "sube" })
            if (PanelIslemi.Yazi(p, alan) is string d) parcalar.Add(d);
        return string.Join(" · ", parcalar);
    }

    /// <summary>Sorguyu çalıştırır, sonucu modelin okuyacağı kısa metin olarak döndürür.</summary>
    public async Task<string> CalistirAsync(JsonObject p)
    {
        var sb = new StringBuilder();
        try
        {
            switch (PanelIslemi.Yazi(p, "sorgu"))
            {
                case "ozet": await OzetAsync(sb); break;
                case "gelir": await GelirAsync(p, sb); break;
                case "aylik_gelir": await AylikGelirAsync(p, sb); break;
                case "rezervasyonlar": await RezervasyonlarAsync(p, sb); break;
                case "araclar": await AraclarAsync(p, sb); break;
                case "musteriler": await MusterilerAsync(p, sb); break;
                case "odemeler": await OdemelerAsync(p, sb); break;
                case "bakimlar": await BakimlarAsync(p, sb); break;
                case "kampanya_kullanimi": await KampanyaKullanimiAsync(p, sb); break;
                default: sb.Append("Bilinmeyen sorgu. Geçerli sorgular: " + string.Join(", ", VeriSorgula.Sorgular)); break;
            }
        }
        catch (Exception hata) when (hata is not OperationCanceledException)
        {
            sb.Append("Sorgu çalıştırılamadı: " + hata.Message);
        }
        var metin = sb.ToString().TrimEnd();
        return metin.Length <= EnCokKarakter ? metin : metin[..EnCokKarakter] + "\n… (devamı kesildi; daha dar bir süzgeç kullan)";
    }

    // ---------------- Yardımcılar ----------------

    private static int Adet(JsonObject p, int varsayilan = 15) => (int)Math.Clamp(PanelIslemi.Sayi(p, "adet") ?? varsayilan, 1, 60);
    private static string Para(decimal t) => Bicim.Para(t);
    private static string Gun(DateTime t) => t.ToString("dd.MM.yyyy", Bicim.Tr);
    private static string Saat(DateTime t) => t.ToString("dd.MM.yyyy HH:mm", Bicim.Tr);

    /// <summary>Tarih aralığı; verilmediyse varsayılan (bitiş günü dahil).</summary>
    private static (DateTime Bas, DateTime Bit) Aralik(JsonObject p, DateTime varsayilanBas, DateTime varsayilanBit)
    {
        var bas = PanelIslemi.Tarih(p, "baslangic")?.Date ?? varsayilanBas;
        var bit = PanelIslemi.Tarih(p, "bitis")?.Date ?? varsayilanBit;
        return bit < bas ? (bit, bas) : (bas, bit);
    }

    private static DateTime AyBasi => new(DateTime.Today.Year, DateTime.Today.Month, 1);

    private static bool Icinde(string? metin, string? aranan) => aranan == null || PanelIslemi.Sade(metin).Contains(PanelIslemi.Sade(aranan));

    // ---------------- Sorgular ----------------

    private async Task OzetAsync(StringBuilder sb)
    {
        var v = await _rapor.PanelVerileriAsync();
        sb.AppendLine($"Bugün: {DateTime.Now.ToString("dd.MM.yyyy dddd HH:mm", Bicim.Tr)}");
        sb.AppendLine($"Araçlar: {v.ToplamArac} (kirada {v.KiradakiArac}, bakımda {v.BakimdakiArac}, müsait {v.ToplamArac - v.KiradakiArac - v.BakimdakiArac}) · doluluk %{v.DolulukOrani * 100:0}");
        sb.AppendLine($"Onay bekleyen talep: {v.BekleyenTalep} · bugün teslim: {v.BugunTeslimler.Count} · bugün iade: {v.BugunIadeler.Count} · geciken iade: {v.Gecikenler.Count}");
        sb.AppendLine($"Bu ay gelir: {Para(v.BuAyGelir)} (geçen ayın aynı dönemi: {Para(v.GecenAyAyniDonemGelir)})");
        sb.AppendLine("Son 12 ay gelir: " + string.Join(", ", v.AylikGelir.Select(g => $"{g.Etiket} {Para(g.Deger)}")));
        sb.AppendLine("En çok kiralanan araçlar (iptal/ret hariç, tüm zamanlar): " + string.Join(", ", v.EnCokKiralananlar.Select(g => $"{g.Etiket} ({g.Deger:0})")));
        sb.AppendLine("Kategorilere göre kiralama: " + string.Join(", ", v.KategoriDagilimi.Select(g => $"{g.Etiket} {g.Deger:0}")));
        if (v.Gecikenler.Count > 0) sb.AppendLine("Gecikenler: " + string.Join("; ", v.Gecikenler.Select(r => $"{r.Kod} {r.Musteri?.TamAd} {r.Arac?.TamAd} (iade {Saat(r.BitisTarihi)})")));
        if (v.BugunTeslimler.Count > 0) sb.AppendLine("Bugün teslim edilecekler: " + string.Join("; ", v.BugunTeslimler.Select(r => $"{r.Kod} {r.Musteri?.TamAd} {r.Arac?.TamAd} {r.BaslangicTarihi:HH:mm} {r.AlisSube?.Ad}")));
        if (v.BugunIadeler.Count > 0) sb.AppendLine("Bugün iade edilecekler: " + string.Join("; ", v.BugunIadeler.Select(r => $"{r.Kod} {r.Musteri?.TamAd} {r.Arac?.TamAd} {r.BitisTarihi:HH:mm} {r.IadeSube?.Ad}")));
    }

    private async Task GelirAsync(JsonObject p, StringBuilder sb)
    {
        var (bas, bit) = Aralik(p, AyBasi, DateTime.Today);
        var r = await _rapor.RaporAsync(bas, bit);
        var markalar = await _vt.Araclar.Select(a => new { a.Id, Marka = a.Marka!.Ad }).ToDictionaryAsync(a => a.Id, a => a.Marka);
        var satirlar = r.Araclar.Where(a => Icinde(a.Kategori, PanelIslemi.Yazi(p, "kategori")) && Icinde(a.Sube, PanelIslemi.Yazi(p, "sube"))
                                            && Icinde(markalar.GetValueOrDefault(a.AracId), PanelIslemi.Yazi(p, "marka"))).ToList();
        sb.AppendLine($"Gelir raporu {Gun(r.Baslangic)} – {Gun(r.Bitis)} (gelir = bu aralıkta iade edilen, tamamlanan kiralamaların toplam tutarı)");
        sb.AppendLine($"Toplam gelir: {Para(r.ToplamGelir)} · tamamlanan kiralama: {r.KiralamaSayisi} · kiralama başına ortalama: {Para(r.OrtalamaKiralama)} · ortalama araç kullanım oranı: %{r.OrtalamaKullanim * 100:0}");
        var siralama = PanelIslemi.Yazi(p, "siralama");
        Func<AracRaporSatiri, decimal> anahtar = siralama == "kiralama" ? a => a.KiralamaSayisi : a => a.Gelir;
        var adet = Adet(p, 10);
        sb.AppendLine($"En çok {(siralama == "kiralama" ? "kiralanan" : "kazandıran")} {Math.Min(adet, satirlar.Count)} araç:");
        foreach (var a in satirlar.OrderByDescending(anahtar).ThenByDescending(a => a.Gelir).Take(adet))
            sb.AppendLine($"- {a.Plaka} {a.Arac} ({a.Kategori}, {a.Sube}): gelir {Para(a.Gelir)}, {a.KiralamaSayisi} kiralama, {a.KiraliGun} gün kirada, kullanım %{a.KullanimOrani * 100:0}");
        sb.AppendLine("En az kazandıran 5 araç: " + string.Join("; ", satirlar.OrderBy(anahtar).ThenBy(a => a.KullanimOrani).Take(5).Select(a => $"{a.Plaka} {a.Arac} {Para(a.Gelir)} ({a.KiralamaSayisi} kiralama)")));
        sb.AppendLine("Şubelere göre (alış şubesi): " + string.Join("; ", r.Subeler.Select(s => $"{s.Sube} {Para(s.Gelir)} ({s.KiralamaSayisi})")));
        sb.AppendLine("Kategorilere göre: " + string.Join("; ", satirlar.GroupBy(a => a.Kategori).OrderByDescending(g => g.Sum(a => a.Gelir))
            .Select(g => $"{g.Key} {Para(g.Sum(a => a.Gelir))} ({g.Sum(a => a.KiralamaSayisi)} kiralama)")));
        sb.AppendLine("Markalara göre: " + string.Join("; ", satirlar.GroupBy(a => markalar.GetValueOrDefault(a.AracId) ?? "?").OrderByDescending(g => g.Sum(a => a.Gelir))
            .Select(g => $"{g.Key} {Para(g.Sum(a => a.Gelir))} ({g.Sum(a => a.KiralamaSayisi)} kiralama)")));
    }

    private async Task AylikGelirAsync(JsonObject p, StringBuilder sb)
    {
        var (bas, bit) = Aralik(p, AyBasi.AddMonths(-11), DateTime.Today);
        var ilkAy = new DateTime(bas.Year, bas.Month, 1);
        var tamamlananlar = await _vt.Rezervasyonlar.Where(r => r.Durum == RezervasyonDurumu.Tamamlandi && r.IadeTarihi >= ilkAy && r.IadeTarihi < bit.AddDays(1))
            .Select(r => new { r.IadeTarihi, r.ToplamTutar, Sube = r.AlisSube!.Ad }).ToListAsync();
        sb.AppendLine($"Aylık gelir (tamamlanan kiralamalar, iade tarihine göre) {Gun(bas)} – {Gun(bit)}; her ayın en çok kazandıran 3 şubesiyle (alış şubesi):");
        for (var ay = ilkAy; ay <= bit; ay = ay.AddMonths(1))
        {
            var o = tamamlananlar.Where(r => r.IadeTarihi >= ay && r.IadeTarihi < ay.AddMonths(1)).ToList();
            var subeler = o.GroupBy(r => r.Sube).OrderByDescending(g => g.Sum(r => r.ToplamTutar)).Take(3).Select(g => $"{g.Key} {Para(g.Sum(r => r.ToplamTutar))}");
            sb.AppendLine($"- {ay.ToString("MMMM yyyy", Bicim.Tr)}: {Para(o.Sum(r => r.ToplamTutar))} ({o.Count} kiralama){(o.Count > 0 ? " · şubeler: " + string.Join(", ", subeler) : "")}");
        }
        sb.AppendLine($"Toplam: {Para(tamamlananlar.Sum(r => r.ToplamTutar))} ({tamamlananlar.Count} kiralama). Araç / kategori / marka kırılımı için: gelir sorgusu + baslangic/bitis.");
    }

    /// <summary>"onay_bekliyor", "Onay Bekliyor", "bekleyen" → durum.</summary>
    private static RezervasyonDurumu? RezervasyonDurumuBul(string? durum) => PanelIslemi.Sade(durum).Replace("_", " ") switch
    {
        "onay bekliyor" or "bekleyen" or "bekliyor" or "talep" => RezervasyonDurumu.OnayBekliyor,
        "onaylandi" or "onayli" => RezervasyonDurumu.Onaylandi,
        "kirada" or "devam eden" => RezervasyonDurumu.Kirada,
        "tamamlandi" or "tamamlanan" => RezervasyonDurumu.Tamamlandi,
        "iptal" or "iptal edildi" => RezervasyonDurumu.IptalEdildi,
        "reddedildi" or "red" => RezervasyonDurumu.Reddedildi,
        _ => null,
    };

    private async Task RezervasyonlarAsync(JsonObject p, StringBuilder sb)
    {
        var sorgu = _vt.Rezervasyonlar.Include(r => r.Musteri).Include(r => r.Arac).ThenInclude(a => a!.Marka).Include(r => r.Arac).ThenInclude(a => a!.Kategori)
            .Include(r => r.AlisSube).Include(r => r.IadeSube).AsNoTracking();
        var durum = PanelIslemi.Sade(PanelIslemi.Yazi(p, "durum")).Replace("_", " ");
        var simdi = DateTime.Now;
        if (durum is "geciken" or "gecikmis") sorgu = sorgu.Where(r => r.Durum == RezervasyonDurumu.Kirada && r.BitisTarihi < simdi);
        else if (durum is "bugun teslim") sorgu = sorgu.Where(r => r.Durum == RezervasyonDurumu.Onaylandi && r.BaslangicTarihi >= DateTime.Today && r.BaslangicTarihi < DateTime.Today.AddDays(1));
        else if (durum is "bugun iade") sorgu = sorgu.Where(r => r.Durum == RezervasyonDurumu.Kirada && r.BitisTarihi >= DateTime.Today && r.BitisTarihi < DateTime.Today.AddDays(1));
        else if (RezervasyonDurumuBul(durum) is RezervasyonDurumu d) sorgu = sorgu.Where(r => r.Durum == d);
        if (PanelIslemi.Tarih(p, "baslangic") is DateTime bas) sorgu = sorgu.Where(r => r.BitisTarihi >= bas.Date);
        if (PanelIslemi.Tarih(p, "bitis") is DateTime bit) sorgu = sorgu.Where(r => r.BaslangicTarihi < bit.Date.AddDays(1));
        var liste = await sorgu.ToListAsync();
        var arama = PanelIslemi.Yazi(p, "arama");
        if (arama != null)
        {
            var plaka = AracSecici.PlakaAnahtari(arama);
            liste = liste.Where(r => Icinde($"{r.Kod} {r.Musteri?.TamAd} {r.Musteri?.Email} {r.Musteri?.PhoneNumber} {r.Arac?.TamAd}", arama)
                                     || (plaka.Length >= 4 && AracSecici.PlakaAnahtari(r.Arac?.Plaka).Contains(plaka))).ToList();
        }
        liste = liste.Where(r => Icinde(r.Arac?.Kategori?.Ad, PanelIslemi.Yazi(p, "kategori")) && Icinde(r.Arac?.Marka?.Ad, PanelIslemi.Yazi(p, "marka"))
                                 && (PanelIslemi.Yazi(p, "sube") == null || Icinde(r.AlisSube?.Ad, PanelIslemi.Yazi(p, "sube")) || Icinde(r.IadeSube?.Ad, PanelIslemi.Yazi(p, "sube")))).ToList();
        liste = PanelIslemi.Yazi(p, "siralama") switch
        {
            "gelir" => liste.OrderByDescending(r => r.ToplamTutar).ToList(),
            "eski" => liste.OrderBy(r => r.BaslangicTarihi).ToList(),
            "yeni" => liste.OrderByDescending(r => r.OlusturmaTarihi).ToList(),
            _ => durum is "onay bekliyor" or "bekleyen" ? liste.OrderBy(r => r.OlusturmaTarihi).ToList() : liste.OrderByDescending(r => r.BaslangicTarihi).ToList(),
        };
        sb.AppendLine($"{liste.Count} rezervasyon · toplam tutar {Para(liste.Sum(r => r.ToplamTutar))} · durumlar: "
            + string.Join(", ", liste.GroupBy(r => r.Durum).Select(g => $"{g.Key.Ad()} {g.Count()}")));
        foreach (var r in liste.Take(Adet(p)))
            sb.AppendLine($"- {r.Kod} · {r.Musteri?.TamAd} ({r.Musteri?.Email}) · {r.Arac?.TamAd} {r.Arac?.Plaka} · {Saat(r.BaslangicTarihi)} – {Saat(r.BitisTarihi)} · {r.GunSayisi} gün · "
                          + $"{Para(r.ToplamTutar)}{(r.Indirim > 0 ? $" (indirim {Para(r.Indirim)} {r.IndirimAciklamasi})" : "")} · {r.Durum.Ad()}{(r.Durum == RezervasyonDurumu.Kirada && r.BitisTarihi < simdi ? " (GECİKMİŞ)" : "")} · {r.AlisSube?.Ad}"
                          + (r.DurumAciklamasi != null ? $" · not: {r.DurumAciklamasi}" : ""));
        if (liste.Count > Adet(p)) sb.AppendLine($"… ve {liste.Count - Adet(p)} rezervasyon daha.");
    }

    private async Task AraclarAsync(JsonObject p, StringBuilder sb)
    {
        var sorgu = _vt.Araclar.Include(a => a.Marka).Include(a => a.Kategori).Include(a => a.Sube).Include(a => a.YakitTuru).Include(a => a.VitesTuru).AsNoTracking();
        var durum = PanelIslemi.Sade(PanelIslemi.Yazi(p, "durum"));
        sorgu = durum switch
        {
            "musait" => sorgu.Where(a => a.Durum == AracDurumu.Musait),
            "kirada" => sorgu.Where(a => a.Durum == AracDurumu.Kirada),
            "bakimda" => sorgu.Where(a => a.Durum == AracDurumu.Bakimda),
            "pasif" => sorgu.Where(a => a.Durum == AracDurumu.Pasif),
            _ => sorgu.Where(a => a.Durum != AracDurumu.Pasif),
        };
        var tarihli = PanelIslemi.Tarih(p, "baslangic") is DateTime bas && PanelIslemi.Tarih(p, "bitis") is DateTime bit;
        if (tarihli)
        {
            var b1 = PanelIslemi.Tarih(p, "baslangic")!.Value;
            var b2 = PanelIslemi.Tarih(p, "bitis")!.Value;
            if (b2.TimeOfDay == TimeSpan.Zero) b2 = b2.AddDays(1).AddMinutes(-1);
            sorgu = new MusaitlikServisi(_vt).SadeceMusaitler(sorgu, b1, b2);
        }
        var liste = (await sorgu.ToListAsync()).Where(a => Icinde(a.Kategori?.Ad, PanelIslemi.Yazi(p, "kategori")) && Icinde(a.Marka?.Ad, PanelIslemi.Yazi(p, "marka"))
            && Icinde(a.Sube?.Ad, PanelIslemi.Yazi(p, "sube"))
            && (PanelIslemi.Yazi(p, "arama") == null || Icinde($"{a.TamAd} {a.Yil} {a.Renk}", PanelIslemi.Yazi(p, "arama")) || AracSecici.PlakaAnahtari(a.Plaka).Contains(AracSecici.PlakaAnahtari(PanelIslemi.Yazi(p, "arama"))))).ToList();
        var kiralama = (await _vt.Rezervasyonlar.Where(r => r.Durum == RezervasyonDurumu.Tamamlandi || r.Durum == RezervasyonDurumu.Kirada || r.Durum == RezervasyonDurumu.Onaylandi)
            .GroupBy(r => r.AracId).Select(g => new { g.Key, Sayi = g.Count() }).ToListAsync()).ToDictionary(x => x.Key, x => x.Sayi);
        liste = PanelIslemi.Yazi(p, "siralama") switch
        {
            "fiyat_artan" => liste.OrderBy(a => a.GunlukFiyat).ToList(),
            "fiyat_azalan" => liste.OrderByDescending(a => a.GunlukFiyat).ToList(),
            "km" => liste.OrderByDescending(a => a.Kilometre).ToList(),
            "yeni" => liste.OrderByDescending(a => a.Yil).ThenByDescending(a => a.EklenmeTarihi).ToList(),
            "eski" => liste.OrderBy(a => a.Yil).ToList(),
            "kiralama" or "gelir" => liste.OrderByDescending(a => kiralama.GetValueOrDefault(a.Id)).ToList(),
            _ => liste.OrderBy(a => a.Marka?.Ad).ThenBy(a => a.Model).ToList(),
        };
        sb.AppendLine($"{liste.Count} araç{(tarihli ? " (bu tarihlerde müsait)" : "")}" + (liste.Count > 0 ? $" · günlük fiyat en düşük {Para(liste.Min(a => a.GunlukFiyat))}, en yüksek {Para(liste.Max(a => a.GunlukFiyat))}, ortalama {Para(Math.Round(liste.Average(a => a.GunlukFiyat)))}" : ""));
        sb.AppendLine("Durumlar: " + string.Join(", ", liste.GroupBy(a => a.Durum).Select(g => $"{g.Key.Ad()} {g.Count()}")) + " · kategoriler: " + string.Join(", ", liste.GroupBy(a => a.Kategori?.Ad).Select(g => $"{g.Key} {g.Count()}")));
        foreach (var a in liste.Take(Adet(p, 20)))
            sb.AppendLine($"- {a.Plaka} {a.TamAd} {a.Yil} · {a.Kategori?.Ad} · {a.YakitTuru?.Ad}/{a.VitesTuru?.Ad} · {a.Renk} · {a.Kilometre:N0} km · günlük {Para(a.GunlukFiyat)} · depozito {Para(a.Depozito)} · {a.Durum.Ad()} · {a.Sube?.Ad} · {kiralama.GetValueOrDefault(a.Id)} kiralama{(a.OneCikan ? " · öne çıkan" : "")}");
        if (liste.Count > Adet(p, 20)) sb.AppendLine($"… ve {liste.Count - Adet(p, 20)} araç daha.");
    }

    private async Task MusterilerAsync(JsonObject p, StringBuilder sb)
    {
        var roller = await KullaniciRolleri.RollerAsync(_vt);
        var kullanicilar = (await _vt.Users.AsNoTracking().ToListAsync()).Where(k => roller.GetValueOrDefault(k.Id) != Roller.SuperAdmin).ToList();
        // SQLite ondalık sayıları toplayamadığı için toplama bellekte yapılır
        var harcama = (await _vt.Rezervasyonlar.Where(r => r.Durum == RezervasyonDurumu.Tamamlandi).Select(r => new { r.MusteriId, r.ToplamTutar }).ToListAsync())
            .GroupBy(r => r.MusteriId).ToDictionary(g => g.Key, g => new { Sayi = g.Count(), Toplam = g.Sum(r => r.ToplamTutar) });
        var durum = PanelIslemi.Sade(PanelIslemi.Yazi(p, "durum")).Replace("_", " ");
        var liste = kullanicilar.Where(k => durum switch
        {
            "kara liste" or "karaliste" => k.KaraListede,
            "dondurulmus" => k.Dondurulmus,
            "personel" or "yetkili" => roller.GetValueOrDefault(k.Id, Roller.Musteri) != Roller.Musteri,
            _ => true,
        }).Where(k => PanelIslemi.Yazi(p, "arama") == null || Icinde($"{k.TamAd} {k.Email} {k.PhoneNumber}", PanelIslemi.Yazi(p, "arama"))).ToList();
        liste = PanelIslemi.Yazi(p, "siralama") switch
        {
            "yeni" => liste.OrderByDescending(k => k.KayitTarihi).ToList(),
            "eski" => liste.OrderBy(k => k.KayitTarihi).ToList(),
            "kiralama" => liste.OrderByDescending(k => harcama.GetValueOrDefault(k.Id)?.Sayi ?? 0).ToList(),
            _ => liste.OrderByDescending(k => harcama.GetValueOrDefault(k.Id)?.Toplam ?? 0).ToList(),
        };
        sb.AppendLine($"Toplam kullanıcı: {kullanicilar.Count} · bu ay yeni üye: {kullanicilar.Count(k => k.KayitTarihi >= AyBasi)} · kara listede: {kullanicilar.Count(k => k.KaraListede)} · "
                      + $"yetkili (Admin/Personel): {kullanicilar.Count(k => roller.GetValueOrDefault(k.Id, Roller.Musteri) != Roller.Musteri)}");
        sb.AppendLine($"Süzgece uyan: {liste.Count}");
        foreach (var k in liste.Take(Adet(p)))
        {
            var h = harcama.GetValueOrDefault(k.Id);
            sb.AppendLine($"- {k.TamAd} · {k.Email} · {k.PhoneNumber ?? "telefon yok"} · {Roller.Ad(roller.GetValueOrDefault(k.Id, Roller.Musteri))} · üyelik {Gun(k.KayitTarihi)} · "
                          + $"{h?.Sayi ?? 0} tamamlanan kiralama, {Para(h?.Toplam ?? 0)}{(k.KaraListede ? $" · KARA LİSTEDE ({k.KaraListeSebebi})" : "")}{(k.Dondurulmus ? " · DONDURULMUŞ" : "")}");
        }
    }

    private async Task OdemelerAsync(JsonObject p, StringBuilder sb)
    {
        var (bas, bit) = Aralik(p, AyBasi, DateTime.Today);
        var odemeler = await _vt.Odemeler.Where(o => o.Tarih >= bas && o.Tarih < bit.AddDays(1)).AsNoTracking().ToListAsync();
        sb.AppendLine($"Ödemeler {Gun(bas)} – {Gun(bit)}: {odemeler.Count} hareket");
        foreach (var g in odemeler.GroupBy(o => o.Tur)) sb.AppendLine($"- {g.Key.Ad()}: {Para(g.Sum(o => o.Tutar))} ({g.Count()})");
        sb.AppendLine("Yönteme göre (kira + ceza tahsilatı): " + string.Join(", ", odemeler.Where(o => o.Tur is OdemeTuru.KiraBedeli or OdemeTuru.Ceza)
            .GroupBy(o => o.Yontem).Select(g => $"{g.Key.Ad()} {Para(g.Sum(o => o.Tutar))}")));
        sb.AppendLine($"Tahsil edilen kira + ceza toplamı: {Para(odemeler.Where(o => o.Tur is OdemeTuru.KiraBedeli or OdemeTuru.Ceza).Sum(o => o.Tutar))}");
    }

    private async Task BakimlarAsync(JsonObject p, StringBuilder sb)
    {
        var sorgu = _vt.Bakimlar.Include(b => b.Arac).ThenInclude(a => a!.Marka).AsNoTracking();
        if (PanelIslemi.Sade(PanelIslemi.Yazi(p, "durum")) is "acik" or "devam eden" or "bakimda") sorgu = sorgu.Where(b => !b.Tamamlandi);
        if (PanelIslemi.Tarih(p, "baslangic") is DateTime bas) sorgu = sorgu.Where(b => b.BitisTarihi >= bas);
        if (PanelIslemi.Tarih(p, "bitis") is DateTime bit) sorgu = sorgu.Where(b => b.BaslangicTarihi < bit.Date.AddDays(1));
        var liste = (await sorgu.OrderByDescending(b => b.BaslangicTarihi).ToListAsync())
            .Where(b => PanelIslemi.Yazi(p, "arama") == null || Icinde($"{b.Arac?.TamAd} {b.Arac?.Plaka}", PanelIslemi.Yazi(p, "arama"))).ToList();
        sb.AppendLine($"{liste.Count} bakım kaydı · açık: {liste.Count(b => !b.Tamamlandi)} · toplam maliyet {Para(liste.Sum(b => b.Maliyet))}");
        foreach (var b in liste.Take(Adet(p)))
            sb.AppendLine($"- {b.Arac?.Plaka} {b.Arac?.TamAd} · {b.Tur.Ad()} · {Saat(b.BaslangicTarihi)} – {Saat(b.BitisTarihi)} · {Para(b.Maliyet)} · {(b.Tamamlandi ? "tamamlandı" : "AÇIK")}{(b.Aciklama != null ? " · " + b.Aciklama : "")}");
    }

    private async Task KampanyaKullanimiAsync(JsonObject p, StringBuilder sb)
    {
        var (bas, bit) = Aralik(p, new DateTime(2000, 1, 1), DateTime.Today.AddYears(5));
        var liste = (await _vt.Rezervasyonlar.Where(r => r.Durum != RezervasyonDurumu.IptalEdildi && r.Durum != RezervasyonDurumu.Reddedildi
                && r.BaslangicTarihi >= bas && r.BaslangicTarihi < bit.AddDays(1))
            .Select(r => new { r.IndirimAciklamasi, r.Indirim, r.ToplamTutar }).ToListAsync()).Where(r => r.Indirim > 0).ToList();
        sb.AppendLine($"İndirimli rezervasyon: {liste.Count} · toplam verilen indirim {Para(liste.Sum(r => r.Indirim))}"
                      + (PanelIslemi.Yazi(p, "baslangic") != null ? $" ({Gun(bas)} – {Gun(bit)}, alış tarihine göre)" : " (tüm zamanlar)"));
        foreach (var g in liste.GroupBy(r => r.IndirimAciklamasi ?? "(adsız)").OrderByDescending(g => g.Count()))
            sb.AppendLine($"- {g.Key}: {g.Count()} kez · indirim {Para(g.Sum(r => r.Indirim))} · bu rezervasyonların tutarı {Para(g.Sum(r => r.ToplamTutar))}");
        var kampanyalar = await _vt.Kampanyalar.AsNoTracking().ToListAsync();
        sb.AppendLine("Tanımlı kampanyalar: " + string.Join(", ", kampanyalar.Select(k => $"{k.Ad} {k.OranYazisi}{(k.Aktif ? "" : " (kapalı)")}")));
    }
}
