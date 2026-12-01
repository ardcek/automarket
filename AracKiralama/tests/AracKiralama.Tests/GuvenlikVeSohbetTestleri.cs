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
        Assert.Equal(3, await t.Vt.SistemKayitlari.CountAsync());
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

    private static (SohbetServisi Sohbet, SohbetMerkezi Merkez) Kur(TestVeriTabani t)
    {
        var kap = new ServiceCollection().AddSingleton(t.Vt).BuildServiceProvider();
        var icerik = new IcerikServisi(kap.GetRequiredService<IServiceScopeFactory>(), new HttpContextAccessor(), new TaslakServisi());
        var merkez = new SohbetMerkezi();
        return (new SohbetServisi(t.Vt, merkez, new AsistanServisi(t.Vt, icerik, t.Ayarlar), t.Ayarlar), merkez);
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
}
