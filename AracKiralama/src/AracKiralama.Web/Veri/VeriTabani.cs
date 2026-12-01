// ============================================================================
// VERİTABANI BAĞLANTISI (Entity Framework Core)
// Her "DbSet" bir tablodur. Örn: veriTabani.Araclar.Where(a => a.Yil > 2020)
// Tablolar uygulama ilk açıldığında otomatik oluşturulur (Program.cs → EnsureCreated).
// Bilgisayarda SQLite (tek dosya), canlı sitede PostgreSQL (Neon) kullanılır;
// kod ikisinde de aynıdır.
// ============================================================================
using AracKiralama.Modeller;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Veri;

public class VeriTabani : IdentityDbContext<Kullanici>   // Identity: kullanıcı, rol, giriş tabloları
{
    public VeriTabani(DbContextOptions<VeriTabani> secenekler) : base(secenekler) { }

    // ---- İşletme tabloları ----
    public DbSet<Arac> Araclar => Set<Arac>();
    public DbSet<Rezervasyon> Rezervasyonlar => Set<Rezervasyon>();
    public DbSet<RezervasyonEkstrasi> RezervasyonEkstralari => Set<RezervasyonEkstrasi>();
    public DbSet<Odeme> Odemeler => Set<Odeme>();
    public DbSet<Hasar> Hasarlar => Set<Hasar>();
    public DbSet<Bakim> Bakimlar => Set<Bakim>();

    // ---- Tanımlar (admin panelinden yönetilir) ----
    public DbSet<Marka> Markalar => Set<Marka>();
    public DbSet<Kategori> Kategoriler => Set<Kategori>();
    public DbSet<YakitTuru> YakitTurleri => Set<YakitTuru>();
    public DbSet<VitesTuru> VitesTurleri => Set<VitesTuru>();
    public DbSet<Sube> Subeler => Set<Sube>();
    public DbSet<Ekstra> Ekstralar => Set<Ekstra>();

    // ---- Panelden eklenen araç özellikleri (Yönetim → Filtreler ve Özellikler) ----
    public DbSet<AracOzelligi> AracOzellikleri => Set<AracOzelligi>();
    public DbSet<AracOzellikDegeri> AracOzellikDegerleri => Set<AracOzellikDegeri>();

    // ---- Panelden eklenen müşteri bilgileri ve kampanyalar (Yönetim → Müşteri Bilgileri / Kampanyalar) ----
    public DbSet<MusteriAlani> MusteriAlanlari => Set<MusteriAlani>();
    public DbSet<MusteriAlanDegeri> MusteriAlanDegerleri => Set<MusteriAlanDegeri>();
    public DbSet<Kampanya> Kampanyalar => Set<Kampanya>();

    // ---- Yapay Zekâ Asistanı'nın yaptığı değişikliklerin geçmişi (geri almak için) ----
    public DbSet<YapayZekaKaydi> YapayZekaKayitlari => Set<YapayZekaKaydi>();

    // ---- Site içeriği ----
    public DbSet<SiteAyarlari> SiteAyarlari => Set<SiteAyarlari>();
    public DbSet<Sayfa> Sayfalar => Set<Sayfa>();
    public DbSet<Metin> Metinler => Set<Metin>();
    public DbSet<Gorsel> Gorseller => Set<Gorsel>();

    // ---- Canlı destek, hazır yanıtlar, onay kayıtları (Modeller/Sohbet.cs) ----
    public DbSet<SohbetGorusmesi> SohbetGorusmeleri => Set<SohbetGorusmesi>();
    public DbSet<SohbetMesaji> SohbetMesajlari => Set<SohbetMesaji>();
    public DbSet<HazirYanit> HazirYanitlar => Set<HazirYanit>();
    public DbSet<DestekSorusu> DestekSorulari => Set<DestekSorusu>();
    public DbSet<SohbetYasagi> SohbetYasaklari => Set<SohbetYasagi>();
    public DbSet<OnayKaydi> OnayKayitlari => Set<OnayKaydi>();
    public DbSet<SistemKaydi> SistemKayitlari => Set<SistemKaydi>();

    // ---- Oturum / form güvenlik anahtarları (sadece canlı sitede kullanılır: Veri/AnahtarDeposu.cs) ----
    public DbSet<GuvenlikAnahtari> GuvenlikAnahtarlari => Set<GuvenlikAnahtari>();

    protected override void ConfigureConventions(ModelConfigurationBuilder ayar)
    {
        // SQLite'ta "decimal" türü yok; hesap yapabilmesi için sayıları double olarak saklıyoruz.
        if (Database.IsSqlite())
            ayar.Properties<decimal>().HaveConversion<double>();

        // Enum'lar veritabanında okunabilir metin olarak saklanır ("OnayBekliyor", "Kirada"...).
        ayar.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
    }

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);

        // Aynı plakadan / rezervasyon kodundan iki tane olamaz.
        model.Entity<Arac>().HasIndex(a => a.Plaka).IsUnique();
        model.Entity<Rezervasyon>().HasIndex(r => r.Kod).IsUnique();
        model.Entity<Sayfa>().HasIndex(s => s.Adres).IsUnique();

        // Rezervasyon ↔ Ekstra çoka-çok tablosunun anahtarı iki kolondan oluşur.
        model.Entity<RezervasyonEkstrasi>().HasKey(x => new { x.RezervasyonId, x.EkstraId });

        // Rezervasyonun iki ayrı şubesi ve iki ayrı kullanıcısı var; EF'e hangisinin hangisi olduğunu söylüyoruz.
        model.Entity<Rezervasyon>().HasOne(r => r.AlisSube).WithMany().HasForeignKey(r => r.AlisSubeId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Rezervasyon>().HasOne(r => r.IadeSube).WithMany().HasForeignKey(r => r.IadeSubeId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Rezervasyon>().HasOne(r => r.Musteri).WithMany(k => k.Rezervasyonlar).HasForeignKey(r => r.MusteriId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Rezervasyon>().HasOne(r => r.IslemYapan).WithMany().HasForeignKey(r => r.IslemYapanId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<Odeme>().HasOne(o => o.AlanKullanici).WithMany().HasForeignKey(o => o.AlanKullaniciId).OnDelete(DeleteBehavior.SetNull);

        // Kiralaması olan araç, kullanılan marka / kategori / şube yanlışlıkla silinemesin.
        model.Entity<Rezervasyon>().HasOne(r => r.Arac).WithMany(a => a.Rezervasyonlar).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Arac>().HasOne(a => a.Marka).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<Arac>().HasOne(a => a.Kategori).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<Arac>().HasOne(a => a.YakitTuru).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<Arac>().HasOne(a => a.VitesTuru).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<Arac>().HasOne(a => a.Sube).WithMany().OnDelete(DeleteBehavior.Restrict);
        model.Entity<RezervasyonEkstrasi>().HasOne(x => x.Ekstra).WithMany().OnDelete(DeleteBehavior.Restrict);

        // Araç özelliği değerleri: bir araç × bir özellik = bir satır (anahtar iki sütundan oluşur).
        // Araç ya da özellik silinirse ona ait değerler de kendiliğinden silinir (Cascade).
        model.Entity<AracOzellikDegeri>().HasKey(x => new { x.AracId, x.OzellikId });
        model.Entity<AracOzellikDegeri>().HasOne(x => x.Arac).WithMany(a => a.OzellikDegerleri).HasForeignKey(x => x.AracId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<AracOzellikDegeri>().HasOne(x => x.Ozellik).WithMany(o => o.Degerler).HasForeignKey(x => x.OzellikId).OnDelete(DeleteBehavior.Cascade);

        // Müşteri bilgisi cevapları: bir müşteri × bir alan = bir satır. Müşteri ya da alan silinirse cevaplar da silinir.
        model.Entity<MusteriAlanDegeri>().HasKey(x => new { x.KullaniciId, x.AlanId });
        model.Entity<MusteriAlanDegeri>().HasOne(x => x.Kullanici).WithMany().HasForeignKey(x => x.KullaniciId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<MusteriAlanDegeri>().HasOne(x => x.Alan).WithMany(a => a.Degerler).HasForeignKey(x => x.AlanId).OnDelete(DeleteBehavior.Cascade);

        // Kampanya koşulları: koşulda kullanılan alan / kategori / marka / özellik silinirse kampanya silinmez,
        // o koşul boşalır (SetNull). Panel silmeden önce uyarır.
        model.Entity<Kampanya>().HasOne(k => k.MusteriAlani).WithMany().HasForeignKey(k => k.MusteriAlanId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<Kampanya>().HasOne(k => k.Kategori).WithMany().HasForeignKey(k => k.KategoriId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<Kampanya>().HasOne(k => k.Marka).WithMany().HasForeignKey(k => k.MarkaId).OnDelete(DeleteBehavior.SetNull);
        // Sohbet: üye silinirse sohbeti kalır ama kişiye bağı kopar; görüşme silinirse mesajları da silinir.
        model.Entity<SohbetGorusmesi>().HasIndex(s => s.AnahtarOzeti).IsUnique();
        model.Entity<SohbetGorusmesi>().HasIndex(s => new { s.Durum, s.SonMesajTarihi });
        model.Entity<SohbetGorusmesi>().Ignore(s => s.GorunenAd);
        model.Entity<SohbetYasagi>().Ignore(y => y.SureYazisi);
        model.Entity<SohbetGorusmesi>().HasOne(s => s.Kullanici).WithMany().HasForeignKey(s => s.KullaniciId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<SohbetGorusmesi>().HasOne(s => s.Ustlenen).WithMany().HasForeignKey(s => s.UstlenenId).OnDelete(DeleteBehavior.SetNull);
        model.Entity<SohbetMesaji>().HasOne(m => m.Gorusme).WithMany(g => g.Mesajlar).HasForeignKey(m => m.GorusmeId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<OnayKaydi>().HasOne(o => o.Kullanici).WithMany().HasForeignKey(o => o.KullaniciId).OnDelete(DeleteBehavior.Cascade);

        model.Entity<Kampanya>().HasOne(k => k.AracOzelligi).WithMany().HasForeignKey(k => k.AracOzellikId).OnDelete(DeleteBehavior.SetNull);
    }
}
