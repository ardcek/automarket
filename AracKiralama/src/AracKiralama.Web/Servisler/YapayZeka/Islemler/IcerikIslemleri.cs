// ============================================================================
// İÇERİK İŞLEMLERİ (Yapay Zekâ Asistanı): sitedeki yazılar, ana başlık, ayarlar,
// sayfalar (Hakkımızda, SSS...), yardım penceresindeki hazır sorular ve
// canlı destekteki hazır yanıtlar. Altyapı: ../PanelIslemleri.cs
// ============================================================================
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AracKiralama.Modeller;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

/// <summary>Sitedeki bir yazıyı değiştirir (Metinler tablosu).</summary>
public class MetinDegistir : PanelIslemi
{
    public override string Tur => "metin_degistir";
    public override string Baslik => "Yazıyı değiştir";
    public override string Ikon => "bi-fonts";
    public override bool OnizlemeVar => true;
    public override string Aciklama => "Sitedeki bir başlığı, butonu ya da açıklamayı değiştirir. anahtar: YAZILAR listesindeki anahtar. yeni_metin: yeni yazı. "
        + "Parçalı bir yazıyı değiştirirken her parçaya cümlenin FARKLI bir kısmını yaz (aynı cümleyi her parçaya yazma).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["anahtar"] = Sema("string", null, new JsonArray(VarsayilanMetinler.Liste.Keys.Select(k => (JsonNode)k).ToArray())),
        ["yeni_metin"] = Sema("string"),
    }, ["anahtar", "yeni_metin"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var anahtar = Yazi(p, "anahtar") ?? "";
        var yeni = Yazi(p, "yeni_metin");
        if (!VarsayilanMetinler.Liste.ContainsKey(anahtar)) { hatalar.Add($"\"{anahtar}\" diye bir yazı yok."); return anahtar; }
        if (yeni == null) hatalar.Add("Yeni yazı boş olamaz.");
        // Parçalı yazılarda (büyük başlık) küçük modeller bazen aynı cümleyi her parçaya yazar → sitede cümle tekrarlanır
        else if (yeni.Length > 3 && b.YeniYazilar.TryGetValue(yeni, out var digerAnahtar) && digerAnahtar != anahtar)
            hatalar.Add($"Aynı yazı \"{digerAnahtar}\" için de yazılmış; sitede tekrar eder. Parçalı yazıda cümleyi parçalara bölün (örn. \"Yolculuk\" / \"burada\" / \"başlar.\").");
        else b.YeniYazilar[yeni] = anahtar;
        var eski = (await b.Vt.Metinler.AsNoTracking().FirstOrDefaultAsync(m => m.Anahtar == anahtar))?.Deger ?? VarsayilanMetinler.Liste[anahtar];
        var (bolum, ad) = DuzenleyiciTanimlari.Aciklama(anahtar);
        return eski == yeni ? $"{bolum} › {ad}: zaten {Tirnak(eski)} (değişiklik yok)" : $"{bolum} › {ad}: {Tirnak(eski)} → {Tirnak(yeni)}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var anahtar = Yazi(p, "anahtar")!;
        var kayit = await o.Vt.Metinler.FindAsync(anahtar);
        var geri = Geri(("anahtar", anahtar), ("eski", kayit?.Deger));   // eski null = varsayılan yazıydı
        if (kayit == null) o.Vt.Metinler.Add(new Metin { Anahtar = anahtar, Deger = Yazi(p, "yeni_metin")! });   // INSERT
        else kayit.Deger = Yazi(p, "yeni_metin")!;                                                              // UPDATE
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var kayit = await o.Vt.Metinler.FindAsync(Yazi(geri, "anahtar"));
        var eski = Yazi(geri, "eski");
        if (eski == null) { if (kayit != null) o.Vt.Metinler.Remove(kayit); }
        else if (kayit == null) o.Vt.Metinler.Add(new Metin { Anahtar = Yazi(geri, "anahtar")!, Deger = eski });
        else kayit.Deger = eski;
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => (Yazi(p, "anahtar") ?? "").Split('.')[0] switch
    {
        "araclar" => "/Araclar",
        "hesap" => "/Hesap/Giris",
        _ => "/",
    };
}

/// <summary>
/// Ana sayfadaki büyük başlığı tek cümleyle değiştirir. Başlık sayfada üç parçadır:
/// anasayfa.baslik + (renkli) anasayfa.baslik-vurgu + anasayfa.baslik-son. Cümleyi parçalara bölmek
/// küçük modellere zor geldiği için bölme işini kod yapar.
/// </summary>
public class AnaBaslikDegistir : PanelIslemi
{
    private static readonly string[] Anahtarlar = ["anasayfa.baslik", "anasayfa.baslik-vurgu", "anasayfa.baslik-son"];

    public override string Tur => "ana_baslik_degistir";
    public override string Baslik => "Ana sayfa başlığını değiştir";
    public override string Ikon => "bi-type-h1";
    public override bool OnizlemeVar => true;
    public override string Aciklama => "Ana sayfadaki büyük başlığın TAMAMINI değiştirir. metin: yeni başlık cümlesi. renkli_kisim: cümlenin içinden renkli gösterilecek kelime(ler) "
        + "(boşsa ortadaki kelime renkli olur). Büyük başlık için metin_degistir kullanma.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["metin"] = Sema("string"), ["renkli_kisim"] = Sema("string") }, ["metin"]);

    /// <summary>"Yolculuk burada başlar" → ("Yolculuk", "burada", "başlar"). Renkli kısım verilirse onun etrafından bölünür.</summary>
    public static Dictionary<string, string> Parcalar(JsonObject p)
    {
        var metin = Yazi(p, "metin") ?? "";
        var renkli = Yazi(p, "renkli_kisim");
        string bas, vurgu, son;
        var konum = renkli == null ? -1 : metin.IndexOf(renkli, StringComparison.CurrentCultureIgnoreCase);
        if (konum >= 0)
            (bas, vurgu, son) = (metin[..konum].Trim(), metin.Substring(konum, renkli!.Length), metin[(konum + renkli.Length)..].Trim());
        else
        {
            var kelimeler = metin.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            var orta = kelimeler.Length / 2;   // 3 kelime → ortadaki, 2 kelime → ikincisi, 1 kelime → kendisi
            (bas, vurgu, son) = kelimeler.Length == 0 ? ("", "", "")
                : (string.Join(' ', kelimeler[..orta]), kelimeler[orta], string.Join(' ', kelimeler[(orta + 1)..]));
        }
        return new() { [Anahtarlar[0]] = bas, [Anahtarlar[1]] = vurgu, [Anahtarlar[2]] = son };
    }

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        if (Yazi(p, "metin") == null) { hatalar.Add("Başlık boş olamaz."); return ""; }
        if (Yazi(p, "renkli_kisim") is string renkli && !Yazi(p, "metin")!.Contains(renkli, StringComparison.CurrentCultureIgnoreCase))
            hatalar.Add($"Renkli kısım \"{renkli}\" başlığın içinde geçmiyor.");
        var eskiler = new List<string>();
        foreach (var anahtar in Anahtarlar) eskiler.Add((await b.Vt.Metinler.AsNoTracking().FirstOrDefaultAsync(m => m.Anahtar == anahtar))?.Deger ?? VarsayilanMetinler.Liste[anahtar]);
        var yeni = Parcalar(p);
        return $"\"{eskiler[0]} [{eskiler[1]}] {eskiler[2]}\" → \"{yeni[Anahtarlar[0]]} [{yeni[Anahtarlar[1]]}] {yeni[Anahtarlar[2]]}\" (köşeli parantez = renkli kısım)";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var geri = new JsonObject();
        foreach (var (anahtar, yeni) in Parcalar(p))
        {
            var kayit = await o.Vt.Metinler.FindAsync(anahtar);
            geri[anahtar] = kayit?.Deger;   // null = varsayılan yazıydı
            if (kayit == null) o.Vt.Metinler.Add(new Metin { Anahtar = anahtar, Deger = yeni });
            else kayit.Deger = yeni;
        }
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        foreach (var anahtar in Anahtarlar)
        {
            var kayit = await o.Vt.Metinler.FindAsync(anahtar);
            var eski = geri[anahtar]?.GetValue<string>();
            if (eski == null) { if (kayit != null) o.Vt.Metinler.Remove(kayit); }
            else if (kayit == null) o.Vt.Metinler.Add(new Metin { Anahtar = anahtar, Deger = eski });
            else kayit.Deger = eski;
        }
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/";
}

/// <summary>Bir site ayarını değiştirir (SiteAyarlari tablosu, [Ayar] etiketli özellikler).</summary>
public class AyarDegistir : PanelIslemi
{
    public override string Tur => "ayar_degistir";
    public override string Baslik => "Ayarı değiştir";
    public override string Ikon => "bi-sliders";
    public override bool OnizlemeVar => true;
    public override string Aciklama => "Bir site ayarını değiştirir (renk, telefon, filtreleri aç/kapa, fiyat oranları, rezervasyon kuralları...). ayar: AYARLAR listesindeki ad. "
        + "deger: yeni değer; aç/kapa için true/false, oranlar için 0.15 gibi, renk için #rrggbb.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ayar"] = Sema("string", null, new JsonArray(Ayarlar().Select(a => (JsonNode)a.Name).ToArray())),
        ["deger"] = Deger(),
    }, ["ayar", "deger"]);

    public static IEnumerable<System.Reflection.PropertyInfo> Ayarlar()
        => typeof(SiteAyarlari).GetProperties().Where(o => AyarCevirici.AyarOzelligi(o.Name) != null);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ad = Yazi(p, "ayar") ?? "";
        var ozellik = AyarCevirici.AyarOzelligi(ad);
        if (ozellik == null) { hatalar.Add($"\"{ad}\" diye bir ayar yok."); return ad; }
        // Oranlar: model "%15" ya da "15" yazdıysa 0.15'e çevir (ayar 0-1 arası oran bekliyorsa)
        if (ozellik.PropertyType == typeof(decimal) && Sayi(p, "deger") is decimal sayi && sayi > 1 && sayi <= 100
            && (ad.Contains("Oran", StringComparison.OrdinalIgnoreCase) || ad.Contains("Indirim", StringComparison.OrdinalIgnoreCase)) && (decimal?)ozellik.GetValue(new SiteAyarlari()) < 1)
            p["deger"] = (sayi / 100m).ToString(System.Globalization.CultureInfo.InvariantCulture);
        var ayarlar = await b.Vt.SiteAyarlari.AsNoTracking().FirstAsync();
        var deneme = AyarCevirici.Kopyala(ayarlar);
        if (!AyarCevirici.Uygula(deneme, ad, Yazi(p, "deger"))) hatalar.Add($"\"{Yazi(p, "deger")}\" bu ayar için geçerli bir değer değil.");
        var bilgi = (AyarAttribute)ozellik.GetCustomAttributes(typeof(AyarAttribute), false)[0];
        var (eski, yeni) = (Goster(ozellik.GetValue(ayarlar)), Goster(ozellik.GetValue(deneme)));
        return eski == yeni ? $"{bilgi.Grup} › {bilgi.Ad}: zaten {eski} (değişiklik yok)" : $"{bilgi.Grup} › {bilgi.Ad}: {eski} → {yeni}";
    }

    private static string Goster(object? deger) => deger switch { true => "Açık", false => "Kapalı", null => "(boş)", _ => Tirnak(AyarCevirici.Yazi(deger)) };

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var ad = Yazi(p, "ayar")!;
        var ayarlar = await o.Vt.SiteAyarlari.FirstAsync();
        var geri = Geri(("ayar", ad), ("eski", AyarCevirici.Yazi(AyarCevirici.AyarOzelligi(ad)!.GetValue(ayarlar))));
        AyarCevirici.Uygula(ayarlar, ad, Yazi(p, "deger"));   // UPDATE "SiteAyarlari" SET ...
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var ayarlar = await o.Vt.SiteAyarlari.FirstAsync();
        AyarCevirici.Uygula(ayarlar, Yazi(geri, "ayar")!, Yazi(geri, "eski") ?? "");
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p)
    {
        var grup = (AyarCevirici.AyarOzelligi(Yazi(p, "ayar") ?? "")?.GetCustomAttributes(typeof(AyarAttribute), false).FirstOrDefault() as AyarAttribute)?.Grup;
        return grup switch { "Araç Listesi" => "/Araclar", "Sunum" => "/Hesap/Giris", _ => "/" };
    }
}

// =============================== SAYFALAR ===============================

/// <summary>Sayfa bulma: adresle ("sss") ya da başlıkla ("Sıkça Sorulan Sorular"), esnek.</summary>
internal static class SayfaBulucu
{
    public static Sayfa? Bul(JsonObject p, string alan, IEnumerable<Sayfa> sayfalar)
    {
        var aranan = PanelIslemi.Yazi(p, alan);
        if (aranan == null) return null;
        var liste = sayfalar.ToList();
        var adres = PanelIslemi.AdresYap(aranan.Replace("/Sayfa/", "", StringComparison.OrdinalIgnoreCase));
        var bulunan = liste.FirstOrDefault(s => s.Adres == adres) ?? PanelIslemi.Esle(p, alan, liste, s => s.Baslik)
                      ?? (PanelIslemi.Sade(aranan) is "sss" or "sikca sorulan sorular" ? liste.FirstOrDefault(s => s.SoruCevapDuzeni) : null);
        if (bulunan != null) p[alan] = bulunan.Adres;
        return bulunan;
    }
}

/// <summary>Siteye yeni bir yazı sayfası ekler (Sayfalar tablosu).</summary>
public class SayfaEkle : PanelIslemi
{
    public override string Tur => "sayfa_ekle";
    public override string Baslik => "Sayfa ekle";
    public override string Ikon => "bi-file-earmark-text";
    public override string Aciklama => "Siteye YENİ bir yazı sayfası ekler. icerik: sayfanın metninin TAMAMI, en az birkaç paragraf, gerçekçi ve sitenin bilgilerine uygun; "
        + "boş satır = yeni paragraf, \"- \" ile başlayan satır = madde, \"## \" = ara başlık. adres boşsa başlıktan üretilir. "
        + "menude_goster: üst menüde görünsün mü. menu_adi: menüde görünecek kısa ad. menu_grubu: aynı grup adını taşıyan sayfalar menüde tek açılır menüde toplanır (örn. \"Kurumsal\"). "
        + "soru_cevap: true ise \"## Soru?\" satırları açılır kapanır soru olur, altındaki satırlar cevabıdır (SSS sayfaları için). Var olan sayfayı değiştirmek için sayfa_guncelle kullan.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["baslik"] = Sema("string"), ["icerik"] = Sema("string"), ["adres"] = Sema("string"), ["menude_goster"] = EvetHayir(false),
        ["menu_adi"] = Sema("string"), ["menu_grubu"] = Sema("string"), ["soru_cevap"] = EvetHayir(false), ["iletisim_kartlari"] = EvetHayir(false),
    }, ["baslik", "icerik"]);

    private static string AdresBul(JsonObject p) => AdresYap(Yazi(p, "adres") ?? Yazi(p, "baslik") ?? "");

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var adres = AdresBul(p);
        if (Yazi(p, "baslik") == null) hatalar.Add("Sayfa başlığı boş olamaz.");
        else if (Yazi(p, "baslik")!.Length > 100) hatalar.Add("Sayfa başlığı en fazla 100 karakter olabilir.");
        if ((Yazi(p, "icerik")?.Length ?? 0) < 80) hatalar.Add("Sayfa içeriği çok kısa; sayfanın metnini (birkaç paragraf) yazın.");
        if ((Yazi(p, "menu_adi")?.Length ?? 0) > 40) hatalar.Add("Menüdeki ad en fazla 40 karakter olabilir.");
        if (adres.Length is 0 or > 60) hatalar.Add("Sayfa adresi üretilemedi (en fazla 60 karakter).");
        else if (b.Sayfalar.Any(s => s.Adres == adres) || !b.YeniSayfalar.Add(adres)) hatalar.Add($"/Sayfa/{adres} adresinde bir sayfa zaten var. Var olan sayfayı değiştirmek için sayfa_guncelle kullanın.");
        return Task.FromResult($"\"{Yazi(p, "baslik")}\" → /Sayfa/{adres}{(Evet(p, "menude_goster", false) ? " · üst menüde" + (Yazi(p, "menu_grubu") is string g ? $" ({g} altında)" : "") : "")} · {(Yazi(p, "icerik")?.Length ?? 0)} karakter");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var sayfa = new Sayfa
        {
            Baslik = Yazi(p, "baslik")!, Adres = AdresBul(p), Icerik = Yazi(p, "icerik")!.Replace("\r", ""),
            MenudeGoster = Evet(p, "menude_goster", false), MenuAdi = Yazi(p, "menu_adi"), AltBilgideGoster = true, Aktif = true,
            Sira = await o.Vt.Sayfalar.CountAsync() + 1, MenuGrubu = Yazi(p, "menu_grubu"), SoruCevapDuzeni = Evet(p, "soru_cevap", false),
            IletisimKartlari = Evet(p, "iletisim_kartlari", false),
        };
        o.Vt.Sayfalar.Add(sayfa);
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", sayfa.Id));
    }

    public override Task GeriAlAsync(JsonObject geri, IslemOrtami o)
        => o.Vt.Sayfalar.Where(s => s.Id == geri["eklenenId"]!.GetValue<int>()).ExecuteDeleteAsync();

    public override string? Link(JsonObject p) => "/Sayfa/" + AdresBul(p);
}

/// <summary>Var olan bir sayfanın başlığını, metnini, menü ayarlarını değiştirir; metnin sonuna ekleme yapabilir (SSS'ye soru eklemek gibi).</summary>
public class SayfaGuncelle : PanelIslemi
{
    public override string Tur => "sayfa_guncelle";
    public override string Baslik => "Sayfayı güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "VAR OLAN bir sayfayı değiştirir. sayfa: SAYFALAR listesindeki adres ya da başlık. Sadece değişecek alanları yaz: "
        + "yeni_baslik, icerik (metnin TAMAMINI değiştirir), icerige_ekle (metnin SONUNA eklenir; örn. SSS'ye \"## Soru?\\nCevap\" eklemek için), "
        + "menude_goster, menu_adi, menu_grubu, soru_cevap, alt_bilgide_goster, iletisim_kartlari.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["sayfa"] = Sema("string"), ["yeni_baslik"] = Sema("string"), ["icerik"] = Sema("string"), ["icerige_ekle"] = Sema("string"),
        ["menude_goster"] = Sema("boolean"), ["menu_adi"] = Sema("string"), ["menu_grubu"] = Sema("string"), ["soru_cevap"] = Sema("boolean"),
        ["alt_bilgide_goster"] = Sema("boolean"), ["iletisim_kartlari"] = Sema("boolean"),
    }, ["sayfa"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var sayfa = SayfaBulucu.Bul(p, "sayfa", b.Sayfalar);
        if (sayfa == null) { hatalar.Add(YokHatasi(Yazi(p, "sayfa"), "sayfa", b.Sayfalar.Select(s => s.Adres))); return Task.FromResult(""); }
        var degisenler = new List<string>();
        if (Yazi(p, "yeni_baslik") is string baslik) { if (baslik.Length > 100) hatalar.Add("Başlık en fazla 100 karakter."); degisenler.Add($"başlık → \"{baslik}\""); }
        if (Yazi(p, "icerik") is string icerik) { if (icerik.Length < 40) hatalar.Add("Yeni metin çok kısa (metnin tamamını yazın ya da icerige_ekle kullanın)."); degisenler.Add($"metin baştan yazılacak ({icerik.Length} karakter)"); }
        if (Yazi(p, "icerige_ekle") is string ek) degisenler.Add($"sona eklenecek: {Tirnak(ek.Replace("\n", " ").Replace("##", "").Trim(), 90)}");
        if (EvetMi(p, "menude_goster") is bool menu) degisenler.Add(menu ? "üst menüde görünecek" : "üst menüden kalkacak");
        if (Yazi(p, "menu_adi") is string menuAdi) { if (menuAdi.Length > 40) hatalar.Add("Menüdeki ad en fazla 40 karakter."); degisenler.Add($"menüdeki adı → \"{menuAdi}\""); }
        if (p.ContainsKey("menu_grubu")) degisenler.Add(Yazi(p, "menu_grubu") is string grup ? $"menü grubu → \"{grup}\"" : "menü grubundan çıkacak");
        if (EvetMi(p, "soru_cevap") is bool sc) degisenler.Add(sc ? "soru-cevap düzeni açılacak" : "soru-cevap düzeni kapanacak");
        if (EvetMi(p, "alt_bilgide_goster") is bool alt) degisenler.Add(alt ? "alt bilgide görünecek" : "alt bilgiden kalkacak");
        if (EvetMi(p, "iletisim_kartlari") is bool ik) degisenler.Add(ik ? "iletişim kartları görünecek" : "iletişim kartları gizlenecek");
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış.");
        return Task.FromResult($"\"{sayfa.Baslik}\" (/Sayfa/{sayfa.Adres}): {string.Join(", ", degisenler)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var sayfa = await o.Vt.Sayfalar.FirstAsync(s => s.Adres == Yazi(p, "sayfa"));
        var geri = Geri(("id", sayfa.Id), ("eski", Anlik.Al(o.Vt, sayfa)));
        if (Yazi(p, "yeni_baslik") is string baslik) sayfa.Baslik = baslik;
        if (Yazi(p, "icerik") is string icerik) sayfa.Icerik = icerik.Replace("\r", "");
        if (Yazi(p, "icerige_ekle") is string ek) sayfa.Icerik = sayfa.Icerik.TrimEnd() + "\n\n" + ek.Replace("\r", "").Trim();
        if (EvetMi(p, "menude_goster") is bool menu) sayfa.MenudeGoster = menu;
        if (p.ContainsKey("menu_adi")) sayfa.MenuAdi = Yazi(p, "menu_adi");
        if (p.ContainsKey("menu_grubu")) sayfa.MenuGrubu = Yazi(p, "menu_grubu");
        if (EvetMi(p, "soru_cevap") is bool sc) sayfa.SoruCevapDuzeni = sc;
        if (EvetMi(p, "alt_bilgide_goster") is bool alt) sayfa.AltBilgideGoster = alt;
        if (EvetMi(p, "iletisim_kartlari") is bool ik) sayfa.IletisimKartlari = ik;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var sayfa = await o.Vt.Sayfalar.FindAsync(geri["id"]!.GetValue<int>());
        if (sayfa == null) return;
        Anlik.Yukle(o.Vt, sayfa, geri["eski"]!.AsObject());
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Sayfa/" + Yazi(p, "sayfa");
}

/// <summary>Bir sayfayı (Hakkımızda, KVKK...) yayına alır ya da kaldırır.</summary>
public class SayfaAcKapat : PanelIslemi
{
    public override string Tur => "sayfa_ac_kapat";
    public override string Baslik => "Sayfayı aç / kapat";
    public override string Ikon => "bi-eye";
    public override string Aciklama => "Var olan bir sayfayı yayına alır (acik: true) ya da yayından kaldırır (acik: false; silmez). sayfa: SAYFALAR listesindeki adres ya da başlık.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["sayfa"] = Sema("string"), ["acik"] = Sema("boolean") }, ["sayfa", "acik"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var sayfa = SayfaBulucu.Bul(p, "sayfa", b.Sayfalar);
        if (sayfa == null && b.YeniSayfalar.Contains(AdresYap(Yazi(p, "sayfa") ?? "")))
            hatalar.Add("Bu sayfa bu istekte ekleniyor ve zaten yayında olacak; bu kart gereksiz, işaretini kaldırın.");
        else if (sayfa == null) hatalar.Add(YokHatasi(Yazi(p, "sayfa"), "sayfa", b.Sayfalar.Select(s => s.Adres)));
        var acik = Evet(p, "acik", true);
        return Task.FromResult(sayfa != null && sayfa.Aktif == acik ? $"\"{sayfa.Baslik}\" zaten {(acik ? "yayında" : "kapalı")} (değişiklik yok)"
            : $"\"{sayfa?.Baslik ?? Yazi(p, "sayfa")}\" → {(acik ? "yayında" : "kapalı")}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var sayfa = await o.Vt.Sayfalar.FirstAsync(s => s.Adres == Yazi(p, "sayfa"));
        var geri = Geri(("id", sayfa.Id), ("eskiAktif", sayfa.Aktif));
        sayfa.Aktif = Evet(p, "acik", true);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var sayfa = await o.Vt.Sayfalar.FindAsync(geri["id"]!.GetValue<int>());
        if (sayfa != null) { sayfa.Aktif = geri["eskiAktif"]!.GetValue<bool>(); await o.Vt.SaveChangesAsync(); }
    }

    public override string? Link(JsonObject p) => "/Yonetim/Sayfalar";
}

/// <summary>Bir sayfayı tamamen siler (geri alınabilir).</summary>
public class SayfaSil : PanelIslemi
{
    public override string Tur => "sayfa_sil";
    public override string Baslik => "Sayfayı sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir sayfayı tamamen siler. sayfa: SAYFALAR listesindeki adres ya da başlık. Sadece kullanıcı açıkça \"sil\" derse kullan; \"kaldır / gizle\" için sayfa_ac_kapat.";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["sayfa"] = Sema("string") }, ["sayfa"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var sayfa = SayfaBulucu.Bul(p, "sayfa", b.Sayfalar);
        if (sayfa == null) { hatalar.Add(YokHatasi(Yazi(p, "sayfa"), "sayfa", b.Sayfalar.Select(s => s.Adres))); return Task.FromResult(""); }
        return Task.FromResult($"\"{sayfa.Baslik}\" (/Sayfa/{sayfa.Adres}) silinecek.");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var sayfa = await o.Vt.Sayfalar.FirstAsync(s => s.Adres == Yazi(p, "sayfa"));
        var geri = Geri(("kayit", Anlik.Al(o.Vt, sayfa)));
        o.Vt.Sayfalar.Remove(sayfa);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var sayfa = Anlik.Olustur<Sayfa>(o.Vt, geri["kayit"]!.AsObject());
        if (await o.Vt.Sayfalar.AnyAsync(s => s.Adres == sayfa.Adres)) throw new IsKuraliHatasi($"/Sayfa/{sayfa.Adres} adresinde artık başka bir sayfa var; geri alınamadı.");
        o.Vt.Sayfalar.Add(sayfa);
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Sayfalar";
}

// =============================== YARDIM PENCERESİ: HAZIR SORULAR ===============================

/// <summary>Yardım penceresinde basılan hazır sorulara yenisini ekler.</summary>
public class DestekSorusuEkle : PanelIslemi
{
    public override string Tur => "destek_sorusu_ekle";
    public override string Baslik => "Yardım penceresine soru ekle";
    public override string Ikon => "bi-question-circle";
    public override string Aciklama => "Sitedeki yardım penceresine (canlı destek balonu) basılabilen hazır soru-cevap ekler. grup: konu başlığı (YARDIM SORULARI'ndaki gruplardan biri ya da yeni), "
        + "soru (en fazla 160 karakter), cevap (en fazla 2000 karakter; \"• \" ile başlayan satır madde olur), anahtarlar: müşterinin yazabileceği eş anlamlı kelimeler (virgülle), "
        + "one_cikan: ilk ekranda görünsün, dugme_yazi + dugme_adres: cevabın altındaki düğme (site içi adres /Araclar gibi ya da tel:...).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["grup"] = Sema("string"), ["soru"] = Sema("string"), ["cevap"] = Sema("string"), ["anahtarlar"] = Sema("string"),
        ["one_cikan"] = EvetHayir(false), ["dugme_yazi"] = Sema("string"), ["dugme_adres"] = Sema("string"),
    }, ["grup", "soru", "cevap"]);

    public static void Denetle(JsonObject p, List<string> hatalar)
    {
        if ((Yazi(p, "grup")?.Length ?? 0) > 40) hatalar.Add("Konu başlığı en fazla 40 karakter.");
        if ((Yazi(p, "soru")?.Length ?? 0) > 160) hatalar.Add("Soru en fazla 160 karakter.");
        if ((Yazi(p, "cevap")?.Length ?? 0) > 2000) hatalar.Add("Cevap en fazla 2000 karakter.");
        if ((Yazi(p, "anahtarlar")?.Length ?? 0) > 300) hatalar.Add("Eş anlamlı kelimeler en fazla 300 karakter.");
        if ((Yazi(p, "dugme_yazi")?.Length ?? 0) > 40) hatalar.Add("Düğme yazısı en fazla 40 karakter.");
        if (Yazi(p, "dugme_adres") is string adres && !Regex.IsMatch(adres, @"^(/(?!/)\S*|tel:[\d+]+)$")) hatalar.Add("Düğme adresi site içi bir adres (/Araclar gibi) ya da tel: olmalı.");
    }

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        if (Yazi(p, "grup") == null || Yazi(p, "soru") == null || Yazi(p, "cevap") == null) hatalar.Add("Konu başlığı, soru ve cevap boş olamaz.");
        Denetle(p, hatalar);
        var sorular = await b.Vt.DestekSorulari.AsNoTracking().ToListAsync();
        if (AdIle(sorular, s => s.Soru, Yazi(p, "soru")) != null) hatalar.Add($"\"{Yazi(p, "soru")}\" sorusu zaten var; değiştirmek için destek_sorusu_guncelle kullanın.");
        var grup = Esle(p, "grup", sorular.Select(s => s.Grup).Distinct().ToList(), g => g) ?? Yazi(p, "grup");   // var olan konu başlığının yazılışı
        return $"[{grup}] \"{Yazi(p, "soru")}\" → {Tirnak(Yazi(p, "cevap"), 90)}{(Evet(p, "one_cikan", false) ? " · ilk ekranda" : "")}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var soru = new DestekSorusu
        {
            Grup = Yazi(p, "grup")!, Soru = Yazi(p, "soru")!, Cevap = Yazi(p, "cevap")!.Replace("\r", ""), Anahtarlar = Yazi(p, "anahtarlar"),
            OneCikan = Evet(p, "one_cikan", false), DugmeYazi = Yazi(p, "dugme_yazi"), DugmeAdres = Yazi(p, "dugme_adres"), Sira = 500, Aktif = true,
            Ikon = (await o.Vt.DestekSorulari.Where(s => s.Grup == Yazi(p, "grup")).Select(s => s.Ikon).FirstOrDefaultAsync()) ?? "bi-chat-dots",
        };
        o.Vt.DestekSorulari.Add(soru);
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", soru.Id));
    }

    public override Task GeriAlAsync(JsonObject geri, IslemOrtami o)
        => o.Vt.DestekSorulari.Where(s => s.Id == geri["eklenenId"]!.GetValue<int>()).ExecuteDeleteAsync();

    public override string? Link(JsonObject p) => "/Yonetim/DestekSorulari";
}

/// <summary>Yardım penceresindeki bir hazır sorunun sorusunu, cevabını ya da ayarlarını değiştirir.</summary>
public class DestekSorusuGuncelle : PanelIslemi
{
    public override string Tur => "destek_sorusu_guncelle";
    public override string Baslik => "Yardım sorusunu güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "Yardım penceresindeki VAR OLAN bir hazır soruyu değiştirir. soru: YARDIM SORULARI listesindeki soru. Sadece değişecek alanları yaz: "
        + "yeni_soru, cevap, grup, anahtarlar, one_cikan, aktif (false = gizle), dugme_yazi, dugme_adres.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["soru"] = Sema("string"), ["yeni_soru"] = Sema("string"), ["cevap"] = Sema("string"), ["grup"] = Sema("string"), ["anahtarlar"] = Sema("string"),
        ["one_cikan"] = Sema("boolean"), ["aktif"] = Sema("boolean"), ["dugme_yazi"] = Sema("string"), ["dugme_adres"] = Sema("string"),
    }, ["soru"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var sorular = await b.Vt.DestekSorulari.AsNoTracking().ToListAsync();
        var soru = Esle(p, "soru", sorular, s => s.Soru);
        if (soru == null) { hatalar.Add(YokHatasi(Yazi(p, "soru"), "yardım sorusu", sorular.Select(s => s.Soru))); return ""; }
        var kopya = (JsonObject)p.DeepClone();
        if (Yazi(kopya, "yeni_soru") is string ys) kopya["soru"] = ys; else kopya.Remove("soru");
        DestekSorusuEkle.Denetle(kopya, hatalar);
        var degisenler = new List<string>();
        if (Yazi(p, "yeni_soru") is string yeni) degisenler.Add($"soru → \"{yeni}\"");
        if (Yazi(p, "cevap") is string cevap) degisenler.Add($"cevap → {Tirnak(cevap, 90)}");
        if (Yazi(p, "grup") is string grup) degisenler.Add($"konu → \"{grup}\"");
        if (Yazi(p, "anahtarlar") is string an) degisenler.Add($"eş anlamlılar → \"{an}\"");
        if (EvetMi(p, "one_cikan") is bool oc) degisenler.Add(oc ? "ilk ekranda görünecek" : "ilk ekrandan kalkacak");
        if (EvetMi(p, "aktif") is bool ak) degisenler.Add(ak ? "yayına alınacak" : "gizlenecek");
        if (Yazi(p, "dugme_yazi") is string dy) degisenler.Add($"düğme → \"{dy}\"");
        if (Yazi(p, "dugme_adres") is string da) degisenler.Add($"düğme adresi → {da}");
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış.");
        return $"\"{soru.Soru}\": {string.Join(", ", degisenler)}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var soru = AdIle(await o.Vt.DestekSorulari.ToListAsync(), s => s.Soru, Yazi(p, "soru"))!;
        var geri = Geri(("id", soru.Id), ("eski", Anlik.Al(o.Vt, soru)));
        if (Yazi(p, "yeni_soru") is string yeni) soru.Soru = yeni;
        if (Yazi(p, "cevap") is string cevap) soru.Cevap = cevap.Replace("\r", "");
        if (Yazi(p, "grup") is string grup) soru.Grup = grup;
        if (p.ContainsKey("anahtarlar")) soru.Anahtarlar = Yazi(p, "anahtarlar");
        if (EvetMi(p, "one_cikan") is bool oc) soru.OneCikan = oc;
        if (EvetMi(p, "aktif") is bool ak) soru.Aktif = ak;
        if (p.ContainsKey("dugme_yazi")) soru.DugmeYazi = Yazi(p, "dugme_yazi");
        if (p.ContainsKey("dugme_adres")) soru.DugmeAdres = Yazi(p, "dugme_adres");
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var soru = await o.Vt.DestekSorulari.FindAsync(geri["id"]!.GetValue<int>());
        if (soru == null) return;
        Anlik.Yukle(o.Vt, soru, geri["eski"]!.AsObject());
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/DestekSorulari";
}

/// <summary>Yardım penceresindeki bir hazır soruyu siler.</summary>
public class DestekSorusuSil : PanelIslemi
{
    public override string Tur => "destek_sorusu_sil";
    public override string Baslik => "Yardım sorusunu sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Yardım penceresindeki bir hazır soruyu siler. soru: YARDIM SORULARI listesindeki soru.";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["soru"] = Sema("string") }, ["soru"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var sorular = await b.Vt.DestekSorulari.AsNoTracking().ToListAsync();
        var soru = Esle(p, "soru", sorular, s => s.Soru);
        if (soru == null) { hatalar.Add(YokHatasi(Yazi(p, "soru"), "yardım sorusu", sorular.Select(s => s.Soru))); return ""; }
        return $"[{soru.Grup}] \"{soru.Soru}\" silinecek.";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var soru = AdIle(await o.Vt.DestekSorulari.ToListAsync(), s => s.Soru, Yazi(p, "soru"))!;
        var geri = Geri(("kayit", Anlik.Al(o.Vt, soru)));
        o.Vt.DestekSorulari.Remove(soru);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.DestekSorulari.Add(Anlik.Olustur<DestekSorusu>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/DestekSorulari";
}

// =============================== CANLI DESTEK: HAZIR YANITLAR ===============================

/// <summary>Temsilcilerin canlı destekte tek tıkla gönderdiği hazır yanıtlara yenisini ekler.</summary>
public class HazirYanitEkle : PanelIslemi
{
    public override string Tur => "hazir_yanit_ekle";
    public override string Baslik => "Hazır yanıt ekle";
    public override string Ikon => "bi-chat-square-quote";
    public override string Aciklama => "Canlı destekte temsilcinin tek tıkla gönderdiği hazır yanıt ekler. grup (örn. Genel, Rezervasyon), baslik: kısa ad, metin: mesaj "
        + "({isim} = müşterinin adı, {temsilci} = temsilcinin adı, {telefon}, {eposta}, {marka} yazılabilir).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["grup"] = Sema("string"), ["baslik"] = Sema("string"), ["metin"] = Sema("string") }, ["baslik", "metin"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        if (Yazi(p, "baslik") is not { } baslik || Yazi(p, "metin") == null) { hatalar.Add("Kısa ad ve metin boş olamaz."); return ""; }
        if (baslik.Length > 60) hatalar.Add("Kısa ad en fazla 60 karakter.");
        if (Yazi(p, "metin")!.Length > 1500) hatalar.Add("Metin en fazla 1500 karakter.");
        if (AdIle(await b.Vt.HazirYanitlar.AsNoTracking().ToListAsync(), h => h.Baslik, baslik) != null) hatalar.Add($"\"{baslik}\" adında bir hazır yanıt zaten var.");
        return $"[{Yazi(p, "grup") ?? "Genel"}] \"{baslik}\": {Tirnak(Yazi(p, "metin"), 90)}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var yanit = new HazirYanit { Grup = Yazi(p, "grup") ?? "Genel", Baslik = Yazi(p, "baslik")!, Metin = Yazi(p, "metin")!, Sira = 50, Aktif = true };
        o.Vt.HazirYanitlar.Add(yanit);
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", yanit.Id));
    }

    public override Task GeriAlAsync(JsonObject geri, IslemOrtami o)
        => o.Vt.HazirYanitlar.Where(h => h.Id == geri["eklenenId"]!.GetValue<int>()).ExecuteDeleteAsync();

    public override string? Link(JsonObject p) => "/Yonetim/HazirYanitlar";
}

/// <summary>Bir hazır yanıtı siler.</summary>
public class HazirYanitSil : PanelIslemi
{
    public override string Tur => "hazir_yanit_sil";
    public override string Baslik => "Hazır yanıtı sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Canlı destekteki bir hazır yanıtı siler. baslik: HAZIR YANITLAR listesindeki kısa ad.";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["baslik"] = Sema("string") }, ["baslik"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var liste = await b.Vt.HazirYanitlar.AsNoTracking().ToListAsync();
        var yanit = Esle(p, "baslik", liste, h => h.Baslik);
        if (yanit == null) { hatalar.Add(YokHatasi(Yazi(p, "baslik"), "hazır yanıt", liste.Select(h => h.Baslik))); return ""; }
        return $"[{yanit.Grup}] \"{yanit.Baslik}\" silinecek.";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var yanit = AdIle(await o.Vt.HazirYanitlar.ToListAsync(), h => h.Baslik, Yazi(p, "baslik"))!;
        var geri = Geri(("kayit", Anlik.Al(o.Vt, yanit)));
        o.Vt.HazirYanitlar.Remove(yanit);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.HazirYanitlar.Add(Anlik.Olustur<HazirYanit>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/HazirYanitlar";
}
