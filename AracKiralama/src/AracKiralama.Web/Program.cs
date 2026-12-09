// ============================================================================
// PROGRAM.CS — uygulamanın başlangıç noktası
// Yukarıdan aşağı okunur:
//   1) Servisleri kaydet (veritabanı, giriş sistemi, iş kuralları)
//   2) Uygulamayı oluştur, veritabanını hazırla
//   3) İstek hattını (middleware) kur ve çalıştır
// ============================================================================
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using AracKiralama.Modeller;
using AracKiralama.Servisler;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.DataProtection.KeyManagement;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.WebEncoders;

var builder = WebApplication.CreateBuilder(args);

// ---------------------------------------------------------------------------
// 1) VERİTABANI
// İki veritabanı var:
//   • SQLite (arackiralama.db) : bilgisayardaki tek dosyalık veritabanı, örnek verilerle dolu.
//   • Neon (PostgreSQL)        : buluttaki gerçek veritabanı. Adresi ConnectionStrings:PostgreSql'den gelir.
// Sayfaların hangisinden okuyacağını appsettings.json → VeriTabani:SayfalarNeredenOkusun belirler:
//   "Ornek" → sayfalar SQLite'tan okur; Neon'a bağlanılır, tablolar oluşturulur ama boş kalır (bu hafta).
//   "Neon"  → sayfalar Neon'dan okur (Neon adresi doluysa).
// ---------------------------------------------------------------------------
var veriKlasoru = Environment.GetEnvironmentVariable("DATA_DIR") ?? builder.Environment.ContentRootPath;
Directory.CreateDirectory(veriKlasoru);
var postgreBaglantisi = PostgreBaglantisi.Duzenle(builder.Configuration.GetConnectionString("PostgreSql"));
var sayfalarNeondan = builder.Configuration["VeriTabani:SayfalarNeredenOkusun"] == "Neon" && !string.IsNullOrWhiteSpace(postgreBaglantisi);

// PostgreSQL'in tarih kuralını SQLite ile aynı yapar (yerel saatli tarihler sorunsuz kaydedilsin).
AppContext.SetSwitch("Npgsql.EnableLegacyTimestampBehavior", true);

builder.Services.AddDbContext<VeriTabani>(secenek =>
{
    if (sayfalarNeondan) secenek.UseNpgsql(postgreBaglantisi);
    else secenek.UseSqlite($"Data Source={Path.Combine(veriKlasoru, "arackiralama.db")}");
});

// ---------------------------------------------------------------------------
// 2) GİRİŞ SİSTEMİ (ASP.NET Identity): kullanıcılar, şifreler, roller
// ---------------------------------------------------------------------------
builder.Services.AddIdentity<Kullanici, IdentityRole>(secenek =>
    {
        secenek.User.RequireUniqueEmail = true;
        // Şifre: zorunlu karakter türü yok, "tahmin edilmesi zor" olması istenir → Yardimcilar/SifreGucu.cs
        secenek.Password.RequiredLength = SifreGucu.EnAz;
        secenek.Password.RequireDigit = false;
        secenek.Password.RequireLowercase = false;
        secenek.Password.RequireNonAlphanumeric = false;
        secenek.Password.RequireUppercase = false;
        // Aynı hesaba üst üste yanlış şifre: 8 denemeden sonra 10 dakika kilit (şifre deneme saldırısına karşı)
        secenek.Lockout.MaxFailedAccessAttempts = 8;
        secenek.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(10);
    })
    .AddEntityFrameworkStores<VeriTabani>()
    .AddErrorDescriber<TurkceIdentityMesajlari>()
    .AddPasswordValidator<SifreDenetimi>()
    .AddClaimsPrincipalFactory<KimlikFabrikasi>()   // geçici şifreyle girene "yeni şifre belirle" (Yardimcilar/SifreKontrolu.cs)
    .AddDefaultTokenProviders();
// Dondurulan / şifresi değişen hesabın açık oturumu en geç 15 dakikada düşer (varsayılan 30; daha sık olursa Neon hiç uyumaz)
builder.Services.Configure<SecurityStampValidatorOptions>(s => s.ValidationInterval = TimeSpan.FromMinutes(15));
// "Şifremi unuttum" linki 2 saat geçerli (varsayılan 1 gün)
builder.Services.Configure<DataProtectionTokenProviderOptions>(s => s.TokenLifespan = TimeSpan.FromHours(2));
// E-posta gönderimi (şifre sıfırlama linki). Ayarları appsettings.json → "Eposta"; canlıda Render → Environment.
// Canlıda Brevo (HTTPS) kullanılır: Render'ın ücretsiz planı SMTP portlarını kapatıyor (Servisler/EpostaServisi.cs).
builder.Services.Configure<EpostaAyarlari>(builder.Configuration.GetSection("Eposta"));
builder.Services.AddHttpClient<EpostaServisi>(h => h.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddMemoryCache();   // "Şifremi unuttum": aynı adrese dakikada en fazla bir e-posta
// SuperAdmin aynı zamanda Admin sayılır (veritabanında sadece SuperAdmin satırı olması yeter). Roller: Yardimcilar/Genel.cs
builder.Services.AddTransient<Microsoft.AspNetCore.Authentication.IClaimsTransformation, SuperAdminAyniZamandaAdmin>();

builder.Services.ConfigureApplicationCookie(secenek =>
{
    secenek.LoginPath = "/Hesap/Giris";
    secenek.AccessDeniedPath = "/Hesap/ErisimEngellendi";
    secenek.ReturnUrlParameter = "donusAdresi";   // girişten sonra kullanıcının gitmek istediği sayfaya dönülür
    secenek.ExpireTimeSpan = TimeSpan.FromDays(7);
});

// Oturum çerezlerinin şifreleme anahtarları diske yazılır (uygulama yeniden başlayınca oturum düşmesin).
// Canlı sitede (Neon) anahtarlar veritabanında durur: Render'ın diski her uyanışta sıfırlanır, anahtar diskte
// olsaydı herkesin oturumu kapanır, açık formlar reddedilirdi (Veri/AnahtarDeposu.cs).
var koruma = builder.Services.AddDataProtection().SetApplicationName("RotaAracKiralama");
if (sayfalarNeondan)
    builder.Services.AddSingleton<IConfigureOptions<KeyManagementOptions>>(s => new ConfigureOptions<KeyManagementOptions>(
        secenek => secenek.XmlRepository = new VeritabaniAnahtarDeposu(s.GetRequiredService<IServiceScopeFactory>())));
else
    koruma.PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(veriKlasoru, "anahtarlar")));

// ---------------------------------------------------------------------------
// 3) UYGULAMA SERVİSLERİ (iş kuralları — Servisler klasörü)
// Singleton = uygulama boyunca tek örnek · Scoped = her istekte yeni örnek
// ---------------------------------------------------------------------------
builder.Services.AddHttpContextAccessor();   // servislerin o anki isteğe ulaşabilmesi için (önizleme)
builder.Services.AddSingleton<TaslakServisi>();   // Site Düzenleyici'nin kaydedilmemiş değişiklikleri
builder.Services.AddSingleton<IcerikServisi>();
builder.Services.AddScoped(s => s.GetRequiredService<IcerikServisi>().Ayarlar);   // SiteAyarlari'nı isteyen her yere güncel ayarlar
builder.Services.AddScoped<FiyatServisi>();
builder.Services.AddScoped<MusaitlikServisi>();
builder.Services.AddScoped<KampanyaServisi>();          // Yönetim → Kampanyalar: hangi indirim kime uygulanır
builder.Services.AddScoped<MusteriBilgisiServisi>();    // Yönetim → Müşteri Bilgileri: Meslek gibi panelden eklenen sorular
builder.Services.AddScoped<RezervasyonServisi>();
builder.Services.AddScoped<RaporServisi>();
builder.Services.AddScoped<SozlesmeServisi>();
builder.Services.AddScoped<GorselServisi>();
builder.Services.AddHostedService<GecikmeKontrolu>();
builder.Services.AddSingleton<VitrinAraclari>();        // giriş / kayıt sayfasında dönen araç fotoğrafları

// CANLI DESTEK (sağ alttaki sohbet): asistan cevaplar, gerekirse Yönetim → Canlı Destek'teki kişi devralır
builder.Services.AddSingleton<SohbetMerkezi>();         // "yeni mesaj var" haberi (bellekte; boş yoklamada veritabanına gidilmez)
builder.Services.AddSingleton<YasakServisi>();          // sohbet engelleri (IP / hesap / tarayıcı)
builder.Services.AddScoped<DestekSorulari>();           // pencerede basılan hazır sorular
builder.Services.AddScoped<AsistanServisi>();           // soruyu anlayıp cevap hazırlar
builder.Services.AddScoped<SohbetServisi>();            // görüşme ve mesaj kayıtları

// YAPAY ZEKÂ ASİSTANI (Yönetim → Yapay Zekâ Asistanı): internetsiz, bilgisayardaki modelle çalışır.
// Ayarları appsettings.json → "YapayZeka". Motor ve modeller: AracKiralama/yapay-zeka/ (BENI-OKU.md)
builder.Services.Configure<YapayZekaAyarlari>(builder.Configuration.GetSection("YapayZeka"));
builder.Services.AddSingleton<YapayZekaSunucusu>();   // motoru açıp kapatan tek örnek
builder.Services.AddHttpClient<YapayZekaServisi>(h => h.Timeout = TimeSpan.FromMinutes(15));   // yavaş bilgisayarda cevap uzun sürebilir
builder.Services.AddScoped<YapayZekaBaglami>();
builder.Services.AddScoped<PanelIslemleri>();
builder.Services.AddScoped<VeriSorgulari>();     // asistanın "bu ay ciro ne?" gibi sorulara gerçek veriden cevap vermesi
builder.Services.AddScoped<KodModu>();

QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;
QuestPDF.Settings.ThrowOnMissingTextGlyphs = false;   // fontta olmayan karakter PDF'i bozmasın

// ---------------------------------------------------------------------------
// 4) MVC, API ve diğer ayarlar
// ---------------------------------------------------------------------------
builder.Services.AddControllersWithViews(secenek =>
{
    TurkceFormMesajlari.Uygula(secenek.ModelBindingMessageProvider);        // "abc sayı değil" gibi mesajlar
    secenek.ModelMetadataDetailsProviders.Add(new TurkceDogrulamaMesajlari());  // "X zorunludur" gibi mesajlar
});
builder.Services.Configure<WebEncoderOptions>(s => s.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All)); // "ş" → "&#x15F;" olmasın
builder.Services.AddOpenApi();        // API dokümantasyonu (/swagger)
builder.Services.AddHealthChecks();   // /health → sunucu ayakta mı?
builder.Services.VitrinOnbellegiEkle();   // herkese açık sayfalar bir kez üretilip bellekte tutulur (Yardimcilar/VitrinOnbellegi.cs)
builder.GuvenlikEkle();   // hız sınırı, CSRF, güvenli çerezler, gerçek ziyaretçi adresi (Yardimcilar/Guvenlik.cs)

var app = builder.Build();
Gorseller.Yukle(app.Environment.WebRootPath);   // kartlardaki küçük fotoğraf kopyaları (Yardimcilar/Gorseller.cs)

// Formdaki sayılar "1500.50" gelir → okuma kültürden bağımsız. Ekrandaki Türkçe biçim: Yardimcilar/Bicim.cs
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("tr-TR");

// ---------------------------------------------------------------------------
// 5) VERİTABANINI HAZIRLA: tablolar yoksa oluştur, boşsa örnek verileri yükle
// ---------------------------------------------------------------------------
// Yapay zekâ kod modu bir model dosyasını değiştirdiyse "veritabanini-yenile.isaret" bırakır.
// Veriler SİLİNMEZ: yerel SQLite dosyasının bir kopyası yedek olarak alınır, sonra aşağıdaki OrnekVeriler.YukleAsync →
// SemaGuncelleyici koda eklenen yeni tablo / kolonları mevcut verilerin üstüne ekler. (Kod modu alan silmeye, adını ya da
// türünü değiştirmeye izin vermez: KodModu.Denetle.) Neon'a asla dokunulmaz.
var yenileIsareti = Path.Combine(builder.Environment.ContentRootPath, "veritabanini-yenile.isaret");
if (File.Exists(yenileIsareti) && !sayfalarNeondan)
{
    var dbYolu = Path.Combine(veriKlasoru, "arackiralama.db");
    var damga = DateTime.Now.ToString("yyyyMMdd-HHmmss");
    foreach (var ek in new[] { "", "-wal" })   // -wal: henüz ana dosyaya yazılmamış son değişiklikler
        if (File.Exists(dbYolu + ek)) File.Copy(dbYolu + ek, $"{dbYolu}.yedek-{damga}{ek}", overwrite: true);
    File.Delete(yenileIsareti);
    app.Logger.LogWarning("Model değişti: yerel veritabanı yedeklendi ({Yedek}); yeni tablo / kolonlar verilere dokunmadan eklenecek.", $"arackiralama.db.yedek-{damga}");
}

using (var kapsam = app.Services.CreateScope())
{
    var sure = System.Diagnostics.Stopwatch.StartNew();
    await OrnekVeriler.YukleAsync(kapsam.ServiceProvider);
    app.Logger.LogInformation("Sayfaların veritabanı hazır ({Tur}, {Ms} ms).", sayfalarNeondan ? "PostgreSQL / Neon" : "SQLite / örnek veri", sure.ElapsedMilliseconds);
    if (sayfalarNeondan)   // hangi Neon veritabanına bağlanıldığı (şifre yazılmaz): Render loglarında kontrol için
    {
        var neon = new Npgsql.NpgsqlConnectionStringBuilder(postgreBaglantisi);
        app.Logger.LogInformation("Neon: sunucu {Sunucu}, veritabanı {Veritabani}", neon.Host, neon.Database);
    }
    if (app.Environment.IsProduction() && !sayfalarNeondan)
        app.Logger.LogError("DİKKAT: Canlı site GEÇİCİ SQLite ile açıldı. Neon adresi (ConnectionStrings__PostgreSql) boş; " +
                            "yeniden başlatınca üyeler ve panel değişiklikleri silinir. Render → Environment'a ekleyin (README 13.3).");
}

// Neon adresi varsa ama sayfalar henüz örnek veriden okunuyorsa: Neon'a bağlan, tabloları oluştur (veri yazılmaz).
// Arka planda çalışır; internet yoksa site beklemeden açılır, loga sadece uyarı düşer.
if (!string.IsNullOrWhiteSpace(postgreBaglantisi) && !sayfalarNeondan)
    _ = Task.Run(() => NeonBaglantisi.TablolariHazirlaAsync(postgreBaglantisi, app.Logger));

// ---------------------------------------------------------------------------
// 6) İSTEK HATTI: her istek bu sırayla bu adımlardan geçer
// ---------------------------------------------------------------------------
app.UseForwardedHeaders();
app.UseGuvenlikBasliklari();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/AnaSayfa/Hata");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/AnaSayfa/Durum", "?kod={0}");   // 404 vb. için özel sayfa
app.UseHttpsRedirection();
app.UseRouting();
app.UseRateLimiter();     // Yardimcilar/Guvenlik.cs
app.UseAuthentication();
app.UseSifreKontrolu();   // geçici şifreyle giren kişi önce yeni şifresini belirler
app.UseAuthorization();
app.UseVitrinOnbellegi(); // giriş yapmamış ziyaretçiye hazır sayfa; panelde değişiklik olunca temizlenir

app.MapStaticAssets();
app.MapHealthChecks("/health");
// API dokümantasyonu: bilgisayarda hep açık; canlıda sadece Ayarlar → Sunum → "API linkini göster" açıkken
app.Use(async (istek, sonraki) =>
{
    var yol = istek.Request.Path;
    if ((yol.StartsWithSegments("/swagger") || yol.StartsWithSegments("/openapi")) && !app.Environment.IsDevelopment()
        && !istek.RequestServices.GetRequiredService<IcerikServisi>().Ayarlar.ApiLinkiniGoster)
    {
        istek.Response.StatusCode = StatusCodes.Status404NotFound;
        return;
    }
    await sonraki();
});
app.MapOpenApi();
app.UseSwaggerUI(s => s.SwaggerEndpoint("/openapi/v1.json", "Araç Kiralama API"));

// Adres kalıpları: /Yonetim/Araclar/Duzenle/5  ve  /Araclar/Detay/5
app.MapControllerRoute("yonetim", "{area:exists}/{controller=Panel}/{action=Index}/{id?}");
app.MapControllerRoute("varsayilan", "{controller=AnaSayfa}/{action=Index}/{id?}").WithStaticAssets();

app.Run();

public partial class Program;   // testlerin uygulamaya erişebilmesi için
