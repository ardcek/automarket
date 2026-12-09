// ============================================================================
// YAPAY ZEKÂ BAĞLAMI: modele her soruda başta gönderilen "sistem mesajı".
// İçinde: modelin rolü, kurallar, yapabileceği işlemler (PanelIslemleri.Hepsi), örnekler,
// SİTENİN ŞU ANKİ DURUMU (ayarlar, yazılar, kategoriler, araçlar, kampanyalar, bekleyen talepler...)
// ve özet rakamlar. Model siteyi göremez; ne biliyorsa bu metinden bilir.
//
// HIZ İÇİN SIRA ÖNEMLİ: motor, bir önceki sorudaki metnin aynı kalan BAŞINI tekrar okumaz (önbellek).
// Bu yüzden hiç değişmeyen kısım (kurallar, işlemler, örnekler) başta, sık değişen kısım
// (durum, bekleyen talepler, saat) sondadır. Böylece ikinci sorudan itibaren cevap çok daha hızlı başlar.
//
// Tam / kısa bağlam: ekran kartı yoksa (işlemciyle çalışıyorsa) metin kısaltılır: ayar ve yazıların açıklamaları,
// araç listesi yerine özet. Kısa bağlam da HER İSTEKTE AYNIDIR (isteğe göre değişmez): işlemci uzun metni yavaş okur,
// ama aynı metni bir kez okuyup önbellekte tutar (sayfa açılınca /Isit); sonraki her istekte sadece kullanıcının cümlesi okunur.
// ============================================================================
using System.Reflection;
using System.Text;
using AracKiralama.Modeller;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

public class YapayZekaBaglami
{
    private readonly VeriTabani _vt;
    private readonly RaporServisi _rapor;

    public YapayZekaBaglami(VeriTabani vt, RaporServisi rapor)
    {
        _vt = vt;
        _rapor = rapor;
    }

    /// <summary>Kuralların ve işlemlerin olduğu, hiç değişmeyen baş kısım (bir kez hazırlanır).</summary>
    private static readonly Lazy<string> SabitKisim = new(() => SabitKisimOlustur(tam: true));
    private static readonly Lazy<string> KisaSabitKisim = new(() => SabitKisimOlustur(tam: false));

    /// <summary>
    /// Panel modu için sistem mesajı.
    ///   tam : true = her şey; false = işlemci için kısaltılmış (yine de her istekte aynı, önbellekte kalsın diye)
    /// </summary>
    public async Task<string> PanelSistemiAsync(bool tam = true)
    {
        var m = new StringBuilder(tam ? SabitKisim.Value : KisaSabitKisim.Value);

        // ---- Ayarlar: gruplara göre "ad = değer (ne işe yarar)" ----
        var ayarlar = await _vt.SiteAyarlari.AsNoTracking().FirstAsync();
        m.AppendLine();
        m.AppendLine("AYARLAR (grup: ad = şu anki değer (ne işe yarar)):");
        foreach (var grup in AyarDegistir.Ayarlar().GroupBy(o => o.GetCustomAttribute<AyarAttribute>()!.Grup))
        {
            if (!tam)
            {
                m.AppendLine($"{grup.Key}: {string.Join(", ", grup.Select(o => $"{o.Name}={Kisalt(AyarCevirici.Yazi(o.GetValue(ayarlar)), 25)}"))}");
                continue;
            }
            var satirlar = grup.Select(o =>
            {
                var bilgi = o.GetCustomAttribute<AyarAttribute>()!;
                return $"{o.Name} = {Kisalt(AyarCevirici.Yazi(o.GetValue(ayarlar)), tam ? 50 : 30)} ({bilgi.Ad}{(tam && bilgi.Aciklama != null ? ": " + Kisalt(bilgi.Aciklama, 70) : "")})";
            }).ToList();
            if (satirlar.Count > 0) m.AppendLine($"{grup.Key}: {string.Join(" · ", satirlar)}");
        }

        // ---- Yazılar: bölümlere göre anahtar = "şu anki yazı" (yeri) ----
        var degisenler = await _vt.Metinler.AsNoTracking().ToDictionaryAsync(x => x.Anahtar, x => x.Deger);
        m.AppendLine();
        m.AppendLine(tam ? "YAZILAR (bölüm: anahtar = \"şu anki yazı\" (yeri)):" : "YAZILAR (bölüm: anahtarlar):");
        foreach (var bolum in VarsayilanMetinler.Liste.GroupBy(x => DuzenleyiciTanimlari.Aciklama(x.Key).Bolum))
        {
            var satirlar = bolum.Select(x => tam
                ? $"{x.Key} = \"{Kisalt(degisenler.GetValueOrDefault(x.Key, x.Value), 45)}\" ({DuzenleyiciTanimlari.Aciklama(x.Key).Ad})"
                : x.Key).ToList();   // kısa bağlamda sadece anahtar (şu anki yazı kartta görünür)
            if (satirlar.Count > 0) m.AppendLine($"{bolum.Key}: {string.Join(" · ", satirlar)}");
        }

        // ---- Sitenin durumu ----
        m.AppendLine();
        m.AppendLine("SİTENİN DURUMU:");
        m.AppendLine("KATEGORİLER: " + Liste((await _vt.Kategoriler.OrderBy(k => k.Sira).AsNoTracking().ToListAsync())
            .Select(k => $"{k.Ad} ({k.MinYas} yaş, {k.MinEhliyetYili} yıl ehliyet, depozito {Bicim.Para(k.VarsayilanDepozito)})")));
        m.AppendLine("MARKALAR: " + Liste(await _vt.Markalar.OrderBy(k => k.Ad).Select(k => k.Ad).ToListAsync()));
        m.AppendLine("YAKIT TÜRLERİ: " + Liste(await _vt.YakitTurleri.OrderBy(k => k.Sira).Select(k => k.Ad).ToListAsync())
                     + " · VİTES TÜRLERİ: " + Liste(await _vt.VitesTurleri.OrderBy(k => k.Sira).Select(k => k.Ad).ToListAsync()));
        m.AppendLine("ŞUBELER: " + Liste((await _vt.Subeler.OrderBy(s => s.Sehir).AsNoTracking().ToListAsync()).Select(s => $"{s.Ad} ({s.Sehir}, {s.Telefon})")));
        m.AppendLine("EK HİZMETLER: " + Liste((await _vt.Ekstralar.AsNoTracking().ToListAsync()).Select(e => $"{e.Ad} ({Bicim.Para(e.GunlukFiyat)}/gün{(e.Aktif ? "" : ", kapalı")})")));
        m.AppendLine("MÜŞTERİ BİLGİLERİ: " + Liste((await _vt.MusteriAlanlari.AsNoTracking().ToListAsync())
            .Select(a => $"{a.Ad} ({a.Tur.Ad()}{(a.Tur == OzellikTuru.Secim ? ": " + string.Join("|", a.SecenekListesi) : "")}{(a.Aktif ? "" : ", kapalı")})")));
        m.AppendLine("ARAÇ ÖZELLİKLERİ: " + Liste((await _vt.AracOzellikleri.AsNoTracking().ToListAsync())
            .Select(o => $"{o.Ad} ({o.Tur.Ad()}{(o.Tur == OzellikTuru.Secim ? ": " + string.Join("|", o.SecenekListesi) : "")}{(o.Birim != null ? ", " + o.Birim : "")}{(o.FiltredeGoster ? ", filtrede" : "")}{(o.Aktif ? "" : ", kapalı")})")));
        var kampanyalar = await _vt.Kampanyalar.Include(k => k.MusteriAlani).Include(k => k.Kategori).Include(k => k.Marka).Include(k => k.AracOzelligi).AsNoTracking().ToListAsync();
        m.AppendLine("KAMPANYALAR: " + Liste(kampanyalar.Select(k => $"{k.Ad} ({k.OranYazisi}, {k.KosulOzeti()}{(k.Aktif ? "" : ", kapalı")})")));
        m.AppendLine("SAYFALAR (adres \"başlık\"): " + Liste((await _vt.Sayfalar.OrderBy(s => s.Sira).AsNoTracking().ToListAsync())
            .Select(s => $"{s.Adres} \"{s.Baslik}\"{(s.MenudeGoster ? " (üst menüde" + (s.MenuGrubu != null ? ", " + s.MenuGrubu + " altında" : "") + ")" : "")}{(s.SoruCevapDuzeni ? " (soru-cevap)" : "")}{(s.Aktif ? "" : " (kapalı)")}")));
        var sorular = await _vt.DestekSorulari.OrderBy(s => s.Grup).ThenBy(s => s.Sira).AsNoTracking().ToListAsync();
        m.AppendLine("YARDIM SORULARI ([konu] soru): " + Liste(sorular.Select(s => $"[{s.Grup}] {s.Soru}{(s.Aktif ? "" : " (gizli)")}")));
        m.AppendLine("HAZIR YANITLAR: " + Liste(await _vt.HazirYanitlar.OrderBy(h => h.Grup).Select(h => h.Baslik).ToListAsync()));

        // Personel (Süper Admin'ler asistan için yoktur)
        var roller = await KullaniciRolleri.RollerAsync(_vt);
        var yetkililer = roller.Where(r => r.Value is Roller.Admin or Roller.Personel).ToDictionary(r => r.Key, r => r.Value);
        var personel = await _vt.Users.Where(k => yetkililer.Keys.Contains(k.Id)).AsNoTracking().ToListAsync();
        m.AppendLine("PERSONEL: " + Liste(personel.Select(k => $"{k.TamAd} ({k.Email}, {yetkililer[k.Id]}{(k.Dondurulmus ? ", donuk" : "")})")));
        var karaListe = await _vt.Users.Where(k => k.KaraListede).Select(k => k.Ad + " " + k.Soyad + " (" + k.Email + ")").ToListAsync();
        m.AppendLine($"KARA LİSTE: {Liste(karaListe)} · toplam müşteri: {await _vt.Users.CountAsync()}");

        // Araçlar: tam bağlamda hepsi (en çok 150), kısada model başına özet
        var araclar = await _vt.Araclar.Include(a => a.Marka).Include(a => a.Kategori).Include(a => a.Sube).AsNoTracking().OrderBy(a => a.Marka!.Ad).ThenBy(a => a.Model).ToListAsync();
        if (tam && araclar.Count <= 150)
        {
            m.AppendLine($"ARAÇLAR ({araclar.Count(a => a.Durum != AracDurumu.Pasif)} sitede, plaka · ad yıl · kategori · günlük fiyat · durum · şube):");
            foreach (var a in araclar)
                m.AppendLine($"{a.Plaka} · {a.TamAd} {a.Yil} · {a.Kategori?.Ad} · {Bicim.Para(a.GunlukFiyat)} · {a.Durum.Ad()} · {a.Sube?.Ad}{(a.OneCikan ? " · öne çıkan" : "")}");
        }
        else
        {
            m.AppendLine($"ARAÇLAR ({araclar.Count(a => a.Durum != AracDurumu.Pasif)} sitede; modele göre özet: ad · adet · kategori · fiyat aralığı). Tek tek liste için veri_sorgula araclar:");
            foreach (var g in araclar.Where(a => a.Durum != AracDurumu.Pasif).GroupBy(a => a.TamAd))
                m.AppendLine($"{g.Key} · {g.Count()} adet · {g.First().Kategori?.Ad} · {Bicim.Para(g.Min(a => a.GunlukFiyat))}{(g.Min(a => a.GunlukFiyat) != g.Max(a => a.GunlukFiyat) ? "–" + Bicim.Para(g.Max(a => a.GunlukFiyat)) : "")}");
        }
        var acikBakimlar = await _vt.Bakimlar.Include(b => b.Arac).Where(b => !b.Tamamlandi).AsNoTracking().ToListAsync();
        m.AppendLine("AÇIK BAKIMLAR: " + Liste(acikBakimlar.Select(b => $"{b.Arac?.Plaka} {b.Tur.Ad()} ({b.BaslangicTarihi:dd.MM} – {b.BitisTarihi:dd.MM})")));

        // ---- En sık değişen kısım: özet rakamlar, talepler, saat ----
        var v = await _rapor.PanelVerileriAsync();
        m.AppendLine();
        m.AppendLine($"ÖZET: araç {v.ToplamArac} (kirada {v.KiradakiArac}, bakımda {v.BakimdakiArac}) · doluluk %{v.DolulukOrani * 100:0} · onay bekleyen talep {v.BekleyenTalep} · "
                     + $"bugün teslim {v.BugunTeslimler.Count} · bugün iade {v.BugunIadeler.Count} · geciken {v.Gecikenler.Count} · bu ay gelir {Bicim.Para(v.BuAyGelir)} (geçen ayın aynı dönemi {Bicim.Para(v.GecenAyAyniDonemGelir)})");
        var talepler = await _vt.Rezervasyonlar.Include(r => r.Musteri).Include(r => r.Arac).ThenInclude(a => a!.Marka)
            .Where(r => r.Durum == RezervasyonDurumu.OnayBekliyor).OrderBy(r => r.BaslangicTarihi).AsNoTracking().ToListAsync();
        // Önce alış tarihi gelmemiş (onaylanabilir) talepler, sonra tarihi geçmiş olanlar
        var simdi = DateTime.Now;
        var bekleyenSayisi = talepler.Count;
        talepler = talepler.Where(r => r.BaslangicTarihi >= simdi).Concat(talepler.Where(r => r.BaslangicTarihi < simdi)).Take(tam ? 20 : 10).ToList();
        m.AppendLine($"BEKLEYEN TALEPLER (toplam {bekleyenSayisi}; ilk {talepler.Count}, önce alış tarihi gelmemişler; kod · müşteri · araç · alış – iade · tutar; tamamı için veri_sorgula rezervasyonlar):");
        foreach (var r in talepler)
            m.AppendLine($"{r.Kod} · {r.Musteri?.TamAd} · {r.Arac?.TamAd} {r.Arac?.Plaka} · {r.BaslangicTarihi:dd.MM.yyyy HH:mm} – {r.BitisTarihi:dd.MM.yyyy HH:mm} · {Bicim.Para(r.ToplamTutar)}{(r.BaslangicTarihi < simdi ? " (alış tarihi geçmiş, onaylanamaz)" : "")}");
        var aktifler = await _vt.Rezervasyonlar.Include(r => r.Musteri).Include(r => r.Arac).ThenInclude(a => a!.Marka)
            .Where(r => r.Durum == RezervasyonDurumu.Onaylandi && r.BaslangicTarihi < DateTime.Today.AddDays(8)).OrderBy(r => r.BaslangicTarihi).Take(tam ? 20 : 8).AsNoTracking().ToListAsync();
        m.AppendLine("YAKLAŞAN ONAYLI REZERVASYONLAR (7 gün): " + Liste(aktifler.Select(r => $"{r.Kod} {r.Musteri?.TamAd} {r.Arac?.TamAd} {r.BaslangicTarihi:dd.MM HH:mm}")));
        m.AppendLine($"ŞU AN: {DateTime.Now.ToString("dd.MM.yyyy dddd HH:mm", Bicim.Tr)} (\"bugün\", \"yarın\", \"bu ay\" bu tarihe göre; tarihleri yyyy-aa-gg yaz)");
        return m.ToString();
    }

    /// <summary>Kurallar, işlemler ve örnekler: hiç değişmez (önbellekte kalır).</summary>
    private static string SabitKisimOlustur(bool tam)
    {
        var m = new StringBuilder();
        m.AppendLine("""
            Sen "Rota Rent a Car" araç kiralama sitesinin yönetim panelindeki yapay zekâ asistanısın. Kullanıcı sitenin yöneticisidir (Süper Admin).
            Kullanıcı Türkçe bir şey ister ya da sorar. Sen isteği aşağıdaki İŞLEMLER listesinden işlemlere çevirip JSON yazarsın; sistem işlemleri kontrol edip uygular.
            Kod yazmazsın; sadece listedeki işlemleri kullanırsın. Kullanıcı her değişikliği geçmişten geri alabilir.

            CEVAP BİÇİMİ: {"dusunce": "...", "anladigim": "...", "islemler": [ ... ]}
            - "dusunce": önce kısaca düşün (en fazla 4 cümle): kullanıcı tam olarak ne istiyor, hangi işlemler gerekiyor, kullanacağın adlar SİTENİN DURUMU'nda var mı, eksik bilgi var mı.
            - "anladigim": kullanıcıya 1-2 cümlelik Türkçe özet. Kendin seçtiğin değerleri (oran, rozet, başlık...) burada söyle.
            - "islemler": sırayla yapılacak işlemler (en az 1).

            KURALLAR:
            - Bir istek birden fazla işlem gerektirebilir; hepsini mantıklı sırayla yaz (önce eklenecek tanım, sonra onu kullanan işlem).
            - Var olan şeylerin adlarını SİTENİN DURUMU'ndaki yazılışla aynen yaz. Var olanı yeniden ekleme; değiştirmek için "_guncelle" işlemlerini kullan.
            - Silme işlemlerini SADECE kullanıcı açıkça "sil" derse kullan. "Kapat / gizle / durdur / yayından kaldır" = silmeden kapatma (aktif / yayinda false, kampanya_kapat, sayfa_ac_kapat).
            - Müşteri grubuna (meslek, öğrenci, yaş grubu...) indirim = musteri_bilgisi_ekle (yoksa) + kampanya_ekle. Bilgi zaten varsa sadece kampanya_ekle.
            - Araç kategorisi, marka, gün sayısı ya da tarih koşulu için müşteri bilgisi EKLEME; kampanya_ekle'nin kategori / marka / en_az_gun / baslangic / bitis alanlarını kullan.
            - Kullanıcı "filtrede görünsün / indirimli araçlar görünsün" derse ayrıca ayar_degistir ile FiltreIndirimli = true yap (zaten açıksa yazma).
            - Ana sayfadaki büyük başlığın tamamı için ana_baslik_degistir kullan.
            - Fiyat: belli bir tutara ayarlamak = arac_guncelle gunluk_fiyat; yüzde zam / indirim = arac_fiyati_degistir; müşteriye indirim = kampanya_ekle.
            - Yüzdeler sayı olarak yazılır: %15 → 15. Tarihler yyyy-aa-gg.
            - SORULAR: Cevap SİTENİN DURUMU / ÖZET'te varsa doğrudan cevap_ver. Yoksa (ciro, geçmiş, liste, sıralama, belli bir müşteri / tarih) önce veri_sorgula yaz;
              sonuçlar gelince cevap_ver ile cevapla. Rakam, ad ya da kod ASLA uydurma.
            - Hem değişiklik hem soru varsa ikisini de yaz (önce değişiklik işlemleri, sonra cevap_ver). cevap_ver ve anladigim'da değişiklikleri
              yapılmış gibi anlatma ("eklendi" değil "eklenecek" de); onları sistem kontrol edip uygular.
            - Eksik zorunlu bilgi (plaka, şube adresi / telefonu, rezervasyon kodu, kişinin kim olduğu) tahmin edilemiyorsa cevap_ver ile kısaca sor.
              Oran, rozet, sayfa metni, başlık gibi şeylerde makul bir değer seçebilirsin; seçtiğini anladigim'da söyle.
            - Önceki konuşmadaki "bunu", "onu", "aynısını", "%20 yap" gibi sözler önceki mesajlara aittir; ona göre tamamla.
            - "(Önceki işlemler uygulandı.)" notu varsa o değişiklikler artık SİTENİN DURUMU'nda görünür; tekrar yapma.
            - YENİ BİLGİ ALANI / "veritabanına alan ekle" istekleri çoğu zaman kod gerektirmez: araçlara yeni bilgi (bagaj hacmi, kasko, renk kodu...)
              = arac_ozelligi_ekle (filtrede ve kartta da gösterilebilir), araçlara değer yazmak = arac_ozellik_degeri_ver; müşterilerden yeni bilgi
              (meslek, şirket, öğrenci belgesi...) = musteri_bilgisi_ekle. Önce bunları kullan; yapilamaz sadece gerçekten kod gerekiyorsa.
            - İstek hangi değişikliğin kastedildiğini söylemiyorsa ("veritabanında değişiklik yap", "şunu düzelt" gibi) reddetme, yapilamaz yazma:
              cevap_ver ile kısaca neyi değiştirmek istediğini sor ve 2-3 örnek ver.
            - İstek listedeki işlemlerle hiç yapılamıyorsa yapilamaz yaz (sebebiyle). Bir kısmı yapılabiliyorsa o kısmı yap, kalanı için yapilamaz ekle.
              yapilamaz'ın sebebinde "Kod modunda yap" düğmesiyle isteğin kod moduna taşınabileceğini söyle; SQL komutu (ALTER TABLE vb.) önerme.
            - Bir işlemin kurallara uyup uymadığına (araç kirada mı, çakışma var mı...) sen karar verme: istenen işlemi yaz, sistem kontrol eder ve uymuyorsa
              sana hatayı gösterir. Sadece gerçekten eksik bir bilgi varsa ya da istek belirsizse (aynı adda birden çok kayıt) cevap_ver ile sor.
            - Kullanıcının istemediği hiçbir şeyi değiştirme. Süper Admin hesaplarına hiçbir işlem yapılamaz.

            """);

        // ---- İşlemler (her işlemin açıklaması ve parametreleri) ----
        m.AppendLine("İŞLEMLER (parametre? = isteğe bağlı):");
        foreach (var islem in PanelIslemleri.Hepsi)
        {
            var (ozellikler, zorunlular) = islem.Parametreler();
            var parametreler = string.Join(", ", ozellikler.Select(o => zorunlular.Contains(o.Key) ? o.Key : o.Key + "?"));
            m.AppendLine($"- {islem.Tur} ({parametreler}): {(tam ? islem.Aciklama : KisaAciklama(islem.Aciklama))}");
        }

        // ---- Örnekler (kısa bağlamda sadece ilk dördü ve veri sorusu örneği) ----
        var ornekler = OrnekMetni.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries).Select(o => o.Trim('\n', ' ')).ToList();
        var baslik = ornekler[0];
        var secilen = tam ? ornekler.Skip(1) : ornekler.Skip(1).Where((o, sira) => sira < 3 || o.Contains("veri_sorgula"));
        m.AppendLine();
        m.AppendLine(baslik);
        foreach (var ornek in secilen) { m.AppendLine(); m.AppendLine(ornek); }
        return m.ToString();
    }

    // ---------------- Yardımcılar ----------------

    private static string Liste(IEnumerable<string> ogeler)
    {
        var liste = ogeler.ToList();
        return liste.Count == 0 ? "(yok)" : string.Join(", ", liste);
    }

    private static string Kisalt(string? metin, int uzunluk)
    {
        metin = (metin ?? "").Replace("\r", " ").Replace("\n", " ");
        return metin.Length <= uzunluk ? metin : metin[..uzunluk] + "…";
    }


    /// <summary>Modele gösterilen örnekler (boş satırla ayrılır; ilk paragraf başlıktır).</summary>
    private const string OrnekMetni = """

            ÖRNEKLER (adlar örnektir; gerçek adları SİTENİN DURUMU'ndan al):

            İstek: Meslek gruplarına göre indirim yap, filtrede de indirimli araçlar görünsün
            Cevap: {"dusunce":"Müşteri grubu indirimi: Meslek bilgisi yoksa eklenir, her meslek için ayrı kampanya. Filtre isteniyor: FiltreIndirimli kapalıysa açılır.","anladigim":"Müşterilere meslekleri sorulacak; öğrenci, öğretmen ve sağlık çalışanlarına indirim yapılacak ve araç listesinde indirim filtresi açılacak. Oranları ben seçtim: %10, %15, %12.","islemler":[{"tur":"musteri_bilgisi_ekle","ad":"Meslek","bilgi_turu":"secim","secenekler":["Öğrenci","Öğretmen","Sağlık çalışanı","Diğer"],"kayitta_sor":true,"zorunlu":false},{"tur":"kampanya_ekle","ad":"Öğrenci indirimi","indirim_yuzdesi":10,"rozet":"Öğrencilere %10","musteri_bilgisi":"Meslek","musteri_degeri":"Öğrenci"},{"tur":"kampanya_ekle","ad":"Öğretmen indirimi","indirim_yuzdesi":15,"rozet":"Öğretmenlere %15","musteri_bilgisi":"Meslek","musteri_degeri":"Öğretmen"},{"tur":"kampanya_ekle","ad":"Sağlık çalışanı indirimi","indirim_yuzdesi":12,"rozet":"Sağlıkçılara %12","musteri_bilgisi":"Meslek","musteri_degeri":"Sağlık çalışanı"},{"tur":"ayar_degistir","ayar":"FiltreIndirimli","deger":"true"}]}

            İstek: Ana sayfadaki büyük başlık "Hayalindeki araç burada" olsun, butonlar turuncu olsun
            Cevap: {"dusunce":"Büyük başlık için ana_baslik_degistir, buton rengi AnaRenk ayarı.","anladigim":"Ana sayfanın büyük başlığı değişecek (\"araç\" renkli) ve ana renk turuncu yapılacak.","islemler":[{"tur":"ana_baslik_degistir","metin":"Hayalindeki araç burada","renkli_kisim":"araç"},{"tur":"ayar_degistir","ayar":"AnaRenk","deger":"#f97316"}]}

            İstek: Lüks araçlarda 5 gün ve üzeri kiralamalara %8 indirim yap
            Cevap: {"dusunce":"Araç kategorisi ve gün koşulu: müşteri bilgisi gerekmez, kampanya_ekle kategori + en_az_gun.","anladigim":"Lüks kategorisinde 5 gün ve üzeri kiralamalara %8 indirim yapılacak.","islemler":[{"tur":"kampanya_ekle","ad":"Lüks uzun kiralama indirimi","indirim_yuzdesi":8,"rozet":"5+ gün %8","kategori":"Lüks","en_az_gun":5}]}

            İstek: Araçlara klima bilgisi ekle, filtrede seçilebilsin
            Cevap: {"dusunce":"Klima hazır özelliklerden; değerleri kendiliğinden dolar, ayrıca değer vermeye gerek yok.","anladigim":"Araçlara Klima (Var/Yok) özelliği eklenecek; araçların değerleri hazır bilgilerden dolacak ve filtrede görünecek.","islemler":[{"tur":"arac_ozelligi_ekle","ad":"Klima","ozellik_turu":"evet_hayir","filtrede_goster":true,"kartta_goster":true}]}

            İstek: 34 ABC 123'ün günlük fiyatı 1800 olsun, Ankara şubesine taşınsın
            Cevap: {"dusunce":"Tek araç, belli fiyat ve şube değişikliği: arac_guncelle. Şube adı ŞUBELER'de Ankara Esenboğa.","anladigim":"34 ABC 123 plakalı aracın günlük fiyatı 1.800 ₺ olacak ve Ankara Esenboğa şubesine taşınacak.","islemler":[{"tur":"arac_guncelle","arac":"34 ABC 123","gunluk_fiyat":1800,"yeni_sube":"Ankara Esenboğa"}]}

            İstek: Bu ay en çok kazandıran araç hangisi?
            Cevap: {"dusunce":"Araç bazında bu ayın geliri ÖZET'te yok; gelir sorgusu gerekiyor.","anladigim":"Bu ayın gelir raporuna bakıyorum.","islemler":[{"tur":"veri_sorgula","sorgu":"gelir","adet":5}]}
            (Sistem SORGU SONUÇLARI'nı gönderir; sonra:)
            Cevap: {"dusunce":"Sonuçlarda ilk sıradaki araç en çok kazandıran.","anladigim":"Bu ayın en çok kazandıran aracı soruldu.","islemler":[{"tur":"cevap_ver","metin":"Bu ay en çok kazandıran araç 34 AB 100 Renault Clio: 18.400 ₺ (6 kiralama). İkinci 06 XY 200 Fiat Egea: 15.200 ₺."}]}

            İstek: Bekleyen talepleri onayla
            Cevap: {"dusunce":"BEKLEYEN TALEPLER listesindeki her kod için ayrı rezervasyon_onayla; alış tarihi geçmiş olanlar onaylanamaz.","anladigim":"Alış tarihi geçmemiş bekleyen 2 talep onaylanacak.","islemler":[{"tur":"rezervasyon_onayla","kod":"RZ-2026-0101"},{"tur":"rezervasyon_onayla","kod":"RZ-2026-0102"}]}

            İstek: Ahmet Yılmaz'ı kara listeye al, aracı hasarlı getirdi
            Cevap: {"dusunce":"Kullanıcı işlemi: kara_liste, sebep hasar.","anladigim":"Ahmet Yılmaz kara listeye alınacak (sebep: aracı hasarlı getirdi).","islemler":[{"tur":"kara_liste","kisi":"Ahmet Yılmaz","kara_listede":true,"sebep":"Aracı hasarlı getirdi"}]}

            İstek: SSS sayfasına "Depozito ne zaman iade edilir?" sorusunu ekle
            Cevap: {"dusunce":"SSS sayfası var (soru-cevap düzeni); metnin sonuna ## soru ve cevabı eklenir.","anladigim":"SSS sayfasına depozito iadesi sorusu ve cevabı eklenecek.","islemler":[{"tur":"sayfa_guncelle","sayfa":"sss","icerige_ekle":"## Depozito ne zaman iade edilir?\nDepozito, araç hasarsız ve eksiksiz teslim edildiğinde iade işlemiyle birlikte aynı gün içinde iade edilir; bankanıza göre hesabınıza geçmesi birkaç iş günü sürebilir."}]}

            İstek: Yeni bir Clio ekle
            Cevap: {"dusunce":"Araç eklemek için plaka zorunlu ve tahmin edilemez; fiyat ve şubeyi de sormak iyi olur.","anladigim":"Yeni araç eklemek için plaka gerekiyor.","islemler":[{"tur":"cevap_ver","metin":"Yeni Renault Clio'yu eklemem için plakasını yazar mısınız? İsterseniz günlük fiyatını, model yılını ve hangi şubede duracağını da yazın; yazmazsanız filodaki diğer Clio'nun bilgilerini kullanırım."}]}
            """;

    /// <summary>Kısa bağlamda işlem açıklaması: ilk cümle, en çok ~90 karakter (işlem ve parametre adları zaten açıklayıcı).</summary>
    private static string KisaAciklama(string aciklama)
    {
        var nokta = aciklama.IndexOf(". ", StringComparison.Ordinal);
        var ilk = nokta > 0 ? aciklama[..(nokta + 1)] : aciklama;
        if (ilk.Length <= 90) return ilk;
        var kes = ilk.LastIndexOfAny([',', ';', '('], 90);
        return (kes > 40 ? ilk[..kes] : ilk[..90]).TrimEnd() + "…";
    }
}
