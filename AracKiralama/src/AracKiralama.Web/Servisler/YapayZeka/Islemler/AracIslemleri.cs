// ============================================================================
// ARAÇ İŞLEMLERİ (Yapay Zekâ Asistanı): araç ekle / güncelle / sil, toplu fiyat,
// araç özellikleri (filtreler) ve bakım kayıtları. Altyapı: ../PanelIslemleri.cs
// Kurallar panelin kendisiyle aynıdır (Areas/Yonetim/Controllers/AracControllerlari.cs):
// kiralama geçmişi olan araç silinmez pasif yapılır, devam eden kiralaması olan araca dokunulmaz.
// ============================================================================
using System.Globalization;
using System.Text.Json.Nodes;
using AracKiralama.Modeller;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

/// <summary>İşlemlerin hangi araçlara uygulanacağını bulur: plaka, ad ("Renault Clio") ya da kategori / marka / şube süzgeci.</summary>
internal static class AracSecici
{
    /// <summary>Araç seçme parametrelerinin şeması (arac_guncelle, arac_fiyati_degistir...).</summary>
    public static void SemayaEkle(JsonObject s)
    {
        s["arac"] = PanelIslemi.Sema("string", "plaka (34 ABC 123) ya da araç adı (Renault Clio)");
        s["kategori"] = PanelIslemi.Sema("string");
        s["marka"] = PanelIslemi.Sema("string");
        s["sube"] = PanelIslemi.Sema("string");
        s["model_iceren"] = PanelIslemi.Sema("string", "araç adında geçen kelime, örn. Clio");
        s["hepsi"] = PanelIslemi.Sema("boolean", "true = bütün araçlar");
    }

    /// <summary>"34abc123" → "34 ABC 123" gibi tek biçim (karşılaştırma için boşluksuz büyük harf).</summary>
    public static string PlakaAnahtari(string? plaka) => new((plaka ?? "").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    /// <summary>
    /// Seçilen araçlar. Plaka verildiyse o araç (pasif de olsa); ad verildiyse o adı taşıyan araçlar;
    /// süzgeç verildiyse uyan araçlar. Hiçbiri yoksa hata yazar.
    /// </summary>
    public static List<Arac> Sec(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        PanelIslemi.Esle(p, "kategori", b.Kategoriler, k => k.Ad);
        PanelIslemi.Esle(p, "marka", b.Markalar, m => m.Ad);
        PanelIslemi.Esle(p, "sube", b.Subeler, s => s.Ad);
        var kategori = PanelIslemi.Yazi(p, "kategori");
        var marka = PanelIslemi.Yazi(p, "marka");
        var sube = PanelIslemi.Yazi(p, "sube");
        if (kategori != null && !b.KategoriVar(kategori)) hatalar.Add(KampanyaKosullari.KategoriYok(kategori, b));
        if (marka != null && !b.MarkaVar(marka)) hatalar.Add($"\"{marka}\" diye bir marka yok.");
        if (sube != null && !b.SubeVar(sube)) hatalar.Add($"\"{sube}\" diye bir şube yok (var olanlar: {string.Join(", ", b.Subeler.Select(s => s.Ad))}).");

        var arac = PanelIslemi.Yazi(p, "arac");
        List<Arac> secilen;
        if (arac != null)
        {
            var plaka = PlakaAnahtari(arac);
            var plakayla = b.Araclar.FirstOrDefault(a => PlakaAnahtari(a.Plaka) == plaka);
            if (plakayla != null) { p["arac"] = plakayla.Plaka; return [plakayla]; }
            var sade = PanelIslemi.Sade(arac);
            var gorunenler = b.Araclar.Where(a => a.Durum != AracDurumu.Pasif).ToList();
            secilen = gorunenler.Where(a => PanelIslemi.Sade(a.TamAd) == sade || PanelIslemi.Sade(a.Model) == sade).ToList();
            if (secilen.Count == 0) secilen = gorunenler.Where(a => PanelIslemi.Sade($"{a.TamAd} {a.Yil} {a.Renk}").Contains(sade)).ToList();
            secilen = secilen.Where(a => (kategori == null || PlanBaglami.Karsilastirici.Equals(a.Kategori?.Ad, kategori))
                                         && (sube == null || PlanBaglami.Karsilastirici.Equals(a.Sube?.Ad, sube))).ToList();
            if (secilen.Count == 0) hatalar.Add($"\"{arac}\" plakalı ya da adlı bir araç bulunamadı.");
            return secilen;
        }
        if (kategori == null && marka == null && sube == null && PanelIslemi.Yazi(p, "model_iceren") == null && !PanelIslemi.Evet(p, "hepsi", false))
        {
            hatalar.Add("Hangi araç(lar)? Plaka, araç adı, kategori, marka ya da şube yazın (bütün araçlar için hepsi: true).");
            return new();
        }
        secilen = b.Uyanlar(kategori, marka, PanelIslemi.Yazi(p, "model_iceren"), sube);
        if (secilen.Count == 0 && hatalar.Count == 0) hatalar.Add("Koşula uyan araç yok.");
        return secilen;
    }

    /// <summary>Kartta görünecek kısa liste: "34 ABC 123 Renault Clio, … (12 araç)".</summary>
    public static string Ozet(List<Arac> araclar)
        => araclar.Count == 1 ? $"{araclar[0].Plaka} {araclar[0].TamAd}"
            : $"{araclar.Count} araç ({string.Join(", ", araclar.Take(3).Select(a => a.Plaka + " " + a.TamAd))}{(araclar.Count > 3 ? ", …" : "")})";

    /// <summary>Uygularken: doğrulamada seçilen araçların numaraları kart parametresine yazılır (aynı araçlara uygulansın).</summary>
    public static void IdleriYaz(JsonObject p, List<Arac> araclar) => p["_araclar"] = new JsonArray(araclar.Select(a => (JsonNode)a.Id).ToArray());

    public static List<int> Idler(JsonObject p) => p["_araclar"] is JsonArray d ? d.Select(x => x!.GetValue<int>()).ToList() : new();
}

/// <summary>Filoya yeni bir araç ekler.</summary>
public class AracEkle : PanelIslemi
{
    public override string Tur => "arac_ekle";
    public override string Baslik => "Araç ekle";
    public override string Ikon => "bi-car-front";
    public override string Aciklama => "Filoya YENİ bir araç ekler. plaka (örn. 34 ABC 123), marka, model, yil, kategori, gunluk_fiyat zorunlu. yakit, vites, koltuk, renk, kilometre, "
        + "depozito (boşsa kategorinin varsayılanı), sube, aciklama, one_cikan isteğe bağlı. Aynı model filoda varsa eksik bilgiler ve fotoğraf ondan alınır. "
        + "Marka ya da kategori yoksa önce marka_ekle / kategori_ekle yaz.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["plaka"] = Sema("string"), ["marka"] = Sema("string"), ["model"] = Sema("string"), ["yil"] = Sema("integer"), ["kategori"] = Sema("string"),
        ["gunluk_fiyat"] = Sema("number"), ["yakit"] = Sema("string"), ["vites"] = Sema("string"), ["koltuk"] = Sema("integer"), ["renk"] = Sema("string"),
        ["kilometre"] = Sema("integer"), ["depozito"] = Sema("number"), ["sube"] = Sema("string"), ["aciklama"] = Sema("string"), ["one_cikan"] = EvetHayir(false),
    }, ["plaka", "marka", "model", "yil", "kategori", "gunluk_fiyat"]);

    /// <summary>Filoda aynı marka-modelden bir araç (eksik bilgileri ve fotoğrafı ondan almak için).</summary>
    private static Arac? Benzeri(IEnumerable<Arac> araclar, string? marka, string? model)
        => araclar.Where(a => Sade(a.Marka?.Ad) == Sade(marka) && Sade(a.Model) == Sade(model)).OrderByDescending(a => a.Yil).FirstOrDefault();

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        if (Yazi(p, "plaka") is not string plaka) hatalar.Add("Plaka yazılmamış (örn. 34 ABC 123). Kartta \"Değerleri düzenle\"den yazabilirsiniz.");
        else
        {
            var temiz = Plaka.Duzenle(plaka);
            p["plaka"] = temiz;
            if (!Plaka.GecerliMi(temiz)) hatalar.Add($"\"{plaka}\" geçerli bir Türk plakası değil (örn. 34 ABC 123).");
            else if (b.Araclar.Any(a => a.Plaka == temiz) || !b.YeniPlakalar.Add(temiz)) hatalar.Add($"{temiz} plakalı bir araç zaten var.");
        }
        Esle(p, "marka", b.Markalar, m => m.Ad);
        Esle(p, "kategori", b.Kategoriler, k => k.Ad);
        Esle(p, "sube", b.Subeler, s => s.Ad);
        Esle(p, "yakit", b.Yakitlar, y => y.Ad);
        Esle(p, "vites", b.Vitesler, v => v.Ad);
        if (Yazi(p, "marka") is not string marka || !b.MarkaVar(marka)) hatalar.Add($"\"{Yazi(p, "marka")}\" diye bir marka yok; önce marka_ekle yazın.");
        if (Yazi(p, "kategori") is not string kategori || !b.KategoriVar(kategori)) hatalar.Add(KampanyaKosullari.KategoriYok(Yazi(p, "kategori") ?? "", b));
        if (Yazi(p, "model") == null) hatalar.Add("Model yazılmamış.");
        if (Sayi(p, "yil") is not decimal yil || yil < 1990 || yil > DateTime.Today.Year + 2) hatalar.Add("Model yılı 1990 ile gelecek yıl arasında olmalı.");
        if (Sayi(p, "gunluk_fiyat") is not decimal fiyat || fiyat < 1 || fiyat > 1_000_000) hatalar.Add("Günlük fiyat 1 ile 1.000.000 ₺ arasında olmalı.");
        if (Sayi(p, "koltuk") is decimal koltuk && koltuk is < 1 or > 20) hatalar.Add("Koltuk sayısı 1-20 arası olmalı.");
        if (Sayi(p, "kilometre") is decimal km && km is < 0 or > 2_000_000) hatalar.Add("Kilometre 0 ile 2.000.000 arası olmalı.");
        if (Sayi(p, "depozito") is decimal dep && dep is < 0 or > 1_000_000) hatalar.Add("Depozito 0 ile 1.000.000 ₺ arası olmalı.");
        if (Yazi(p, "yakit") is string yakit && AdIle(b.Yakitlar, y => y.Ad, yakit) == null) hatalar.Add($"\"{yakit}\" diye bir yakıt türü yok ({string.Join(", ", b.Yakitlar.Select(y => y.Ad))}).");
        if (Yazi(p, "vites") is string vites && AdIle(b.Vitesler, v => v.Ad, vites) == null) hatalar.Add($"\"{vites}\" diye bir vites türü yok ({string.Join(", ", b.Vitesler.Select(v => v.Ad))}).");
        if (Yazi(p, "sube") is string sube && !b.SubeVar(sube)) hatalar.Add($"\"{sube}\" diye bir şube yok.");

        var benzeri = Benzeri(b.Araclar, Yazi(p, "marka"), Yazi(p, "model"));
        return Task.FromResult($"{Yazi(p, "plaka")} · {Yazi(p, "marka")} {Yazi(p, "model")} {Yazi(p, "yil")} · {Yazi(p, "kategori")} · günlük {Bicim.Para(Sayi(p, "gunluk_fiyat") ?? 0)}"
            + $" · {Yazi(p, "sube") ?? b.Subeler.OrderBy(s => s.Id).FirstOrDefault()?.Ad} şubesi{(benzeri != null ? $" · eksik bilgiler ve fotoğraf {benzeri.Plaka}'dan" : "")}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var vt = o.Vt;
        var benzeri = Benzeri(await vt.Araclar.Include(a => a.Marka).AsNoTracking().ToListAsync(), Yazi(p, "marka"), Yazi(p, "model"));
        var kategori = AdIle(await vt.Kategoriler.ToListAsync(), k => k.Ad, Yazi(p, "kategori"))!;
        var arac = new Arac
        {
            Plaka = Yazi(p, "plaka")!,
            MarkaId = AdIle(await vt.Markalar.ToListAsync(), m => m.Ad, Yazi(p, "marka"))!.Id,
            Model = Yazi(p, "model")!, Yil = (int)Sayi(p, "yil")!.Value, KategoriId = kategori.Id,
            YakitTuruId = AdIle(await vt.YakitTurleri.ToListAsync(), y => y.Ad, Yazi(p, "yakit"))?.Id ?? benzeri?.YakitTuruId ?? (await vt.YakitTurleri.OrderBy(y => y.Sira).FirstAsync()).Id,
            VitesTuruId = AdIle(await vt.VitesTurleri.ToListAsync(), v => v.Ad, Yazi(p, "vites"))?.Id ?? benzeri?.VitesTuruId ?? (await vt.VitesTurleri.OrderBy(v => v.Sira).FirstAsync()).Id,
            KoltukSayisi = (int)(Sayi(p, "koltuk") ?? benzeri?.KoltukSayisi ?? 5),
            Renk = Yazi(p, "renk") ?? benzeri?.Renk ?? "Beyaz",
            Kilometre = (int)(Sayi(p, "kilometre") ?? 0),
            GunlukFiyat = Sayi(p, "gunluk_fiyat")!.Value,
            Depozito = Sayi(p, "depozito") ?? kategori.VarsayilanDepozito,
            SubeId = AdIle(await vt.Subeler.ToListAsync(), s => s.Ad, Yazi(p, "sube"))?.Id ?? benzeri?.SubeId ?? (await vt.Subeler.OrderBy(s => s.Id).FirstAsync()).Id,
            GorselAdresi = benzeri?.GorselAdresi,
            Aciklama = Yazi(p, "aciklama") ?? benzeri?.Aciklama,
            OneCikan = Evet(p, "one_cikan", false),
        };
        vt.Araclar.Add(arac);
        await vt.SaveChangesAsync();
        // Hazır özellikler (motor hacmi, bagaj...) modelin katalog bilgisinden dolar (panelden eklemedeki gibi)
        foreach (var ozellik in await vt.AracOzellikleri.ToListAsync())
            await AracKatalogu.DoldurAsync(vt, ozellik, sadeceAracId: arac.Id);
        return Geri(("eklenenId", arac.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var id = geri["eklenenId"]!.GetValue<int>();
        if (await o.Vt.Rezervasyonlar.AnyAsync(r => r.AracId == id))
            throw new IsKuraliHatasi("Bu araç için rezervasyon yapılmış; geri alınamaz (araçlardan pasif yapabilirsiniz).");
        await o.Vt.AracOzellikDegerleri.Where(d => d.AracId == id).ExecuteDeleteAsync();
        await o.Vt.Bakimlar.Where(x => x.AracId == id).ExecuteDeleteAsync();
        await o.Vt.Araclar.Where(a => a.Id == id).ExecuteDeleteAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Araclar";
}

/// <summary>Bir ya da birden çok aracın bilgilerini değiştirir (fiyat, durum, şube, kilometre...).</summary>
public class AracGuncelle : PanelIslemi
{
    public override string Tur => "arac_guncelle";
    public override string Baslik => "Araç bilgilerini değiştir";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "Var olan araç(lar)ın bilgilerini değiştirir. Hangi araçlar: arac (plaka ya da ad) VEYA kategori / marka / sube / model_iceren süzgeci (hepsi: true = bütün araçlar). "
        + "Sadece değişecek alanları yaz: gunluk_fiyat (yeni fiyat, ₺), depozito, durum (musait / bakimda / pasif; pasif = sitede görünmez), kilometre, renk, yeni_sube (aracı başka şubeye taşı), "
        + "yeni_kategori, yil, koltuk, yakit, vites, aciklama, one_cikan (ana sayfada öne çıksın), yeni_plaka (tek araçta). Yüzde zam / indirim için arac_fiyati_degistir.";

    public override (JsonObject, string[]) Parametreler()
    {
        var s = new JsonObject();
        AracSecici.SemayaEkle(s);
        s["gunluk_fiyat"] = Sema("number"); s["depozito"] = Sema("number"); s["durum"] = Secim("musait", "bakimda", "pasif");
        s["kilometre"] = Sema("integer"); s["renk"] = Sema("string"); s["yeni_sube"] = Sema("string"); s["yeni_kategori"] = Sema("string");
        s["yil"] = Sema("integer"); s["koltuk"] = Sema("integer"); s["yakit"] = Sema("string"); s["vites"] = Sema("string");
        s["aciklama"] = Sema("string"); s["one_cikan"] = Sema("boolean"); s["yeni_plaka"] = Sema("string");
        return (s, []);
    }

    public override bool Riskli(JsonObject p, PlanBaglami b) => AracSecici.Idler(p).Count > 1 || Yazi(p, "durum") == "pasif";

    private static AracDurumu? Durum(JsonObject p) => Yazi(p, "durum") switch { "musait" => AracDurumu.Musait, "bakimda" => AracDurumu.Bakimda, "pasif" => AracDurumu.Pasif, _ => null };

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var araclar = AracSecici.Sec(p, b, hatalar);
        AracSecici.IdleriYaz(p, araclar);
        var degisenler = new List<string>();
        if (Sayi(p, "gunluk_fiyat") is decimal fiyat)
        {
            if (fiyat is < 1 or > 1_000_000) hatalar.Add("Günlük fiyat 1 ile 1.000.000 ₺ arasında olmalı.");
            degisenler.Add(araclar.Count == 1 ? $"günlük {Bicim.Para(araclar[0].GunlukFiyat)} → {Bicim.Para(fiyat)}" : $"günlük fiyat → {Bicim.Para(fiyat)}");
        }
        if (Sayi(p, "depozito") is decimal dep) { if (dep is < 0 or > 1_000_000) hatalar.Add("Depozito 0 ile 1.000.000 ₺ arası olmalı."); degisenler.Add($"depozito → {Bicim.Para(dep)}"); }
        if (Durum(p) is AracDurumu durum)
        {
            degisenler.Add($"durum → {durum.Ad()}");
            var kilitli = await b.Vt.Rezervasyonlar.Where(r => araclar.Select(a => a.Id).Contains(r.AracId) && (r.Durum == RezervasyonDurumu.Kirada || (durum == AracDurumu.Pasif && r.Durum == RezervasyonDurumu.Onaylandi)))
                .Select(r => r.Kod).ToListAsync();
            if (kilitli.Count > 0) hatalar.Add($"Devam eden ya da onaylı kiralaması olan araç var ({string.Join(", ", kilitli.Take(5))}); önce onları sonuçlandırın.");
        }
        if (Sayi(p, "kilometre") is decimal km)
        {
            if (km is < 0 or > 2_000_000) hatalar.Add("Kilometre 0 ile 2.000.000 arası olmalı.");
            if (araclar.Any(a => a.Kilometre > km)) hatalar.Add("Yeni kilometre aracın kayıtlı kilometresinden küçük olamaz.");
            degisenler.Add($"kilometre → {km:N0}");
        }
        if (Yazi(p, "renk") is string renk) degisenler.Add($"renk → {renk}");
        if (Yazi(p, "yeni_sube") is string) { if (Esle(p, "yeni_sube", b.Subeler, s => s.Ad) == null && !b.YeniSubeler.Contains(Yazi(p, "yeni_sube")!)) hatalar.Add($"\"{Yazi(p, "yeni_sube")}\" diye bir şube yok."); degisenler.Add($"şube → {Yazi(p, "yeni_sube")}"); }
        if (Yazi(p, "yeni_kategori") is string) { if (Esle(p, "yeni_kategori", b.Kategoriler, k => k.Ad) == null && !b.YeniKategoriler.Contains(Yazi(p, "yeni_kategori")!)) hatalar.Add(KampanyaKosullari.KategoriYok(Yazi(p, "yeni_kategori")!, b)); degisenler.Add($"kategori → {Yazi(p, "yeni_kategori")}"); }
        if (Sayi(p, "yil") is decimal yil) { if (yil < 1990 || yil > DateTime.Today.Year + 2) hatalar.Add("Model yılı geçersiz."); degisenler.Add($"yıl → {yil:0}"); }
        if (Sayi(p, "koltuk") is decimal koltuk) { if (koltuk is < 1 or > 20) hatalar.Add("Koltuk sayısı 1-20 arası olmalı."); degisenler.Add($"koltuk → {koltuk:0}"); }
        if (Yazi(p, "yakit") is string) { if (Esle(p, "yakit", b.Yakitlar, y => y.Ad) == null) hatalar.Add($"\"{Yazi(p, "yakit")}\" diye bir yakıt türü yok."); degisenler.Add($"yakıt → {Yazi(p, "yakit")}"); }
        if (Yazi(p, "vites") is string) { if (Esle(p, "vites", b.Vitesler, v => v.Ad) == null) hatalar.Add($"\"{Yazi(p, "vites")}\" diye bir vites türü yok."); degisenler.Add($"vites → {Yazi(p, "vites")}"); }
        if (Yazi(p, "aciklama") is string acik) degisenler.Add($"açıklama → {Tirnak(acik, 50)}");
        if (EvetMi(p, "one_cikan") is bool oc) degisenler.Add(oc ? "ana sayfada öne çıkacak" : "öne çıkanlardan kalkacak");
        if (Yazi(p, "yeni_plaka") is string yp)
        {
            var temiz = Plaka.Duzenle(yp);
            p["yeni_plaka"] = temiz;
            if (araclar.Count != 1) hatalar.Add("Plaka sadece tek araçta değiştirilebilir.");
            if (!Plaka.GecerliMi(temiz)) hatalar.Add($"\"{yp}\" geçerli bir plaka değil.");
            else if (b.Araclar.Any(a => a.Plaka == temiz && !araclar.Contains(a)) || !b.YeniPlakalar.Add(temiz)) hatalar.Add($"{temiz} plakalı başka bir araç var.");
            degisenler.Add($"plaka → {temiz}");
        }
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir bilgi yazılmamış.");
        return $"{AracSecici.Ozet(araclar)}: {string.Join(", ", degisenler)}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var vt = o.Vt;
        var idler = AracSecici.Idler(p);
        var araclar = await vt.Araclar.Where(a => idler.Contains(a.Id)).ToListAsync();
        var eskiler = new JsonArray();
        var sube = AdIle(await vt.Subeler.ToListAsync(), s => s.Ad, Yazi(p, "yeni_sube"));
        var kategori = AdIle(await vt.Kategoriler.ToListAsync(), k => k.Ad, Yazi(p, "yeni_kategori"));
        var yakit = AdIle(await vt.YakitTurleri.ToListAsync(), y => y.Ad, Yazi(p, "yakit"));
        var vites = AdIle(await vt.VitesTurleri.ToListAsync(), v => v.Ad, Yazi(p, "vites"));
        foreach (var a in araclar)
        {
            eskiler.Add(Anlik.Al(vt, a));
            if (Sayi(p, "gunluk_fiyat") is decimal fiyat) a.GunlukFiyat = fiyat;
            if (Sayi(p, "depozito") is decimal dep) a.Depozito = dep;
            if (Durum(p) is AracDurumu durum) a.Durum = durum;
            if (Sayi(p, "kilometre") is decimal km) a.Kilometre = (int)km;
            if (Yazi(p, "renk") is string renk) a.Renk = renk;
            if (sube != null) a.SubeId = sube.Id;
            if (kategori != null) a.KategoriId = kategori.Id;
            if (Sayi(p, "yil") is decimal yil) a.Yil = (int)yil;
            if (Sayi(p, "koltuk") is decimal koltuk) a.KoltukSayisi = (int)koltuk;
            if (yakit != null) a.YakitTuruId = yakit.Id;
            if (vites != null) a.VitesTuruId = vites.Id;
            if (Yazi(p, "aciklama") is string acik) a.Aciklama = acik;
            if (EvetMi(p, "one_cikan") is bool oc) a.OneCikan = oc;
            if (Yazi(p, "yeni_plaka") is string yp) a.Plaka = yp;
        }
        await vt.SaveChangesAsync();   // UPDATE "Araclar" SET ...
        return Geri(("araclar", eskiler));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        foreach (var eski in geri["araclar"]!.AsArray().OfType<JsonObject>())
        {
            var arac = await o.Vt.Araclar.FindAsync(eski["Id"]!.GetValue<int>());
            if (arac != null) Anlik.Yukle(o.Vt, arac, eski);
        }
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => AracSecici.Idler(p) is { Count: 1 } id ? $"/Yonetim/Araclar/Detay/{id[0]}" : "/Yonetim/Araclar";
}

/// <summary>Araç siler. Kiralama geçmişi olan araç silinmez, pasif yapılır (raporlar bozulmasın).</summary>
public class AracSil : PanelIslemi
{
    public override string Tur => "arac_sil";
    public override string Baslik => "Aracı sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Araç(lar)ı filodan siler. arac: plaka ya da ad (ya da kategori / marka / sube süzgeci). Kiralama geçmişi olan araç silinmez, pasif yapılır (sitede görünmez).";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler()
    {
        var s = new JsonObject();
        AracSecici.SemayaEkle(s);
        return (s, []);
    }

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var araclar = AracSecici.Sec(p, b, hatalar);
        AracSecici.IdleriYaz(p, araclar);
        var idler = araclar.Select(a => a.Id).ToList();
        var aktif = await b.Vt.Rezervasyonlar.Where(r => idler.Contains(r.AracId) && (r.Durum == RezervasyonDurumu.Onaylandi || r.Durum == RezervasyonDurumu.Kirada)).Select(r => r.Kod).ToListAsync();
        if (aktif.Count > 0) hatalar.Add($"Onaylı ya da devam eden kiralaması olan araç var ({string.Join(", ", aktif.Take(5))}); önce bunları sonuçlandırın.");
        var gecmisli = (await b.Vt.Rezervasyonlar.Where(r => idler.Contains(r.AracId)).Select(r => r.AracId).Distinct().ToListAsync()).Count;
        return $"{AracSecici.Ozet(araclar)}: {(gecmisli == 0 ? "silinecek" : gecmisli == araclar.Count ? "kiralama geçmişi olduğu için pasif yapılacak (sitede görünmez)" : $"{araclar.Count - gecmisli} silinecek, {gecmisli} pasif yapılacak")}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var vt = o.Vt;
        var idler = AracSecici.Idler(p);
        var gecmisli = (await vt.Rezervasyonlar.Where(r => idler.Contains(r.AracId)).Select(r => r.AracId).Distinct().ToListAsync()).ToHashSet();
        var pasifler = new JsonArray();
        var silinenler = new JsonArray();
        foreach (var arac in await vt.Araclar.Where(a => idler.Contains(a.Id)).ToListAsync())
        {
            if (gecmisli.Contains(arac.Id))
            {
                pasifler.Add(new JsonObject { ["id"] = arac.Id, ["eskiDurum"] = arac.Durum.ToString() });
                arac.Durum = AracDurumu.Pasif;
                continue;
            }
            var degerler = await vt.AracOzellikDegerleri.Where(d => d.AracId == arac.Id).ToListAsync();
            var bakimlar = await vt.Bakimlar.Where(x => x.AracId == arac.Id).ToListAsync();
            silinenler.Add(new JsonObject
            {
                ["arac"] = Anlik.Al(vt, arac),
                ["degerler"] = new JsonArray(degerler.Select(d => (JsonNode)Anlik.Al(vt, d)).ToArray()),
                ["bakimlar"] = new JsonArray(bakimlar.Select(x => (JsonNode)Anlik.Al(vt, x)).ToArray()),
            });
            vt.AracOzellikDegerleri.RemoveRange(degerler);
            vt.Bakimlar.RemoveRange(bakimlar);
            vt.Araclar.Remove(arac);
        }
        await vt.SaveChangesAsync();
        return Geri(("pasifler", pasifler), ("silinenler", silinenler));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var vt = o.Vt;
        foreach (var s in geri["pasifler"]!.AsArray().OfType<JsonObject>())
            if (await vt.Araclar.FindAsync(s["id"]!.GetValue<int>()) is { } arac) arac.Durum = Enum.Parse<AracDurumu>(Yazi(s, "eskiDurum")!);
        foreach (var s in geri["silinenler"]!.AsArray().OfType<JsonObject>())
        {
            var arac = Anlik.Olustur<Arac>(vt, s["arac"]!.AsObject());
            if (await vt.Araclar.AnyAsync(a => a.Plaka == arac.Plaka)) throw new IsKuraliHatasi($"{arac.Plaka} plakalı başka bir araç eklenmiş; geri alınamadı.");
            vt.Araclar.Add(arac);
            foreach (var d in s["degerler"]!.AsArray().OfType<JsonObject>()) vt.AracOzellikDegerleri.Add(Anlik.Olustur<AracOzellikDegeri>(vt, d));
            foreach (var x in s["bakimlar"]!.AsArray().OfType<JsonObject>()) vt.Bakimlar.Add(Anlik.Olustur<Bakim>(vt, x));
        }
        await vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Araclar";
}

/// <summary>Koşula uyan araçların günlük fiyatını yüzde olarak değiştirir.</summary>
public class AracFiyatiDegistir : PanelIslemi
{
    public override string Tur => "arac_fiyati_degistir";
    public override string Baslik => "Araç fiyatlarını değiştir";
    public override string Ikon => "bi-cash-coin";
    public override string Aciklama => "Araçların günlük fiyatını YÜZDE olarak artırır ya da azaltır. yuzde: 10 = %10 zam, -10 = %10 ucuzlatma. Hangi araçlar: arac / kategori / marka / sube / model_iceren, "
        + "hiçbiri yazılmazsa hepsi: true ile bütün araçlar. Müşteri grubuna indirim için bunu değil kampanya_ekle'yi kullan; belli bir fiyata ayarlamak için arac_guncelle.";

    public override (JsonObject, string[]) Parametreler()
    {
        var s = new JsonObject { ["yuzde"] = Sema("number") };
        AracSecici.SemayaEkle(s);
        return (s, ["yuzde"]);
    }

    public override bool Riskli(JsonObject p, PlanBaglami b) => AracSecici.Idler(p).Count > 1;

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var yuzde = Sayi(p, "yuzde");
        if (yuzde is null or 0 or < -90 or > 300) hatalar.Add("Yüzde -90 ile 300 arasında ve sıfırdan farklı olmalı.");
        // Süzgeç yazılmadıysa bütün araçlar (eski davranış)
        if (Yazi(p, "arac") == null && Yazi(p, "kategori") == null && Yazi(p, "marka") == null && Yazi(p, "sube") == null && Yazi(p, "model_iceren") == null) p["hepsi"] = true;
        var araclar = AracSecici.Sec(p, b, hatalar);
        AracSecici.IdleriYaz(p, araclar);
        var ornek = araclar.FirstOrDefault();
        return Task.FromResult($"{(Evet(p, "hepsi", false) ? $"Bütün araçlar ({araclar.Count})" : AracSecici.Ozet(araclar))}: günlük fiyat %{yuzde:+0.#;-0.#}"
            + (ornek != null && yuzde != null ? $" (örn. {ornek.TamAd}: {Bicim.Para(ornek.GunlukFiyat)} → {Bicim.Para(YeniFiyat(ornek.GunlukFiyat, yuzde.Value))})" : ""));
    }

    private static decimal YeniFiyat(decimal eski, decimal yuzde) => Math.Max(1, Math.Round(eski * (1 + yuzde / 100m)));

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var idler = AracSecici.Idler(p);
        var eskiler = new JsonArray();
        foreach (var arac in await o.Vt.Araclar.Where(a => idler.Contains(a.Id)).ToListAsync())
        {
            eskiler.Add(new JsonObject { ["id"] = arac.Id, ["eski"] = arac.GunlukFiyat });
            arac.GunlukFiyat = YeniFiyat(arac.GunlukFiyat, Sayi(p, "yuzde")!.Value);   // UPDATE "Araclar" SET "GunlukFiyat" = ...
        }
        await o.Vt.SaveChangesAsync();
        return Geri(("araclar", eskiler));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        foreach (var satir in geri["araclar"]!.AsArray())
        {
            var arac = await o.Vt.Araclar.FindAsync(satir!["id"]!.GetValue<int>());
            if (arac != null) arac.GunlukFiyat = satir["eski"]!.GetValue<decimal>();
        }
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Araclar";
}

// =============================== ARAÇ ÖZELLİKLERİ (FİLTRELER) ===============================

/// <summary>Araçlara yeni bir özellik / filtre ekler (Renk, Klima, Bagaj hacmi...). Hazır özelliklerin değerleri katalogdan dolar.</summary>
public class AracOzelligiEkle : PanelIslemi
{
    public override string Tur => "arac_ozelligi_ekle";
    public override string Baslik => "Araç özelliği / filtre ekle";
    public override string Ikon => "bi-funnel";
    public override string Aciklama => "Araçlara yeni bir bilgi ekler; araç listesinde filtre olur. ozellik_turu: secim (seçenekli), evet_hayir (var/yok, örn. Klima), sayi (örn. Bagaj hacmi; birim: lt), yazi. "
        + "HAZIR ÖZELLİKLER (bu adlardan biriyse türünü ve değerlerini sistem kendisi doldurur, arac_ozellik_degeri_ver gerekmez): "
        + string.Join(", ", OzellikSablonlari.Liste.Select(s => s.Ad)) + ". "
        + "Diğer özelliklerde araçlara değer vermek için ardından arac_ozellik_degeri_ver kullanılır.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"),
        ["ozellik_turu"] = Secim(TurSecenekleri),
        ["secenekler"] = YaziListesi(),
        ["birim"] = Sema("string"),
        ["filtrede_goster"] = EvetHayir(true),
        ["kartta_goster"] = EvetHayir(false),
        ["ikon"] = Sema("string", "Bootstrap ikon adı, örn. bi-snow, bi-palette, bi-suitcase"),
    }, ["ad", "ozellik_turu"]);

    /// <summary>Ad hazır bir özelliğe uyuyorsa onun şablonu ("bagaj" → Bagaj hacmi).</summary>
    public static OzellikSablonu? Sablon(string? ad)
    {
        var sade = Sade(ad);
        if (sade.Length == 0) return null;
        return OzellikSablonlari.Liste.FirstOrDefault(s => Sade(s.Ad) == sade || s.Kod == sade.Replace(' ', '-'))
               ?? (OzellikSablonlari.Liste.Where(s => Sade(s.Ad).StartsWith(sade + " ") || Sade(s.Ad).Split(' ')[0] == sade).ToList() is { Count: 1 } t ? t[0] : null);
    }

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var sablon = Sablon(Yazi(p, "ad"));
        if (sablon != null)
        {
            // Hazır özellik: tür, seçenekler, birim ve ikon şablondan (değerler katalogdan dolacak)
            p["ad"] = sablon.Ad;
            p["ozellik_turu"] = sablon.Tur switch { OzellikTuru.EvetHayir => "evet_hayir", OzellikTuru.Sayi => "sayi", OzellikTuru.Yazi => "yazi", _ => "secim" };
            if (sablon.Secenekler != null) p["secenekler"] = new JsonArray(sablon.Secenekler.Split('|').Select(x => (JsonNode)x).ToArray());
            if (sablon.Birim != null) p["birim"] = sablon.Birim;
            p["ikon"] = sablon.Ikon;
        }
        var ad = Yazi(p, "ad");
        var tur = TurCevir(Yazi(p, "ozellik_turu"));
        var secenekler = Liste(p, "secenekler");
        if (ad == null) { hatalar.Add("Özellik adı boş olamaz."); return Task.FromResult(""); }
        if (ad.Length > 60) hatalar.Add("Özellik adı en fazla 60 karakter.");
        if (AdIle(b.Ozellikler, o => o.Ad, ad) != null || b.YeniOzellikler.ContainsKey(ad)) hatalar.Add($"\"{ad}\" adında bir özellik zaten var.");
        if (tur == OzellikTuru.Secim && secenekler.Count == 0) hatalar.Add("Seçim listesi için en az bir seçenek gerekli.");
        b.YeniOzellikler[ad] = (tur, secenekler);
        var katalog = sablon != null && AracKatalogu.Doldurabilir(sablon.Kod);
        return Task.FromResult($"\"{ad}\" ({tur.Ad()}){(secenekler.Count > 0 ? ": " + string.Join(", ", secenekler) : "")}{(Yazi(p, "birim") is string birim && tur == OzellikTuru.Sayi ? $" ({birim})" : "")}"
            + $"{(Evet(p, "filtrede_goster", true) ? " · filtrede" : "")}{(Evet(p, "kartta_goster", false) ? " · kartta" : "")} · detayda"
            + (katalog ? " · araçların değerleri hazır bilgilerden kendiliğinden dolar" : ""));
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var tur = TurCevir(Yazi(p, "ozellik_turu"));
        var sablon = Sablon(Yazi(p, "ad"));
        var ozellik = new AracOzelligi
        {
            Ad = Yazi(p, "ad")!, Tur = tur,
            Secenekler = tur == OzellikTuru.Secim ? string.Join("|", Liste(p, "secenekler")) : null,
            Birim = tur == OzellikTuru.Sayi ? Yazi(p, "birim") : null,
            Ikon = Yazi(p, "ikon") is string ikon && ikon.StartsWith("bi-") ? ikon : "bi-tag",
            SablonKod = sablon?.Kod,
            FiltredeGoster = Evet(p, "filtrede_goster", true), KarttaGoster = Evet(p, "kartta_goster", false), DetaydaGoster = true,
            Sira = await o.Vt.AracOzellikleri.CountAsync() + 1,
        };
        o.Vt.AracOzellikleri.Add(ozellik);   // INSERT INTO "AracOzellikleri"
        await o.Vt.SaveChangesAsync();
        await AracKatalogu.DoldurAsync(o.Vt, ozellik);   // hazır özellikse değerler katalogdan dolar
        return Geri(("eklenenId", ozellik.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var id = geri["eklenenId"]!.GetValue<int>();
        if (await o.Vt.Kampanyalar.AnyAsync(k => k.AracOzellikId == id))
            throw new IsKuraliHatasi("Bu özellik bir kampanyada kullanılıyor; önce o kampanyayı silin.");
        await o.Vt.AracOzellikDegerleri.Where(d => d.OzellikId == id).ExecuteDeleteAsync();
        await o.Vt.AracOzellikleri.Where(x => x.Id == id).ExecuteDeleteAsync();
    }

    public override string? Link(JsonObject p) => "/Araclar";
}

/// <summary>Var olan bir araç özelliğinin adını, seçeneklerini, nerede görüneceğini değiştirir.</summary>
public class AracOzelligiGuncelle : PanelIslemi
{
    public override string Tur => "arac_ozelligi_guncelle";
    public override string Baslik => "Araç özelliğini güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "VAR OLAN bir araç özelliğini değiştirir. ad: ARAÇ ÖZELLİKLERİ listesindeki ad. Sadece değişecek alanları yaz: yeni_ad, secenek_ekle, birim, ikon, "
        + "filtrede_goster, kartta_goster, detayda_goster, aktif (false = her yerden gizle).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"), ["yeni_ad"] = Sema("string"), ["secenek_ekle"] = YaziListesi(), ["birim"] = Sema("string"), ["ikon"] = Sema("string"),
        ["filtrede_goster"] = Sema("boolean"), ["kartta_goster"] = Sema("boolean"), ["detayda_goster"] = Sema("boolean"), ["aktif"] = Sema("boolean"),
    }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var oz = Esle(p, "ad", b.Ozellikler, x => x.Ad);
        // Aynı istekte az önce eklenen özellik de güncellenebilir (uygularken sırayla yapıldığı için o an var olur)
        if (oz == null && Yazi(p, "ad") is string yeniOzellik && b.YeniOzellikler.TryGetValue(yeniOzellik, out var plan))
            oz = new AracOzelligi { Ad = yeniOzellik, Tur = plan.Tur, Secenekler = string.Join("|", plan.Secenekler) };
        if (oz == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "araç özelliği", b.Ozellikler.Select(x => x.Ad))); return Task.FromResult(""); }
        var degisenler = new List<string>();
        if (Yazi(p, "yeni_ad") is string yeniAd)
        {
            if (AdIle(b.Ozellikler.Where(x => x.Id != oz.Id), x => x.Ad, yeniAd) != null) hatalar.Add($"\"{yeniAd}\" adında başka bir özellik var.");
            degisenler.Add($"ad → \"{yeniAd}\"");
            b.YeniOzellikler[yeniAd] = (oz.Tur, oz.SecenekListesi.ToList());
        }
        var ekle = Liste(p, "secenek_ekle").Where(s => !oz.SecenekListesi.Contains(s, PlanBaglami.Karsilastirici)).ToList();
        if (ekle.Count > 0) { if (oz.Tur != OzellikTuru.Secim) hatalar.Add($"\"{oz.Ad}\" seçim listesi değil."); degisenler.Add("eklenecek seçenekler: " + string.Join(", ", ekle)); b.YeniOzellikler[oz.Ad] = (oz.Tur, oz.SecenekListesi.Concat(ekle).ToList()); }
        if (Yazi(p, "birim") is string birim) degisenler.Add($"birim → {birim}");
        if (Yazi(p, "ikon") is string ikon) { if (!ikon.StartsWith("bi-")) hatalar.Add("İkon \"bi-\" ile başlamalı (örn. bi-snow)."); degisenler.Add($"ikon → {ikon}"); }
        if (EvetMi(p, "filtrede_goster") is bool f) degisenler.Add(f ? "filtrede görünecek" : "filtreden kalkacak");
        if (EvetMi(p, "kartta_goster") is bool k) degisenler.Add(k ? "kartta görünecek" : "karttan kalkacak");
        if (EvetMi(p, "detayda_goster") is bool d) degisenler.Add(d ? "detayda görünecek" : "detaydan kalkacak");
        if (EvetMi(p, "aktif") is bool a) degisenler.Add(a ? "yayına alınacak" : "her yerden gizlenecek");
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış.");
        return Task.FromResult($"\"{oz.Ad}\": {string.Join(", ", degisenler)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var oz = AdIle(await o.Vt.AracOzellikleri.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", oz.Id), ("eski", Anlik.Al(o.Vt, oz)));
        if (Yazi(p, "yeni_ad") is string yeniAd) oz.Ad = yeniAd;
        if (oz.Tur == OzellikTuru.Secim && Liste(p, "secenek_ekle").Count > 0) oz.Secenekler = string.Join("|", oz.SecenekListesi.Concat(Liste(p, "secenek_ekle")).Distinct(PlanBaglami.Karsilastirici));
        if (Yazi(p, "birim") is string birim) oz.Birim = birim;
        if (Yazi(p, "ikon") is string ikon) oz.Ikon = ikon;
        if (EvetMi(p, "filtrede_goster") is bool f) oz.FiltredeGoster = f;
        if (EvetMi(p, "kartta_goster") is bool k) oz.KarttaGoster = k;
        if (EvetMi(p, "detayda_goster") is bool d) oz.DetaydaGoster = d;
        if (EvetMi(p, "aktif") is bool a) oz.Aktif = a;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var oz = await o.Vt.AracOzellikleri.FindAsync(geri["id"]!.GetValue<int>());
        if (oz == null) return;
        Anlik.Yukle(o.Vt, oz, geri["eski"]!.AsObject());
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Ozellikler";
}

/// <summary>Bir araç özelliğini ve araçlardaki değerlerini siler.</summary>
public class AracOzelligiSil : PanelIslemi
{
    public override string Tur => "arac_ozelligi_sil";
    public override string Baslik => "Araç özelliğini sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir araç özelliğini (filtreyi) ve araçlardaki değerlerini siler. ad: ARAÇ ÖZELLİKLERİ listesindeki ad. Sadece gizlemek için arac_ozelligi_guncelle aktif: false.";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var oz = Esle(p, "ad", b.Ozellikler, x => x.Ad);
        if (oz == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "araç özelliği", b.Ozellikler.Select(x => x.Ad))); return ""; }
        var silinecekler = MusteriBilgisiSil.SilinecekKampanyalar.GetOrCreateValue(b);
        var kullanan = b.Kampanyalar.Where(k => k.AracOzellikId == oz.Id && !silinecekler.Contains(k.Id)).Select(k => k.Ad).ToList();
        if (kullanan.Count > 0) hatalar.Add($"\"{oz.Ad}\" şu kampanyalarda koşul: {string.Join(", ", kullanan)}. Önce onları silin ya da koşulu kaldırın.");
        return $"\"{oz.Ad}\" ve {await b.Vt.AracOzellikDegerleri.CountAsync(d => d.OzellikId == oz.Id)} araçtaki değeri silinecek.";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var oz = AdIle(await o.Vt.AracOzellikleri.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var degerler = await o.Vt.AracOzellikDegerleri.Where(d => d.OzellikId == oz.Id).ToListAsync();
        var geri = Geri(("kayit", Anlik.Al(o.Vt, oz)), ("degerler", new JsonArray(degerler.Select(d => (JsonNode)Anlik.Al(o.Vt, d)).ToArray())));
        o.Vt.AracOzellikDegerleri.RemoveRange(degerler);
        o.Vt.AracOzellikleri.Remove(oz);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.AracOzellikleri.Add(Anlik.Olustur<AracOzelligi>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
        var araclar = (await o.Vt.Araclar.Select(a => a.Id).ToListAsync()).ToHashSet();
        foreach (var d in geri["degerler"]!.AsArray().OfType<JsonObject>())
            if (araclar.Contains(d["AracId"]!.GetValue<int>())) o.Vt.AracOzellikDegerleri.Add(Anlik.Olustur<AracOzellikDegeri>(o.Vt, d));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Ozellikler";
}

/// <summary>Bir özelliğe, koşula uyan araçlarda değer verir (örn. bütün SUV'larda Klima = Var).</summary>
public class AracOzellikDegeriVer : PanelIslemi
{
    public override string Tur => "arac_ozellik_degeri_ver";
    public override string Baslik => "Araçlara özellik değeri ver";
    public override string Ikon => "bi-table";
    public override string Aciklama => "Bir araç özelliğine, seçilen araçlarda değer verir. Araçlar: arac (plaka / ad) ya da kategori / marka / sube / model_iceren; hiçbiri yoksa BÜTÜN araçlar. "
        + "deger: seçim listesinde seçeneklerden biri, evet_hayir için true/false, sayı için rakam.";

    /// <summary>Bu istekte hangi özelliğe hangi araçta değer verildi (aynı araca iki değer verilmesin).</summary>
    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<PlanBaglami, HashSet<(string, int)>> Verilenler = new();

    public override (JsonObject, string[]) Parametreler()
    {
        var s = new JsonObject { ["ozellik"] = Sema("string"), ["deger"] = Deger() };
        AracSecici.SemayaEkle(s);
        return (s, ["ozellik", "deger"]);
    }

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        Esle(p, "ozellik", b.Ozellikler, x => x.Ad);
        var ad = Yazi(p, "ozellik") ?? "";
        var deger = Yazi(p, "deger");
        var oz = b.Ozellik(ad);
        if (oz == null) hatalar.Add($"\"{ad}\" diye bir araç özelliği yok.");
        else if (oz.Value.Tur == OzellikTuru.EvetHayir)
        {
            if (Sade(deger) is "true" or "var" or "evet") p["deger"] = "true";
            else if (Sade(deger) is "false" or "yok" or "hayir") p["deger"] = "false";
            else hatalar.Add($"\"{deger}\" Var/Yok özelliği için geçerli değil (true / false).");
        }
        else if (oz.Value.Tur == OzellikTuru.Secim)
        {
            var bulunan = AdIle(oz.Value.Secenekler.ToList(), s => s, deger);
            if (bulunan == null) hatalar.Add($"\"{deger}\", \"{ad}\" seçenekleri arasında yok ({string.Join(", ", oz.Value.Secenekler)}).");
            else p["deger"] = bulunan;
        }
        else if (AracOzellikDegeri.Temizle(new AracOzelligi { Tur = oz.Value.Tur }, deger) == null) hatalar.Add($"\"{deger}\" bu özellik için geçerli değil.");
        if (Yazi(p, "arac") == null && Yazi(p, "kategori") == null && Yazi(p, "marka") == null && Yazi(p, "sube") == null && Yazi(p, "model_iceren") == null) p["hepsi"] = true;
        var araclar = AracSecici.Sec(p, b, hatalar);
        AracSecici.IdleriYaz(p, araclar);
        // Aynı istekte aynı araçlara aynı özellik için ikinci kez değer verilirse ilki silinir: model süzgeçleri karıştırmış demektir
        var verilenler = Verilenler.GetOrCreateValue(b);
        var cakisan = araclar.Where(a => verilenler.Contains((ad.ToLowerInvariant(), a.Id))).ToList();
        if (cakisan.Count > 0)
            hatalar.Add($"Bu istekte {AracSecici.Ozet(cakisan)} için \"{ad}\" değeri zaten verildi; aynı araca iki değer verilemez. Her değeri farklı araçlara (plaka, model, kategori) ver.");
        foreach (var a in araclar) verilenler.Add((ad.ToLowerInvariant(), a.Id));
        var d = Yazi(p, "deger");
        return Task.FromResult($"{(Evet(p, "hepsi", false) ? $"Bütün araçlar ({araclar.Count})" : AracSecici.Ozet(araclar))}: {ad} = {(d == "true" ? "Var" : d == "false" ? "Yok" : d)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var ozellik = AdIle(await o.Vt.AracOzellikleri.ToListAsync(), x => x.Ad, Yazi(p, "ozellik"))!;
        var ham = Yazi(p, "deger");
        if (ozellik.Tur == OzellikTuru.Secim) ham = ozellik.SecenekListesi.FirstOrDefault(s => PlanBaglami.Karsilastirici.Equals(s, ham)) ?? ham;
        var temiz = AracOzellikDegeri.Temizle(ozellik, ham);   // "false" (Yok) → null → değer silinir

        var idler = AracSecici.Idler(p);
        var mevcut = await o.Vt.AracOzellikDegerleri.Where(d => d.OzellikId == ozellik.Id).ToDictionaryAsync(d => d.AracId);
        var eskiler = new JsonArray();
        foreach (var aracId in idler)
        {
            mevcut.TryGetValue(aracId, out var kayit);
            eskiler.Add(new JsonObject { ["aracId"] = aracId, ["eski"] = kayit?.Deger });
            if (temiz == null) { if (kayit != null) o.Vt.AracOzellikDegerleri.Remove(kayit); continue; }
            if (kayit == null) { kayit = new AracOzellikDegeri { AracId = aracId, OzellikId = ozellik.Id }; o.Vt.AracOzellikDegerleri.Add(kayit); }
            kayit.Deger = temiz;
            kayit.SayiDeger = ozellik.Tur == OzellikTuru.Sayi ? decimal.Parse(temiz, CultureInfo.InvariantCulture) : null;
        }
        await o.Vt.SaveChangesAsync();
        return Geri(("ozellikId", ozellik.Id), ("araclar", eskiler));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var ozellikId = geri["ozellikId"]!.GetValue<int>();
        var ozellik = await o.Vt.AracOzellikleri.FindAsync(ozellikId);
        if (ozellik == null) return;   // özellik zaten silinmiş
        var mevcut = await o.Vt.AracOzellikDegerleri.Where(d => d.OzellikId == ozellikId).ToDictionaryAsync(d => d.AracId);
        foreach (var satir in geri["araclar"]!.AsArray())
        {
            var aracId = satir!["aracId"]!.GetValue<int>();
            var eski = satir["eski"]?.GetValue<string>();
            mevcut.TryGetValue(aracId, out var kayit);
            if (eski == null) { if (kayit != null) o.Vt.AracOzellikDegerleri.Remove(kayit); continue; }
            if (kayit == null) { kayit = new AracOzellikDegeri { AracId = aracId, OzellikId = ozellikId }; o.Vt.AracOzellikDegerleri.Add(kayit); }
            kayit.Deger = eski;
            kayit.SayiDeger = ozellik.Tur == OzellikTuru.Sayi ? decimal.Parse(eski, CultureInfo.InvariantCulture) : null;
        }
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Araclar";
}

// =============================== BAKIM ===============================

/// <summary>Bir araca bakım kaydı açar; bakım tarihlerinde araç kiralanamaz.</summary>
public class BakimEkle : PanelIslemi
{
    public override string Tur => "bakim_ekle";
    public override string Baslik => "Bakım kaydı aç";
    public override string Ikon => "bi-tools";
    public override string Aciklama => "Bir araca bakım kaydı açar (bu tarihlerde kiralanamaz; bugün başlıyorsa araç \"Bakımda\" olur). arac: plaka ya da ad (tek araç), "
        + "bakim_turu: periyodik / onarim / lastik / muayene / temizlik, baslangic (boşsa şimdi), bitis (yyyy-aa-gg ya da yyyy-aa-ggTss:dd; boşsa ertesi gün 18:00), maliyet (₺), aciklama.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["arac"] = Sema("string"), ["bakim_turu"] = Secim("periyodik", "onarim", "lastik", "muayene", "temizlik"),
        ["baslangic"] = Sema("string"), ["bitis"] = Sema("string"), ["maliyet"] = Sema("number"), ["aciklama"] = Sema("string"),
    }, ["arac", "bakim_turu"]);

    private static BakimTuru TurBul(JsonObject p) => Yazi(p, "bakim_turu") switch
    {
        "onarim" => BakimTuru.Onarim, "lastik" => BakimTuru.Lastik, "muayene" => BakimTuru.Muayene, "temizlik" => BakimTuru.Temizlik, _ => BakimTuru.Periyodik,
    };

    /// <summary>
    /// Tarihler: başlangıç yazılmadıysa ŞİMDİ ("bakıma al" = hemen). Sadece gün yazıldıysa o gün 09:00 (bugünse ve 09:00 geçtiyse şimdi);
    /// bitiş yazılmadıysa başlangıçtan sonraki gün 18:00, sadece gün yazıldıysa o gün 18:00.
    /// </summary>
    private static (DateTime Bas, DateTime Bit) Tarihler(JsonObject p)
    {
        var simdi = DateTime.Now;
        simdi = new DateTime(simdi.Year, simdi.Month, simdi.Day, simdi.Hour, simdi.Minute, 0);
        var bas = Tarih(p, "baslangic") is DateTime b
            ? (b.TimeOfDay != TimeSpan.Zero ? b : b.Date == simdi.Date && simdi.Hour >= 9 ? simdi : b.AddHours(9))
            : simdi;
        var bit = Tarih(p, "bitis") is DateTime s ? (s.TimeOfDay == TimeSpan.Zero ? s.AddHours(18) : s) : bas.Date.AddDays(1).AddHours(18);
        return (bas, bit);
    }

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var araclar = AracSecici.Sec(p, b, hatalar);
        if (araclar.Count > 1) hatalar.Add($"\"{Yazi(p, "arac")}\" birden fazla araca uyuyor ({string.Join(", ", araclar.Take(5).Select(a => a.Plaka))}); plakasını yazın.");
        AracSecici.IdleriYaz(p, araclar);
        foreach (var alan in new[] { "baslangic", "bitis" }) if (Yazi(p, alan) != null && Tarih(p, alan) == null) hatalar.Add($"\"{Yazi(p, alan)}\" geçerli bir tarih değil.");
        var (bas, bit) = Tarihler(p);
        if (bit <= bas) hatalar.Add("Bitiş başlangıçtan sonra olmalı.");
        if (Sayi(p, "maliyet") is decimal m && m is < 0 or > 10_000_000) hatalar.Add("Maliyet 0 ile 10.000.000 ₺ arası olmalı.");
        if (araclar.Count == 1)
        {
            var id = araclar[0].Id;
            var cakisan = await b.Vt.Rezervasyonlar.Where(r => r.AracId == id && MusaitlikServisi.KilitleyenDurumlar.Contains(r.Durum) && r.BaslangicTarihi < bit && bas < r.BitisTarihi)
                .Select(r => r.Kod).FirstOrDefaultAsync();
            if (cakisan != null) hatalar.Add($"Bu tarihlerde aracın {cakisan} kodlu kiralaması var.");
        }
        return $"{AracSecici.Ozet(araclar)} · {TurBul(p).Ad()} · {Bicim.TarihSaat(bas)} – {Bicim.TarihSaat(bit)}{(Sayi(p, "maliyet") is decimal mal ? " · " + Bicim.Para(mal) : "")}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var arac = await o.Vt.Araclar.FirstAsync(a => a.Id == AracSecici.Idler(p)[0]);
        var (bas, bit) = Tarihler(p);
        var bakim = new Bakim { AracId = arac.Id, Tur = TurBul(p), BaslangicTarihi = bas, BitisTarihi = bit, Kilometre = arac.Kilometre, Maliyet = Sayi(p, "maliyet") ?? 0, Aciklama = Yazi(p, "aciklama") };
        o.Vt.Bakimlar.Add(bakim);
        var eskiDurum = arac.Durum;
        // Bakım şu an başlıyorsa aracın durumu "Bakımda" olsun (paneldeki gibi)
        if (arac.Durum == AracDurumu.Musait && bas <= o.Simdi && o.Simdi < bit) arac.Durum = AracDurumu.Bakimda;
        await o.Vt.SaveChangesAsync();
        return Geri(("bakimId", bakim.Id), ("aracId", arac.Id), ("eskiDurum", eskiDurum.ToString()));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        await o.Vt.Bakimlar.Where(x => x.Id == geri["bakimId"]!.GetValue<int>()).ExecuteDeleteAsync();
        if (await o.Vt.Araclar.FindAsync(geri["aracId"]!.GetValue<int>()) is { Durum: AracDurumu.Bakimda } arac)
        {
            arac.Durum = Enum.Parse<AracDurumu>(Yazi(geri, "eskiDurum")!);
            await o.Vt.SaveChangesAsync();
        }
    }

    public override string? Link(JsonObject p) => "/Yonetim/Bakim";
}

/// <summary>Aracın açık bakımlarını tamamlar; araç tekrar kiralamaya açılır.</summary>
public class BakimTamamla : PanelIslemi
{
    public override string Tur => "bakim_tamamla";
    public override string Baslik => "Bakımı tamamla";
    public override string Ikon => "bi-check2-square";
    public override string Aciklama => "Bir aracın açık bakım kayıtlarını tamamlar; araç tekrar kiralamaya açılır. arac: plaka ya da ad (AÇIK BAKIMLAR listesinde).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["arac"] = Sema("string") }, ["arac"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var araclar = AracSecici.Sec(p, b, hatalar);
        var idler = araclar.Select(a => a.Id).ToList();
        var acik = await b.Vt.Bakimlar.Where(x => idler.Contains(x.AracId) && !x.Tamamlandi).Select(x => x.AracId).Distinct().ToListAsync();
        if (araclar.Count > 0 && acik.Count == 0) hatalar.Add("Bu aracın açık bir bakım kaydı yok.");
        var secilen = araclar.Where(a => acik.Contains(a.Id)).ToList();
        AracSecici.IdleriYaz(p, secilen);
        return $"{AracSecici.Ozet(secilen)}: açık bakımlar tamamlanacak, araç müsait olacak.";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var idler = AracSecici.Idler(p);
        var bakimlar = await o.Vt.Bakimlar.Include(x => x.Arac).Where(x => idler.Contains(x.AracId) && !x.Tamamlandi).ToListAsync();
        var eskiler = new JsonArray();
        foreach (var bakim in bakimlar)
        {
            eskiler.Add(new JsonObject { ["id"] = bakim.Id, ["bitis"] = TarihYaz(bakim.BitisTarihi), ["aracDurum"] = bakim.Arac!.Durum.ToString() });
            bakim.Tamamlandi = true;
            if (bakim.BitisTarihi > o.Simdi) bakim.BitisTarihi = o.Simdi;
            if (bakim.Arac.Durum == AracDurumu.Bakimda) bakim.Arac.Durum = AracDurumu.Musait;
        }
        await o.Vt.SaveChangesAsync();
        return Geri(("bakimlar", eskiler));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        foreach (var s in geri["bakimlar"]!.AsArray().OfType<JsonObject>())
        {
            var bakim = await o.Vt.Bakimlar.Include(x => x.Arac).FirstOrDefaultAsync(x => x.Id == s["id"]!.GetValue<int>());
            if (bakim == null) continue;
            bakim.Tamamlandi = false;
            bakim.BitisTarihi = GeriTarih(s, "bitis")!.Value;
            if (bakim.Arac!.Durum == AracDurumu.Musait) bakim.Arac.Durum = Enum.Parse<AracDurumu>(Yazi(s, "aracDurum")!);
        }
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Bakim";
}
