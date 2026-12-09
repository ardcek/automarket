// ============================================================================
// KAMPANYA İŞLEMLERİ (Yapay Zekâ Asistanı): müşterilere sorulan bilgiler
// (Meslek, Öğrenci mi...) ve indirim kampanyaları. Altyapı: ../PanelIslemleri.cs
// Kampanyanın fiyata nasıl yansıdığı: Servisler/KampanyaServisi.cs
// ============================================================================
using System.Globalization;
using System.Text.Json.Nodes;
using AracKiralama.Modeller;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

// =============================== MÜŞTERİ BİLGİLERİ ===============================

/// <summary>Müşterilere sorulacak yeni bir bilgi ekler (örn. Meslek). Zaten varsa eksik seçenekleri ekler.</summary>
public class MusteriBilgisiEkle : PanelIslemi
{
    public override string Tur => "musteri_bilgisi_ekle";
    public override string Baslik => "Müşteri bilgisi ekle";
    public override string Ikon => "bi-person-vcard";
    public override string Aciklama => "Müşterilere sorulacak yeni bir bilgi ekler (kayıt formunda ve profilde sorulur), örn. Meslek, Öğrenci mi. Kampanyalarda koşul olarak kullanılabilir. "
        + "bilgi_turu: secim (seçenekli liste), evet_hayir, sayi, yazi. Zaten varsa sadece eksik seçenekleri ekler.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"),
        ["bilgi_turu"] = Secim(TurSecenekleri),
        ["secenekler"] = YaziListesi(),
        ["kayitta_sor"] = EvetHayir(true),
        ["zorunlu"] = EvetHayir(false),
    }, ["ad", "bilgi_turu", "secenekler"]);

    private static readonly string[] AracaAitAdlar = ["Kategori", "Araç kategorisi", "Araç sınıfı", "Marka", "Araç markası", "Gün", "Gün sayısı", "Kiralama süresi", "Süre", "Tarih", "Araç"];

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ad = Yazi(p, "ad");
        var tur = TurCevir(Yazi(p, "bilgi_turu"));
        var secenekler = Liste(p, "secenekler");
        if (ad == null) { hatalar.Add("Bilginin adı boş olamaz."); return Task.FromResult(""); }
        if (ad.Length > 60) hatalar.Add("Bilginin adı en fazla 60 karakter.");
        if (tur == OzellikTuru.Secim && secenekler.Count == 0) hatalar.Add("Seçim listesi için en az bir seçenek gerekli.");
        // Araca ait koşullar müşteri bilgisi değildir (küçük modeller "SUV'lara indirim" için "Kategori" sorusu eklemeye kalkabiliyor)
        if (AracaAitAdlar.Any(a => PlanBaglami.Karsilastirici.Equals(a, ad)))
            hatalar.Add($"\"{ad}\" araca ait bir bilgi, müşteriye sorulmaz. Kampanyada kategori / marka / en_az_gun alanlarını kullanın; bu kartı çıkarın.");

        var mevcut = AdIle(b.MusteriAlanlari, a => a.Ad, ad);
        if (mevcut != null)
        {
            // Zaten var: yeniden eklenmez, sadece listede olmayan seçenekler eklenir
            p["ad"] = mevcut.Ad;
            var eksikler = secenekler.Where(s => !mevcut.SecenekListesi.Contains(s, PlanBaglami.Karsilastirici)).ToList();
            b.YeniMusteriAlanlari[mevcut.Ad] = (mevcut.Tur, eksikler);
            return Task.FromResult(eksikler.Count == 0 ? $"\"{mevcut.Ad}\" zaten var; değişiklik yok." : $"\"{mevcut.Ad}\" zaten var; eklenecek seçenekler: {string.Join(", ", eksikler)}");
        }
        b.YeniMusteriAlanlari[ad] = (tur, tur == OzellikTuru.Secim ? secenekler : new());
        return Task.FromResult($"\"{ad}\" ({tur.Ad()}){(tur == OzellikTuru.Secim ? ": " + string.Join(", ", secenekler) : "")}{(Evet(p, "kayitta_sor", true) ? " · kayıt formunda sorulur" : "")}{(Evet(p, "zorunlu", false) ? " · zorunlu" : "")}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var ad = Yazi(p, "ad")!;
        var mevcut = AdIle(await o.Vt.MusteriAlanlari.ToListAsync(), a => a.Ad, ad);
        if (mevcut != null)
        {
            // Zaten var: sadece eksik seçenekleri ekle
            var geri = Geri(("guncellenenId", mevcut.Id), ("eskiSecenekler", mevcut.Secenekler));
            var yeniler = mevcut.SecenekListesi.Concat(Liste(p, "secenekler")).Distinct(PlanBaglami.Karsilastirici);
            mevcut.Secenekler = mevcut.Tur == OzellikTuru.Secim ? string.Join("|", yeniler) : mevcut.Secenekler;
            await o.Vt.SaveChangesAsync();
            return geri;
        }
        var tur = TurCevir(Yazi(p, "bilgi_turu"));
        var alan = new MusteriAlani
        {
            Ad = ad, Tur = tur, Secenekler = tur == OzellikTuru.Secim ? string.Join("|", Liste(p, "secenekler")) : null,
            KayittaGoster = Evet(p, "kayitta_sor", true), Zorunlu = Evet(p, "zorunlu", false),
            Sira = await o.Vt.MusteriAlanlari.CountAsync() + 1,
        };
        o.Vt.MusteriAlanlari.Add(alan);   // INSERT INTO "MusteriAlanlari"
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", alan.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        if (geri["eklenenId"] is JsonNode eklenen)
        {
            var id = eklenen.GetValue<int>();
            if (await o.Vt.Kampanyalar.AnyAsync(k => k.MusteriAlanId == id))
                throw new IsKuraliHatasi("Bu müşteri bilgisi bir kampanyada kullanılıyor; önce o kampanyayı silin ya da o kaydı geri alın.");
            await o.Vt.MusteriAlanDegerleri.Where(d => d.AlanId == id).ExecuteDeleteAsync();
            await o.Vt.MusteriAlanlari.Where(a => a.Id == id).ExecuteDeleteAsync();
        }
        else if (geri["guncellenenId"] is JsonNode guncellenen)
        {
            var alan = await o.Vt.MusteriAlanlari.FindAsync(guncellenen.GetValue<int>());
            if (alan != null) { alan.Secenekler = Yazi(geri, "eskiSecenekler"); await o.Vt.SaveChangesAsync(); }
        }
    }

    public override string? Link(JsonObject p) => "/Yonetim/MusteriAlanlari";
}

/// <summary>Var olan bir müşteri bilgisinin adını, seçeneklerini, kayıtta sorulup sorulmadığını değiştirir.</summary>
public class MusteriBilgisiGuncelle : PanelIslemi
{
    public override string Tur => "musteri_bilgisi_guncelle";
    public override string Baslik => "Müşteri bilgisini güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "VAR OLAN bir müşteri bilgisini değiştirir. ad: MÜŞTERİ BİLGİLERİ listesindeki ad. Sadece değişecek alanları yaz: yeni_ad, "
        + "secenek_ekle / secenek_cikar (seçim listesi), kayitta_sor, zorunlu, aktif (false = artık sorulmaz).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"), ["yeni_ad"] = Sema("string"), ["secenek_ekle"] = YaziListesi(), ["secenek_cikar"] = YaziListesi(),
        ["kayitta_sor"] = Sema("boolean"), ["zorunlu"] = Sema("boolean"), ["aktif"] = Sema("boolean"),
    }, ["ad"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var alan = Esle(p, "ad", b.MusteriAlanlari, a => a.Ad);
        // Aynı istekte az önce eklenen bilgi de güncellenebilir
        if (alan == null && Yazi(p, "ad") is string yeniAlan && b.YeniMusteriAlanlari.TryGetValue(yeniAlan, out var plan))
            alan = new MusteriAlani { Ad = yeniAlan, Tur = plan.Tur, Secenekler = string.Join("|", plan.Secenekler) };
        if (alan == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "müşteri bilgisi", b.MusteriAlanlari.Select(a => a.Ad))); return ""; }
        var degisenler = new List<string>();
        if (Yazi(p, "yeni_ad") is string yeniAd)
        {
            if (yeniAd.Length > 60) hatalar.Add("Ad en fazla 60 karakter.");
            if (AdIle(b.MusteriAlanlari.Where(a => a.Id != alan.Id), a => a.Ad, yeniAd) != null) hatalar.Add($"\"{yeniAd}\" adında başka bir müşteri bilgisi var.");
            degisenler.Add($"ad → \"{yeniAd}\"");
            b.YeniMusteriAlanlari[yeniAd] = (alan.Tur, alan.SecenekListesi.ToList());
        }
        var ekle = Liste(p, "secenek_ekle").Where(s => !alan.SecenekListesi.Contains(s, PlanBaglami.Karsilastirici)).ToList();
        var cikar = Liste(p, "secenek_cikar");
        if ((ekle.Count > 0 || cikar.Count > 0) && alan.Tur != OzellikTuru.Secim) hatalar.Add($"\"{alan.Ad}\" seçim listesi değil; seçenek eklenemez.");
        if (ekle.Count > 0) { degisenler.Add("eklenecek seçenekler: " + string.Join(", ", ekle)); b.YeniMusteriAlanlari[alan.Ad] = (alan.Tur, ekle); }
        foreach (var s in cikar)
        {
            if (!alan.SecenekListesi.Contains(s, PlanBaglami.Karsilastirici)) { hatalar.Add($"\"{s}\" zaten \"{alan.Ad}\" seçenekleri arasında yok."); continue; }
            var kullanan = b.Kampanyalar.FirstOrDefault(k => k.MusteriAlanId == alan.Id && k.MusteriDegerListesi.Contains(s, PlanBaglami.Karsilastirici));
            if (kullanan != null) hatalar.Add($"\"{s}\" seçeneği \"{kullanan.Ad}\" kampanyasında kullanılıyor; önce kampanyayı değiştirin.");
        }
        if (cikar.Count > 0) degisenler.Add("çıkarılacak seçenekler: " + string.Join(", ", cikar));
        if (EvetMi(p, "kayitta_sor") is bool ks) degisenler.Add(ks ? "kayıt formunda sorulacak" : "kayıt formunda sorulmayacak");
        if (EvetMi(p, "zorunlu") is bool z) degisenler.Add(z ? "zorunlu olacak" : "isteğe bağlı olacak");
        if (EvetMi(p, "aktif") is bool ak) degisenler.Add(ak ? "yayına alınacak" : "artık sorulmayacak (gizlenecek)");
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış.");
        await Task.CompletedTask;
        return $"\"{alan.Ad}\": {string.Join(", ", degisenler)}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var alan = AdIle(await o.Vt.MusteriAlanlari.ToListAsync(), a => a.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", alan.Id), ("eski", Anlik.Al(o.Vt, alan)));
        if (Yazi(p, "yeni_ad") is string yeniAd) alan.Ad = yeniAd;
        if (alan.Tur == OzellikTuru.Secim)
        {
            var cikar = Liste(p, "secenek_cikar");
            var liste = alan.SecenekListesi.Where(s => !cikar.Contains(s, PlanBaglami.Karsilastirici)).Concat(Liste(p, "secenek_ekle")).Distinct(PlanBaglami.Karsilastirici);
            alan.Secenekler = string.Join("|", liste);
        }
        if (EvetMi(p, "kayitta_sor") is bool ks) alan.KayittaGoster = ks;
        if (EvetMi(p, "zorunlu") is bool z) alan.Zorunlu = z;
        if (EvetMi(p, "aktif") is bool ak) alan.Aktif = ak;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var alan = await o.Vt.MusteriAlanlari.FindAsync(geri["id"]!.GetValue<int>());
        if (alan == null) return;
        Anlik.Yukle(o.Vt, alan, geri["eski"]!.AsObject());
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/MusteriAlanlari";
}

/// <summary>Bir müşteri bilgisini ve müşterilerin bu bilgideki cevaplarını siler.</summary>
public class MusteriBilgisiSil : PanelIslemi
{
    public override string Tur => "musteri_bilgisi_sil";
    public override string Baslik => "Müşteri bilgisini sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir müşteri bilgisini ve müşterilerin bu bilgideki cevaplarını siler. ad: MÜŞTERİ BİLGİLERİ listesindeki ad. Bir kampanyada kullanılıyorsa önce o kampanya silinmeli (kampanya_sil, aynı istekte önce).";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    /// <summary>Aynı istekte silinecek kampanyalar (önce kampanya_sil yazıldıysa bu bilgi silinebilir).</summary>
    internal static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlanBaglami, HashSet<int>> SilinecekKampanyalar = new();

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var alan = Esle(p, "ad", b.MusteriAlanlari, a => a.Ad);
        if (alan == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "müşteri bilgisi", b.MusteriAlanlari.Select(a => a.Ad))); return ""; }
        var silinecekler = SilinecekKampanyalar.GetOrCreateValue(b);
        var kullanan = b.Kampanyalar.Where(k => k.MusteriAlanId == alan.Id && !silinecekler.Contains(k.Id)).Select(k => k.Ad).ToList();
        if (kullanan.Count > 0) hatalar.Add($"\"{alan.Ad}\" şu kampanyalarda koşul: {string.Join(", ", kullanan)}. Önce onları silin (kampanya_sil) ya da koşulu kaldırın.");
        var cevap = await b.Vt.MusteriAlanDegerleri.CountAsync(d => d.AlanId == alan.Id);
        return $"\"{alan.Ad}\" ve {cevap} müşterinin cevabı silinecek.";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var alan = AdIle(await o.Vt.MusteriAlanlari.ToListAsync(), a => a.Ad, Yazi(p, "ad"))!;
        var degerler = await o.Vt.MusteriAlanDegerleri.Where(d => d.AlanId == alan.Id).ToListAsync();
        var geri = Geri(("kayit", Anlik.Al(o.Vt, alan)), ("degerler", new JsonArray(degerler.Select(d => (JsonNode)Anlik.Al(o.Vt, d)).ToArray())));
        o.Vt.MusteriAlanDegerleri.RemoveRange(degerler);
        o.Vt.MusteriAlanlari.Remove(alan);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.MusteriAlanlari.Add(Anlik.Olustur<MusteriAlani>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
        var kullanicilar = (await o.Vt.Users.Select(k => k.Id).ToListAsync()).ToHashSet();
        foreach (var d in geri["degerler"]!.AsArray().OfType<JsonObject>())
            if (kullanicilar.Contains(Yazi(d, "KullaniciId") ?? "")) o.Vt.MusteriAlanDegerleri.Add(Anlik.Olustur<MusteriAlanDegeri>(o.Vt, d));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/MusteriAlanlari";
}

// =============================== KAMPANYALAR ===============================

/// <summary>Kampanya ekleme ve güncellemede ortak koşul kontrolü ve aktarımı.</summary>
internal static class KampanyaKosullari
{
    /// <summary>Koşulu kaldırmak için kullanılan değer (kampanya_guncelle).</summary>
    public static bool Kaldir(JsonObject p, string ad) => PanelIslemi.Sade(PanelIslemi.Yazi(p, ad)) is "yok" or "kaldir" or "hepsi" or "herkes" or "-";

    /// <summary>Koşulları kontrol eder (adları düzeltir) ve okunur listesini döndürür.</summary>
    public static List<string> Denetle(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kosullar = new List<string>();
        var bilgi = PanelIslemi.Yazi(p, "musteri_bilgisi");
        var deger = PanelIslemi.Yazi(p, "musteri_degeri");
        if (Kaldir(p, "musteri_bilgisi")) kosullar.Add("müşteri koşulu kaldırılacak");
        else if (bilgi != null || deger != null)
        {
            PanelIslemi.Esle(p, "musteri_bilgisi", b.MusteriAlanlari, a => a.Ad);
            bilgi = PanelIslemi.Yazi(p, "musteri_bilgisi");
            var alan = bilgi == null ? null : b.MusteriAlani(bilgi);
            if (alan == null) hatalar.Add($"\"{bilgi}\" diye bir müşteri bilgisi yok (önce musteri_bilgisi_ekle ile eklenmeli).");
            else if (deger == null) hatalar.Add($"\"{bilgi}\" için hangi değer? (örn. Öğretmen)");
            else if (alan.Value.Tur == OzellikTuru.EvetHayir)
            {
                if (PanelIslemi.Sade(deger) is not ("evet" or "true" or "var")) hatalar.Add($"\"{bilgi}\" bir Evet/Hayır bilgisi; kampanya koşulu sadece \"Evet\" olabilir.");
                else p["musteri_degeri"] = "Evet";
            }
            else if (alan.Value.Tur == OzellikTuru.Secim)
            {
                // Birden çok değer: "Sağlık çalışanı, Emekli" → herhangi biri yeter
                var secenekler = alan.Value.Secenekler.ToList();
                var duzeltilmis = new List<string>();
                foreach (var tek in deger.Split(['|', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    var bulunan = PanelIslemi.AdIle(secenekler, s => s, tek)
                                  ?? (secenekler.Where(s => PanelIslemi.Sade(s).StartsWith(PanelIslemi.Sade(tek))).ToList() is { Count: 1 } t ? t[0] : null);
                    if (bulunan == null) hatalar.Add($"\"{tek}\", \"{bilgi}\" seçenekleri arasında yok ({string.Join(", ", secenekler)}). Gerekirse önce musteri_bilgisi_ekle ile seçeneği ekleyin.");
                    duzeltilmis.Add(bulunan ?? tek);
                }
                p["musteri_degeri"] = string.Join("|", duzeltilmis);
            }
            kosullar.Add($"{bilgi}: {PanelIslemi.Yazi(p, "musteri_degeri")?.Replace("|", " / ")}");
        }
        if (Kaldir(p, "kategori")) kosullar.Add("kategori koşulu kaldırılacak");
        else if (PanelIslemi.Yazi(p, "kategori") != null)
        {
            PanelIslemi.Esle(p, "kategori", b.Kategoriler, k => k.Ad);
            var kategori = PanelIslemi.Yazi(p, "kategori")!;
            if (!b.KategoriVar(kategori)) hatalar.Add(KategoriYok(kategori, b));
            kosullar.Add($"Kategori: {kategori}");
        }
        if (Kaldir(p, "marka")) kosullar.Add("marka koşulu kaldırılacak");
        else if (PanelIslemi.Yazi(p, "marka") != null)
        {
            PanelIslemi.Esle(p, "marka", b.Markalar, m => m.Ad);
            var marka = PanelIslemi.Yazi(p, "marka")!;
            if (!b.MarkaVar(marka)) hatalar.Add($"\"{marka}\" diye bir marka yok (var olanlar: {string.Join(", ", b.Markalar.Select(m => m.Ad))}).");
            kosullar.Add($"Marka: {marka}");
        }
        if (Kaldir(p, "arac_ozelligi")) kosullar.Add("araç özelliği koşulu kaldırılacak");
        else if (PanelIslemi.Yazi(p, "arac_ozelligi") != null)
        {
            PanelIslemi.Esle(p, "arac_ozelligi", b.Ozellikler, o => o.Ad);
            var ozellik = PanelIslemi.Yazi(p, "arac_ozelligi")!;
            var oz = b.Ozellik(ozellik);
            var ozDeger = PanelIslemi.Yazi(p, "arac_ozellik_degeri");
            if (oz == null) hatalar.Add($"\"{ozellik}\" diye bir araç özelliği yok.");
            else if (ozDeger == null) hatalar.Add($"\"{ozellik}\" için hangi değer?");
            kosullar.Add($"{ozellik}: {ozDeger}");
        }
        if (Kaldir(p, "en_az_gun")) kosullar.Add("gün koşulu kaldırılacak");
        else if (PanelIslemi.Sayi(p, "en_az_gun") is decimal gun) { if (gun is < 1 or > 365) hatalar.Add("En az gün 1-365 arası olmalı."); kosullar.Add($"{gun:0}+ gün"); }
        foreach (var alanAdi in new[] { "baslangic", "bitis" })
            if (!Kaldir(p, alanAdi) && PanelIslemi.Yazi(p, alanAdi) is string t)
            {
                if (PanelIslemi.Tarih(p, alanAdi) is DateTime tarih) p[alanAdi] = tarih.ToString("yyyy-MM-dd");
                else hatalar.Add($"\"{t}\" geçerli bir tarih değil (yyyy-aa-gg).");
            }
        if (PanelIslemi.Tarih(p, "baslangic") is DateTime bas && PanelIslemi.Tarih(p, "bitis") is DateTime bit && bit < bas) hatalar.Add("Bitiş tarihi başlangıçtan önce olamaz.");
        if (Kaldir(p, "baslangic") || Kaldir(p, "bitis")) kosullar.Add("tarih sınırı kaldırılacak");
        else if (PanelIslemi.Yazi(p, "baslangic") != null || PanelIslemi.Yazi(p, "bitis") != null)
            kosullar.Add($"{PanelIslemi.Yazi(p, "baslangic") ?? "…"} – {PanelIslemi.Yazi(p, "bitis") ?? "…"}");
        return kosullar;
    }

    public static string KategoriYok(string ad, PlanBaglami b) => $"\"{ad}\" diye bir kategori yok (var olanlar: {string.Join(", ", b.Kategoriler.Select(k => k.Ad))}).";

    /// <summary>Parametredeki koşulları kampanyaya yazar. guncelleme = true ise sadece yazılan koşullar değişir.</summary>
    public static async Task AktarAsync(JsonObject p, Kampanya kampanya, IslemOrtami o, bool guncelleme)
    {
        var vt = o.Vt;
        if (Kaldir(p, "musteri_bilgisi")) (kampanya.MusteriAlanId, kampanya.MusteriDegeri) = (null, null);
        else if (PanelIslemi.Yazi(p, "musteri_bilgisi") != null || !guncelleme)
        {
            var alan = PanelIslemi.AdIle(await vt.MusteriAlanlari.ToListAsync(), a => a.Ad, PanelIslemi.Yazi(p, "musteri_bilgisi"));
            kampanya.MusteriAlanId = alan?.Id;
            kampanya.MusteriDegeri = alan == null ? null
                : alan.Tur == OzellikTuru.EvetHayir ? "true"
                : string.Join("|", (PanelIslemi.Yazi(p, "musteri_degeri") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(d => alan.SecenekListesi.FirstOrDefault(s => PlanBaglami.Karsilastirici.Equals(s, d)) ?? d));
        }
        if (Kaldir(p, "kategori")) kampanya.KategoriId = null;
        else if (PanelIslemi.Yazi(p, "kategori") != null || !guncelleme)
            kampanya.KategoriId = PanelIslemi.AdIle(await vt.Kategoriler.ToListAsync(), k => k.Ad, PanelIslemi.Yazi(p, "kategori"))?.Id;
        if (Kaldir(p, "marka")) kampanya.MarkaId = null;
        else if (PanelIslemi.Yazi(p, "marka") != null || !guncelleme)
            kampanya.MarkaId = PanelIslemi.AdIle(await vt.Markalar.ToListAsync(), m => m.Ad, PanelIslemi.Yazi(p, "marka"))?.Id;
        if (Kaldir(p, "arac_ozelligi")) (kampanya.AracOzellikId, kampanya.AracOzellikDegeri) = (null, null);
        else if (PanelIslemi.Yazi(p, "arac_ozelligi") != null || !guncelleme)
        {
            var oz = PanelIslemi.AdIle(await vt.AracOzellikleri.ToListAsync(), x => x.Ad, PanelIslemi.Yazi(p, "arac_ozelligi"));
            var deger = PanelIslemi.Yazi(p, "arac_ozellik_degeri") ?? "";
            kampanya.AracOzellikId = oz?.Id;
            kampanya.AracOzellikDegeri = oz == null ? null : oz.Tur == OzellikTuru.EvetHayir ? "true" : oz.SecenekListesi.FirstOrDefault(s => PlanBaglami.Karsilastirici.Equals(s, deger)) ?? deger;
        }
        if (Kaldir(p, "en_az_gun")) kampanya.EnAzGun = null;
        else if (PanelIslemi.Sayi(p, "en_az_gun") is decimal g) kampanya.EnAzGun = (int)g;
        else if (!guncelleme) kampanya.EnAzGun = null;
        if (Kaldir(p, "baslangic")) kampanya.BaslangicTarihi = null;
        else if (PanelIslemi.Tarih(p, "baslangic") is DateTime bas) kampanya.BaslangicTarihi = bas.Date;
        if (Kaldir(p, "bitis")) kampanya.BitisTarihi = null;
        else if (PanelIslemi.Tarih(p, "bitis") is DateTime bit) kampanya.BitisTarihi = bit.Date;
    }
}

/// <summary>Yeni bir kampanya (indirim kuralı) ekler.</summary>
public class KampanyaEkle : PanelIslemi
{
    public override string Tur => "kampanya_ekle";
    public override string Baslik => "Kampanya ekle";
    public override string Ikon => "bi-percent";
    public override string Aciklama => "İndirim kampanyası ekler. indirim_yuzdesi: 15 = %15. Koşullar isteğe bağlıdır (boş = herkese / bütün araçlara), hepsi birlikte sağlanmalı: "
        + "musteri_bilgisi + musteri_degeri (örn. Meslek + Öğretmen; birkaç değerden biri yeterse \"Sağlık çalışanı|Emekli\"), kategori, marka, arac_ozelligi + arac_ozellik_degeri, "
        + "en_az_gun, baslangic / bitis (alış tarihi aralığı, yyyy-aa-gg). rozet: araç kartında görünen kısa yazı (örn. \"Öğretmenlere %15\"). Her meslek / grup için ayrı oran isteniyorsa ayrı kampanya eklenir.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"),
        ["indirim_yuzdesi"] = Sema("number"),
        ["rozet"] = Sema("string"),
        ["musteri_bilgisi"] = Sema("string"),
        ["musteri_degeri"] = Sema("string"),
        ["kategori"] = Sema("string"),
        ["marka"] = Sema("string"),
        ["arac_ozelligi"] = Sema("string"),
        ["arac_ozellik_degeri"] = Sema("string"),
        ["en_az_gun"] = Sema("integer"),
        ["baslangic"] = Sema("string"),
        ["bitis"] = Sema("string"),
    }, ["ad", "indirim_yuzdesi"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ad = Yazi(p, "ad");
        var yuzde = Sayi(p, "indirim_yuzdesi");
        if (yuzde is > 0 and < 1) { yuzde *= 100; p["indirim_yuzdesi"] = yuzde; }   // model 0.15 yazdıysa %15
        if (ad == null) hatalar.Add("Kampanya adı boş olamaz.");
        else if (ad.Length > 80) hatalar.Add("Kampanya adı en fazla 80 karakter.");
        else if (AdIle(b.Kampanyalar, k => k.Ad, ad) != null || b.YeniKampanyalar.Contains(ad)) hatalar.Add($"\"{ad}\" adında bir kampanya zaten var; değiştirmek için kampanya_guncelle kullanın.");
        else b.YeniKampanyalar.Add(ad);
        if (yuzde is null or < 1 or > 90) hatalar.Add("İndirim %1 ile %90 arasında olmalı.");
        if ((Yazi(p, "rozet")?.Length ?? 0) > 60) hatalar.Add("Rozet yazısı en fazla 60 karakter.");
        foreach (var alan in new[] { "musteri_bilgisi", "kategori", "marka", "arac_ozelligi", "en_az_gun", "baslangic", "bitis" })
            if (KampanyaKosullari.Kaldir(p, alan)) p.Remove(alan);   // yeni kampanyada "yok" = koşul yok
        var kosullar = KampanyaKosullari.Denetle(p, b, hatalar);
        return Task.FromResult($"\"{ad}\": %{yuzde:0.#} · {(kosullar.Count == 0 ? "herkese, bütün araçlarda" : string.Join(" · ", kosullar))}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var kampanya = new Kampanya
        {
            Ad = Yazi(p, "ad")!,
            IndirimOrani = Math.Round(Sayi(p, "indirim_yuzdesi")!.Value / 100m, 4),
            RozetYazisi = Yazi(p, "rozet"),
            Sira = await o.Vt.Kampanyalar.CountAsync() + 1,
        };
        await KampanyaKosullari.AktarAsync(p, kampanya, o, guncelleme: false);
        o.Vt.Kampanyalar.Add(kampanya);   // INSERT INTO "Kampanyalar"
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", kampanya.Id));
    }

    public override Task GeriAlAsync(JsonObject geri, IslemOrtami o)
        => o.Vt.Kampanyalar.Where(k => k.Id == geri["eklenenId"]!.GetValue<int>()).ExecuteDeleteAsync();

    public override string? Link(JsonObject p) => "/Araclar?SadeceIndirimli=true";
}

/// <summary>Var olan bir kampanyanın oranını, adını, rozetini, koşullarını ya da yayın durumunu değiştirir.</summary>
public class KampanyaGuncelle : PanelIslemi
{
    public override string Tur => "kampanya_guncelle";
    public override string Baslik => "Kampanyayı güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "VAR OLAN bir kampanyayı değiştirir (örn. \"öğretmen indirimini %20 yap\", \"yaz kampanyası 30 Eylül'e kadar sürsün\"). ad: KAMPANYALAR listesindeki ad. "
        + "Sadece değişecek alanları yaz: indirim_yuzdesi, yeni_ad, rozet, yayinda, ve koşullar (kampanya_ekle'deki gibi). Bir koşulu kaldırmak için değerine \"yok\" yaz.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"), ["yeni_ad"] = Sema("string"), ["indirim_yuzdesi"] = Sema("number"), ["rozet"] = Sema("string"), ["yayinda"] = Sema("boolean"),
        ["musteri_bilgisi"] = Sema("string"), ["musteri_degeri"] = Sema("string"), ["kategori"] = Sema("string"), ["marka"] = Sema("string"),
        ["arac_ozelligi"] = Sema("string"), ["arac_ozellik_degeri"] = Sema("string"), ["en_az_gun"] = Deger(), ["baslangic"] = Sema("string"), ["bitis"] = Sema("string"),
    }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kampanya = Esle(p, "ad", b.Kampanyalar, k => k.Ad);
        if (kampanya == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "kampanya", b.Kampanyalar.Select(k => k.Ad))); return Task.FromResult(""); }
        var degisenler = new List<string>();
        if (Sayi(p, "indirim_yuzdesi") is decimal yuzde)
        {
            if (yuzde is > 0 and < 1) { yuzde *= 100; p["indirim_yuzdesi"] = yuzde; }
            if (yuzde is < 1 or > 90) hatalar.Add("İndirim %1 ile %90 arasında olmalı.");
            degisenler.Add($"indirim {kampanya.OranYazisi} → %{yuzde:0.#}");
        }
        if (Yazi(p, "yeni_ad") is string yeniAd)
        {
            if (AdIle(b.Kampanyalar.Where(k => k.Id != kampanya.Id), k => k.Ad, yeniAd) != null) hatalar.Add($"\"{yeniAd}\" adında başka bir kampanya var.");
            degisenler.Add($"ad → \"{yeniAd}\"");
        }
        if (Yazi(p, "rozet") is string rozet) { if (rozet.Length > 60) hatalar.Add("Rozet en fazla 60 karakter."); degisenler.Add($"rozet → \"{rozet}\""); }
        if (EvetMi(p, "yayinda") is bool yayinda) degisenler.Add(yayinda ? "yayına alınacak" : "yayından kaldırılacak");
        // Sadece değer yazıldıysa (örn. "emeklilere de uygula") kampanyanın kendi müşteri bilgisi / özelliği kullanılır
        if (Yazi(p, "musteri_degeri") != null && Yazi(p, "musteri_bilgisi") == null && b.MusteriAlanlari.FirstOrDefault(a => a.Id == kampanya.MusteriAlanId) is { } alan)
            p["musteri_bilgisi"] = alan.Ad;
        if (Yazi(p, "arac_ozellik_degeri") != null && Yazi(p, "arac_ozelligi") == null && b.Ozellikler.FirstOrDefault(x => x.Id == kampanya.AracOzellikId) is { } oz)
            p["arac_ozelligi"] = oz.Ad;
        degisenler.AddRange(KampanyaKosullari.Denetle(p, b, hatalar));
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış (indirim, rozet, koşul ya da yayında).");
        return Task.FromResult($"\"{kampanya.Ad}\": {string.Join(", ", degisenler)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var kampanya = AdIle(await o.Vt.Kampanyalar.ToListAsync(), k => k.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", kampanya.Id), ("eski", Anlik.Al(o.Vt, kampanya)));
        if (Sayi(p, "indirim_yuzdesi") is decimal yuzde) kampanya.IndirimOrani = Math.Round(yuzde / 100m, 4);
        if (Yazi(p, "yeni_ad") is string yeniAd) kampanya.Ad = yeniAd;
        if (Yazi(p, "rozet") is string rozet) kampanya.RozetYazisi = rozet;
        if (EvetMi(p, "yayinda") is bool yayinda) kampanya.Aktif = yayinda;
        await KampanyaKosullari.AktarAsync(p, kampanya, o, guncelleme: true);
        await o.Vt.SaveChangesAsync();   // UPDATE "Kampanyalar" SET ...
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var kampanya = await o.Vt.Kampanyalar.FindAsync(geri["id"]!.GetValue<int>());
        if (kampanya == null) return;
        if (geri["eski"] is JsonObject eski) Anlik.Yukle(o.Vt, kampanya, eski);
        else
        {
            // Eski sürümün kaydı (sadece oran, rozet, yayında saklanmıştı)
            kampanya.IndirimOrani = geri["oran"]!.GetValue<decimal>();
            kampanya.RozetYazisi = Yazi(geri, "rozet");
            kampanya.Aktif = geri["aktif"]!.GetValue<bool>();
        }
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Kampanyalar";
}

/// <summary>Bir kampanyayı yayından kaldırır (silmez).</summary>
public class KampanyaKapat : PanelIslemi
{
    public override string Tur => "kampanya_kapat";
    public override string Baslik => "Kampanyayı kapat";
    public override string Ikon => "bi-pause-circle";
    public override string Aciklama => "Var olan bir kampanyayı yayından kaldırır (silmez, sonra tekrar açılabilir). ad: KAMPANYALAR listesindeki ad.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kampanya = Esle(p, "ad", b.Kampanyalar, k => k.Ad);
        if (kampanya == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "kampanya", b.Kampanyalar.Select(k => k.Ad))); return Task.FromResult(""); }
        return Task.FromResult(kampanya.Aktif ? $"\"{kampanya.Ad}\" yayından kaldırılacak." : $"\"{kampanya.Ad}\" zaten kapalı (değişiklik yok).");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var kampanya = AdIle(await o.Vt.Kampanyalar.ToListAsync(), k => k.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", kampanya.Id), ("eskiAktif", kampanya.Aktif));
        kampanya.Aktif = false;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var kampanya = await o.Vt.Kampanyalar.FindAsync(geri["id"]!.GetValue<int>());
        if (kampanya != null) { kampanya.Aktif = geri["eskiAktif"]!.GetValue<bool>(); await o.Vt.SaveChangesAsync(); }
    }

    public override string? Link(JsonObject p) => "/Yonetim/Kampanyalar";
}

/// <summary>Bir kampanyayı tamamen siler (geçmiş rezervasyonlar etkilenmez: indirim tutarı onlara kopyalanmıştı).</summary>
public class KampanyaSil : PanelIslemi
{
    public override string Tur => "kampanya_sil";
    public override string Baslik => "Kampanyayı sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir kampanyayı tamamen siler. ad: KAMPANYALAR listesindeki ad. Sadece \"sil\" denirse kullan; \"durdur / kapat\" için kampanya_kapat.";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kampanya = Esle(p, "ad", b.Kampanyalar, k => k.Ad);
        if (kampanya == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "kampanya", b.Kampanyalar.Select(k => k.Ad))); return Task.FromResult(""); }
        MusteriBilgisiSil.SilinecekKampanyalar.GetOrCreateValue(b).Add(kampanya.Id);
        return Task.FromResult($"\"{kampanya.Ad}\" ({kampanya.OranYazisi}) silinecek.");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var kampanya = AdIle(await o.Vt.Kampanyalar.ToListAsync(), k => k.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("kayit", Anlik.Al(o.Vt, kampanya)));
        o.Vt.Kampanyalar.Remove(kampanya);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.Kampanyalar.Add(Anlik.Olustur<Kampanya>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Kampanyalar";
}
