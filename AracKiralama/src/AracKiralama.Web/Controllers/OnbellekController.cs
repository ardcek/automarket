// ============================================================================
// ÇEVRİMDIŞI ÖNBELLEK LİSTESİ:  GET /onbellek-listesi
// Siteye ilk girişte açılış ekranı beklerken tarayıcıdaki "service worker" (wwwroot/sw.js) bu listeyi alır ve
// sitenin herkese açık bütün sayfalarını (+ içlerindeki fotoğraf, yazı tipi, stil dosyalarını) cihaza indirir.
// Sonra her tıklama ağı beklemeden cihazdan açılır; internet giderse de site gezilebilir.
// Listede SADECE herkese açık sayfalar var: giriş, profil, rezervasyon, yönetim paneli asla önbelleğe alınmaz.
// ============================================================================
using AracKiralama.Modeller;
using AracKiralama.Veri;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Controllers;

public class OnbellekController(VeriTabani vt) : TemelController
{
    [HttpGet("onbellek-listesi")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Liste()
    {
        var sayfalar = new List<string> { "/", "/Araclar" };
        sayfalar.AddRange(await vt.Sayfalar.Where(s => s.Aktif).OrderBy(s => s.Sira).Select(s => "/Sayfa/" + s.Adres).ToListAsync());
        sayfalar.AddRange(await vt.Araclar.Where(a => a.Durum != AracDurumu.Pasif).OrderBy(a => a.Id).Select(a => "/Araclar/Detay/" + a.Id).ToListAsync());
        return Json(new { sayfalar });
    }
}
