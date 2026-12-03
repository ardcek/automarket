// ============================================================================
// ROL TESTLERİ: Süper Admin / Admin ayrımı (Yardimcilar/Genel.cs → Roller)
// - Site düzenleme sayfaları sadece Süper Admin'e açık; operasyon ve kayıt sayfaları Admin'e açık
// - Süper Admin aynı zamanda Admin sayılır
// - Panelden Süper Admin yetkisi verilemez
// ============================================================================
using System.Reflection;
using System.Security.Claims;
using AracKiralama.Areas.Yonetim.Controllers;
using AracKiralama.Yardimcilar;
using Microsoft.AspNetCore.Authorization;

namespace AracKiralama.Testler;

public class RolTestleri
{
    private static string[] Roller_(Type controller) =>
        controller.GetCustomAttributes<AuthorizeAttribute>(inherit: false).Select(a => a.Roles ?? "").ToArray();

    [Theory]
    [InlineData(typeof(YapayZekaController))]
    [InlineData(typeof(DuzenleyiciController))]
    [InlineData(typeof(OzelliklerController))]
    [InlineData(typeof(KampanyalarController))]
    [InlineData(typeof(AyarlarController))]
    [InlineData(typeof(SayfalarController))]
    [InlineData(typeof(MetinlerController))]
    [InlineData(typeof(GorsellerController))]
    public void Site_duzenleme_sayfalari_sadece_super_admine_acik(Type controller)
        => Assert.Contains(Roller.SuperAdmin, Roller_(controller));

    [Theory]
    [InlineData(typeof(PanelController))]
    [InlineData(typeof(TakvimController))]
    [InlineData(typeof(RezervasyonlarController))]
    [InlineData(typeof(BakimController))]
    [InlineData(typeof(OdemelerController))]
    [InlineData(typeof(MusterilerController))]
    [InlineData(typeof(MusteriAlanlariController))]
    [InlineData(typeof(RaporlarController))]
    [InlineData(typeof(AraclarController))]
    [InlineData(typeof(KategorilerController))]
    [InlineData(typeof(SubelerController))]
    public void Hocanin_paneli_admin_ve_personele_acik(Type controller)
        => Assert.DoesNotContain(Roller.SuperAdmin, Roller_(controller));

    [Fact]
    public async Task Super_admin_ayni_zamanda_admin_sayilir()
    {
        var kimlik = new ClaimsIdentity([new Claim(ClaimTypes.Role, Roller.SuperAdmin)], "deneme");
        var kullanici = await new SuperAdminAyniZamandaAdmin(new Microsoft.AspNetCore.Http.HttpContextAccessor()).TransformAsync(new ClaimsPrincipal(kimlik));
        kullanici = await new SuperAdminAyniZamandaAdmin(new Microsoft.AspNetCore.Http.HttpContextAccessor()).TransformAsync(kullanici);   // iki kez çalışsa da tek "Admin" eklenir

        Assert.True(kullanici.IsInRole(Roller.Admin));
        Assert.Single(kullanici.FindAll(ClaimTypes.Role), c => c.Value == Roller.Admin);
    }

    [Fact]
    public async Task Admin_super_admin_sayilmaz()
    {
        var kimlik = new ClaimsIdentity([new Claim(ClaimTypes.Role, Roller.Admin)], "deneme");
        var kullanici = await new SuperAdminAyniZamandaAdmin(new Microsoft.AspNetCore.Http.HttpContextAccessor()).TransformAsync(new ClaimsPrincipal(kimlik));
        Assert.False(kullanici.IsInRole(Roller.SuperAdmin));
    }

    private static ClaimsPrincipal Kisi(string rol) => new(new ClaimsIdentity([new Claim(ClaimTypes.Role, rol)], "deneme"));

    [Fact]
    public void Admin_sadece_admin_ve_personel_verebilir()
        => Assert.Equal([Roller.Admin, Roller.Personel], Roller.Verebilecegi(Kisi(Roller.Admin)));

    [Fact]
    public void Super_admin_uc_yetkiyi_de_verebilir()
        => Assert.Equal([Roller.SuperAdmin, Roller.Admin, Roller.Personel], Roller.Verebilecegi(Kisi(Roller.SuperAdmin)));

    [Fact]
    public void Super_admin_panele_girebilir()
        => Assert.Contains(Roller.SuperAdmin, Roller.Yonetim.Split(','));

    // ---- PANİK MODU: "panik=1" çerezi Süper Admin'i o istekte Admin yapar; başkasına yetki vermez ----
    private static async Task<ClaimsPrincipal> PanikteAsync(string[] roller, bool cerez)
    {
        var istek = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        if (cerez) istek.Request.Headers.Cookie = "panik=1";
        var kimlik = new ClaimsIdentity(roller.Select(r => new Claim(ClaimTypes.Role, r)), "deneme");
        return await new SuperAdminAyniZamandaAdmin(new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = istek }).TransformAsync(new ClaimsPrincipal(kimlik));
    }

    [Fact]
    public async Task Panik_modunda_super_admin_admin_gibi_gorunur()
    {
        var k = await PanikteAsync([Roller.SuperAdmin], cerez: true);
        Assert.False(k.IsInRole(Roller.SuperAdmin));
        Assert.True(k.IsInRole(Roller.Admin));
        Assert.True(k.HasClaim(SuperAdminAyniZamandaAdmin.PanikBilgisi, "1"));
        Assert.True((await PanikteAsync([Roller.SuperAdmin], cerez: false)).IsInRole(Roller.SuperAdmin));   // çerez yoksa normal
    }

    [Theory]
    [InlineData(Roller.Admin)]
    [InlineData(Roller.Personel)]
    [InlineData(Roller.Musteri)]
    public async Task Panik_cerezi_baskasina_yetki_vermez_ve_iz_birakmaz(string rol)
    {
        var k = await PanikteAsync([rol], cerez: true);
        Assert.False(k.IsInRole(Roller.SuperAdmin));
        Assert.False(k.HasClaim(c => c.Type == SuperAdminAyniZamandaAdmin.PanikBilgisi));
        Assert.Equal(rol == Roller.Admin, k.IsInRole(Roller.Admin));
    }

    [Fact]
    public void Super_admin_sayfalarinin_menusu_panik_listesinde()
    {
        // Yönetim şablonundaki SuperMenuleri listesi, [Authorize(Roles = SuperAdmin)] olan bütün yönetim sayfalarını içermeli
        var superler = typeof(PanelController).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(YonetimController)) && Roller_(t).Contains(Roller.SuperAdmin)).Select(t => t.Name.Replace("Controller", ""));
        var kok = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(kok!.FullName, "src"))) kok = kok.Parent;
        var sablon = File.ReadAllText(Path.Combine(kok.FullName, "src", "AracKiralama.Web", "Views", "Shared", "_YonetimLayout.cshtml"));
        Assert.All(superler, s => Assert.Contains($"\"{s}\"", sablon));
    }
}
