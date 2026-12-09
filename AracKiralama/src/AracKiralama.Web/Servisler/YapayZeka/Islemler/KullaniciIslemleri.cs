// ============================================================================
// KULLANICI İŞLEMLERİ (Yapay Zekâ Asistanı): kara liste, yetki (Admin / Personel /
// Müşteri), hesap dondurma. Kurallar Yönetim → Müşteriler ve Personel ve Roller ile aynıdır.
// GÜVENLİK: Süper Admin hesapları asistan için hiç yoktur (PlanBaglami.KullanicilarAsync);
// kimseye Süper Admin yetkisi verilemez; kişi kendi hesabına dokunamaz. Hepsi "riskli"dir.
// ============================================================================
using System.Text.Json.Nodes;
using AracKiralama.Modeller;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

public abstract class KullaniciIslemi : PanelIslemi
{
    public override bool Riskli(JsonObject p, PlanBaglami b) => true;
    public override string? Link(JsonObject p) => Yazi(p, "_id") is string id ? $"/Yonetim/Musteriler/Detay/{id}" : "/Yonetim/Musteriler";

    /// <summary>Kişiyi bulur; e-postasını ve numarasını kart parametresine yazar (uygularken aynı kişiye uygulansın).</summary>
    protected static async Task<(Kullanici Kullanici, string Rol)?> KisiAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kisi = await b.KisiBulAsync(Yazi(p, "kisi"), hatalar);
        if (kisi is { } k) { p["kisi"] = k.Kullanici.Email; p["_id"] = k.Kullanici.Id; }
        return kisi;
    }

    /// <summary>Uygularken: kişi (Süper Admin değilse ve kendisi değilse).</summary>
    protected static async Task<Kullanici> KullaniciAsync(JsonObject p, IslemOrtami o)
    {
        var id = Yazi(p, "_id") ?? "";
        var roller = await KullaniciRolleri.RollerAsync(o.Vt);
        if (id == o.KullaniciId || roller.GetValueOrDefault(id) == Roller.SuperAdmin) throw new IsKuraliHatasi("Kullanıcı bulunamadı.");
        return await o.Vt.Users.FirstOrDefaultAsync(k => k.Id == id) ?? throw new IsKuraliHatasi("Kullanıcı bulunamadı.");
    }

    protected static string Kim(Kullanici k, string rol) => $"{k.TamAd} ({k.Email}, {Roller.Ad(rol)})";
}

/// <summary>Müşteriyi kara listeye alır (rezervasyon yapamaz) ya da çıkarır.</summary>
public class KaraListe : KullaniciIslemi
{
    public override string Tur => "kara_liste";
    public override string Baslik => "Kara liste";
    public override string Ikon => "bi-person-x";
    public override string Aciklama => "Bir müşteriyi kara listeye alır (rezervasyon yapamaz) ya da çıkarır. kisi: e-posta ya da ad soyad, kara_listede: true = al, false = çıkar, sebep (alırken).";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["kisi"] = Sema("string"), ["kara_listede"] = EvetHayir(true), ["sebep"] = Sema("string") }, ["kisi"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kisi = await KisiAsync(p, b, hatalar);
        if (kisi is not { } k) return Yazi(p, "kisi") ?? "";
        var al = Evet(p, "kara_listede", true);
        if ((Yazi(p, "sebep")?.Length ?? 0) > 300) hatalar.Add("Sebep en fazla 300 karakter.");
        if (k.Kullanici.KaraListede == al) return $"{Kim(k.Kullanici, k.Rol)} zaten {(al ? "kara listede" : "kara listede değil")} (değişiklik yok)";
        return al ? $"{Kim(k.Kullanici, k.Rol)} kara listeye alınacak (rezervasyon yapamaz) · sebep: {Yazi(p, "sebep") ?? "Belirtilmedi"}"
                  : $"{Kim(k.Kullanici, k.Rol)} kara listeden çıkarılacak";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var k = await KullaniciAsync(p, o);
        var geri = Geri(("id", k.Id), ("eski", k.KaraListede), ("eskiSebep", k.KaraListeSebebi));
        k.KaraListede = Evet(p, "kara_listede", true);
        k.KaraListeSebebi = k.KaraListede ? Yazi(p, "sebep") ?? "Belirtilmedi" : null;
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        if (await o.Vt.Users.FirstOrDefaultAsync(k => k.Id == Yazi(geri, "id")) is not { } k) return;
        k.KaraListede = GeriEvet(geri, "eski");
        k.KaraListeSebebi = Yazi(geri, "eskiSebep");
        await o.Vt.SaveChangesAsync();
    }
}

/// <summary>Kişinin panel yetkisini değiştirir: Admin, Personel ya da Müşteri (yetkisiz). Süper Admin verilemez.</summary>
public class YetkiDegistir : KullaniciIslemi
{
    public override string Tur => "yetki_degistir";
    public override string Baslik => "Yetkiyi değiştir";
    public override string Ikon => "bi-shield-lock";
    public override string Aciklama => "Sitede üye olan birinin panel yetkisini değiştirir. kisi: e-posta ya da ad soyad, rol: Admin / Personel / Musteri (Musteri = panele giremez). Süper Admin yetkisi verilemez.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["kisi"] = Sema("string"), ["rol"] = Secim(Roller.Admin, Roller.Personel, Roller.Musteri) }, ["kisi", "rol"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kisi = await KisiAsync(p, b, hatalar);
        var rol = Yazi(p, "rol");
        if (rol is not (Roller.Admin or Roller.Personel or Roller.Musteri)) hatalar.Add("Rol Admin, Personel ya da Musteri olabilir.");
        if (kisi is not { } k) return Yazi(p, "kisi") ?? "";
        if (k.Rol == rol) return $"{Kim(k.Kullanici, k.Rol)} zaten {Roller.Ad(rol!)} (değişiklik yok)";
        if (k.Kullanici.Dondurulmus) hatalar.Add("Hesap dondurulmuş; önce hesabı açın (hesap_dondur dondur: false).");
        return $"{Kim(k.Kullanici, k.Rol)} → {(rol == Roller.Musteri ? "Müşteri (panele giremez)" : Roller.Ad(rol!))} · görünmesi için kişinin bir kez çıkış yapıp girmesi gerekir";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var k = await KullaniciAsync(p, o);
        var roller = await o.Vt.Roles.ToListAsync();
        var mevcut = await o.Vt.UserRoles.Where(r => r.UserId == k.Id).ToListAsync();
        var geri = Geri(("id", k.Id), ("eskiRoller", new JsonArray(mevcut.Select(r => (JsonNode)r.RoleId).ToArray())));
        await RolleriYazAsync(o, k.Id, [roller.First(r => r.Name == Yazi(p, "rol")).Id]);
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        var id = Yazi(geri, "id")!;
        if (!await o.Vt.Users.AnyAsync(k => k.Id == id)) return;
        await RolleriYazAsync(o, id, geri["eskiRoller"]!.AsArray().Select(r => r!.ToString()).ToList());
    }

    /// <summary>Kişinin rollerini verilenlerle değiştirir (Müşteri / Personel / Admin; Süper Admin satırına asla dokunmaz).</summary>
    private static async Task RolleriYazAsync(IslemOrtami o, string kullaniciId, List<string> rolIdleri)
    {
        var superAdmin = await o.Vt.Roles.Where(r => r.Name == Roller.SuperAdmin).Select(r => r.Id).FirstOrDefaultAsync();
        var mevcut = await o.Vt.UserRoles.Where(r => r.UserId == kullaniciId && r.RoleId != superAdmin).ToListAsync();
        o.Vt.UserRoles.RemoveRange(mevcut.Where(r => !rolIdleri.Contains(r.RoleId)));
        foreach (var rolId in rolIdleri.Where(r => r != superAdmin && mevcut.All(m => m.RoleId != r)))
            o.Vt.UserRoles.Add(new IdentityUserRole<string> { UserId = kullaniciId, RoleId = rolId });
        await o.Vt.SaveChangesAsync();
    }

    public override string? Link(JsonObject p) => "/Yonetim/Personel";
}

/// <summary>Hesabı dondurur (giriş yapamaz, açık oturumu kapanır) ya da açar. Kayıtları silinmez.</summary>
public class HesapDondur : KullaniciIslemi
{
    public override string Tur => "hesap_dondur";
    public override string Baslik => "Hesabı dondur / aç";
    public override string Ikon => "bi-snow";
    public override string Aciklama => "Bir kullanıcının hesabını dondurur (giriş yapamaz, açık oturumu kapanır) ya da yeniden açar. kisi: e-posta ya da ad soyad, dondur: true = dondur, false = aç.";

    public override (JsonObject, string[]) Parametreler() => (new JsonObject { ["kisi"] = Sema("string"), ["dondur"] = EvetHayir(true) }, ["kisi"]);

    public override async Task<string> DogrulaAsync(JsonObject p, PlanBaglami b, List<string> hatalar)
    {
        var kisi = await KisiAsync(p, b, hatalar);
        if (kisi is not { } k) return Yazi(p, "kisi") ?? "";
        var dondur = Evet(p, "dondur", true);
        if (k.Kullanici.Dondurulmus == dondur) return $"{Kim(k.Kullanici, k.Rol)} zaten {(dondur ? "dondurulmuş" : "açık")} (değişiklik yok)";
        return dondur ? $"{Kim(k.Kullanici, k.Rol)} hesabı dondurulacak (giriş yapamaz, kayıtları silinmez)" : $"{Kim(k.Kullanici, k.Rol)} hesabı yeniden açılacak";
    }

    public override async Task<JsonObject> UygulaAsync(JsonObject p, IslemOrtami o)
    {
        var k = await KullaniciAsync(p, o);
        var geri = Geri(("id", k.Id), ("eskiKilit", k.LockoutEnd?.ToString("o")), ("eskiKilitAcik", k.LockoutEnabled));
        k.LockoutEnabled = true;
        if (Evet(p, "dondur", true))
        {
            k.LockoutEnd = DateTimeOffset.MaxValue;
            k.SecurityStamp = Guid.NewGuid().ToString();   // açık oturumu da kapansın (paneldeki gibi)
        }
        else k.LockoutEnd = null;
        k.ConcurrencyStamp = Guid.NewGuid().ToString();
        await o.Vt.SaveChangesAsync();
        return geri;
    }

    public override async Task GeriAlAsync(JsonObject geri, IslemOrtami o)
    {
        if (await o.Vt.Users.FirstOrDefaultAsync(k => k.Id == Yazi(geri, "id")) is not { } k) return;
        k.LockoutEnd = Yazi(geri, "eskiKilit") is string t ? DateTimeOffset.Parse(t, System.Globalization.CultureInfo.InvariantCulture) : null;
        k.LockoutEnabled = GeriEvet(geri, "eskiKilitAcik");
        k.ConcurrencyStamp = Guid.NewGuid().ToString();
        await o.Vt.SaveChangesAsync();
    }
}
