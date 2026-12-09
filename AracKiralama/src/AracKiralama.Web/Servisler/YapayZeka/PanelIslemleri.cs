// ============================================================================
// PANEL İŞLEMLERİ: Yapay Zekâ Asistanı'nın yapabileceği değişikliklerin altyapısı.
// Yapay zekâ kod yazmaz; kullanıcının isteğini işlem listesine çevirir (JSON).
// Her işlem önce DOĞRULANIR (ekranda kart olarak gösterilir), sonra UYGULANIR ve
// eski değerler saklanır; böylece GERİ ALINABİLİR.
//
// İşlemlerin kendisi Islemler/ klasöründe, konularına göre ayrı dosyalarda:
//   IcerikIslemleri.cs     → yazılar, ayarlar, sayfalar, yardım penceresi soruları, hazır yanıtlar
//   KampanyaIslemleri.cs   → müşteri bilgileri ve kampanyalar
//   AracIslemleri.cs       → araçlar, araç özellikleri (filtreler), fiyatlar, bakım
//   TanimIslemleri.cs      → kategori, marka, şube, ek hizmet, yakıt / vites türü
//   RezervasyonIslemleri.cs→ rezervasyon onayla / reddet / iptal
//   KullaniciIslemleri.cs  → kara liste, yetki, hesap dondurma (Süper Admin'e asla dokunmaz)
//   SohbetIslemleri.cs     → cevap ver, veri sorgula, yapılamaz (hiçbir şey değiştirmez)
//
// ► Asistana yeni bir yetenek eklemek (örn. "şube sil"):
//   1) İlgili dosyaya PanelIslemi'nden türeyen yeni bir sınıf yazın (en benzer olanı kopyalayın):
//      Tur, Baslik, Aciklama (modele anlatılan), Parametreler (JSON şeması), Dogrula, Uygula, GeriAl
//   2) Aşağıdaki PanelIslemleri.Hepsi listesine ekleyin.
//   Yapay zekâya anlatım, JSON şeması ve ekrandaki kart kendiliğinden oluşur.
// ============================================================================
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AracKiralama.Modeller;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

/// <summary>Bir işlemin ekrandaki kartı: ne yapılacağı, hatalar, düzenlenebilir değerler.</summary>
public class IslemOnizleme
{
    public string Tur { get; set; } = "";
    public string Baslik { get; set; } = "";        // "Kampanya ekle"
    public string Ikon { get; set; } = "bi-gear";
    public string Ozet { get; set; } = "";          // "\"Öğretmen indirimi\": %15 · Meslek: Öğretmen"
    public List<string> Hatalar { get; set; } = new();
    public JsonObject Parametreler { get; set; } = new();
    public string? Link { get; set; }               // uygulandıktan sonra bakılacak sayfa
    public bool Uygulanabilir { get; set; } = true; // cevap_ver / yapilamaz uygulanmaz
    public bool OnizlemeVar { get; set; }           // yazı / ayar değişikliği canlı önizlemede görülebilir
    public bool Riskli { get; set; }                // silme, toplu fiyat, rezervasyon, kullanıcı: "hemen uygula" açıkken bile onay ister

    /// <summary>Kart ekranda işaretli mi gelsin? Hatalı ya da "değişiklik yok" diyen kartlar işaretsiz gelir.</summary>
    public bool Secili => Uygulanabilir && Hatalar.Count == 0 && !Ozet.Contains("değişiklik yok");
}

/// <summary>Uygulama ve geri alma sırasında işlemlerin kullandığı ortam.</summary>
public class IslemOrtami
{
    public required VeriTabani Vt { get; init; }
    public string? KullaniciId { get; init; }        // işlemi yapan (rezervasyonda "işlem yapan", kişi kendi hesabına dokunamaz)
    public DateTime Simdi { get; init; } = DateTime.Now;
}

/// <summary>
/// Doğrulama sırasında sitenin durumu + bu istekte eklenecek olanlar.
/// Örn. aynı istekte önce "Meslek" eklenip sonra kampanyada kullanılabilsin diye "planlananlar" tutulur.
/// </summary>
public class PlanBaglami
{
    public static readonly StringComparer Karsilastirici = StringComparer.Create(Bicim.Tr, ignoreCase: true);

    public required VeriTabani Vt { get; init; }
    public string? KullaniciId { get; init; }
    public List<Kategori> Kategoriler { get; init; } = new();
    public List<Marka> Markalar { get; init; } = new();
    public List<AracOzelligi> Ozellikler { get; init; } = new();
    public List<MusteriAlani> MusteriAlanlari { get; init; } = new();
    public List<Kampanya> Kampanyalar { get; init; } = new();
    public List<Sayfa> Sayfalar { get; init; } = new();
    public List<Arac> Araclar { get; init; } = new();     // pasifler dahil (Durum ile ayırın)
    public List<Sube> Subeler { get; init; } = new();
    public List<Ekstra> Ekstralar { get; init; } = new();
    public List<YakitTuru> Yakitlar { get; init; } = new();
    public List<VitesTuru> Vitesler { get; init; } = new();

    // Bu istekte eklenecekler (ad → türü ve seçenekleri)
    public Dictionary<string, (OzellikTuru Tur, List<string> Secenekler)> YeniMusteriAlanlari { get; } = new(Karsilastirici);
    public Dictionary<string, (OzellikTuru Tur, List<string> Secenekler)> YeniOzellikler { get; } = new(Karsilastirici);
    public HashSet<string> YeniKategoriler { get; } = new(Karsilastirici);
    public HashSet<string> YeniMarkalar { get; } = new(Karsilastirici);
    public HashSet<string> YeniSubeler { get; } = new(Karsilastirici);
    public HashSet<string> YeniKampanyalar { get; } = new(Karsilastirici);
    public HashSet<string> YeniSayfalar { get; } = new(Karsilastirici);
    public HashSet<string> YeniEkstralar { get; } = new(Karsilastirici);
    public HashSet<string> YeniPlakalar { get; } = new(StringComparer.OrdinalIgnoreCase);
    public Dictionary<string, string> YeniYazilar { get; } = new(Karsilastirici);   // yeni yazı → hangi anahtara yazıldı

    public static async Task<PlanBaglami> OlusturAsync(VeriTabani vt, string? kullaniciId = null) => new()
    {
        Vt = vt,
        KullaniciId = kullaniciId,
        Kategoriler = await vt.Kategoriler.AsNoTracking().ToListAsync(),
        Markalar = await vt.Markalar.AsNoTracking().ToListAsync(),
        Ozellikler = await vt.AracOzellikleri.AsNoTracking().ToListAsync(),
        MusteriAlanlari = await vt.MusteriAlanlari.AsNoTracking().ToListAsync(),
        Kampanyalar = await vt.Kampanyalar.AsNoTracking().ToListAsync(),
        Sayfalar = await vt.Sayfalar.AsNoTracking().ToListAsync(),
        Araclar = await vt.Araclar.Include(a => a.Kategori).Include(a => a.Marka).Include(a => a.Sube).AsNoTracking().ToListAsync(),
        Subeler = await vt.Subeler.AsNoTracking().ToListAsync(),
        Ekstralar = await vt.Ekstralar.AsNoTracking().ToListAsync(),
        Yakitlar = await vt.YakitTurleri.AsNoTracking().ToListAsync(),
        Vitesler = await vt.VitesTurleri.AsNoTracking().ToListAsync(),
    };

    /// <summary>Müşteri bilgisinin türü ve seçenekleri (var olan ya da bu istekte eklenecek).</summary>
    public (OzellikTuru Tur, IEnumerable<string> Secenekler)? MusteriAlani(string ad)
    {
        var alan = PanelIslemi.AdIle(MusteriAlanlari, a => a.Ad, ad);
        if (alan != null) return (alan.Tur, alan.SecenekListesi.Concat(YeniMusteriAlanlari.GetValueOrDefault(ad).Secenekler ?? new()));
        return YeniMusteriAlanlari.TryGetValue(ad, out var yeni) ? (yeni.Tur, yeni.Secenekler) : null;
    }

    /// <summary>Araç özelliğinin türü ve seçenekleri (var olan ya da bu istekte eklenecek).</summary>
    public (OzellikTuru Tur, IEnumerable<string> Secenekler)? Ozellik(string ad)
    {
        var oz = PanelIslemi.AdIle(Ozellikler, o => o.Ad, ad);
        if (oz != null) return (oz.Tur, oz.SecenekListesi);
        return YeniOzellikler.TryGetValue(ad, out var yeni) ? (yeni.Tur, yeni.Secenekler) : null;
    }

    public bool KategoriVar(string ad) => PanelIslemi.AdIle(Kategoriler, k => k.Ad, ad) != null || YeniKategoriler.Contains(ad);
    public bool MarkaVar(string ad) => PanelIslemi.AdIle(Markalar, m => m.Ad, ad) != null || YeniMarkalar.Contains(ad);
    public bool SubeVar(string ad) => PanelIslemi.AdIle(Subeler, s => s.Ad, ad) != null || YeniSubeler.Contains(ad);

    /// <summary>Kategori / marka / model / şube koşuluna uyan, sitede görünen (pasif olmayan) araçlar.</summary>
    public List<Arac> Uyanlar(string? kategori, string? marka, string? modelIceren, string? sube = null) => Araclar
        .Where(a => a.Durum != AracDurumu.Pasif)
        .Where(a => kategori == null || Karsilastirici.Equals(a.Kategori?.Ad, kategori))
        .Where(a => marka == null || Karsilastirici.Equals(a.Marka?.Ad, marka))
        .Where(a => modelIceren == null || PanelIslemi.Sade(a.TamAd + " " + a.Yil).Contains(PanelIslemi.Sade(modelIceren)))
        .Where(a => sube == null || Karsilastirici.Equals(a.Sube?.Ad, sube))
        .ToList();

    // ---------------- Kullanıcılar (gerekince bir kez yüklenir) ----------------
    private List<(Kullanici Kullanici, string Rol)>? _kullanicilar;

    /// <summary>Süper Admin OLMAYAN bütün kullanıcılar ve en yüksek rolleri. Süper Admin'ler asistan için hiç yoktur.</summary>
    public async Task<List<(Kullanici Kullanici, string Rol)>> KullanicilarAsync()
    {
        if (_kullanicilar != null) return _kullanicilar;
        var roller = await KullaniciRolleri.RollerAsync(Vt);
        _kullanicilar = (await Vt.Users.AsNoTracking().ToListAsync())
            .Select(k => (k, roller.GetValueOrDefault(k.Id, Roller.Musteri)))
            .Where(x => x.Item2 != Roller.SuperAdmin).ToList();
        return _kullanicilar;
    }

    /// <summary>E-posta ya da ad soyadla kişiyi bulur. Birden fazla kişi uyarsa hata yazar.</summary>
    public async Task<(Kullanici Kullanici, string Rol)?> KisiBulAsync(string? kisi, List<string> hatalar)
    {
        if (string.IsNullOrWhiteSpace(kisi)) { hatalar.Add("Kişinin e-postası ya da adı soyadı yazılmamış."); return null; }
        var liste = await KullanicilarAsync();
        var aranan = kisi.Trim();
        var eposta = liste.Where(x => string.Equals(x.Kullanici.Email, aranan, StringComparison.OrdinalIgnoreCase)).ToList();
        var uyanlar = eposta.Count > 0 ? eposta
            : liste.Where(x => PanelIslemi.Sade(x.Kullanici.TamAd) == PanelIslemi.Sade(aranan)).ToList();
        if (uyanlar.Count == 0 && PanelIslemi.Sade(aranan).Length >= 3)
            uyanlar = liste.Where(x => PanelIslemi.Sade(x.Kullanici.TamAd + " " + x.Kullanici.Email).Contains(PanelIslemi.Sade(aranan))).ToList();
        if (uyanlar.Count == 0) { hatalar.Add($"\"{kisi}\" adında ya da e-postasında bir kullanıcı bulunamadı."); return null; }
        if (uyanlar.Count > 1)
        {
            hatalar.Add($"\"{kisi}\" birden fazla kişiye uyuyor: {string.Join(", ", uyanlar.Take(5).Select(x => $"{x.Kullanici.TamAd} ({x.Kullanici.Email})"))}. E-postasını yazın.");
            return null;
        }
        if (uyanlar[0].Kullanici.Id == KullaniciId) { hatalar.Add("Kendi hesabınızda bu işlem yapılamaz."); return null; }
        return uyanlar[0];
    }

    // ---------------- Rezervasyonlar ----------------
    /// <summary>"RZ-2026-0042", "rz-2026-42" ya da "42" → rezervasyon (araç ve müşteriyle).</summary>
    public async Task<Rezervasyon?> RezervasyonBulAsync(string? kod, List<string> hatalar)
    {
        if (string.IsNullOrWhiteSpace(kod)) { hatalar.Add("Rezervasyon kodu yazılmamış (örn. RZ-2026-0042)."); return null; }
        var temiz = kod.Trim().ToUpperInvariant();
        var sorgu = Vt.Rezervasyonlar.Include(r => r.Arac).ThenInclude(a => a!.Marka).Include(r => r.Musteri).AsNoTracking();
        var r = await sorgu.FirstOrDefaultAsync(x => x.Kod.ToUpper() == temiz);
        // "rz-2026-42" ya da sadece "42": sayısı aynı olan kodlar (en yenisi)
        var sayi = Regex.Match(temiz, @"(\d+)\s*$");
        if (r == null && sayi.Success && int.TryParse(sayi.Groups[1].Value, out var no))
        {
            var yil = Regex.Match(temiz, @"(20\d\d)\D+\d+\s*$") is { Success: true } y ? y.Groups[1].Value : null;
            var aday = (await sorgu.Where(x => x.Kod.EndsWith("-" + no.ToString("D4"))).ToListAsync())
                .Where(x => yil == null || x.Kod.Contains("-" + yil + "-")).OrderByDescending(x => x.Kod).ToList();
            r = aday.FirstOrDefault();
        }
        if (r == null) hatalar.Add($"\"{kod}\" kodlu bir rezervasyon yok.");
        return r;
    }
}

/// <summary>
/// Bir kaydın fotoğrafı: bütün sütunları JSON'a yazar, geri alırken aynen geri yükler.
/// Silinen bir kaydı (aynı numarasıyla) geri eklemek ya da güncellenen bir kaydı eski haline döndürmek için.
/// Sütunlar Entity Framework'ün tablo bilgisinden okunur; modele yeni alan eklense de kendiliğinden çalışır.
/// </summary>
public static class Anlik
{
    public static JsonObject Al(VeriTabani vt, object kayit)
    {
        var json = new JsonObject();
        foreach (var sutun in vt.Entry(kayit).Properties)
            json[sutun.Metadata.Name] = System.Text.Json.JsonSerializer.SerializeToNode(sutun.CurrentValue, sutun.Metadata.ClrType);
        return json;
    }

    /// <summary>Fotoğraftaki değerleri kayda yazar (anahtar sütun hariç).</summary>
    public static void Yukle(VeriTabani vt, object kayit, JsonObject json)
    {
        foreach (var sutun in vt.Entry(kayit).Properties)
        {
            if (sutun.Metadata.IsPrimaryKey() || !json.TryGetPropertyValue(sutun.Metadata.Name, out var deger)) continue;
            sutun.CurrentValue = deger == null ? null : System.Text.Json.JsonSerializer.Deserialize(deger, sutun.Metadata.ClrType);
        }
    }

    /// <summary>Fotoğraftan yeni bir kayıt oluşturur (anahtar dahil: silinen kayıt aynı numarasıyla geri gelir).</summary>
    public static T Olustur<T>(VeriTabani vt, JsonObject json) where T : class, new()
    {
        var kayit = new T();
        foreach (var sutun in vt.Entry(kayit).Properties)
            if (json.TryGetPropertyValue(sutun.Metadata.Name, out var deger))
                sutun.CurrentValue = deger == null ? null : System.Text.Json.JsonSerializer.Deserialize(deger, sutun.Metadata.ClrType);
        return kayit;
    }
}

/// <summary>Kullanıcıların en yüksek rolü (Süper Admin &gt; Admin &gt; Personel &gt; Müşteri).</summary>
public static class KullaniciRolleri
{
    public static readonly string[] Sira = [Roller.SuperAdmin, Roller.Admin, Roller.Personel, Roller.Musteri];

    public static async Task<Dictionary<string, string>> RollerAsync(VeriTabani vt)
    {
        var satirlar = await (from ur in vt.UserRoles join r in vt.Roles on ur.RoleId equals r.Id select new { ur.UserId, r.Name }).ToListAsync();
        return satirlar.GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => Sira.FirstOrDefault(s => g.Any(x => x.Name == s)) ?? Roller.Musteri);
    }
}

/// <summary>Bütün işlemlerin atası. Yeni işlem = bu sınıftan türeyen yeni bir sınıf.</summary>
public abstract class PanelIslemi
{
    public abstract string Tur { get; }            // modelin yazdığı ad: "kampanya_ekle"
    public abstract string Baslik { get; }         // kartın başlığı: "Kampanya ekle"
    public virtual string Ikon => "bi-gear";
    public abstract string Aciklama { get; }       // modele anlatılan: ne işe yarar, ne zaman kullanılır
    public virtual bool Uygulanabilir => true;

    /// <summary>
    /// Riskli işlem mi? (silme, toplu fiyat, rezervasyon, kullanıcı hesabı). Riskliyse "hemen uygula"
    /// açık olsa bile kendiliğinden uygulanmaz, kullanıcı karta bakıp "Uygula"ya basar.
    /// </summary>
    public virtual bool Riskli(JsonObject p, PlanBaglami b) => false;

    /// <summary>Parametrelerin JSON şeması (özellik adı → şema) ve zorunlu olanlar.</summary>
    public abstract (JsonObject Ozellikler, string[] Zorunlular) Parametreler();

    /// <summary>
    /// Kontrol eder; sorun varsa hatalar listesine yazar. Kartta görünecek özeti döndürür.
    /// Adları düzeltebilir (örn. "luks" → "Lüks"): düzeltilmiş parametreler kartta görünür ve öyle uygulanır.
    /// </summary>
    public abstract Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar);

    /// <summary>Değişikliği yapar (SaveChanges dahil). Geri almak için gereken bilgiyi döndürür.</summary>
    public abstract Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o);

    /// <summary>UygulaAsync'in döndürdüğü bilgiyle değişikliği tersine çevirir.</summary>
    public abstract Task GeriAlAsync(JsonObject geri, IslemOrtami o);

    /// <summary>Uygulandıktan sonra kullanıcının bakacağı sayfa.</summary>
    public virtual string? Link(JsonObject p) => null;

    public virtual bool OnizlemeVar => false;

    // ---------------- Yardımcılar (alt sınıflar kullanır) ----------------

    /// <summary>
    /// Karşılaştırma için sade yazı: küçük harf, Türkçe harfler İngilizce karşılığıyla, fazla boşluk yok.
    /// "Lüks" → "luks", "Orta  Sınıf" → "orta sinif". Model "Luks" ya da "lüks" yazsa da bulunsun diye.
    /// </summary>
    public static string Sade(string? metin)
    {
        if (string.IsNullOrWhiteSpace(metin)) return "";
        var kucuk = metin.Trim().ToLower(Bicim.Tr);
        var sb = new StringBuilder(kucuk.Length);
        foreach (var c in kucuk)
            sb.Append(c switch { 'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u', 'â' => 'a', 'î' => 'i', 'û' => 'u', '’' or '\'' => ' ', _ => c });
        return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    /// <summary>Listede adı birebir (Türkçe büyük-küçük harf ve şapka/nokta farkı gözetmeden) eşleşen kayıt.</summary>
    public static T? AdIle<T>(IEnumerable<T> liste, Func<T, string> ad, string? aranan) where T : class
    {
        if (string.IsNullOrWhiteSpace(aranan)) return null;
        var hepsi = liste as IList<T> ?? liste.ToList();
        var tam = hepsi.FirstOrDefault(x => PlanBaglami.Karsilastirici.Equals(ad(x).Trim(), aranan.Trim()));
        if (tam != null) return tam;
        var sade = Sade(aranan);
        var sadeler = hepsi.Where(x => Sade(ad(x)) == sade).ToList();
        return sadeler.Count == 1 ? sadeler[0] : null;
    }

    /// <summary>
    /// Var olan bir kaydı esnek arar: önce birebir, sonra baştan eşleşen, sonra içinde geçen (tek sonuç varsa).
    /// "Ekonomi" → "Ekonomik", "Ankara" → "Ankara Esenboğa". Bulursa parametredeki adı kayıttaki yazılışla değiştirir.
    /// </summary>
    public static T? Esle<T>(JsonObject p, string alan, IEnumerable<T> liste, Func<T, string> ad) where T : class
    {
        var aranan = Yazi(p, alan);
        if (aranan == null) return null;
        var hepsi = liste as IList<T> ?? liste.ToList();
        var bulunan = AdIle(hepsi, ad, aranan);
        var sade = Sade(aranan);
        if (bulunan == null && sade.Length >= 3)
        {
            var bastan = hepsi.Where(x => Sade(ad(x)).StartsWith(sade) || sade.StartsWith(Sade(ad(x)) + " ")).ToList();
            if (bastan.Count == 1) bulunan = bastan[0];
            else if (bastan.Count == 0)
            {
                var icinde = hepsi.Where(x => Sade(ad(x)).Contains(sade)).ToList();
                if (icinde.Count == 1) bulunan = icinde[0];
            }
        }
        if (bulunan != null) p[alan] = ad(bulunan);
        return bulunan;
    }

    /// <summary>Parametredeki yazı (boşsa null). Sayı ya da evet/hayır gelse de yazıya çevrilir.</summary>
    public static string? Yazi(JsonObject p, string ad)
    {
        var deger = p[ad];
        if (deger == null) return null;
        var yazi = deger is JsonValue v && v.TryGetValue<string>(out var s) ? s : deger.ToJsonString().Trim('"');
        return string.IsNullOrWhiteSpace(yazi) || yazi == "null" ? null : yazi.Trim();
    }

    /// <summary>Parametredeki sayı ("15", "15,5", "1.250", "%15" ya da 15 gelebilir).</summary>
    public static decimal? Sayi(JsonObject p, string ad)
    {
        var yazi = Yazi(p, ad)?.Replace("%", "").Replace("₺", "").Replace("TL", "", StringComparison.OrdinalIgnoreCase).Replace(" ", "");
        if (yazi == null) return null;
        // Türkçe yazım: "1.250,5" → 1250.5 ; "1.250" → 1250 ; "15,5" → 15.5
        if (yazi.Contains(',')) yazi = yazi.Replace(".", "").Replace(',', '.');
        else if (Regex.IsMatch(yazi, @"^-?\d{1,3}(\.\d{3})+$")) yazi = yazi.Replace(".", "");
        return decimal.TryParse(yazi, NumberStyles.Number, CultureInfo.InvariantCulture, out var sayi) ? sayi : null;
    }

    public static bool Evet(JsonObject p, string ad, bool varsayilan)
        => Yazi(p, ad)?.ToLower(Bicim.Tr) switch { "true" or "evet" or "1" or "var" or "açık" => true, "false" or "hayır" or "hayir" or "0" or "yok" or "kapalı" => false, _ => varsayilan };

    /// <summary>Evet/hayır parametresi yazılmış mı? (yazılmadıysa null → değiştirme)</summary>
    public static bool? EvetMi(JsonObject p, string ad) => p[ad] == null || Yazi(p, ad) == null ? null : Evet(p, ad, false);

    /// <summary>Parametredeki liste (JSON dizisi ya da satır / virgül ile ayrılmış yazı).</summary>
    public static List<string> Liste(JsonObject p, string ad)
    {
        IEnumerable<string> parcalar = p[ad] is JsonArray dizi
            ? dizi.Select(x => x?.ToString() ?? "")
            : (Yazi(p, ad) ?? "").Split(['\n', ',', '|'], StringSplitOptions.RemoveEmptyEntries);
        return parcalar.Select(s => s.Trim().Replace("|", "/")).Where(s => s.Length > 0).Distinct(PlanBaglami.Karsilastirici).ToList();
    }

    /// <summary>Tarih ("2026-12-25", "25.12.2026", "2026-12-25T10:00") → DateTime; okunamazsa null.</summary>
    public static DateTime? Tarih(JsonObject p, string ad)
    {
        var yazi = Yazi(p, ad);
        if (yazi == null) return null;
        string[] bicimler = ["yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm", "dd.MM.yyyy", "dd.MM.yyyy HH:mm", "d.M.yyyy", "dd/MM/yyyy"];
        return DateTime.TryParseExact(yazi, bicimler, CultureInfo.InvariantCulture, DateTimeStyles.None, out var t) ? t
             : DateTime.TryParse(yazi, Bicim.Tr, DateTimeStyles.None, out t) ? t : null;
    }

    /// <summary>
    /// Yazı, sayı ya da evet/hayır olabilen değer (ayar değeri, özellik değeri). Model "24" yerine 24, "true" yerine true
    /// yazmak isteyebilir; ikisi de kabul edilir (Yazi() ikisini de yazıya çevirir). Sadece yazı zorunlu olunca model
    /// tırnağı açıp içinde takılabiliyordu.
    /// </summary>
    public static JsonObject Deger() => new() { ["type"] = new JsonArray("string", "number", "boolean"), ["maxLength"] = 300 };

    public static JsonObject Sema(string tur, string? aciklama = null, JsonArray? secenekler = null)
    {
        var sema = new JsonObject { ["type"] = tur };
        if (aciklama != null) sema["description"] = aciklama;
        if (secenekler != null) sema["enum"] = secenekler;
        return sema;
    }

    /// <summary>Seçenekli yazı parametresi: model sadece listedekilerden birini yazabilir.</summary>
    public static JsonObject Secim(params string[] secenekler) => Sema("string", null, new JsonArray(secenekler.Select(s => (JsonNode)s).ToArray()));

    /// <summary>
    /// Evet/hayır parametresi ve varsayılanı. Model bu parametreyi yazmasa da kartta varsayılanıyla görünür,
    /// kullanıcı tek tıkla değiştirebilir (örn. "üst menüde göster").
    /// </summary>
    public static JsonObject EvetHayir(bool varsayilan) => new() { ["type"] = "boolean", ["default"] = varsayilan };

    public static JsonObject YaziListesi(int enCok = 30) => new() { ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" }, ["maxItems"] = enCok };

    protected static OzellikTuru TurCevir(string? tur) => tur?.ToLowerInvariant() switch
    {
        "evet_hayir" => OzellikTuru.EvetHayir,
        "sayi" => OzellikTuru.Sayi,
        "yazi" => OzellikTuru.Yazi,
        _ => OzellikTuru.Secim,
    };
    protected static readonly string[] TurSecenekleri = ["secim", "evet_hayir", "sayi", "yazi"];

    /// <summary>"Sağlık Çalışanları" → "saglik-calisanlari" (sayfa adresi için).</summary>
    public static string AdresYap(string metin) => Regex.Replace(Sade(metin), "[^a-z0-9]+", "-").Trim('-');

    protected static string Tirnak(string? metin, int uzunluk = 60)
        => metin == null ? "(varsayılan)" : "\"" + (metin.Length > uzunluk ? metin[..uzunluk] + "…" : metin) + "\"";

    protected static JsonObject Geri(params (string Ad, JsonNode? Deger)[] alanlar)
    {
        var json = new JsonObject();
        foreach (var (ad, deger) in alanlar) json[ad] = deger;
        return json;
    }

    /// <summary>Geri alma bilgisindeki sayı / evet-hayır / tarih (yoksa null).</summary>
    protected static int? GeriSayi(JsonObject g, string ad) => g[ad] is JsonValue v && v.TryGetValue<int>(out var s) ? s : null;
    protected static decimal GeriOndalik(JsonObject g, string ad) => g[ad]!.GetValue<decimal>();
    protected static bool GeriEvet(JsonObject g, string ad) => g[ad]!.GetValue<bool>();
    protected static DateTime? GeriTarih(JsonObject g, string ad) => Yazi(g, ad) is string t ? DateTime.Parse(t, CultureInfo.InvariantCulture) : null;
    protected static string? TarihYaz(DateTime? t) => t?.ToString("s", CultureInfo.InvariantCulture);

    /// <summary>Kayıt bulunamadığında söylenecek: "\"SUVv\" diye bir kategori yok (var olanlar: Ekonomi, SUV...)".</summary>
    protected static string YokHatasi(string? ad, string ne, IEnumerable<string> varOlanlar)
    {
        var liste = varOlanlar.Take(15).ToList();
        return $"\"{ad}\" diye bir {ne} yok{(liste.Count > 0 ? " (var olanlar: " + string.Join(", ", liste) + ")" : "")}.";
    }
}

// ============================================================================
//                     İŞLEM LİSTESİ, DOĞRULAMA, UYGULAMA, GERİ ALMA
// ============================================================================
public class PanelIslemleri
{
    /// <summary>Asistanın yapabildiği her şey. Yeni işlem = bu listeye bir satır. Sıra = modele anlatılma sırası.</summary>
    public static readonly PanelIslemi[] Hepsi =
    [
        // Sohbet (hiçbir şey değiştirmez)
        new CevapVer(), new VeriSorgula(), new Yapilamaz(),
        // Site içeriği ve ayarlar
        new MetinDegistir(), new AnaBaslikDegistir(), new AyarDegistir(),
        new SayfaEkle(), new SayfaGuncelle(), new SayfaAcKapat(), new SayfaSil(),
        new DestekSorusuEkle(), new DestekSorusuGuncelle(), new DestekSorusuSil(), new HazirYanitEkle(), new HazirYanitSil(),
        // Kampanyalar ve müşteri bilgileri
        new MusteriBilgisiEkle(), new MusteriBilgisiGuncelle(), new MusteriBilgisiSil(),
        new KampanyaEkle(), new KampanyaGuncelle(), new KampanyaKapat(), new KampanyaSil(),
        // Araçlar
        new AracEkle(), new AracGuncelle(), new AracSil(), new AracFiyatiDegistir(),
        new AracOzelligiEkle(), new AracOzelligiGuncelle(), new AracOzelligiSil(), new AracOzellikDegeriVer(),
        new BakimEkle(), new BakimTamamla(),
        // Tanımlar
        new KategoriEkle(), new KategoriGuncelle(), new KategoriSil(),
        new MarkaEkle(), new MarkaGuncelle(), new MarkaSil(),
        new SubeEkle(), new SubeGuncelle(), new SubeSil(),
        new EkstraEkle(), new EkstraGuncelle(), new EkstraSil(),
        new SecenekEkle(),
        // Rezervasyonlar
        new RezervasyonOnayla(), new RezervasyonReddet(), new RezervasyonIptal(),
        // Kullanıcılar
        new KaraListe(), new YetkiDegistir(), new HesapDondur(),
    ];

    public static PanelIslemi? Bul(string? tur) => Hepsi.FirstOrDefault(i => i.Tur == tur);

    /// <summary>Uzunluk sınırı konmayan, uzun olabilen metin alanları.</summary>
    private static readonly HashSet<string> UzunAlanlar = ["icerik", "icerige_ekle", "cevap", "metin", "sebep", "yeni_metin"];

    private readonly VeriTabani _vt;
    private readonly IcerikServisi _icerik;
    private readonly DestekSorulari? _destekSorulari;

    public PanelIslemleri(VeriTabani vt, IcerikServisi icerik, DestekSorulari? destekSorulari = null)
    {
        _vt = vt;
        _icerik = icerik;
        _destekSorulari = destekSorulari;
    }

    /// <summary>
    /// Modelin cevabının uyması gereken JSON şeması:
    /// { "dusunce": "...", "anladigim": "...", "islemler": [ { "tur": "kampanya_ekle", ...parametreler }, ... ] }
    /// Her işlem türü için ayrı bir şema vardır (anyOf); motor şemaya uymayan bir şey yazamaz.
    /// "dusunce" modelin önce kısaca plan yapması içindir (küçük modellerde doğruluğu artırır, ekranda gösterilmez).
    /// </summary>
    public static JsonObject Sema(bool dusunce = true)
    {
        var turler = new JsonArray();
        foreach (var islem in Hepsi)
        {
            var (ozellikler, zorunlular) = islem.Parametreler();
            var hepsi = new JsonObject { ["tur"] = new JsonObject { ["const"] = islem.Tur } };
            foreach (var (ad, sema) in ozellikler)
            {
                var kopya = sema!.DeepClone().AsObject();
                // Yazı alanlarına uzunluk sınırı: model bir yazının içinde takılıp kalırsa ("]}]}]}…") dakikalarca yazmasın.
                // Uzun metin alanları (sayfa içeriği, cevaplar) hariç.
                if (kopya["type"]?.ToString() == "string" && kopya["enum"] == null && kopya["maxLength"] == null && !UzunAlanlar.Contains(ad))
                    kopya["maxLength"] = 1500;
                hepsi[ad] = kopya;
            }
            turler.Add(new JsonObject
            {
                ["type"] = "object",
                ["properties"] = hepsi,
                ["required"] = new JsonArray(zorunlular.Prepend("tur").Select(z => (JsonNode)z).ToArray()),
                ["additionalProperties"] = false,
            });
        }
        var alanlar = new JsonObject
        {
            ["dusunce"] = new JsonObject { ["type"] = "string", ["maxLength"] = 700 },
            ["anladigim"] = new JsonObject { ["type"] = "string", ["maxLength"] = 1200 },
            ["islemler"] = new JsonObject { ["type"] = "array", ["items"] = new JsonObject { ["anyOf"] = turler }, ["minItems"] = 1, ["maxItems"] = 30 },
        };
        if (!dusunce) alanlar.Remove("dusunce");   // işlemciyle çalışırken: daha kısa cevap
        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = alanlar,
            ["required"] = dusunce ? new JsonArray("dusunce", "anladigim", "islemler") : new JsonArray("anladigim", "islemler"),
            ["additionalProperties"] = false,
        };
    }

    /// <summary>İşlemleri sırayla kontrol eder ve ekrandaki kartları hazırlar (hiçbir şey değiştirmez).</summary>
    public async Task<List<IslemOnizleme>> DogrulaAsync(JsonArray islemler, string? kullaniciId = null)
    {
        var baglam = await PlanBaglami.OlusturAsync(_vt, kullaniciId);
        var kartlar = new List<IslemOnizleme>();
        foreach (var dugum in islemler)
        {
            if (dugum is not JsonObject ham) continue;
            var p = (JsonObject)ham.DeepClone();   // doğrulama adları düzeltebilir (örn. "luks" → "Lüks"); kart düzeltilmiş hali gösterir
            var tur = p["tur"]?.ToString();
            var islem = Bul(tur);
            var kart = new IslemOnizleme { Tur = tur ?? "?" };
            if (islem == null)
            {
                kart.Baslik = "Bilinmeyen işlem";
                kart.Hatalar.Add($"\"{tur}\" diye bir işlem yok.");
            }
            else
            {
                kart.Baslik = islem.Baslik;
                kart.Ikon = islem.Ikon;
                kart.Uygulanabilir = islem.Uygulanabilir;
                kart.OnizlemeVar = islem.OnizlemeVar;
                try
                {
                    kart.Ozet = await islem.DogrulaAsync(p, baglam, kart.Hatalar);
                    kart.Riskli = islem.Uygulanabilir && islem.Riskli(p, baglam);
                }
                catch (Exception hata) when (hata is not OperationCanceledException)
                {
                    // Beklenmeyen bir durum kartı bozsun, isteğin tamamını bozmasın
                    kart.Hatalar.Add("Bu işlem kontrol edilirken bir sorun çıktı: " + hata.Message);
                }
                kart.Link = islem.Link(p);
                // Modelin yazmadığı, varsayılanı olan parametreler de kartta görünsün (düzenlenebilsin)
                foreach (var (ad, sema) in islem.Parametreler().Ozellikler)
                    if (!p.ContainsKey(ad) && sema?["default"] is JsonNode varsayilan) p[ad] = varsayilan.DeepClone();
            }
            p.Remove("tur");
            kart.Parametreler = p;
            kartlar.Add(kart);
        }
        return kartlar;
    }

    /// <summary>
    /// İşlemleri sırayla uygular ve geçmişe kaydeder. Hepsi tek "transaction" içindedir:
    /// biri hata verirse hiçbiri kaydedilmez. Uygulamadan önce yeniden doğrulanır.
    /// </summary>
    public async Task<YapayZekaKaydi> UygulaAsync(JsonArray islemler, string istek, string? anladigim, string kullaniciAdi, string? modelAdi, double sure,
        string? kullaniciId = null)
    {
        var kartlar = await DogrulaAsync(islemler, kullaniciId);
        var hatalilar = kartlar.Where(k => k.Uygulanabilir && k.Hatalar.Count > 0).ToList();
        if (hatalilar.Count > 0) throw new IsKuraliHatasi("Önce hataları düzeltin: " + string.Join(" ", hatalilar.SelectMany(k => k.Hatalar)));

        // Doğrulamanın düzelttiği adlarla (örn. "luks" → "Lüks") uygulanır
        var uygulanacaklar = kartlar.Where(k => k.Uygulanabilir && Bul(k.Tur) != null).ToList();
        if (uygulanacaklar.Count == 0) throw new IsKuraliHatasi("Uygulanacak bir değişiklik yok.");

        var ortam = new IslemOrtami { Vt = _vt, KullaniciId = kullaniciId };
        var geriAlmalar = new JsonArray();
        var uygulananlar = new JsonArray();
        await using (var islem = await _vt.Database.BeginTransactionAsync())
        {
            foreach (var kart in uygulanacaklar)
            {
                var p = (JsonObject)kart.Parametreler.DeepClone();
                p["tur"] = kart.Tur;
                var geri = await Bul(kart.Tur)!.UygulaAsync(p, ortam);
                geriAlmalar.Add(new JsonObject { ["tur"] = kart.Tur, ["geri"] = geri });
                uygulananlar.Add(p);
            }
            var kayit = new YapayZekaKaydi
            {
                Tur = "Panel", Istek = Kisalt(istek, 2000), Anladigim = anladigim == null ? null : Kisalt(anladigim, 2000), KullaniciAdi = kullaniciAdi,
                Ozet = string.Join("\n", uygulanacaklar.Select(k => $"{k.Baslik}: {k.Ozet}")),
                IslemlerJson = uygulananlar.ToJsonString(),
                GeriAlmaJson = geriAlmalar.ToJsonString(), ModelAdi = modelAdi, Sure = sure,
            };
            _vt.YapayZekaKayitlari.Add(kayit);
            await _vt.SaveChangesAsync();
            await islem.CommitAsync();
            Yenile();
            return kayit;
        }
    }

    /// <summary>Bir kaydın değişikliklerini ters sırayla geri alır.</summary>
    public async Task GeriAlAsync(YapayZekaKaydi kayit, string? kullaniciId = null)
    {
        if (kayit.GeriAlindi) throw new IsKuraliHatasi("Bu değişiklik zaten geri alınmış.");
        var geriAlmalar = JsonNode.Parse(kayit.GeriAlmaJson)!.AsArray();
        var ortam = new IslemOrtami { Vt = _vt, KullaniciId = kullaniciId };

        await using var islem = await _vt.Database.BeginTransactionAsync();
        foreach (var satir in geriAlmalar.Reverse())
            await Bul(satir!["tur"]!.ToString())!.GeriAlAsync(satir["geri"]!.AsObject(), ortam);
        kayit.GeriAlindi = true;
        kayit.GeriAlmaTarihi = DateTime.Now;
        await _vt.SaveChangesAsync();
        await islem.CommitAsync();
        _vt.ChangeTracker.Clear();   // geri alma toplu sorgular (ExecuteDelete) kullandı; bellekteki eski kopyalar karışmasın
        Yenile();
    }

    /// <summary>Yazı / ayar / yardım sorusu değiştiyse sitede hemen görünsün (bellekteki kopyalar yenilenir).</summary>
    private void Yenile()
    {
        _icerik.Yenile();
        _destekSorulari?.Yenile();
    }

    private static string Kisalt(string metin, int uzunluk) => metin.Length <= uzunluk ? metin : metin[..uzunluk];
}
