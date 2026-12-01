// ============================================================================
// CANLI DESTEK: site asistanı + temsilci sohbeti + hazır yanıtlar, ve küçük sistem tabloları
//   SohbetGorusmesi : bir ziyaretçinin sohbeti (önce asistan, gerekirse temsilci)
//   SohbetMesaji    : sohbetteki tek mesaj
//   HazirYanit      : temsilcinin tek tıkla yazdığı metin (Yönetim → Hazır Yanıtlar)
//   OnayKaydi       : kim, hangi metni, ne zaman onayladı (KVKK metni okundu / koşullar kabul edildi)
//   SistemKaydi     : "bir kez yapılır" işleri yapıldı mı (örn. yeni araçların filoya eklenmesi)
// ============================================================================
using System.ComponentModel.DataAnnotations;

namespace AracKiralama.Modeller;

public enum SohbetDurumu
{
    [Display(Name = "Asistanla")] Asistan,       // asistan cevaplıyor, temsilci gerekmedi
    [Display(Name = "Bekliyor")] Bekliyor,       // temsilci bekliyor (panelde kırmızı)
    [Display(Name = "Görüşülüyor")] Canli,       // bir temsilci üstlendi
    [Display(Name = "Kapandı")] Kapali
}

public enum SohbetGonderen
{
    Musteri, Asistan, Temsilci,
    Sistem,     // "Temsilci bağlandı" gibi ortada duran bilgi
    Not         // temsilcilerin kendi aralarındaki not: MÜŞTERİYE ASLA GÖNDERİLMEZ
}

public class SohbetGorusmesi
{
    public int Id { get; set; }

    /// <summary>Ziyaretçinin çerezindeki gizli anahtarın SHA-256 özeti (anahtarın kendisi veritabanında durmaz).</summary>
    [MaxLength(64)] public string AnahtarOzeti { get; set; } = "";

    public string? KullaniciId { get; set; }            // giriş yapmışsa
    public Kullanici? Kullanici { get; set; }
    [MaxLength(60)] public string? Ad { get; set; }     // giriş yapmamışsa sohbette söylediği ad

    public SohbetDurumu Durum { get; set; } = SohbetDurumu.Asistan;
    public string? UstlenenId { get; set; }             // görüşen temsilci
    public Kullanici? Ustlenen { get; set; }

    public DateTime BaslangicTarihi { get; set; } = DateTime.Now;
    public DateTime SonMesajTarihi { get; set; } = DateTime.Now;
    public DateTime? BeklemeBasladi { get; set; }
    public DateTime? KapanisTarihi { get; set; }

    public int OkunmamisTemsilci { get; set; }          // temsilcinin görmediği müşteri mesajı sayısı
    public int AnlasilmayanSayisi { get; set; }         // asistan üst üste kaç kez anlamadı (2 → temsilci)
    public bool AdSoruldu { get; set; }
    [MaxLength(120)] public string? SonSayfa { get; set; }   // müşteri hangi sayfada yazıyor (/Araclar/Detay/5)
    [MaxLength(120)] public string? Konu { get; set; }       // ilk sorunun kısa hâli (listede görünür)
    [MaxLength(64)] public string? SonIp { get; set; }  // engelleme için (görüşmeyle birlikte 180 gün sonra silinir)
    public int? Puan { get; set; }                      // 1-5, sohbet bitince
    [MaxLength(300)] public string? PuanNotu { get; set; }

    public List<SohbetMesaji> Mesajlar { get; set; } = new();

    /// <summary>Panelde görünen ad: üyenin adı, yoksa sohbette söylediği ad, yoksa "Ziyaretçi 12".</summary>
    public string GorunenAd => Kullanici?.TamAd.Trim() is { Length: > 0 } tam ? tam : Ad is { Length: > 0 } ? Ad : $"Ziyaretçi {Id}";
}

public class SohbetMesaji
{
    public int Id { get; set; }
    public int GorusmeId { get; set; }
    public SohbetGorusmesi? Gorusme { get; set; }
    public SohbetGonderen Gonderen { get; set; }
    [MaxLength(80)] public string? GonderenAdi { get; set; }   // temsilcinin adı
    [MaxLength(2000)] public string Metin { get; set; } = "";

    /// <summary>Asistan mesajının altındaki düğmeler (JSON): [{"yazi":"Araçları gör","adres":"/Araclar"}]</summary>
    [MaxLength(1500)] public string? Dugmeler { get; set; }
    public DateTime Tarih { get; set; } = DateTime.Now;
}

public class HazirYanit
{
    public int Id { get; set; }
    [Display(Name = "Grup"), Required(ErrorMessage = "Grup zorunludur."), MaxLength(40)] public string Grup { get; set; } = "Genel";
    [Display(Name = "Kısa ad"), Required(ErrorMessage = "Kısa ad zorunludur."), MaxLength(60)] public string Baslik { get; set; } = "";

    /// <summary>{isim} müşterinin adı, {temsilci} yazan kişinin adı, {marka} / {telefon} / {eposta} site ayarlarından gelir.</summary>
    [Display(Name = "Metin"), Required(ErrorMessage = "Metin zorunludur."), MaxLength(1500)] public string Metin { get; set; } = "";
    [Display(Name = "Sıra")] public int Sira { get; set; }
    [Display(Name = "Kullanımda")] public bool Aktif { get; set; } = true;
}

public enum OnayTuru
{
    [Display(Name = "Aydınlatma metni okundu")] AydinlatmaOkundu,
    [Display(Name = "Kiralama koşulları kabul edildi")] KosulKabul
}

/// <summary>Onayların kanıtı: geri alma da yeni bir satırdır (Verildi = false), eski satır silinmez.</summary>
public class OnayKaydi
{
    public int Id { get; set; }
    public string KullaniciId { get; set; } = "";
    public Kullanici? Kullanici { get; set; }
    public OnayTuru Tur { get; set; }
    public bool Verildi { get; set; }
    [MaxLength(20)] public string MetinSurumu { get; set; } = "";
    [MaxLength(64)] public string? Ip { get; set; }
    public DateTime Tarih { get; set; } = DateTime.Now;
}

public class SistemKaydi
{
    [Key, MaxLength(60)] public string Anahtar { get; set; } = "";
    public DateTime Tarih { get; set; } = DateTime.Now;
}
