// ============================================================================
// ŞİFRE GÜCÜ, GÜVENLİK (SQL enjeksiyonu, bağlantı güvenliği), KVKK METİNLERİ, ASİSTAN VE CANLI DESTEK TESTLERİ
// ============================================================================
using System.Text.RegularExpressions;
using AracKiralama.Modeller;
using AracKiralama.Servisler;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AracKiralama.Testler;

public class GuvenlikVeSohbetTestleri
{
    private static string Kok()
    {
        var k = new DirectoryInfo(AppContext.BaseDirectory);
        while (k != null && !Directory.Exists(Path.Combine(k.FullName, "src", "AracKiralama.Web"))) k = k.Parent;
        return Path.Combine(k!.FullName, "src", "AracKiralama.Web");
    }

    // ------------------------------------------------------------------ ŞİFRE
    [Theory]
    [InlineData("mavi kalem dolap")]      // sadece küçük harf: uzun olduğu için güçlü
    [InlineData("kirmizibisiklet")]
    [InlineData("Tz7!kQ2m")]              // kısa ama karışık
    [InlineData("kemr-4827-bzty")]        // geçici şifre biçimi
    public void Guclu_sifre_karakter_turu_zorunlulugu_olmadan_kabul_edilir(string sifre)
        => Assert.True(SifreGucu.Olc(sifre, "Ayşe", "Yılmaz", "ayse@ornek.test").Uygun);

    [Theory]
    [InlineData("")]
    [InlineData("Ab1!")]                  // kısa
    [InlineData("12345678")]
    [InlineData("sifre123")]
    [InlineData("P@ssw0rd1!")]
    [InlineData("Galatasaray1905")]
    [InlineData("aaaaaaaaaaaa")]
    [InlineData("abcabcabcabc")]
    [InlineData("qwertyuiop12")]
    [InlineData("YılmazAyşe7!x")]         // kendi adı geçiyor
    public void Kolay_tahmin_edilen_sifre_reddedilir(string sifre)
        => Assert.False(SifreGucu.Olc(sifre, "Ayşe", "Yılmaz", "ayse@ornek.test").Uygun);

    [Fact]
    public void Cok_uzun_sifre_reddedilir() => Assert.False(SifreGucu.Olc(new string('x', 129)).Uygun);

    [Fact]
    public void Tarayicidaki_kelime_listesi_sunucudakiyle_ayni()
    {
        var js = File.ReadAllText(Path.Combine(Kok(), "wwwroot", "js", "sifre-gucu.js"));
        var liste = Regex.Match(js, @"const SIK = \[(.*?)\];", RegexOptions.Singleline).Groups[1].Value;
        Assert.Equal(SifreGucu.SikKullanilanlar, Regex.Matches(liste, "\"([^\"]+)\"").Select(m => m.Groups[1].Value));
    }

    // ------------------------------------------------------------------ SQL ENJEKSİYONU
    [Fact]
    public void Kullanici_girdisiyle_SQL_yazilmaz()
    {
        // Ham SQL sadece şema / bağlantı kodunda olabilir (kullanıcıdan gelen değer içermez)
        string[] izinli = ["SemaGuncelleyici.cs", "NeonBaglantisi.cs"];
        var yasak = new Regex(@"FromSqlRaw|ExecuteSqlRaw|SqlQueryRaw|CommandText\s*=");
        var ayirac = Path.DirectorySeparatorChar;
        var bulunan = Directory.GetFiles(Kok(), "*.cs", SearchOption.AllDirectories)
            .Where(d => !d.Contains($"{ayirac}obj{ayirac}") && !d.Contains($"{ayirac}bin{ayirac}") && !izinli.Contains(Path.GetFileName(d)))
            .Where(d => yasak.IsMatch(File.ReadAllText(d))).Select(Path.GetFileName);
        Assert.Empty(bulunan);
    }

    [Theory]
    [InlineData("' OR '1'='1")]
    [InlineData("x'; DROP TABLE Araclar; --")]
    [InlineData("\" OR 1=1 --")]
    public async Task Enjeksiyon_denemesi_sadece_aranan_yazi_sayilir(string saldiri)
    {
        using var t = new TestVeriTabani();
        Assert.Empty(await t.Vt.Araclar.Where(a => a.Model.Contains(saldiri)).ToListAsync());
        Assert.Empty(await t.Vt.Users.Where(k => k.Email == saldiri).ToListAsync());
        Assert.Equal(2, await t.Vt.Araclar.CountAsync());      // tablo yerinde
        var sorgu = t.Vt.Users.Where(k => k.Email == saldiri).ToQueryString();
        Assert.DoesNotContain(saldiri, sorgu[sorgu.IndexOf("SELECT", StringComparison.Ordinal)..]);   // değer sorgu metninde yok: parametre
    }

    // ------------------------------------------------------------------ METİN BİÇİMİ
    [Fact]
    public void Panelde_yazilan_metinde_zararli_kod_calismaz()
    {
        var html = Bicim.Paragraflar("<script>alert(1)</script> **kalın** [tıkla](javascript:alert(1)) [kvkk](/Sayfa/kvkk) [dis](//kotu.example)\n| <b>a</b> | b |\n| --- | --- |\n| 1 | <img onerror=x> |").ToString()!;
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("href=\"javascript", html);
        Assert.DoesNotContain("href=\"//", html);
        Assert.Contains("<strong>kalın</strong>", html);
        Assert.Contains("<a href=\"/Sayfa/kvkk\">kvkk</a>", html);
        Assert.Contains("<th scope=\"col\">", html);
    }

    [Fact]
    public void Baslik_capalari_icindekilerle_ayni()
    {
        const string metin = "## 1. Giriş\nyazı\n## Giriş\n## Giriş";
        var html = Bicim.Paragraflar(metin).ToString()!;
        Assert.All(Bicim.Basliklar(metin), b => Assert.Contains($"id=\"{b.Capa}\"", html));
        Assert.Equal(3, Bicim.Basliklar(metin).Select(b => b.Capa).Distinct().Count());
    }

    // ------------------------------------------------------------------ KVKK
    [Fact]
    public void KVKK_metinlerindeki_baglantilar_var_olan_sayfalara_gider()
    {
        var sayfalar = KvkkMetinleri.Sayfalar();
        var adresler = sayfalar.Select(s => s.Adres).ToHashSet();
        foreach (var s in sayfalar)
            Assert.All(Regex.Matches(s.Icerik, @"\(/Sayfa/([a-z-]+)\)").Select(m => m.Groups[1].Value), a => Assert.Contains(a, adresler));
        Assert.Equal(KvkkMetinleri.YasalAdresler.Order(), adresler.Order());
    }

    [Fact]
    public void Aydinlatma_metni_zorunlu_unsurlari_icerir_ve_onay_istemez()
    {
        var m = KvkkMetinleri.Sayfalar().First(s => s.Adres == "kvkk").Icerik;
        Assert.All(new[] { "Veri sorumlusu", "Hukuki sebep", "topluyoruz", "aktarıyoruz", "11. madde", "Yurt dışına", "saklıyoruz" }, u => Assert.Contains(u, m));   // Kanun m.10
        var kayit = File.ReadAllText(Path.Combine(Kok(), "Views", "Hesap", "Kayit.cshtml"));
        Assert.Contains("okudum ve anladım", kayit);          // Kurul'un 2026/347 ilke kararı: aydınlatma "kabul edilmez"
        Assert.DoesNotContain("okudum, kabul ediyorum", kayit);
    }

    [Fact]
    public async Task Bir_kez_yapilan_guncelleme_ikinci_kez_calismaz_ve_panel_metnine_dokunmaz()
    {
        using var t = new TestVeriTabani();
        t.Vt.Sayfalar.Add(new Sayfa { Baslik = "KVKK", Adres = "kvkk", Icerik = "Panelden yazdım." });
        await t.Vt.SaveChangesAsync();
        await Guncellemeler.UygulaAsync(t.Vt, NullLogger.Instance);
        Assert.Equal(5, await t.Vt.SistemKayitlari.CountAsync());
        var araclar = await t.Vt.Araclar.CountAsync();
        Assert.Equal("Panelden yazdım.", (await t.Vt.Sayfalar.SingleAsync(s => s.Adres == "kvkk")).Icerik);
        Assert.True(await t.Vt.HazirYanitlar.CountAsync() >= 15);

        t.Vt.Sayfalar.Remove(await t.Vt.Sayfalar.SingleAsync(s => s.Adres == "acik-riza"));
        await t.Vt.SaveChangesAsync();
        await Guncellemeler.UygulaAsync(t.Vt, NullLogger.Instance);
        Assert.Equal(araclar, await t.Vt.Araclar.CountAsync());
        Assert.False(await t.Vt.Sayfalar.AnyAsync(s => s.Adres == "acik-riza"));   // silinen sayfa geri gelmez
    }

    [Fact]
    public void Yeni_araclarin_fotografi_ve_teknik_bilgisi_var()
        => Assert.All(Guncellemeler.YeniAraclar, a =>
        {
            Assert.True(File.Exists(Path.Combine(Kok(), "wwwroot", "img", "cars", $"{a.Marka}_{a.Model.Replace(' ', '_')}.jpg")), a.Model);
            Assert.True(AracKatalogu.Modeller.ContainsKey($"{a.Marka} {a.Model}"), a.Model);
        });

    // ------------------------------------------------------------------ SOHBET
    [Theory]
    [InlineData("kartım 4242 4242 4242 4242", false)]
    [InlineData("tc 10000000146", false)]
    [InlineData("telefonum 0532 123 45 67", true)]      // telefon maskelenmez
    [InlineData("RZ-2026-1539", true)]
    public void Kart_ve_kimlik_numarasi_maskelenir(string metin, bool ayni) => Assert.Equal(ayni, SohbetServisi.Maskele(metin) == metin);

    [Theory]
    [InlineData("Ahmet", "Ahmet")]
    [InlineData("merhaba ben ayşe", "Ayşe")]
    [InlineData("adım mehmet ali", "Mehmet Ali")]
    [InlineData("fiyat", null)]
    [InlineData("ben araç kiralamak istiyorum", null)]
    [InlineData("merhaba", null)]
    [InlineData("depozito ne kadar?", null)]
    public void Ziyaretcinin_adi_anlasilir(string metin, string? beklenen)
        => Assert.Equal(beklenen, AsistanServisi.AdBul(metin, AsistanServisi.Sadelestir(metin).Split(' ')));

    [Fact]
    public void Karsilama_uyeye_adiyla_ziyaretciye_adini_sorarak()
    {
        var a = new SiteAyarlari();
        Assert.Contains("Merhaba Ayşe!", SohbetServisi.Karsilama("Ayşe", a));
        Assert.Contains("İsminizi öğrenebilir miyim?", SohbetServisi.Karsilama(null, a));
        Assert.Contains(a.DestekMarkasi, SohbetServisi.Karsilama(null, a));
    }

    private static (SohbetServisi Sohbet, SohbetMerkezi Merkez) Kur(TestVeriTabani t) { var (s, m, _, _) = KurHepsi(t); return (s, m); }

    private static (SohbetServisi Sohbet, SohbetMerkezi Merkez, YasakServisi Yasaklar, DestekSorulari Sorular) KurHepsi(TestVeriTabani t)
    {
        var kap = new ServiceCollection().AddSingleton(t.Vt).BuildServiceProvider();
        var icerik = new IcerikServisi(kap.GetRequiredService<IServiceScopeFactory>(), new HttpContextAccessor(), new TaslakServisi());
        var merkez = new SohbetMerkezi();
        var yasaklar = new YasakServisi(kap.GetRequiredService<IServiceScopeFactory>(), NullLogger<YasakServisi>.Instance);
        var sorular = new DestekSorulari(t.Vt, icerik, new MemoryCache(new MemoryCacheOptions()));
        return (new SohbetServisi(t.Vt, merkez, new AsistanServisi(t.Vt, icerik, t.Ayarlar, sorular), t.Ayarlar, yasaklar), merkez, yasaklar, sorular);
    }

    // ------------------------------------------------------------------ ENGELLEME
    private const string Ip = "85.105.10.20";

    private static async Task<SohbetGorusmesi> GorusmeAsync(TestVeriTabani t, SohbetServisi s, string? uye = null, string ip = Ip)
    {
        var g = await s.BaslatAsync(SohbetServisi.YeniAnahtar(), uye);
        g.SonIp = ip;
        await s.TemsilciIsteAsync(g);
        return g;
    }

    [Theory]
    [InlineData("1", 1)]
    [InlineData("3", 3)]
    [InlineData("7", 7)]
    [InlineData("30", 28)]          // 1 ay: en az 28 gün
    [InlineData("sinirsiz", 3650)]
    public async Task Engel_secilen_sure_boyunca_gecerli(string sure, int gun)
    {
        using var t = new TestVeriTabani();
        var (s, _, y, _) = KurHepsi(t);
        var g = await GorusmeAsync(t, s);
        Assert.True((await s.EngelleAsync(g, t.Personel, sure, "Hakaret / küfür", null, ipDahil: true)).Tamam);
        Assert.Equal(SohbetDurumu.Kapali, g.Durum);                                   // görüşme de sonlanır
        Assert.NotNull(await y.BulAsync(Ip, null, null));                             // aynı IP, başka tarayıcı
        Assert.NotNull(await y.BulAsync("1.2.3.4", null, g.AnahtarOzeti));            // aynı tarayıcı, başka IP
        Assert.Null(await y.BulAsync("1.2.3.4", null, "baska"));                      // ilgisiz kişi
        var kayit = await t.Vt.SohbetYasaklari.SingleAsync();
        Assert.True(kayit.Gecerli(DateTime.Now.AddDays(gun).AddMinutes(-5)));
        if (sure != "sinirsiz") Assert.False(kayit.Gecerli(DateTime.Now.AddDays(32)));
    }

    [Fact]
    public async Task Engel_kaldirilinca_kisi_yeniden_yazabilir()
    {
        using var t = new TestVeriTabani();
        var (s, _, y, _) = KurHepsi(t);
        await s.EngelleAsync(await GorusmeAsync(t, s), t.Personel, "7", "Tehdit", null, true);
        Assert.NotNull(await y.BulAsync(Ip, null, null));
        Assert.True(await s.EngelKaldirAsync((await t.Vt.SohbetYasaklari.SingleAsync()).Id, t.Personel));
        Assert.Null(await y.BulAsync(Ip, null, null));
    }

    [Fact]
    public async Task IP_kapaliyken_ayni_agdaki_baskasi_etkilenmez_ama_uye_her_cihazda_engelli()
    {
        using var t = new TestVeriTabani();
        var (s, _, y, _) = KurHepsi(t);
        await s.EngelleAsync(await GorusmeAsync(t, s, t.Musteri.Id), t.Personel, "1", "Taciz", null, ipDahil: false);
        Assert.Null(await y.BulAsync(Ip, t.DigerMusteri.Id, "baska"));
        Assert.NotNull(await y.BulAsync("9.9.9.9", t.Musteri.Id, "baska"));
    }

    [Fact]
    public async Task Yonetim_ekibi_ve_gecersiz_sure_engellenemez()
    {
        using var t = new TestVeriTabani();
        var (s, _, _, _) = KurHepsi(t);
        t.Vt.Roles.Add(new Microsoft.AspNetCore.Identity.IdentityRole(Roller.Personel) { Id = "rp" });
        t.Vt.UserRoles.Add(new() { UserId = t.Personel.Id, RoleId = "rp" });
        await t.Vt.SaveChangesAsync();
        Assert.False((await s.EngelleAsync(await GorusmeAsync(t, s, t.Personel.Id), t.Personel, "1", "Tehdit", null, true)).Tamam);
        Assert.False((await s.EngelleAsync(await GorusmeAsync(t, s), t.Personel, "9999", "Tehdit", null, true)).Tamam);
        Assert.Equal(0, await t.Vt.SohbetYasaklari.CountAsync());
    }

    [Theory]
    [InlineData("85.105.10.20", true)]
    [InlineData("2a02:4e0:1234:5678::/64", true)]
    [InlineData("10.0.4.7", false)]            // Render'ın iç adresi: engellenirse HERKES engellenir
    [InlineData("127.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("172.68.10.10", false)]        // Cloudflare
    [InlineData("2606:4700:1:2::/64", false)]  // Cloudflare
    [InlineData("100.70.1.1", false)]          // operatör paylaşımlı (CGNAT)
    [InlineData("bilinmiyor", false)]
    [InlineData(null, false)]
    public void Paylasimli_ya_da_belirsiz_adres_IP_olarak_engellenmez(string? ip, bool beklenen) => Assert.Equal(beklenen, YasakServisi.IpEngellenebilir(ip));

    // ------------------------------------------------------------------ HAZIR SORULAR
    [Fact]
    public async Task Hazir_sorularda_yer_tutucu_kalmaz_ve_asistan_yazim_hatasiyla_da_bulur()
    {
        using var t = new TestVeriTabani();
        var (s, _, _, sorular) = KurHepsi(t);
        await Guncellemeler.UygulaAsync(t.Vt, NullLogger.Instance);
        var liste = await sorular.ListeAsync();
        Assert.True(liste.Count >= 25);
        Assert.All(liste, x => Assert.DoesNotContain("{", x.Cevap));
        Assert.All(liste.Where(x => x.DugmeAdres != null), x => Assert.StartsWith("/", x.DugmeAdres));

        var g = await s.BaslatAsync(SohbetServisi.YeniAnahtar(), null);
        foreach (var (yazi, beklenen) in new[] { ("bebek koltugu", "Ek hizmetler"), ("talebim onaylanmadı hala", "onay"), ("aküm bitti yolda kaldım", "") })
        {
            await s.MusteriMesajiAsync(g, yazi, "/");
            if (beklenen.Length > 0) Assert.Equal(0, g.AnlasilmayanSayisi);
        }
        Assert.True(AsistanServisi.Yakin("depzito", "depozito"));
        Assert.True(AsistanServisi.Yakin("iptali", "iptal"));
        Assert.False(AsistanServisi.Yakin("araba", "ara"));
        Assert.Equal("Depozito ne kadar, ne zaman iade edilir?", (await sorular.AraAsync(["depzito"]))[0].Soru.Soru);
    }

    [Fact]
    public void Engel_bilgisi_KVKK_metinlerinde_yaziyor_ve_eski_cumleler_dogru_eslesiyor()
    {
        var metin = string.Join("\n", KvkkMetinleri.Sayfalar().Select(x => x.Icerik));
        Assert.All(KvkkMetinleri.EngelDegisiklikleri, e => Assert.Contains(e.Yeni, metin));
    }

    [Fact]
    public async Task Asistan_iki_kez_anlamazsa_temsilciye_duser_ve_sadece_bir_temsilci_ustlenir()
    {
        using var t = new TestVeriTabani();
        var (s, merkez) = Kur(t);
        var g = await s.BaslatAsync(SohbetServisi.YeniAnahtar(), null);
        await s.MusteriMesajiAsync(g, "asdf qwer zxcv poiu", "/Araclar");
        Assert.Equal(SohbetDurumu.Asistan, g.Durum);
        await s.MusteriMesajiAsync(g, "lkjh mnbv cxzq rewq", "/Araclar");
        Assert.Equal(SohbetDurumu.Bekliyor, g.Durum);

        var onceki = merkez.Surum(SohbetMerkezi.Panel);
        Assert.True(await s.UstlenAsync(g.Id, t.Personel));
        Assert.False(await s.UstlenAsync(g.Id, t.DigerMusteri));   // ikinci kişi alamaz
        Assert.True(merkez.Surum(SohbetMerkezi.Panel) > onceki);   // panele haber gitti
    }

    [Fact]
    public async Task Baskasinin_sohbeti_acilamaz()
    {
        using var t = new TestVeriTabani();
        var (s, _) = Kur(t);
        var anahtar = SohbetServisi.YeniAnahtar();
        await s.BaslatAsync(anahtar, t.Musteri.Id);
        Assert.NotNull(await s.BulAsync(anahtar, t.Musteri.Id));
        Assert.Null(await s.BulAsync(anahtar, null));                  // çıkış yapılmış ortak bilgisayar
        Assert.Null(await s.BulAsync(anahtar, t.DigerMusteri.Id));     // başka üye
        Assert.Null(await s.BulAsync(SohbetServisi.YeniAnahtar(), t.Musteri.Id));
        Assert.Null(await s.BulAsync("' OR 1=1 --", null));
        Assert.DoesNotContain(anahtar, (await t.Vt.SohbetGorusmeleri.SingleAsync()).AnahtarOzeti);   // anahtarın kendisi saklanmaz
    }

    [Fact]
    public async Task Eski_gorusmeler_saklama_suresi_dolunca_silinir()
    {
        using var t = new TestVeriTabani();
        var (s, _) = Kur(t);
        var g = await s.BaslatAsync(SohbetServisi.YeniAnahtar(), null);
        g.SonMesajTarihi = DateTime.Now.AddDays(-SohbetServisi.SaklamaGunu - 1);
        await t.Vt.SaveChangesAsync();
        Assert.Equal(1, await SohbetServisi.EskileriSilAsync(t.Vt, default));
        Assert.Equal(0, await t.Vt.SohbetMesajlari.CountAsync());
    }

    [Fact]
    public async Task Merkez_degisiklik_yoksa_bekler_varsa_hemen_doner()
    {
        var m = new SohbetMerkezi();
        Assert.False(await m.BekleAsync(1, m.Surum(1), TimeSpan.FromMilliseconds(50), default));
        var bekleme = m.BekleAsync(1, m.Surum(1), TimeSpan.FromSeconds(5), default);
        m.Degisti(1);
        Assert.True(await bekleme);
        Assert.True(await m.BekleAsync(1, 0, TimeSpan.FromSeconds(5), default));   // eski sürümle gelen hemen döner
    }

    // ------------------------------------------------------------------ CİHAZA İNDİRME (wwwroot/sw.js)
    private static Regex SwKurali(string ad)
    {
        // sw.js'teki JavaScript düzenli ifadesi (/.../i) okunup aynısı .NET'te denenir
        var m = Regex.Match(File.ReadAllText(Path.Combine(Kok(), "wwwroot", "sw.js")), $@"const {ad} = /(.+?)/i;");
        Assert.True(m.Success, ad + " sw.js'te bulunamadı");
        return new Regex(m.Groups[1].Value.Replace(@"\/", "/"), RegexOptions.IgnoreCase);
    }

    [Theory]
    [InlineData("/", true)]
    [InlineData("/Araclar", true)]
    [InlineData("/Araclar/Detay/12", true)]
    [InlineData("/Sayfa/kvkk-aydinlatma", true)]
    [InlineData("/Hesap/Giris", false)]
    [InlineData("/Hesap/Kayit", false)]
    [InlineData("/Profil", false)]
    [InlineData("/Profil/Verilerim", false)]
    [InlineData("/Rezervasyon/Yeni", false)]
    [InlineData("/Yonetim", false)]
    [InlineData("/Yonetim/Musteriler", false)]
    [InlineData("/Sohbet/Durum", false)]
    [InlineData("/api/fiyat", false)]
    [InlineData("/Araclar/Detay/12/../../Profil", false)]
    [InlineData("/Araclar/Baska", false)]
    public void Cihaza_sadece_herkese_acik_sayfalar_saklanir(string yol, bool saklanir)
        => Assert.Equal(saklanir, SwKurali("SAYFA_YOLU").IsMatch(yol));

    [Fact]
    public void Cikis_formlari_saklanan_sayfada_calisir()
    {
        // Saklanan sayfalarda form anahtarı olursa ASP.NET sayfaya "no-store" koyar ve sayfa cihaza inmez;
        // çıkış bu yüzden anahtarsız, "aynı siteden mi" kontrolüyle korunur (HesapController.Cikis)
        foreach (var dosya in new[] { "_Layout.cshtml", "_MobilMenu.cshtml" })
        {
            var sablon = File.ReadAllText(Path.Combine(Kok(), "Views", "Shared", dosya));
            Assert.Contains(@"asp-action=""Cikis"" method=""post"" asp-antiforgery=""false""", sablon);
        }
    }

    [Theory]
    [InlineData("same-origin", null, true)]
    [InlineData("none", null, true)]
    [InlineData("cross-site", null, false)]
    [InlineData("same-site", null, false)]
    [InlineData(null, "https://automarket.ardcek.com", true)]
    [InlineData(null, "https://kotu-site.com", false)]
    [InlineData(null, null, false)]
    public void Cikis_baska_siteden_gonderilemez(string? fetchSite, string? koken, bool beklenen)
    {
        var istek = new DefaultHttpContext().Request;
        istek.Host = new HostString("automarket.ardcek.com");
        if (fetchSite != null) istek.Headers["Sec-Fetch-Site"] = fetchSite;
        if (koken != null) istek.Headers.Origin = koken;
        Assert.Equal(beklenen, Guvenlik.AyniSitedenMi(istek));
    }

    // ------------------------------------------------------------------ VİTRİN ÖNBELLEĞİ VE AYARLAR
    [Theory]
    [InlineData("/Araclar?MarkaId=3", true)]
    [InlineData("/Araclar?KategoriId=2&Sayfa=2&Siralama=fiyat-artan", true)]
    [InlineData("/Araclar?MarkaId=3&KategoriId=2", false)]
    [InlineData("/Araclar/Detay/5?AlisSubeId=1", false)]
    [InlineData("/Sayfa/sss", true)]
    [InlineData("/Hesap/Giris", false)]
    [InlineData("/Profil", false)]
    public void Isitici_sadece_herkese_acik_tek_filtreli_sayfalari_uretir(string adres, bool beklenen)
        => Assert.Equal(beklenen, VitrinIsitici.TakipEdilir(adres));

    [Fact]
    public void Sunucu_ve_tarayici_ayni_sayfa_kuralini_kullanir()
    {
        foreach (var yol in new[] { "/", "/Araclar", "/Araclar/Detay/7", "/Sayfa/kvkk", "/Hesap/Giris", "/Profil", "/Yonetim", "/Araclar/Baska" })
            Assert.Equal(SwKurali("SAYFA_YOLU").IsMatch(yol), VitrinOnbellegi.Yol().IsMatch(yol));
    }

    [Fact]
    public void Gizli_cerezli_cevap_onbellege_girmez_bildirim_silme_girer()
    {
        Assert.True(VitrinOnbellegi.CerezlerZararsiz(default));
        Assert.True(VitrinOnbellegi.CerezlerZararsiz(".AspNetCore.Mvc.CookieTempDataProvider=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; samesite=lax; httponly"));
        Assert.False(VitrinOnbellegi.CerezlerZararsiz(".AspNetCore.Antiforgery.x=CfDJ8abc; path=/; samesite=strict; httponly"));
        Assert.False(VitrinOnbellegi.CerezlerZararsiz(".AspNetCore.Mvc.CookieTempDataProvider=CfDJ8dolu; path=/"));
    }

    [Fact]
    public void Ayarlarda_bos_birakilan_zorunlu_metin_kaydedilebilir()
    {
        var form = new SiteAyarlari { VeriSorumlusuUnvani = null!, InstagramAdresi = null };
        AracKiralama.Areas.Yonetim.Controllers.AyarlarController.BoslariDoldur(form);
        Assert.Equal("", form.VeriSorumlusuUnvani);   // zorunlu alan: boş yazı
        Assert.Null(form.InstagramAdresi);            // isteğe bağlı alan (string?): olduğu gibi
    }
}
