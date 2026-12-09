// ============================================================================
// REZERVASYON İŞLEMLERİ (Yapay Zekâ Asistanı): onayla, reddet, iptal et.
// Kurallar Servisler/RezervasyonServisi.cs ile aynıdır (durum geçişleri, müsaitlik,
// onaylanınca çakışan bekleyen talepler otomatik reddedilir). Hepsi "riskli" sayılır:
// "hemen uygula" açık olsa bile kullanıcı karta bakıp onaylar. Geri alınabilir
// (durum değişmediyse: örn. onaylanan rezervasyon bu arada teslim edildiyse geri alınamaz).
// ============================================================================
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using AracKiralama.Modeller;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

/// <summary>Rezervasyon işlemlerinin ortak parçaları.</summary>
public abstract class RezervasyonIslemi : PanelIslemi
{
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;
    public override string? Link(JsonObject p) => GeriSayi(p, "_id") is int id ? $"/Yonetim/Rezervasyonlar/Detay/{id}" : "/Yonetim/Rezervasyonlar";

    /// <summary>Aynı istekte işlenen rezervasyonlar (aynı rezervasyona iki işlem yazılmasın).</summary>
    protected static readonly ConditionalWeakTable<PlanBaglami, List<Rezervasyon>> Islenenler = new();

    /// <summary>Rezervasyonu bulur, aynı istekte ikinci kez işlenmesini engeller, kartta görünecek kısa bilgiyi döndürür.</summary>
    protected static async Task<(Rezervasyon? R, string Bilgi)> BulAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var r = await b.RezervasyonBulAsync(Yazi(p, "kod"), hatalar);
        if (r == null) return (null, Yazi(p, "kod") ?? "");
        p["kod"] = r.Kod;
        p["_id"] = r.Id;
        var islenen = Islenenler.GetOrCreateValue(b);
        if (islenen.Any(x => x.Id == r.Id)) hatalar.Add($"{r.Kod} bu istekte zaten işleniyor.");
        islenen.Add(r);
        return (r, $"{r.Kod} · {r.Musteri?.TamAd} · {r.Arac?.TamAd} ({r.Arac?.Plaka}) · {Bicim.TarihSaat(r.BaslangicTarihi)} – {Bicim.TarihSaat(r.BitisTarihi)} · {Bicim.Para(r.ToplamTutar)} · şu an: {r.Durum.Ad()}");
    }

    protected static JsonObject Durumu(Rezervasyon r) => new()
    {
        ["id"] = r.Id, ["durum"] = r.Durum.ToString(), ["aciklama"] = r.DurumAciklamasi, ["islemYapan"] = r.IslemYapanId, ["iptalUcreti"] = r.IptalUcreti,
    };

    /// <summary>Kaydedilmiş durumu geri yükler; rezervasyon bu arada başka bir duruma geçtiyse geri alınamaz.</summary>
    protected static async Task DurumuGeriYukleAsync(IslemOrtami o, JsonObject eski, RezervasyonDurumu simdikiOlmali)
    {
        var r = await o.Vt.Rezervasyonlar.FindAsync(eski["id"]!.GetValue<int>());
        if (r == null) return;
        if (r.Durum != simdikiOlmali)
            throw new IsKuraliHatasi($"{r.Kod} bu arada \"{r.Durum.Ad()}\" durumuna geçmiş; geri alınamaz.");
        r.Durum = Enum.Parse<RezervasyonDurumu>(Yazi(eski, "durum")!);
        r.DurumAciklamasi = Yazi(eski, "aciklama");
        r.IslemYapanId = Yazi(eski, "islemYapan");
        r.IptalUcreti = eski["iptalUcreti"]?.GetValue<decimal>() ?? 0;
    }
}

/// <summary>Bekleyen bir rezervasyon talebini onaylar.</summary>
public class RezervasyonOnayla : RezervasyonIslemi
{
    public override string Tur => "rezervasyon_onayla";
    public override string Baslik => "Rezervasyonu onayla";
    public override string Ikon => "bi-check2-circle";
    public override string Aciklama => "Onay bekleyen bir rezervasyon talebini onaylar. kod: BEKLEYEN TALEPLER listesindeki kod (örn. RZ-2026-0042). "
        + "Aynı araca aynı tarihlerde bekleyen diğer talepler otomatik reddedilir. Birden çok talep için her birine ayrı işlem yaz.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["kod"] = Sema("string") }, ["kod"]);

    /// <summary>Aynı istekte onaylanan rezervasyonlar (aynı araca çakışan iki onay verilmesin).</summary>
    private static readonly ConditionalWeakTable<PlanBaglami, List<Rezervasyon>> Onaylananlar = new();

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var (r, bilgi) = await BulAsync(p, b, hatalar);
        if (r == null) return bilgi;
        if (!RezervasyonServisi.GecisMumkun(r.Durum, RezervasyonDurumu.Onaylandi)) hatalar.Add($"\"{r.Durum.Ad()}\" durumundaki rezervasyon onaylanamaz.");
        else if (r.BaslangicTarihi < DateTime.Now.AddHours(-1)) hatalar.Add("Alış tarihi geçmiş bir talep onaylanamaz; reddedin.");
        else
        {
            if (!await new MusaitlikServisi(b.Vt).MusaitMiAsync(r.AracId, r.BaslangicTarihi, r.BitisTarihi, haricRezervasyonId: r.Id))
                hatalar.Add("Araç bu tarihlerde başka bir rezervasyona ayrılmış veya bakımda.");
            // Aynı istekte aynı araca çakışan ikinci bir onay
            var onaylananlar = Onaylananlar.GetOrCreateValue(b);
            var ayni = onaylananlar.FirstOrDefault(x => x.Id != r.Id && x.AracId == r.AracId
                && MusaitlikServisi.Cakisiyor(x.BaslangicTarihi, x.BitisTarihi, r.BaslangicTarihi, r.BitisTarihi));
            if (ayni != null) hatalar.Add($"{ayni.Kod} ile aynı araç ve çakışan tarihler; ikisi birden onaylanamaz.");
            onaylananlar.Add(r);
        }
        var cakisan = await b.Vt.Rezervasyonlar.CountAsync(x => x.Id != r.Id && x.AracId == r.AracId && x.Durum == RezervasyonDurumu.OnayBekliyor
            && x.BaslangicTarihi < r.BitisTarihi && r.BaslangicTarihi < x.BitisTarihi);
        return $"{bilgi} → Onaylanacak{(cakisan > 0 ? $" ({cakisan} çakışan bekleyen talep otomatik reddedilir)" : "")}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var vt = o.Vt;
        var r = await vt.Rezervasyonlar.FirstAsync(x => x.Kod == Yazi(p, "kod"));
        if (!await new MusaitlikServisi(vt).MusaitMiAsync(r.AracId, r.BaslangicTarihi, r.BitisTarihi, haricRezervasyonId: r.Id))
            throw new IsKuraliHatasi($"{r.Kod}: araç bu tarihlerde başka bir rezervasyona ayrılmış veya bakımda.");
        var geri = Geri(("rez", Durumu(r)));
        r.Durum = RezervasyonDurumu.Onaylandi;
        r.IslemYapanId = o.KullaniciId;
        // Aynı araç için çakışan diğer bekleyen talepler otomatik reddedilir (RezervasyonServisi.OnaylaAsync'teki kural)
        var cakisanlar = await vt.Rezervasyonlar.Where(x => x.Id != r.Id && x.AracId == r.AracId && x.Durum == RezervasyonDurumu.OnayBekliyor
            && x.BaslangicTarihi < r.BitisTarihi && r.BaslangicTarihi < x.BitisTarihi).ToListAsync();
        var reddedilenler = new JsonArray();
        foreach (var x in cakisanlar)
        {
            reddedilenler.Add(Durumu(x));
            x.Durum = RezervasyonDurumu.Reddedildi;
            x.DurumAciklamasi = $"Araç aynı tarihler için başka bir rezervasyona ({r.Kod}) ayrıldı.";
            x.IslemYapanId = o.KullaniciId;
        }
        geri["reddedilenler"] = reddedilenler;
        await vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        await DurumuGeriYukleAsync(o, geri["rez"]!.AsObject(), RezervasyonDurumu.Onaylandi);
        foreach (var x in geri["reddedilenler"]!.AsArray().OfType<JsonObject>())
        {
            var r = await o.Vt.Rezervasyonlar.FindAsync(x["id"]!.GetValue<int>());
            if (r?.Durum == RezervasyonDurumu.Reddedildi) await DurumuGeriYukleAsync(o, x, RezervasyonDurumu.Reddedildi);
        }
        await o.Vt.SaveChangesAsync();
    }
}

/// <summary>Bekleyen bir rezervasyon talebini reddeder.</summary>
public class RezervasyonReddet : RezervasyonIslemi
{
    public override string Tur => "rezervasyon_reddet";
    public override string Baslik => "Rezervasyonu reddet";
    public override string Ikon => "bi-x-circle";
    public override string Aciklama => "Onay bekleyen bir rezervasyon talebini reddeder. kod: talebin kodu, sebep: müşteriye görünen kısa sebep (boşsa \"Talep uygun bulunmadı.\").";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["kod"] = Sema("string"), ["sebep"] = Sema("string") }, ["kod"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var (r, bilgi) = await BulAsync(p, b, hatalar);
        if (r != null && !RezervasyonServisi.GecisMumkun(r.Durum, RezervasyonDurumu.Reddedildi)) hatalar.Add($"\"{r.Durum.Ad()}\" durumundaki rezervasyon reddedilemez (onaylıysa iptal edin).");
        if ((Yazi(p, "sebep")?.Length ?? 0) > 300) hatalar.Add("Sebep en fazla 300 karakter.");
        return $"{bilgi} → Reddedilecek{(Yazi(p, "sebep") is string s ? $" (sebep: {s})" : "")}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var r = await o.Vt.Rezervasyonlar.FirstAsync(x => x.Kod == Yazi(p, "kod"));
        var geri = Geri(("rez", Durumu(r)));
        r.Durum = RezervasyonDurumu.Reddedildi;
        r.DurumAciklamasi = Yazi(p, "sebep") ?? "Talep uygun bulunmadı.";
        r.IslemYapanId = o.KullaniciId;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        await DurumuGeriYukleAsync(o, geri["rez"]!.AsObject(), RezervasyonDurumu.Reddedildi);
        await o.Vt.SaveChangesAsync();
    }
}

/// <summary>Onay bekleyen ya da onaylı bir rezervasyonu iptal eder (personel iptalinde ücret kesilmez).</summary>
public class RezervasyonIptal : RezervasyonIslemi
{
    public override string Tur => "rezervasyon_iptal";
    public override string Baslik => "Rezervasyonu iptal et";
    public override string Ikon => "bi-slash-circle";
    public override string Aciklama => "Onay bekleyen ya da onaylı (henüz teslim edilmemiş) bir rezervasyonu iptal eder; iptal ücreti kesilmez. kod: rezervasyon kodu, sebep isteğe bağlı.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["kod"] = Sema("string"), ["sebep"] = Sema("string") }, ["kod"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var (r, bilgi) = await BulAsync(p, b, hatalar);
        if (r != null && !r.IptalEdilebilir) hatalar.Add($"\"{r.Durum.Ad()}\" durumundaki rezervasyon iptal edilemez.");
        if ((Yazi(p, "sebep")?.Length ?? 0) > 300) hatalar.Add("Sebep en fazla 300 karakter.");
        return $"{bilgi} → İptal edilecek (ücret kesilmez){(Yazi(p, "sebep") is string s ? $" · sebep: {s}" : "")}";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var r = await o.Vt.Rezervasyonlar.FirstAsync(x => x.Kod == Yazi(p, "kod"));
        if (!r.IptalEdilebilir) throw new IsKuraliHatasi($"{r.Kod} artık iptal edilemez ({r.Durum.Ad()}).");
        var geri = Geri(("rez", Durumu(r)));
        r.IptalUcreti = 0;
        r.Durum = RezervasyonDurumu.IptalEdildi;
        r.DurumAciklamasi = Yazi(p, "sebep") ?? "Personel tarafından iptal edildi.";
        r.IslemYapanId = o.KullaniciId;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var eski = geri["rez"]!.AsObject();
        // Onaylıyken iptal edildiyse: araç bu arada başkasına verildiyse geri alınamaz
        if (Yazi(eski, "durum") == nameof(RezervasyonDurumu.Onaylandi) && await o.Vt.Rezervasyonlar.FindAsync(eski["id"]!.GetValue<int>()) is { } r
            && !await new MusaitlikServisi(o.Vt).MusaitMiAsync(r.AracId, r.BaslangicTarihi, r.BitisTarihi, haricRezervasyonId: r.Id))
            throw new IsKuraliHatasi($"{r.Kod}: araç bu tarihlerde artık başka bir rezervasyonda; iptal geri alınamaz.");
        await DurumuGeriYukleAsync(o, eski, RezervasyonDurumu.IptalEdildi);
        await o.Vt.SaveChangesAsync();
    }
}
