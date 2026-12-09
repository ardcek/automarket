// ============================================================================
// TANIM İŞLEMLERİ (Yapay Zekâ Asistanı): kategori, marka, şube, ek hizmet,
// yakıt / vites türü. Silme kuralları panelin kendisiyle aynıdır
// (Areas/Yonetim/Controllers/TanimControllerlari.cs). Altyapı: ../PanelIslemleri.cs
// ============================================================================
using System.Text.Json.Nodes;
using AracKiralama.Modeller;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

// =============================== KATEGORİLER ===============================

/// <summary>Yeni bir kategori ekler.</summary>
public class KategoriEkle : PanelIslemi
{
    public override string Tur => "kategori_ekle";
    public override string Baslik => "Kategori ekle";
    public override string Ikon => "bi-tags";
    public override string Aciklama => "Yeni bir araç kategorisi (sınıfı) ekler, örn. Elektrikli, Minibüs. en_az_yas, en_az_ehliyet_yili (sürücü şartları), varsayilan_depozito (₺), ikon isteğe bağlı.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"),
        ["en_az_yas"] = Sema("integer"),
        ["en_az_ehliyet_yili"] = Sema("integer"),
        ["varsayilan_depozito"] = Sema("number"),
        ["ikon"] = Sema("string", "Bootstrap ikon adı, örn. bi-ev-front, bi-truck"),
    }, ["ad"]);

    public static void Denetle(JsonObject p, List<string> hatalar)
    {
        if (Sayi(p, "en_az_yas") is decimal yas && yas is < 18 or > 80) hatalar.Add("En az sürücü yaşı 18-80 arası olmalı.");
        if (Sayi(p, "en_az_ehliyet_yili") is decimal e && e is < 0 or > 30) hatalar.Add("En az ehliyet yılı 0-30 arası olmalı.");
        if (Sayi(p, "varsayilan_depozito") is decimal d && d is < 0 or > 1_000_000) hatalar.Add("Depozito 0 ile 1.000.000 ₺ arası olmalı.");
        if (Yazi(p, "ikon") is string ikon && !ikon.StartsWith("bi-")) hatalar.Add("İkon \"bi-\" ile başlamalı (örn. bi-truck).");
    }

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ad = Yazi(p, "ad");
        if (ad == null) hatalar.Add("Kategori adı boş olamaz.");
        else if (ad.Length > 50) hatalar.Add("Kategori adı en fazla 50 karakter.");
        else if (b.KategoriVar(ad)) hatalar.Add($"\"{ad}\" kategorisi zaten var.");
        else b.YeniKategoriler.Add(ad);
        Denetle(p, hatalar);
        return Task.FromResult($"\"{ad}\" · en az {Sayi(p, "en_az_yas") ?? 21:0} yaş, {Sayi(p, "en_az_ehliyet_yili") ?? 1:0} yıl ehliyet · depozito {Bicim.Para(Sayi(p, "varsayilan_depozito") ?? 3000)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var kategori = new Kategori
        {
            Ad = Yazi(p, "ad")!, MinYas = (int)(Sayi(p, "en_az_yas") ?? 21), MinEhliyetYili = (int)(Sayi(p, "en_az_ehliyet_yili") ?? 1),
            VarsayilanDepozito = Sayi(p, "varsayilan_depozito") ?? 3000,
            Ikon = Yazi(p, "ikon") is string ikon && ikon.StartsWith("bi-") ? ikon : "bi-car-front",
            Sira = await o.Vt.Kategoriler.CountAsync() + 1,
        };
        o.Vt.Kategoriler.Add(kategori);
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", kategori.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var id = geri["eklenenId"]!.GetValue<int>();
        if (await o.Vt.Araclar.AnyAsync(a => a.KategoriId == id) || await o.Vt.Kampanyalar.AnyAsync(k => k.KategoriId == id))
            throw new IsKuraliHatasi("Bu kategoriye araç ya da kampanya bağlanmış; önce onları değiştirin.");
        await o.Vt.Kategoriler.Where(k => k.Id == id).ExecuteDeleteAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Kategoriler";
}

/// <summary>Bir kategorinin adını, sürücü şartlarını, varsayılan depozitosunu değiştirir.</summary>
public class KategoriGuncelle : PanelIslemi
{
    public override string Tur => "kategori_guncelle";
    public override string Baslik => "Kategoriyi güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "VAR OLAN bir kategoriyi değiştirir. ad: KATEGORİLER listesindeki ad. Sadece değişecek alanları yaz: yeni_ad, en_az_yas, en_az_ehliyet_yili, varsayilan_depozito, ikon.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"), ["yeni_ad"] = Sema("string"), ["en_az_yas"] = Sema("integer"), ["en_az_ehliyet_yili"] = Sema("integer"),
        ["varsayilan_depozito"] = Sema("number"), ["ikon"] = Sema("string"),
    }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var k = Esle(p, "ad", b.Kategoriler, x => x.Ad);
        if (k == null) { hatalar.Add(KampanyaKosullari.KategoriYok(Yazi(p, "ad") ?? "", b)); return Task.FromResult(""); }
        KategoriEkle.Denetle(p, hatalar);
        var degisenler = new List<string>();
        if (Yazi(p, "yeni_ad") is string yeni)
        {
            if (AdIle(b.Kategoriler.Where(x => x.Id != k.Id), x => x.Ad, yeni) != null) hatalar.Add($"\"{yeni}\" adında başka bir kategori var.");
            degisenler.Add($"ad → \"{yeni}\"");
            b.YeniKategoriler.Add(yeni);
        }
        if (Sayi(p, "en_az_yas") is decimal yas) degisenler.Add($"en az yaş {k.MinYas} → {yas:0}");
        if (Sayi(p, "en_az_ehliyet_yili") is decimal e) degisenler.Add($"en az ehliyet {k.MinEhliyetYili} → {e:0} yıl");
        if (Sayi(p, "varsayilan_depozito") is decimal d) degisenler.Add($"varsayılan depozito {Bicim.Para(k.VarsayilanDepozito)} → {Bicim.Para(d)} (var olan araçların depozitosu değişmez)");
        if (Yazi(p, "ikon") is string ikon) degisenler.Add($"ikon → {ikon}");
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış.");
        return Task.FromResult($"\"{k.Ad}\": {string.Join(", ", degisenler)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var k = AdIle(await o.Vt.Kategoriler.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", k.Id), ("eski", Anlik.Al(o.Vt, k)));
        if (Yazi(p, "yeni_ad") is string yeni) k.Ad = yeni;
        if (Sayi(p, "en_az_yas") is decimal yas) k.MinYas = (int)yas;
        if (Sayi(p, "en_az_ehliyet_yili") is decimal e) k.MinEhliyetYili = (int)e;
        if (Sayi(p, "varsayilan_depozito") is decimal d) k.VarsayilanDepozito = d;
        if (Yazi(p, "ikon") is string ikon) k.Ikon = ikon;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        if (await o.Vt.Kategoriler.FindAsync(geri["id"]!.GetValue<int>()) is not { } k) return;
        Anlik.Yukle(o.Vt, k, geri["eski"]!.AsObject());
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Kategoriler";
}

/// <summary>Bir kategoriyi siler (araç ya da kampanya bağlıysa silinmez).</summary>
public class KategoriSil : PanelIslemi
{
    public override string Tur => "kategori_sil";
    public override string Baslik => "Kategoriyi sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir kategoriyi siler. ad: KATEGORİLER listesindeki ad. İçinde araç varsa silinemez (önce araçları başka kategoriye taşı: arac_guncelle yeni_kategori).";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var k = Esle(p, "ad", b.Kategoriler, x => x.Ad);
        if (k == null) { hatalar.Add(KampanyaKosullari.KategoriYok(Yazi(p, "ad") ?? "", b)); return Task.FromResult(""); }
        var arac = b.Araclar.Count(a => a.KategoriId == k.Id);
        if (arac > 0) hatalar.Add($"\"{k.Ad}\" kategorisinde {arac} araç var; önce onları başka kategoriye taşıyın.");
        var silinecekler = MusteriBilgisiSil.SilinecekKampanyalar.GetOrCreateValue(b);
        if (b.Kampanyalar.Any(x => x.KategoriId == k.Id && !silinecekler.Contains(x.Id))) hatalar.Add($"\"{k.Ad}\" bir kampanyada koşul olarak kullanılıyor; önce kampanyayı değiştirin ya da silin.");
        return Task.FromResult($"\"{k.Ad}\" kategorisi silinecek.");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var k = AdIle(await o.Vt.Kategoriler.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("kayit", Anlik.Al(o.Vt, k)));
        o.Vt.Kategoriler.Remove(k);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.Kategoriler.Add(Anlik.Olustur<Kategori>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Kategoriler";
}

// =============================== MARKALAR ===============================

/// <summary>Yeni bir marka ekler.</summary>
public class MarkaEkle : PanelIslemi
{
    public override string Tur => "marka_ekle";
    public override string Baslik => "Marka ekle";
    public override string Ikon => "bi-award";
    public override string Aciklama => "Yeni bir araç markası ekler (örn. Toyota).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ad = Yazi(p, "ad");
        if (ad == null) hatalar.Add("Marka adı boş olamaz.");
        else if (ad.Length > 50) hatalar.Add("Marka adı en fazla 50 karakter.");
        else if (b.MarkaVar(ad)) hatalar.Add($"\"{ad}\" markası zaten var.");
        else b.YeniMarkalar.Add(ad);
        return Task.FromResult($"\"{ad}\"");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var marka = new Marka { Ad = Yazi(p, "ad")!, Sira = await o.Vt.Markalar.CountAsync() + 1 };
        o.Vt.Markalar.Add(marka);
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", marka.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var id = geri["eklenenId"]!.GetValue<int>();
        if (await o.Vt.Araclar.AnyAsync(a => a.MarkaId == id) || await o.Vt.Kampanyalar.AnyAsync(k => k.MarkaId == id))
            throw new IsKuraliHatasi("Bu markaya araç ya da kampanya bağlanmış; önce onları değiştirin.");
        await o.Vt.Markalar.Where(m => m.Id == id).ExecuteDeleteAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Markalar";
}

/// <summary>Bir markanın adını değiştirir.</summary>
public class MarkaGuncelle : PanelIslemi
{
    public override string Tur => "marka_guncelle";
    public override string Baslik => "Markanın adını değiştir";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "Var olan bir markanın adını değiştirir (örn. \"Volkswagen\" → \"VW\"). ad: MARKALAR listesindeki ad, yeni_ad.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string"), ["yeni_ad"] = Sema("string") }, ["ad", "yeni_ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var m = Esle(p, "ad", b.Markalar, x => x.Ad);
        if (m == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "marka", b.Markalar.Select(x => x.Ad))); return Task.FromResult(""); }
        var yeni = Yazi(p, "yeni_ad");
        if (yeni == null || yeni.Length > 50) hatalar.Add("Yeni ad boş olamaz (en fazla 50 karakter).");
        else if (AdIle(b.Markalar.Where(x => x.Id != m.Id), x => x.Ad, yeni) != null) hatalar.Add($"\"{yeni}\" markası zaten var.");
        else b.YeniMarkalar.Add(yeni);
        return Task.FromResult($"\"{m.Ad}\" → \"{yeni}\"");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var m = AdIle(await o.Vt.Markalar.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", m.Id), ("eskiAd", m.Ad));
        m.Ad = Yazi(p, "yeni_ad")!;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        if (await o.Vt.Markalar.FindAsync(geri["id"]!.GetValue<int>()) is { } m) { m.Ad = Yazi(geri, "eskiAd")!; await o.Vt.SaveChangesAsync(); }
    }

    public override string? Link(JsonObject p) => "/Yonetim/Markalar";
}

/// <summary>Bir markayı siler (araç ya da kampanya bağlıysa silinmez).</summary>
public class MarkaSil : PanelIslemi
{
    public override string Tur => "marka_sil";
    public override string Baslik => "Markayı sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir markayı siler. ad: MARKALAR listesindeki ad. O markadan araç varsa silinemez.";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var m = Esle(p, "ad", b.Markalar, x => x.Ad);
        if (m == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "marka", b.Markalar.Select(x => x.Ad))); return Task.FromResult(""); }
        var arac = b.Araclar.Count(a => a.MarkaId == m.Id);
        if (arac > 0) hatalar.Add($"\"{m.Ad}\" markasından {arac} araç var; silinemez.");
        var silinecekler = MusteriBilgisiSil.SilinecekKampanyalar.GetOrCreateValue(b);
        if (b.Kampanyalar.Any(x => x.MarkaId == m.Id && !silinecekler.Contains(x.Id))) hatalar.Add($"\"{m.Ad}\" bir kampanyada koşul olarak kullanılıyor.");
        return Task.FromResult($"\"{m.Ad}\" markası silinecek.");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var m = AdIle(await o.Vt.Markalar.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("kayit", Anlik.Al(o.Vt, m)));
        o.Vt.Markalar.Remove(m);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.Markalar.Add(Anlik.Olustur<Marka>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Markalar";
}

// =============================== ŞUBELER ===============================

/// <summary>Yeni bir şube ekler.</summary>
public class SubeEkle : PanelIslemi
{
    public override string Tur => "sube_ekle";
    public override string Baslik => "Şube ekle";
    public override string Ikon => "bi-buildings";
    public override string Aciklama => "Yeni bir şube (araç alma / iade noktası) ekler. ad, sehir, adres, telefon zorunlu (kullanıcı vermediyse gerçekçi bir adres / telefon uydurma; kartta boş bırak).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"), ["sehir"] = Sema("string"), ["adres"] = Sema("string"), ["telefon"] = Sema("string"),
    }, ["ad", "sehir", "adres", "telefon"]);

    public static void Denetle(JsonObject p, List<string> hatalar)
    {
        if ((Yazi(p, "ad")?.Length ?? 0) > 100) hatalar.Add("Şube adı en fazla 100 karakter.");
        if ((Yazi(p, "sehir")?.Length ?? 0) > 50) hatalar.Add("Şehir en fazla 50 karakter.");
        if ((Yazi(p, "adres")?.Length ?? 0) > 250) hatalar.Add("Adres en fazla 250 karakter.");
        if ((Yazi(p, "telefon")?.Length ?? 0) > 20) hatalar.Add("Telefon en fazla 20 karakter.");
    }

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        foreach (var (alan, ad) in new[] { ("ad", "adı"), ("sehir", "şehri"), ("adres", "adresi"), ("telefon", "telefonu") })
            if (Yazi(p, alan) == null) hatalar.Add($"Şubenin {ad} yazılmamış.");
        Denetle(p, hatalar);
        if (Yazi(p, "ad") is string sube && b.SubeVar(sube)) hatalar.Add($"\"{sube}\" şubesi zaten var.");
        else if (Yazi(p, "ad") is string yeni) b.YeniSubeler.Add(yeni);
        return Task.FromResult($"\"{Yazi(p, "ad")}\" · {Yazi(p, "sehir")} · {Yazi(p, "adres")} · {Yazi(p, "telefon")}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var sube = new Sube { Ad = Yazi(p, "ad")!, Sehir = Yazi(p, "sehir")!, Adres = Yazi(p, "adres")!, Telefon = Yazi(p, "telefon")! };
        o.Vt.Subeler.Add(sube);
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", sube.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var id = geri["eklenenId"]!.GetValue<int>();
        if (await o.Vt.Araclar.AnyAsync(a => a.SubeId == id) || await o.Vt.Rezervasyonlar.AnyAsync(r => r.AlisSubeId == id || r.IadeSubeId == id))
            throw new IsKuraliHatasi("Bu şubeye araç ya da rezervasyon bağlanmış; silinemez.");
        await o.Vt.Subeler.Where(s => s.Id == id).ExecuteDeleteAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Subeler";
}

/// <summary>Bir şubenin adını, şehrini, adresini, telefonunu değiştirir.</summary>
public class SubeGuncelle : PanelIslemi
{
    public override string Tur => "sube_guncelle";
    public override string Baslik => "Şubeyi güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "VAR OLAN bir şubeyi değiştirir. ad: ŞUBELER listesindeki ad. Sadece değişecek alanları yaz: yeni_ad, sehir, adres, telefon.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"), ["yeni_ad"] = Sema("string"), ["sehir"] = Sema("string"), ["adres"] = Sema("string"), ["telefon"] = Sema("string"),
    }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var s = Esle(p, "ad", b.Subeler, x => x.Ad);
        if (s == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "şube", b.Subeler.Select(x => x.Ad))); return Task.FromResult(""); }
        var kopya = (JsonObject)p.DeepClone();
        kopya["ad"] = Yazi(p, "yeni_ad");
        SubeEkle.Denetle(kopya, hatalar);
        var degisenler = new List<string>();
        if (Yazi(p, "yeni_ad") is string yeni)
        {
            if (AdIle(b.Subeler.Where(x => x.Id != s.Id), x => x.Ad, yeni) != null) hatalar.Add($"\"{yeni}\" şubesi zaten var.");
            degisenler.Add($"ad → \"{yeni}\"");
            b.YeniSubeler.Add(yeni);
        }
        if (Yazi(p, "sehir") is string sehir) degisenler.Add($"şehir → {sehir}");
        if (Yazi(p, "adres") is string adres) degisenler.Add($"adres → {adres}");
        if (Yazi(p, "telefon") is string tel) degisenler.Add($"telefon → {tel}");
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış.");
        return Task.FromResult($"\"{s.Ad}\": {string.Join(", ", degisenler)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var s = AdIle(await o.Vt.Subeler.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", s.Id), ("eski", Anlik.Al(o.Vt, s)));
        if (Yazi(p, "yeni_ad") is string yeni) s.Ad = yeni;
        if (Yazi(p, "sehir") is string sehir) s.Sehir = sehir;
        if (Yazi(p, "adres") is string adres) s.Adres = adres;
        if (Yazi(p, "telefon") is string tel) s.Telefon = tel;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        if (await o.Vt.Subeler.FindAsync(geri["id"]!.GetValue<int>()) is not { } s) return;
        Anlik.Yukle(o.Vt, s, geri["eski"]!.AsObject());
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Subeler";
}

/// <summary>Bir şubeyi siler (araç ya da rezervasyon bağlıysa silinmez).</summary>
public class SubeSil : PanelIslemi
{
    public override string Tur => "sube_sil";
    public override string Baslik => "Şubeyi sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir şubeyi siler. ad: ŞUBELER listesindeki ad. Şubede araç ya da şubeye ait rezervasyon varsa silinemez (önce araçları taşı: arac_guncelle yeni_sube).";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var s = Esle(p, "ad", b.Subeler, x => x.Ad);
        if (s == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "şube", b.Subeler.Select(x => x.Ad))); return ""; }
        var arac = b.Araclar.Count(a => a.SubeId == s.Id);
        if (arac > 0) hatalar.Add($"\"{s.Ad}\" şubesinde {arac} araç var; önce başka şubeye taşıyın.");
        if (await b.Vt.Rezervasyonlar.AnyAsync(r => r.AlisSubeId == s.Id || r.IadeSubeId == s.Id)) hatalar.Add($"\"{s.Ad}\" şubesine ait rezervasyon kayıtları var; silinemez.");
        return $"\"{s.Ad}\" şubesi silinecek.";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var s = AdIle(await o.Vt.Subeler.ToListAsync(), x => x.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("kayit", Anlik.Al(o.Vt, s)));
        o.Vt.Subeler.Remove(s);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        o.Vt.Subeler.Add(Anlik.Olustur<Sube>(o.Vt, geri["kayit"]!.AsObject()));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Subeler";
}

// =============================== EK HİZMETLER ===============================

/// <summary>Kiralamaya eklenebilen yeni bir ek hizmet ekler.</summary>
public class EkstraEkle : PanelIslemi
{
    public override string Tur => "ekstra_ekle";
    public override string Baslik => "Ek hizmet ekle";
    public override string Ikon => "bi-plus-square";
    public override string Aciklama => "Kiralamaya eklenebilen YENİ bir ek hizmet ekler (örn. Çocuk koltuğu, günlük 150 TL). EK HİZMETLER listesinde zaten varsa ekstra_guncelle kullan.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"),
        ["gunluk_fiyat"] = Sema("number"),
        ["aciklama"] = Sema("string"),
        ["ikon"] = Sema("string", "Bootstrap ikon adı, örn. bi-snow2"),
    }, ["ad", "gunluk_fiyat"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ad = Yazi(p, "ad");
        if (ad == null) hatalar.Add("Hizmet adı boş olamaz.");
        else if (ad.Length > 60) hatalar.Add("Hizmet adı en fazla 60 karakter.");
        else if (AdIle(b.Ekstralar, e => e.Ad, ad) != null || !b.YeniEkstralar.Add(ad)) hatalar.Add($"\"{ad}\" zaten var; değiştirmek için ekstra_guncelle kullanın.");
        if (Sayi(p, "gunluk_fiyat") is null or < 0 or > 100_000) hatalar.Add("Günlük fiyat 0 ile 100.000 arasında olmalı.");
        if ((Yazi(p, "aciklama")?.Length ?? 0) > 250) hatalar.Add("Açıklama en fazla 250 karakter.");
        return Task.FromResult($"\"{ad}\" · günlük {Bicim.Para(Sayi(p, "gunluk_fiyat") ?? 0)}");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var ekstra = new Ekstra
        {
            Ad = Yazi(p, "ad")!, GunlukFiyat = Sayi(p, "gunluk_fiyat")!.Value, Aciklama = Yazi(p, "aciklama"),
            Ikon = Yazi(p, "ikon") is string ikon && ikon.StartsWith("bi-") ? ikon : "bi-plus-circle",
        };
        o.Vt.Ekstralar.Add(ekstra);
        await o.Vt.SaveChangesAsync();
        return Geri(("eklenenId", ekstra.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var id = geri["eklenenId"]!.GetValue<int>();
        if (await o.Vt.RezervasyonEkstralari.AnyAsync(x => x.EkstraId == id))
            throw new IsKuraliHatasi("Bu hizmet bir rezervasyonda seçilmiş; silinemez (Ek Hizmetler'den pasif yapabilirsiniz).");
        await o.Vt.Ekstralar.Where(e => e.Id == id).ExecuteDeleteAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Ekstralar";
}

/// <summary>Var olan bir ek hizmetin adını, fiyatını, açıklamasını ya da yayın durumunu değiştirir.</summary>
public class EkstraGuncelle : PanelIslemi
{
    public override string Tur => "ekstra_guncelle";
    public override string Baslik => "Ek hizmeti güncelle";
    public override string Ikon => "bi-pencil-square";
    public override string Aciklama => "Var olan bir ek hizmetin günlük fiyatını, adını, açıklamasını ya da sitede görünüp görünmeyeceğini değiştirir. ad: EK HİZMETLER listesindeki ad. Sadece değişecek alanları yaz.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject
    {
        ["ad"] = Sema("string"), ["gunluk_fiyat"] = Sema("number"), ["yeni_ad"] = Sema("string"), ["aciklama"] = Sema("string"), ["aktif"] = Sema("boolean"),
    }, ["ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ekstra = Esle(p, "ad", b.Ekstralar, e => e.Ad);
        if (ekstra == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "ek hizmet", b.Ekstralar.Select(e => e.Ad))); return Task.FromResult(""); }
        var degisenler = new List<string>();
        if (Sayi(p, "gunluk_fiyat") is decimal fiyat)
        {
            if (fiyat is < 0 or > 100_000) hatalar.Add("Günlük fiyat 0 ile 100.000 arasında olmalı.");
            degisenler.Add(fiyat == ekstra.GunlukFiyat ? $"günlük zaten {Bicim.Para(fiyat)} (değişiklik yok)" : $"günlük {Bicim.Para(ekstra.GunlukFiyat)} → {Bicim.Para(fiyat)}");
        }
        if (Yazi(p, "yeni_ad") is string yeniAd)
        {
            if (AdIle(b.Ekstralar.Where(e => e.Id != ekstra.Id), e => e.Ad, yeniAd) != null) hatalar.Add($"\"{yeniAd}\" adında başka bir hizmet var.");
            degisenler.Add($"ad → \"{yeniAd}\"");
        }
        if (Yazi(p, "aciklama") is string acik) { if (acik.Length > 250) hatalar.Add("Açıklama en fazla 250 karakter."); degisenler.Add($"açıklama → {Tirnak(acik, 50)}"); }
        if (EvetMi(p, "aktif") is bool aktif) degisenler.Add(aktif ? "sitede görünecek" : "sitede gizlenecek");
        if (degisenler.Count == 0) hatalar.Add("Değişecek bir şey yazılmamış (fiyat, ad, açıklama ya da aktif).");
        var ozet = $"\"{ekstra.Ad}\": {string.Join(", ", degisenler)}";
        return Task.FromResult(degisenler.Count > 1 ? ozet.Replace(" (değişiklik yok)", "") : ozet);
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var ekstra = AdIle(await o.Vt.Ekstralar.ToListAsync(), e => e.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("id", ekstra.Id), ("eski", Anlik.Al(o.Vt, ekstra)));
        if (Sayi(p, "gunluk_fiyat") is decimal fiyat) ekstra.GunlukFiyat = fiyat;
        if (Yazi(p, "yeni_ad") is string yeniAd) ekstra.Ad = yeniAd;
        if (Yazi(p, "aciklama") is string acik) ekstra.Aciklama = acik;
        if (EvetMi(p, "aktif") is bool aktif) ekstra.Aktif = aktif;
        await o.Vt.SaveChangesAsync();   // UPDATE "Ekstralar" SET ...
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var ekstra = await o.Vt.Ekstralar.FindAsync(geri["id"]!.GetValue<int>());
        if (ekstra == null) return;
        if (geri["eski"] is JsonObject eski) Anlik.Yukle(o.Vt, ekstra, eski);
        else
        {
            // Eski sürümün kaydı
            ekstra.Ad = Yazi(geri, "ad")!;
            ekstra.GunlukFiyat = geri["fiyat"]!.GetValue<decimal>();
            ekstra.Aktif = geri["aktif"]!.GetValue<bool>();
        }
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Ekstralar";
}

/// <summary>Bir ek hizmeti siler; geçmiş rezervasyonlarda kullanıldıysa pasif yapar.</summary>
public class EkstraSil : PanelIslemi
{
    public override string Tur => "ekstra_sil";
    public override string Baslik => "Ek hizmeti sil";
    public override string Ikon => "bi-trash";
    public override string Aciklama => "Bir ek hizmeti siler. ad: EK HİZMETLER listesindeki ad. Geçmiş rezervasyonlarda kullanıldıysa silinmez, pasif yapılır.";
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["ad"] = Sema("string") }, ["ad"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ekstra = Esle(p, "ad", b.Ekstralar, e => e.Ad);
        if (ekstra == null) { hatalar.Add(YokHatasi(Yazi(p, "ad"), "ek hizmet", b.Ekstralar.Select(e => e.Ad))); return ""; }
        var kullanildi = await b.Vt.RezervasyonEkstralari.AnyAsync(x => x.EkstraId == ekstra.Id);
        return kullanildi ? $"\"{ekstra.Ad}\" geçmiş rezervasyonlarda kullanıldığı için silinmeyecek, pasif yapılacak." : $"\"{ekstra.Ad}\" silinecek.";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var ekstra = AdIle(await o.Vt.Ekstralar.ToListAsync(), e => e.Ad, Yazi(p, "ad"))!;
        var geri = Geri(("kayit", Anlik.Al(o.Vt, ekstra)));
        if (await o.Vt.RezervasyonEkstralari.AnyAsync(x => x.EkstraId == ekstra.Id)) { ekstra.Aktif = false; geri["pasif"] = true; }
        else o.Vt.Ekstralar.Remove(ekstra);
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var kayit = geri["kayit"]!.AsObject();
        if (geri["pasif"] != null)
        {
            if (await o.Vt.Ekstralar.FindAsync(kayit["Id"]!.GetValue<int>()) is { } e) Anlik.Yukle(o.Vt, e, kayit);
        }
        else o.Vt.Ekstralar.Add(Anlik.Olustur<Ekstra>(o.Vt, kayit));
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Ekstralar";
}

// =============================== YAKIT / VİTES TÜRLERİ ===============================

/// <summary>Yeni bir yakıt ya da vites türü ekler (örn. "Hidrojen", "Yarı otomatik").</summary>
public class SecenekEkle : PanelIslemi
{
    public override string Tur => "yakit_vites_ekle";
    public override string Baslik => "Yakıt / vites türü ekle";
    public override string Ikon => "bi-fuel-pump";
    public override string Aciklama => "Yeni bir yakıt türü ya da vites türü ekler. liste: yakit / vites, ad: yeni türün adı (örn. Hidrojen, Yarı otomatik).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["liste"] = Secim("yakit", "vites"), ["ad"] = Sema("string") }, ["liste", "ad"]);

    public override Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var ad = Yazi(p, "ad");
        var yakit = Yazi(p, "liste") != "vites";
        if (ad == null || ad.Length > 30) hatalar.Add("Ad boş olamaz (en fazla 30 karakter).");
        else if (yakit ? AdIle(b.Yakitlar, y => y.Ad, ad) != null : AdIle(b.Vitesler, v => v.Ad, ad) != null) hatalar.Add($"\"{ad}\" zaten var.");
        return Task.FromResult($"{(yakit ? "Yakıt" : "Vites")} türü: \"{ad}\"");
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        if (Yazi(p, "liste") == "vites")
        {
            var v = new VitesTuru { Ad = Yazi(p, "ad")!, Sira = await o.Vt.VitesTurleri.CountAsync() + 1 };
            o.Vt.VitesTurleri.Add(v);
            await o.Vt.SaveChangesAsync();
            return Geri(("vitesId", v.Id));
        }
        var y = new YakitTuru { Ad = Yazi(p, "ad")!, Sira = await o.Vt.YakitTurleri.CountAsync() + 1 };
        o.Vt.YakitTurleri.Add(y);
        await o.Vt.SaveChangesAsync();
        return Geri(("yakitId", y.Id));
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        if (GeriSayi(geri, "vitesId") is int vid)
        {
            if (await o.Vt.Araclar.AnyAsync(a => a.VitesTuruId == vid)) throw new IsKuraliHatasi("Bu vites türünde araç var; geri alınamaz.");
            await o.Vt.VitesTurleri.Where(v => v.Id == vid).ExecuteDeleteAsync();
        }
        else if (GeriSayi(geri, "yakitId") is int yid)
        {
            if (await o.Vt.Araclar.AnyAsync(a => a.YakitTuruId == yid)) throw new IsKuraliHatasi("Bu yakıt türünde araç var; geri alınamaz.");
            await o.Vt.YakitTurleri.Where(y => y.Id == yid).ExecuteDeleteAsync();
        }
    }

    public override string? Link(JsonObject p) => "/Yonetim/Secenekler";
}
