// ============================================================================
// SOHBET İŞLEMLERİ (Yapay Zekâ Asistanı): hiçbir şeyi değiştirmeyen "işlemler".
//   cevap_ver     : soruya kısa Türkçe cevap
//   veri_sorgula  : cevap için veritabanından bilgi ister (ciro, en çok kiralanan araç, bekleyen talepler...).
//                   Sorguyu VeriSorgulari.cs çalıştırır, sonuç modele geri verilir, model cevabı öyle yazar.
//   yapilamaz     : istek panelden yapılamıyorsa sebebi (kod modu gerekir)
// ============================================================================
using System.Text.Json.Nodes;

namespace AracKiralama.Servisler;

/// <summary>Kullanıcı soru sorduysa cevap (hiçbir şey değişmez).</summary>
public class CevapVer : PanelIslemi
{
    public override string Tur => "cevap_ver";
    public override string Baslik => "Cevap";
    public override string Ikon => "bi-chat-left-text";
    public override bool Uygulanabilir => false;
    public override string Aciklama => "Kullanıcı bir değişiklik değil soru sorduysa ya da sohbet ediyorsa kısa, net Türkçe cevap yazar (rakamları SİTENİN DURUMU / ÖZET / SORGU SONUÇLARI'ndan al, uydurma). "
        + "İstek belirsizse ya da gerekli bir bilgi eksikse (örn. plaka) bunu da cevap_ver ile sor. Hiçbir şey değiştirmez.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["metin"] = Sema("string") }, ["metin"]);
    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar) => Task.FromResult(Yazi(p, "metin") ?? "");
    public override Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o) => Task.FromResult(new JsonObject());
    public override Task GeriAlAsync(JsonObject geri, IslemOrtami o) => Task.CompletedTask;
}

/// <summary>Cevap için veritabanından bilgi ister. Sonuç modele gösterilir, model cevabı ona göre yazar.</summary>
public class VeriSorgula : PanelIslemi
{
    public static readonly string[] Sorgular = ["ozet", "gelir", "aylik_gelir", "rezervasyonlar", "araclar", "musteriler", "odemeler", "bakimlar", "kampanya_kullanimi"];

    public override string Tur => "veri_sorgula";
    public override string Baslik => "Veriye bakıldı";
    public override string Ikon => "bi-database";
    public override bool Uygulanabilir => false;
    public override string Aciklama => "Cevap için gereken bilgi ÖZET'te yoksa veritabanına sorar; sonucu SORGU SONUÇLARI olarak görürsün, sonra cevap_ver (ve gerekirse işlemler) yazarsın. "
        + "sorgu: ozet (genel durum) / gelir (HERHANGİ bir tarih aralığı için ciro, kiralama sayısı, en çok ve en az kazandıran araçlar, şube / kategori / marka kırılımı; "
        + "\"geçen ay\" için baslangic ve bitis'e o ayın ilk ve son gününü yaz) / aylik_gelir (aylara göre ciro ve her ayın en çok kazandıran şubeleri) / "
        + "rezervasyonlar (liste; durum: onay_bekliyor, onaylandi, kirada, tamamlandi, iptal, reddedildi, geciken, bugun_teslim, bugun_iade) / araclar (liste; durum: musait, kirada, bakimda, pasif; "
        + "baslangic+bitis verilirse o tarihlerde müsait olanlar) / musteriler (durum: kara_liste, dondurulmus, personel) / odemeler (yönteme göre tahsilat) / bakimlar (durum: acik) / "
        + "kampanya_kullanimi (hangi indirim kaç kez kullanıldı). baslangic / bitis: yyyy-aa-gg (gelir için boşsa bu ay). arama: ad, e-posta, plaka, rezervasyon kodu. "
        + "siralama: gelir, kiralama, fiyat_artan, fiyat_azalan, km, yeni, eski. adet: en çok kaç satır (varsayılan 15).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["sorgu"] = Secim(Sorgular),
        ["baslangic"] = Sema("string"), ["bitis"] = Sema("string"), ["durum"] = Sema("string"), ["arama"] = Sema("string"),
        ["kategori"] = Sema("string"), ["marka"] = Sema("string"), ["sube"] = Sema("string"),
        ["siralama"] = Secim("gelir", "kiralama", "fiyat_artan", "fiyat_azalan", "km", "yeni", "eski"),
        ["adet"] = Sema("integer"),
    }, ["sorgu"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar) => Task.FromResult(VeriSorgulari.Baslik(p));
    public override Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o) => Task.FromResult(new JsonObject());
    public override Task GeriAlAsync(JsonObject geri, IslemOrtami o) => Task.CompletedTask;
}

/// <summary>İstek panel işlemleriyle yapılamıyorsa (kod değişikliği gerekiyorsa).</summary>
public class Yapilamaz : PanelIslemi
{
    public override string Tur => "yapilamaz";
    public override string Baslik => "Panelden yapılamıyor";
    public override string Ikon => "bi-code-slash";
    public override bool Uygulanabilir => false;
    public override string Aciklama => "İstek bu listedeki işlemlerin HİÇBİRİYLE yapılamıyorsa (yeni sayfa düzeni, yeni hesaplama kuralı, yeni ekran gibi kod değişikliği gerekiyorsa) kullanılır. "
        + "sebep: kısa Türkçe açıklama ve kod modunda nasıl istenebileceği. Bir kısmı yapılabiliyorsa o kısmı işlemlerle yap, kalanı için yapilamaz ekle.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["sebep"] = Sema("string") }, ["sebep"]);
    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar) => Task.FromResult(Yazi(p, "sebep") ?? "");
    public override Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o) => Task.FromResult(new JsonObject());
    public override Task GeriAlAsync(JsonObject geri, IslemOrtami o) => Task.CompletedTask;
}
