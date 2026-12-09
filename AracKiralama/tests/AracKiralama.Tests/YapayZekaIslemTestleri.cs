// ============================================================================
// YAPAY ZEKÂ İŞLEM TESTLERİ: asistanın yeni işlemleri (araç, tanım, sayfa, yardım sorusu,
// rezervasyon, kullanıcı, veri sorguları) doğrulanır, uygulanır ve GERİ ALINIR.
// Gerçek bir yapay zekâ modeli gerekmez: modelin yazacağı JSON elle verilir.
// Her testte "geri al"dan sonra veritabanının eski haline döndüğü kontrol edilir.
// ============================================================================
using System.Text.Json.Nodes;
using AracKiralama.Modeller;
using AracKiralama.Servisler;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Testler;

public class YapayZekaIslemTestleri : IDisposable
{
    private readonly TestVeriTabani _t = new();
    private readonly PanelIslemleri _panel;
    private readonly Kullanici _superAdmin;

    public YapayZekaIslemTestleri()
    {
        _t.Vt.SiteAyarlari.Add(new SiteAyarlari());
        _t.Vt.YakitTurleri.Add(new YakitTuru { Ad = "Dizel" });
        _t.Vt.VitesTurleri.Add(new VitesTuru { Ad = "Otomatik" });
        // Roller: Personel hesabı Personel, ayrıca bir Süper Admin (asistan ona hiçbir şey yapamamalı)
        foreach (var rol in new[] { Roller.SuperAdmin, Roller.Admin, Roller.Personel, Roller.Musteri })
            _t.Vt.Roles.Add(new IdentityRole(rol) { NormalizedName = rol.ToUpperInvariant() });
        _superAdmin = new Kullanici { UserName = "sa@test.com", Email = "sa@test.com", Ad = "Süper", Soyad = "Yönetici" };
        _t.Vt.Users.Add(_superAdmin);
        _t.Vt.SaveChanges();
        RolVer(_superAdmin.Id, Roller.SuperAdmin);
        RolVer(_t.Personel.Id, Roller.Personel);
        RolVer(_t.Musteri.Id, Roller.Musteri);
        _panel = new PanelIslemleri(_t.Vt, new IcerikServisi(null!, null!, new TaslakServisi()));
    }

    private void RolVer(string kullaniciId, string rol)
    {
        _t.Vt.UserRoles.Add(new IdentityUserRole<string> { UserId = kullaniciId, RoleId = _t.Vt.Roles.Single(r => r.Name == rol).Id });
        _t.Vt.SaveChanges();
    }

    public void Dispose() => _t.Dispose();

    private static JsonArray Json(string metin) => JsonNode.Parse(metin)!.AsArray();

    /// <summary>Doğrular (hata olmamalı), uygular, geri alır.</summary>
    private async Task<YapayZekaKaydi> UygulaAsync(string json, string? kullaniciId = null)
    {
        var kartlar = await _panel.DogrulaAsync(Json(json), kullaniciId);
        Assert.All(kartlar, k => Assert.Empty(k.Hatalar));
        var kayit = await _panel.UygulaAsync(Json(json), "test", null, "sa@test.com", "test", 0, kullaniciId);
        _t.Vt.ChangeTracker.Clear();
        return kayit;
    }

    private async Task GeriAlAsync(YapayZekaKaydi kayit, string? kullaniciId = null)
    {
        await _panel.GeriAlAsync(await _t.Vt.YapayZekaKayitlari.SingleAsync(k => k.Id == kayit.Id), kullaniciId);
        _t.Vt.ChangeTracker.Clear();
    }

    // ===================== Altyapı =====================

    [Fact]
    public void Sema_her_islem_icin_tek_ve_gecerli()
    {
        var turler = PanelIslemleri.Hepsi.Select(i => i.Tur).ToList();
        Assert.Equal(turler.Count, turler.Distinct().Count());   // aynı adla iki işlem yok
        foreach (var islem in PanelIslemleri.Hepsi)
        {
            var (ozellikler, zorunlular) = islem.Parametreler();
            Assert.All(zorunlular, z => Assert.True(ozellikler.ContainsKey(z), $"{islem.Tur}: zorunlu {z} şemada yok"));
            Assert.False(string.IsNullOrWhiteSpace(islem.Aciklama));
        }
        var sema = PanelIslemleri.Sema();
        Assert.Equal(PanelIslemleri.Hepsi.Length, sema["properties"]!["islemler"]!["items"]!["anyOf"]!.AsArray().Count);
        Assert.Contains("dusunce", sema["required"]!.AsArray().Select(x => x!.ToString()));
    }

    [Theory]
    [InlineData("1.250", 1250)]
    [InlineData("1.250,5", 1250.5)]
    [InlineData("%15", 15)]
    [InlineData("15,5", 15.5)]
    [InlineData("2100 TL", 2100)]
    [InlineData("1800₺", 1800)]
    public void Sayi_turkce_yazimi_okur(string yazi, double beklenen)
        => Assert.Equal((decimal)beklenen, PanelIslemi.Sayi(new JsonObject { ["x"] = yazi }, "x"));

    [Fact]
    public void Esle_turkce_harf_ve_eksik_yazimi_bulur_ve_duzeltir()
    {
        var kategoriler = _t.Vt.Kategoriler.ToList();
        var p = new JsonObject { ["k"] = "luks" };
        Assert.Equal("Lüks", PanelIslemi.Esle(p, "k", kategoriler, k => k.Ad)!.Ad);
        Assert.Equal("Lüks", p["k"]!.ToString());                       // kartta doğru yazılış görünür
        Assert.Equal("Ekonomik", PanelIslemi.Esle(new JsonObject { ["k"] = "Ekonomi" }, "k", kategoriler, k => k.Ad)!.Ad);
        Assert.Null(PanelIslemi.Esle(new JsonObject { ["k"] = "Uçan" }, "k", kategoriler, k => k.Ad));
        Assert.Equal("orta sinif", PanelIslemi.Sade("  Orta   Sınıf "));
    }

    [Fact]
    public async Task Sistem_mesaji_butun_islemleri_ve_durumu_icerir()
    {
        var baglam = new YapayZekaBaglami(_t.Vt, new RaporServisi(_t.Vt));
        var tam = await baglam.PanelSistemiAsync(tam: true);
        foreach (var islem in PanelIslemleri.Hepsi) Assert.Contains($"- {islem.Tur} (", tam);
        Assert.Contains("34 AB 100", tam);          // araç listesi
        Assert.Contains("ŞU AN:", tam);
        Assert.DoesNotContain("sa@test.com", tam);   // Süper Admin asistana hiç gösterilmez
        var kisa = await baglam.PanelSistemiAsync(tam: false);
        Assert.True(kisa.Length < tam.Length);
        Assert.Contains("AnaRenk", kisa);            // bütün ayarlar kısa bağlamda da var (açıklamasız)
        // Kısa bağlam her istekte aynıdır (motor önbellekte tutabilsin): saat satırı hariç
        static string SaatsizMetin(string m) => string.Join("\n", m.Split('\n').Where(s => !s.StartsWith("ŞU AN:")));
        Assert.Equal(SaatsizMetin(kisa), SaatsizMetin(await baglam.PanelSistemiAsync(tam: false)));
        Assert.DoesNotContain("dusunce", PanelIslemleri.Sema(dusunce: false)["required"]!.ToJsonString());
    }

    // ===================== Araçlar =====================

    [Fact]
    public async Task Arac_guncelle_plakayla_ve_geri_al()
    {
        var kayit = await UygulaAsync("""[{"tur":"arac_guncelle","arac":"34ab100","gunluk_fiyat":1800,"yeni_sube":"Ankara","one_cikan":true}]""");
        var arac = await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 100");
        Assert.Equal(1800, arac.GunlukFiyat);
        Assert.Equal(_t.Ankara.Id, arac.SubeId);
        Assert.True(arac.OneCikan);
        await GeriAlAsync(kayit);
        arac = await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 100");
        Assert.Equal(1000, arac.GunlukFiyat);
        Assert.Equal(_t.Istanbul.Id, arac.SubeId);
        Assert.False(arac.OneCikan);
    }

    [Fact]
    public async Task Birden_cok_araci_etkileyen_islem_riskli_sayilir()
    {
        var kartlar = await _panel.DogrulaAsync(Json("""[{"tur":"arac_guncelle","marka":"Renault","depozito":5000},{"tur":"arac_guncelle","arac":"Clio","renk":"Kırmızı"},{"tur":"arac_fiyati_degistir","yuzde":10}]"""));
        Assert.True(kartlar[0].Riskli);    // 2 araç
        Assert.False(kartlar[1].Riskli);   // tek araç
        Assert.True(kartlar[2].Riskli);    // bütün araçlar
        Assert.All(kartlar, k => Assert.Empty(k.Hatalar));
    }

    [Fact]
    public async Task Arac_ekle_benzerinden_bilgi_alir_ve_geri_alinir()
    {
        var kayit = await UygulaAsync("""[{"tur":"arac_ekle","plaka":"06ab999","marka":"renault","model":"Clio","yil":2025,"kategori":"Ekonomi","gunluk_fiyat":"1.250"}]""");
        var arac = await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "06 AB 999");
        Assert.Equal(1250, arac.GunlukFiyat);
        Assert.Equal(_t.Ekonomik.KategoriId, arac.KategoriId);
        Assert.Equal(_t.Ekonomik.YakitTuruId, arac.YakitTuruId);     // filodaki Clio'dan
        await GeriAlAsync(kayit);
        Assert.False(await _t.Vt.Araclar.AnyAsync(a => a.Plaka == "06 AB 999"));
    }

    [Fact]
    public async Task Arac_ekle_ayni_plaka_ve_olmayan_marka_hata_verir()
    {
        var kartlar = await _panel.DogrulaAsync(Json("""[{"tur":"arac_ekle","plaka":"34 AB 100","marka":"Toyota","model":"Corolla","yil":2025,"kategori":"Ekonomik","gunluk_fiyat":2000}]"""));
        Assert.Contains(kartlar[0].Hatalar, h => h.Contains("zaten var"));
        Assert.Contains(kartlar[0].Hatalar, h => h.Contains("marka"));
        // Aynı istekte önce marka eklenirse olur
        kartlar = await _panel.DogrulaAsync(Json("""[{"tur":"marka_ekle","ad":"Toyota"},{"tur":"arac_ekle","plaka":"06 TYT 25","marka":"Toyota","model":"Corolla","yil":2025,"kategori":"Ekonomik","gunluk_fiyat":2000}]"""));
        Assert.All(kartlar, k => Assert.Empty(k.Hatalar));
    }

    [Fact]
    public async Task Gecmisi_olmayan_arac_silinir_gecmisli_pasif_olur_ve_ikisi_de_geri_gelir()
    {
        _t.RezervasyonEkle(_t.Luks, _t.Musteri, DateTime.Today.AddDays(-20), DateTime.Today.AddDays(-18), RezervasyonDurumu.Tamamlandi);
        var kayit = await UygulaAsync("""[{"tur":"arac_sil","arac":"34 AB 100"},{"tur":"arac_sil","arac":"34 AB 200"}]""");
        Assert.False(await _t.Vt.Araclar.AnyAsync(a => a.Plaka == "34 AB 100"));
        Assert.Equal(AracDurumu.Pasif, (await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 200")).Durum);
        await GeriAlAsync(kayit);
        Assert.Equal(_t.Ekonomik.Id, (await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 100")).Id);   // aynı numarasıyla geri geldi
        Assert.Equal(AracDurumu.Musait, (await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 200")).Durum);
    }

    [Fact]
    public async Task Kiradaki_arac_silinemez_ve_bakima_alinamaz()
    {
        _t.RezervasyonEkle(_t.Ekonomik, _t.Musteri, DateTime.Now.AddHours(-2), DateTime.Now.AddDays(2), RezervasyonDurumu.Kirada);
        var kartlar = await _panel.DogrulaAsync(Json("""[{"tur":"arac_sil","arac":"34 AB 100"},{"tur":"bakim_ekle","arac":"34 AB 100","bakim_turu":"periyodik"}]"""));
        Assert.All(kartlar, k => Assert.NotEmpty(k.Hatalar));
    }

    [Fact]
    public async Task Bakim_ekle_araci_bakima_alir_tamamla_ve_geri_al()
    {
        var kayit = await UygulaAsync("""[{"tur":"bakim_ekle","arac":"34 AB 200","bakim_turu":"lastik","maliyet":"4.000"}]""");
        Assert.Equal(AracDurumu.Bakimda, (await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 200")).Durum);
        var tamam = await UygulaAsync("""[{"tur":"bakim_tamamla","arac":"34 AB 200"}]""");
        Assert.Equal(AracDurumu.Musait, (await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 200")).Durum);
        await GeriAlAsync(tamam);
        Assert.Equal(AracDurumu.Bakimda, (await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 200")).Durum);
        await GeriAlAsync(kayit);
        Assert.Equal(AracDurumu.Musait, (await _t.Vt.Araclar.SingleAsync(a => a.Plaka == "34 AB 200")).Durum);
        Assert.False(await _t.Vt.Bakimlar.AnyAsync());
    }

    [Fact]
    public async Task Hazir_ozellik_sablondan_gelir()
    {
        var kartlar = await _panel.DogrulaAsync(Json("""[{"tur":"arac_ozelligi_ekle","ad":"bagaj","ozellik_turu":"yazi"}]"""));
        Assert.Empty(kartlar[0].Hatalar);
        Assert.Equal("Bagaj hacmi", kartlar[0].Parametreler["ad"]!.ToString());
        Assert.Equal("sayi", kartlar[0].Parametreler["ozellik_turu"]!.ToString());   // model "yazi" dese de şablonun türü
        var kayit = await UygulaAsync("""[{"tur":"arac_ozelligi_ekle","ad":"Bagaj hacmi","ozellik_turu":"sayi"},{"tur":"arac_ozelligi_guncelle","ad":"Bagaj hacmi","kartta_goster":true}]""");
        Assert.True((await _t.Vt.AracOzellikleri.SingleAsync()).KarttaGoster);
        await GeriAlAsync(kayit);
        Assert.False(await _t.Vt.AracOzellikleri.AnyAsync());
    }

    [Fact]
    public async Task Ayni_araca_ayni_ozellik_icin_iki_deger_hata_verir()
    {
        var kartlar = await _panel.DogrulaAsync(Json("""
            [{"tur":"arac_ozelligi_ekle","ad":"Renk filtresi","ozellik_turu":"secim","secenekler":["Beyaz","Siyah"]},
             {"tur":"arac_ozellik_degeri_ver","ozellik":"Renk filtresi","deger":"Beyaz","marka":"Renault"},
             {"tur":"arac_ozellik_degeri_ver","ozellik":"Renk filtresi","deger":"Siyah","marka":"Renault"},
             {"tur":"arac_ozellik_degeri_ver","ozellik":"Renk filtresi","deger":"Siyah","arac":"34 AB 200"}]
            """));
        Assert.Empty(kartlar[1].Hatalar);
        Assert.Contains(kartlar[2].Hatalar, h => h.Contains("iki değer"));   // aynı araçlar, ikinci değer
        Assert.Contains(kartlar[3].Hatalar, h => h.Contains("iki değer"));   // 34 AB 200 de Renault
    }

    // ===================== Tanımlar =====================

    [Fact]
    public async Task Tanim_guncelle_ve_sil_kurallari()
    {
        var kartlar = await _panel.DogrulaAsync(Json("""[{"tur":"kategori_sil","ad":"Lüks"},{"tur":"sube_sil","ad":"İstanbul"},{"tur":"marka_sil","ad":"Renault"}]"""));
        Assert.All(kartlar, k => Assert.NotEmpty(k.Hatalar));   // içinde araç var
        Assert.All(kartlar, k => Assert.True(k.Riskli));

        var kayit = await UygulaAsync("""[{"tur":"kategori_guncelle","ad":"luks","en_az_yas":30,"varsayilan_depozito":20000},{"tur":"sube_guncelle","ad":"Ankara","telefon":"0312 000 00 00"},{"tur":"marka_guncelle","ad":"Renault","yeni_ad":"Renault Group"},{"tur":"ekstra_guncelle","ad":"tam kasko","gunluk_fiyat":350}]""");
        Assert.Equal(30, (await _t.Vt.Kategoriler.SingleAsync(k => k.Ad == "Lüks")).MinYas);
        Assert.Equal("0312 000 00 00", (await _t.Vt.Subeler.SingleAsync(s => s.Ad == "Ankara")).Telefon);
        Assert.True(await _t.Vt.Markalar.AnyAsync(m => m.Ad == "Renault Group"));
        Assert.Equal(350, (await _t.Vt.Ekstralar.SingleAsync()).GunlukFiyat);
        await GeriAlAsync(kayit);
        Assert.Equal(27, (await _t.Vt.Kategoriler.SingleAsync(k => k.Ad == "Lüks")).MinYas);
        Assert.Equal("-", (await _t.Vt.Subeler.SingleAsync(s => s.Ad == "Ankara")).Telefon);
        Assert.True(await _t.Vt.Markalar.AnyAsync(m => m.Ad == "Renault"));
        Assert.Equal(300, (await _t.Vt.Ekstralar.SingleAsync()).GunlukFiyat);
    }

    [Fact]
    public async Task Kullanilmis_ek_hizmet_silinmez_pasif_olur()
    {
        var r = _t.RezervasyonEkle(_t.Ekonomik, _t.Musteri, DateTime.Today.AddDays(-5), DateTime.Today.AddDays(-3), RezervasyonDurumu.Tamamlandi);
        _t.Vt.RezervasyonEkstralari.Add(new RezervasyonEkstrasi { RezervasyonId = r.Id, EkstraId = _t.Kasko.Id, GunlukFiyat = 300, Tutar = 600 });
        _t.Vt.SaveChanges();
        var kayit = await UygulaAsync("""[{"tur":"ekstra_sil","ad":"Tam Kasko"}]""");
        Assert.False((await _t.Vt.Ekstralar.SingleAsync()).Aktif);
        await GeriAlAsync(kayit);
        Assert.True((await _t.Vt.Ekstralar.SingleAsync()).Aktif);
    }

    // ===================== Kampanyalar =====================

    [Fact]
    public async Task Kampanya_kosulu_kaldirilir_ve_sil_ile_musteri_bilgisi_ayni_istekte_silinir()
    {
        var ekle = await UygulaAsync("""
            [{"tur":"musteri_bilgisi_ekle","ad":"Meslek","bilgi_turu":"secim","secenekler":["Öğrenci","Öğretmen","Emekli"]},
             {"tur":"kampanya_ekle","ad":"Öğretmen indirimi","indirim_yuzdesi":0.15,"musteri_bilgisi":"meslek","musteri_degeri":"öğretmen, emekli","kategori":"Ekonomi","en_az_gun":3}]
            """);
        var k = await _t.Vt.Kampanyalar.SingleAsync();
        Assert.Equal(0.15m, k.IndirimOrani);                 // model 0.15 yazsa da %15
        Assert.Equal("Öğretmen|Emekli", k.MusteriDegeri);     // birden çok değer, listedeki yazılış
        Assert.Equal(_t.Ekonomik.KategoriId, k.KategoriId);

        var guncelle = await UygulaAsync("""[{"tur":"kampanya_guncelle","ad":"öğretmen indirimi","indirim_yuzdesi":20,"kategori":"yok","en_az_gun":"yok"}]""");
        k = await _t.Vt.Kampanyalar.SingleAsync();
        Assert.Equal(0.20m, k.IndirimOrani);
        Assert.Null(k.KategoriId);
        Assert.Null(k.EnAzGun);
        Assert.NotNull(k.MusteriAlanId);                      // yazılmayan koşul değişmez

        // Bilgi kampanyada kullanılırken tek başına silinemez; aynı istekte önce kampanya silinirse olur
        Assert.NotEmpty((await _panel.DogrulaAsync(Json("""[{"tur":"musteri_bilgisi_sil","ad":"Meslek"}]""")))[0].Hatalar);
        var sil = await UygulaAsync("""[{"tur":"kampanya_sil","ad":"Öğretmen indirimi"},{"tur":"musteri_bilgisi_sil","ad":"Meslek"}]""");
        Assert.False(await _t.Vt.Kampanyalar.AnyAsync());
        Assert.False(await _t.Vt.MusteriAlanlari.AnyAsync());

        await GeriAlAsync(sil);
        await GeriAlAsync(guncelle);
        k = await _t.Vt.Kampanyalar.SingleAsync();
        Assert.Equal(0.15m, k.IndirimOrani);
        Assert.Equal(3, k.EnAzGun);
        await GeriAlAsync(ekle);
        Assert.False(await _t.Vt.Kampanyalar.AnyAsync());
    }

    // ===================== Sayfalar ve yardım soruları =====================

    [Fact]
    public async Task Sayfaya_soru_eklenir_sayfa_silinir_ve_geri_gelir()
    {
        _t.Vt.Sayfalar.Add(new Sayfa { Baslik = "Sıkça Sorulan Sorular", Adres = "sss", Icerik = "## Eski soru?\nCevap.", SoruCevapDuzeni = true });
        _t.Vt.SaveChanges();
        var kayit = await UygulaAsync("""[{"tur":"sayfa_guncelle","sayfa":"SSS","icerige_ekle":"## Depozito ne zaman iade edilir?\nAynı gün.","menude_goster":true}]""");
        var sayfa = await _t.Vt.Sayfalar.SingleAsync();
        Assert.EndsWith("## Depozito ne zaman iade edilir?\nAynı gün.", sayfa.Icerik);
        Assert.True(sayfa.MenudeGoster);
        await GeriAlAsync(kayit);
        sayfa = await _t.Vt.Sayfalar.SingleAsync();
        Assert.Equal("## Eski soru?\nCevap.", sayfa.Icerik);
        Assert.False(sayfa.MenudeGoster);

        var sil = await UygulaAsync("""[{"tur":"sayfa_sil","sayfa":"Sıkça Sorulan Sorular"}]""");
        Assert.False(await _t.Vt.Sayfalar.AnyAsync());
        await GeriAlAsync(sil);
        Assert.Equal("sss", (await _t.Vt.Sayfalar.SingleAsync()).Adres);
    }

    [Fact]
    public async Task Yardim_sorusu_ve_hazir_yanit_eklenir_guncellenir_silinir()
    {
        var ekle = await UygulaAsync("""[{"tur":"destek_sorusu_ekle","grup":"Ödeme","soru":"Taksit var mı?","cevap":"Evet, 3 taksit.","dugme_yazi":"Araçlar","dugme_adres":"/Araclar"},{"tur":"hazir_yanit_ekle","baslik":"Ödeme bekliyorum","metin":"Ödemenizi bekliyoruz {isim}."}]""");
        Assert.Equal("Evet, 3 taksit.", (await _t.Vt.DestekSorulari.SingleAsync()).Cevap);
        var guncelle = await UygulaAsync("""[{"tur":"destek_sorusu_guncelle","soru":"taksit var mi","cevap":"Evet, 6 taksit.","one_cikan":true}]""");
        Assert.Equal("Evet, 6 taksit.", (await _t.Vt.DestekSorulari.SingleAsync()).Cevap);
        await GeriAlAsync(guncelle);
        Assert.Equal("Evet, 3 taksit.", (await _t.Vt.DestekSorulari.SingleAsync()).Cevap);
        Assert.NotEmpty((await _panel.DogrulaAsync(Json("""[{"tur":"destek_sorusu_ekle","grup":"X","soru":"Y","cevap":"Z","dugme_adres":"https://kotu.site"}]""")))[0].Hatalar);
        await GeriAlAsync(ekle);
        Assert.False(await _t.Vt.DestekSorulari.AnyAsync());
        Assert.False(await _t.Vt.HazirYanitlar.AnyAsync());
    }

    // ===================== Rezervasyonlar =====================

    [Fact]
    public async Task Rezervasyon_onaylanir_cakisan_reddedilir_ve_ikisi_de_geri_alinir()
    {
        var bas = DateTime.Today.AddDays(5).AddHours(10);
        var r1 = _t.RezervasyonEkle(_t.Ekonomik, _t.Musteri, bas, bas.AddDays(2), RezervasyonDurumu.OnayBekliyor);
        var r2 = _t.RezervasyonEkle(_t.Ekonomik, _t.DigerMusteri, bas.AddDays(1), bas.AddDays(3), RezervasyonDurumu.OnayBekliyor);
        var kayit = await UygulaAsync($$"""[{"tur":"rezervasyon_onayla","kod":"{{r1.Kod.ToLowerInvariant()}}"}]""", _t.Personel.Id);
        Assert.Equal(RezervasyonDurumu.Onaylandi, (await _t.Vt.Rezervasyonlar.FindAsync(r1.Id))!.Durum);
        Assert.Equal(RezervasyonDurumu.Reddedildi, (await _t.Vt.Rezervasyonlar.FindAsync(r2.Id))!.Durum);   // çakışan otomatik reddedildi
        Assert.Equal(_t.Personel.Id, (await _t.Vt.Rezervasyonlar.FindAsync(r1.Id))!.IslemYapanId);
        await GeriAlAsync(kayit);
        Assert.Equal(RezervasyonDurumu.OnayBekliyor, (await _t.Vt.Rezervasyonlar.FindAsync(r1.Id))!.Durum);
        Assert.Equal(RezervasyonDurumu.OnayBekliyor, (await _t.Vt.Rezervasyonlar.FindAsync(r2.Id))!.Durum);
    }

    [Fact]
    public async Task Ayni_araca_cakisan_iki_onay_ve_gecmis_tarihli_onay_hata_verir()
    {
        var bas = DateTime.Today.AddDays(5).AddHours(10);
        var r1 = _t.RezervasyonEkle(_t.Ekonomik, _t.Musteri, bas, bas.AddDays(2), RezervasyonDurumu.OnayBekliyor);
        var r2 = _t.RezervasyonEkle(_t.Ekonomik, _t.DigerMusteri, bas.AddDays(1), bas.AddDays(3), RezervasyonDurumu.OnayBekliyor);
        var eski = _t.RezervasyonEkle(_t.Luks, _t.Musteri, DateTime.Today.AddDays(-3), DateTime.Today.AddDays(-1), RezervasyonDurumu.OnayBekliyor);
        var kartlar = await _panel.DogrulaAsync(Json($$"""[{"tur":"rezervasyon_onayla","kod":"{{r1.Kod}}"},{"tur":"rezervasyon_onayla","kod":"{{r2.Kod}}"},{"tur":"rezervasyon_onayla","kod":"{{eski.Kod}}"}]"""));
        Assert.Empty(kartlar[0].Hatalar);
        Assert.NotEmpty(kartlar[1].Hatalar);
        Assert.NotEmpty(kartlar[2].Hatalar);
        Assert.All(kartlar, k => Assert.True(k.Riskli));
    }

    [Fact]
    public async Task Rezervasyon_iptal_ve_ret_geri_alinir_durum_degistiyse_alinamaz()
    {
        var bas = DateTime.Today.AddDays(5).AddHours(10);
        var onayli = _t.RezervasyonEkle(_t.Ekonomik, _t.Musteri, bas, bas.AddDays(2), RezervasyonDurumu.Onaylandi);
        var bekleyen = _t.RezervasyonEkle(_t.Luks, _t.DigerMusteri, bas, bas.AddDays(2), RezervasyonDurumu.OnayBekliyor);
        var kayit = await UygulaAsync($$"""[{"tur":"rezervasyon_iptal","kod":"{{onayli.Kod}}","sebep":"Müşteri aradı"},{"tur":"rezervasyon_reddet","kod":"{{bekleyen.Kod}}"}]""");
        Assert.Equal(RezervasyonDurumu.IptalEdildi, (await _t.Vt.Rezervasyonlar.FindAsync(onayli.Id))!.Durum);
        Assert.Equal("Talep uygun bulunmadı.", (await _t.Vt.Rezervasyonlar.FindAsync(bekleyen.Id))!.DurumAciklamasi);
        await GeriAlAsync(kayit);
        Assert.Equal(RezervasyonDurumu.Onaylandi, (await _t.Vt.Rezervasyonlar.FindAsync(onayli.Id))!.Durum);
        Assert.Equal(RezervasyonDurumu.OnayBekliyor, (await _t.Vt.Rezervasyonlar.FindAsync(bekleyen.Id))!.Durum);

        // Onaylanıp bu arada teslim edilen rezervasyonun onayı geri alınamaz
        var onay = await UygulaAsync($$"""[{"tur":"rezervasyon_onayla","kod":"{{bekleyen.Kod}}"}]""");
        await _t.Vt.Rezervasyonlar.Where(r => r.Id == bekleyen.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.Durum, RezervasyonDurumu.Kirada));
        await Assert.ThrowsAsync<IsKuraliHatasi>(() => GeriAlAsync(onay));
    }

    // ===================== Kullanıcılar =====================

    [Fact]
    public async Task Kara_liste_yetki_dondurma_uygulanir_ve_geri_alinir()
    {
        var kayit = await UygulaAsync("""
            [{"tur":"kara_liste","kisi":"ayse@test.com","sebep":"Ödeme yapmadı"},
             {"tur":"yetki_degistir","kisi":"mehmet@test.com","rol":"Personel"},
             {"tur":"hesap_dondur","kisi":"genc@test.com"}]
            """, _superAdmin.Id);
        var ayse = await _t.Vt.Users.SingleAsync(k => k.Email == "ayse@test.com");
        Assert.True(ayse.KaraListede);
        Assert.Equal("Ödeme yapmadı", ayse.KaraListeSebebi);
        var roller = await KullaniciRolleri.RollerAsync(_t.Vt);
        Assert.Equal(Roller.Personel, roller[_t.DigerMusteri.Id]);
        Assert.True((await _t.Vt.Users.SingleAsync(k => k.Email == "genc@test.com")).Dondurulmus);

        await GeriAlAsync(kayit, _superAdmin.Id);
        Assert.False((await _t.Vt.Users.SingleAsync(k => k.Email == "ayse@test.com")).KaraListede);
        Assert.False((await KullaniciRolleri.RollerAsync(_t.Vt)).ContainsKey(_t.DigerMusteri.Id));
        Assert.False((await _t.Vt.Users.SingleAsync(k => k.Email == "genc@test.com")).Dondurulmus);
    }

    [Fact]
    public async Task Super_Admin_ve_kendi_hesabi_asistana_kapali()
    {
        var kartlar = await _panel.DogrulaAsync(Json("""
            [{"tur":"kara_liste","kisi":"sa@test.com"},
             {"tur":"hesap_dondur","kisi":"Süper Yönetici"},
             {"tur":"yetki_degistir","kisi":"personel@test.com","rol":"Musteri"}]
            """), _t.Personel.Id);
        Assert.Contains(kartlar[0].Hatalar, h => h.Contains("bulunamadı"));   // Süper Admin "yok"
        Assert.Contains(kartlar[1].Hatalar, h => h.Contains("bulunamadı"));
        Assert.Contains(kartlar[2].Hatalar, h => h.Contains("Kendi hesabınızda"));
        // Süper Admin yetkisi şemada bile yok
        Assert.DoesNotContain(Roller.SuperAdmin, new YetkiDegistir().Parametreler().Item1["rol"]!["enum"]!.AsArray().Select(x => x!.ToString()));
    }

    // ===================== Veri sorguları =====================

    [Theory]
    [InlineData("ozet")]
    [InlineData("gelir")]
    [InlineData("aylik_gelir")]
    [InlineData("rezervasyonlar")]
    [InlineData("araclar")]
    [InlineData("musteriler")]
    [InlineData("odemeler")]
    [InlineData("bakimlar")]
    [InlineData("kampanya_kullanimi")]
    public async Task Her_veri_sorgusu_calisir(string sorgu)
    {
        _t.RezervasyonEkle(_t.Ekonomik, _t.Musteri, DateTime.Today.AddDays(2), DateTime.Today.AddDays(4), RezervasyonDurumu.OnayBekliyor);
        var sorgular = new VeriSorgulari(_t.Vt, new RaporServisi(_t.Vt));
        var sonuc = await sorgular.CalistirAsync(new JsonObject { ["sorgu"] = sorgu, ["baslangic"] = DateTime.Today.AddDays(-30).ToString("yyyy-MM-dd"), ["bitis"] = DateTime.Today.AddDays(10).ToString("yyyy-MM-dd") });
        Assert.DoesNotContain("çalıştırılamadı", sonuc);
        Assert.False(string.IsNullOrWhiteSpace(sonuc));
        Assert.DoesNotContain("sa@test.com", sonuc);   // Süper Admin hiçbir listede görünmez
    }

    [Fact]
    public async Task Musait_araclar_sorgusu_dolu_araci_gostermez()
    {
        var bas = DateTime.Today.AddDays(3).AddHours(10);
        _t.RezervasyonEkle(_t.Ekonomik, _t.Musteri, bas, bas.AddDays(2), RezervasyonDurumu.Onaylandi);
        var sorgular = new VeriSorgulari(_t.Vt, new RaporServisi(_t.Vt));
        var sonuc = await sorgular.CalistirAsync(new JsonObject { ["sorgu"] = "araclar", ["baslangic"] = bas.ToString("yyyy-MM-dd"), ["bitis"] = bas.AddDays(1).ToString("yyyy-MM-dd") });
        Assert.DoesNotContain("34 AB 100", sonuc);
        Assert.Contains("34 AB 200", sonuc);
    }
}
