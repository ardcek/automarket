// ============================================================================
// DESTEK SORULARI ve SOHBET ENGELLERİ
//   DestekSorusu : yardım penceresinde basılan hazır soru ve cevabı (Yönetim → Canlı Destek → Hazır sorular)
//   SohbetYasagi : sohbette rahatsızlık veren kişinin engeli (1 / 3 / 7 gün, 1 ay, sınırsız)
// ============================================================================
using System.ComponentModel.DataAnnotations;

namespace AracKiralama.Modeller;

public class DestekSorusu
{
    public int Id { get; set; }
    [Display(Name = "Konu başlığı"), Required(ErrorMessage = "Konu başlığı zorunludur."), MaxLength(40)] public string Grup { get; set; } = "";
    [Display(Name = "İkon"), MaxLength(40)] public string? Ikon { get; set; }
    [Display(Name = "Soru"), Required(ErrorMessage = "Soru zorunludur."), MaxLength(160)] public string Soru { get; set; } = "";

    /// <summary>{iptal-saati}, {depozito-listesi} gibi yer tutucular güncel bilgiyle dolar. "• " ile başlayan satır madde olur.</summary>
    [Display(Name = "Cevap"), Required(ErrorMessage = "Cevap zorunludur."), MaxLength(2000)] public string Cevap { get; set; } = "";
    [Display(Name = "Düğme yazısı (isteğe bağlı)"), MaxLength(40)] public string? DugmeYazi { get; set; }
    [Display(Name = "Düğme adresi"), MaxLength(200), RegularExpression(@"^(/(?!/)\S*|tel:[\d+]+)$", ErrorMessage = "Site içi adres (/Araclar gibi) ya da tel: yazın.")] public string? DugmeAdres { get; set; }

    /// <summary>Müşteri farklı kelimelerle yazarsa da bulunsun: "provizyon, bloke, teminat".</summary>
    [Display(Name = "Eş anlamlı kelimeler"), MaxLength(300)] public string? Anahtarlar { get; set; }
    [Display(Name = "Öne çıksın (ilk ekranda)")] public bool OneCikan { get; set; }
    [Display(Name = "Sıra")] public int Sira { get; set; }
    [Display(Name = "Yayında")] public bool Aktif { get; set; } = true;
    public int EvetSayisi { get; set; }      // "işime yaradı"
    public int HayirSayisi { get; set; }     // "yaramadı" (panelde hangi cevabın zayıf olduğu görünür)
}

public class SohbetYasagi
{
    public int Id { get; set; }

    // Üçünden biri tutarsa kişi engellidir. IP boşsa (ev / okul ağı paylaşılıyor) sadece kişi engellenir.
    [MaxLength(64)] public string? Ip { get; set; }
    [MaxLength(64)] public string? AnahtarOzeti { get; set; }     // tarayıcı (sohbet çerezinin özeti)
    [MaxLength(450)] public string? KullaniciId { get; set; }     // üyeyse hesabı

    [MaxLength(120)] public string KisiAdi { get; set; } = "";
    [MaxLength(60)] public string Sebep { get; set; } = "";
    [MaxLength(300)] public string? Not { get; set; }
    [MaxLength(300)] public string? SonMesaj { get; set; }        // engele sebep olan son mesaj (kanıt)
    public int? GorusmeId { get; set; }

    public DateTime Baslangic { get; set; } = DateTime.Now;
    public DateTime? Bitis { get; set; }                          // null = sınırsız
    [MaxLength(120)] public string EngelleyenAdi { get; set; } = "";
    public DateTime? KaldirilmaTarihi { get; set; }
    [MaxLength(120)] public string? KaldiranAdi { get; set; }

    public bool Gecerli(DateTime simdi) => KaldirilmaTarihi == null && (Bitis == null || Bitis > simdi);
    public string SureYazisi => Bitis == null ? "Sınırsız" : $"{Bitis:dd.MM.yyyy HH:mm} tarihine kadar";
}
