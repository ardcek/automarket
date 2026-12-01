// ============================================================================
// BİR KEZ YAPILAN GÜNCELLEMELER: var olan (canlı) veritabanına sonradan eklenen hazır içerik
//   • KVKK sayfaları   • hazır yanıtlar   • filoya eklenen yeni araçlar
// Her iş SistemKayitlari tablosuna adıyla yazılır; bir daha çalışmaz. Böylece panelden silinen bir araç ya da
// sayfa, site yeniden başlayınca GERİ GELMEZ ve panelde değiştirilen bir şeyin üzerine yazılmaz.
// OrnekVeriler.YukleAsync açılışta çağırır. Yeni iş eklemek: aşağıya bir satır.
// ============================================================================
using AracKiralama.Modeller;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Veri;

public static class Guncellemeler
{
    public static async Task UygulaAsync(VeriTabani vt, ILogger log)
    {
        await BirKezAsync(vt, log, "kvkk-2026-12", KvkkSayfalariAsync);
        await BirKezAsync(vt, log, "hazir-yanitlar-1", HazirYanitlarAsync);
        await BirKezAsync(vt, log, "filo-2026-12", FiloyuBuyutAsync);
        await BirKezAsync(vt, log, "destek-sorulari-1", DestekSorulariAsync);
        await BirKezAsync(vt, log, "kvkk-engel-1", KvkkEngelAsync);
    }

    private static async Task BirKezAsync(VeriTabani vt, ILogger log, string anahtar, Func<VeriTabani, Task<string>> is_)
    {
        if (await vt.SistemKayitlari.AnyAsync(k => k.Anahtar == anahtar)) return;
        try
        {
            await using var islem = await vt.Database.BeginTransactionAsync();
            var sonuc = await is_(vt);
            vt.SistemKayitlari.Add(new SistemKaydi { Anahtar = anahtar });
            await vt.SaveChangesAsync();
            await islem.CommitAsync();
            log.LogInformation("Güncelleme yapıldı: {Anahtar} ({Sonuc})", anahtar, sonuc);
        }
        catch (Exception hata)   // içerik eklenemedi diye site açılmamazlık etmesin; bir sonraki açılışta yeniden denenir
        {
            vt.ChangeTracker.Clear();
            log.LogError(hata, "Güncelleme yapılamadı: {Anahtar}", anahtar);
        }
    }

    // ------------------------------------------------------------------ KVKK
    private static async Task<string> KvkkSayfalariAsync(VeriTabani vt)
    {
        int yeni = 0, yenilenen = 0;
        foreach (var sayfa in KvkkMetinleri.Sayfalar())
        {
            var mevcut = await vt.Sayfalar.FirstOrDefaultAsync(s => s.Adres == sayfa.Adres);
            if (mevcut == null) { vt.Sayfalar.Add(sayfa); yeni++; }
            else if (KvkkMetinleri.EskiMetinMi(mevcut.Icerik)) { mevcut.Icerik = sayfa.Icerik; yenilenen++; }   // panelden yazılmış metne dokunulmaz
        }
        await vt.SaveChangesAsync();
        return $"{yeni} yeni sayfa, {yenilenen} yenilenen";
    }

    private static async Task<string> KvkkEngelAsync(VeriTabani vt)
    {
        var degisen = 0;
        foreach (var s in await vt.Sayfalar.Where(s => s.Adres == "destek-aydinlatma" || s.Adres == "kvkk-politikasi").ToListAsync())
            foreach (var (eski, yeni) in KvkkMetinleri.EngelDegisiklikleri)
                if (s.Icerik.Contains(eski) && !s.Icerik.Contains(yeni)) { s.Icerik = s.Icerik.Replace(eski, yeni); degisen++; }
        await vt.SaveChangesAsync();
        return $"{degisen} cümle";
    }

    // ------------------------------------------------------------------ HAZIR SORULAR (yardım penceresi)
    private static async Task<string> DestekSorulariAsync(VeriTabani vt)
    {
        if (await vt.DestekSorulari.AnyAsync()) return "zaten var";
        var sira = 0;
        void Ekle(string grup, string ikon, string soru, string cevap, string? adres = null, string? yazi = null, string? es = null, bool one = false)
            => vt.DestekSorulari.Add(new DestekSorusu { Grup = grup, Ikon = ikon, Soru = soru, Cevap = cevap, DugmeAdres = adres, DugmeYazi = yazi, Anahtarlar = es, OneCikan = one, Sira = sira += 10 });

        const string r = "Rezervasyon", ri = "bi-calendar2-check";
        Ekle(r, ri, "Nasıl araç kiralarım?", "Üç adımda kiralayabilirsiniz:\n• Tarih ve şube seçip aracı bulun.\n• Üye olun, ehliyet bilgilerinizi bir kez girin.\n• Talebinizi gönderin; onaylanınca aracı şubeden teslim alın.", "/Araclar", "Araç bul", "kirala rezervasyon yap kiralamak", true);
        Ekle(r, ri, "Rezervasyonumu nereden görürüm?", "Giriş yaptıktan sonra Hesabım sayfasında bütün rezervasyonlarınızı, durumlarını ve sözleşmenizi görebilirsiniz.", "/Profil", "Rezervasyonlarım", "rezervasyonlarım kiralamam talebim durum");
        Ekle(r, ri, "Talebim ne zaman onaylanır?", "Talepleri ekibimiz çalışma saatlerinde ({saatler}) inceler. Durumu Hesabım sayfasından izleyebilirsiniz; \"Onaylandı\" yazınca araç sizin için ayrılmıştır.", "/Profil", "Durumu gör", "onay bekliyor onaylanmadı");
        Ekle(r, ri, "Rezervasyonumu nasıl iptal ederim?", "Hesabım sayfasında rezervasyonun yanındaki İptal düğmesine basın.\n• Alışa {iptal-saati} saatten fazla varken iptal ücretsizdir.\n• Daha geç iptalde 1 günlük ücret kesilir.", "/Profil", "Rezervasyonlarım", "iptal vazgeç cayma iade", true);
        Ekle(r, ri, "Kiralama süremi uzatabilir miyim?", "İade saatinden önce bize haber verin; araç sonraki günlerde müsaitse süreyi uzatırız. Tek rezervasyon en fazla {en-uzun} gün olabilir.", null, null, "uzatma uzat süre ek gün");

        const string f = "Fiyat ve ödeme", fi = "bi-wallet2";
        Ekle(f, fi, "Fiyatlar ne kadar?", "Filomuzda {arac-sayisi} araç var ve günlük fiyatlar {en-dusuk-fiyat}'den başlıyor. Tarih seçtiğinizde her aracın toplam fiyatını görürsünüz.", "/Araclar?Siralama=fiyat-artan", "Ucuzdan pahalıya", "ücret kaç para günlük tutar", true);
        Ekle(f, fi, "Depozito ne kadar, ne zaman iade edilir?", "Depozito aracı teslim alırken alınır, araç sorunsuz iade edilince geri verilir. Araç sınıfına göre:\n{depozito-listesi}", null, null, "provizyon bloke teminat depozit", true);
        Ekle(f, fi, "Nasıl ödeme yaparım?", "Üyelik ve rezervasyonda kart bilgisi istemiyoruz. Ödeme şubede nakit, kart ya da havale ile yapılır; toplam tutarı rezervasyon özetinde baştan görürsünüz.", null, null, "kredi kartı nakit havale taksit fatura");
        Ekle(f, fi, "İndirim ve kampanyalar neler?", "{kampanya-listesi}\nAyrıca {haftalik-gun} gün ve üzerinde {haftalik-indirim}, {aylik-gun} gün ve üzerinde {aylik-indirim} indirim kendiliğinden uygulanır.", "/Araclar?SadeceIndirimli=true", "İndirimli araçlar", "öğretmen öğrenci meslek emekli memur promosyon kupon", true);
        Ekle(f, fi, "Gizli ücret var mı?", "Hayır. Kira bedeli, seçtiğiniz ek hizmetler ve varsa tek yön ücreti rezervasyon özetinde baştan görünür. Sonradan yalnızca geç iade, eksik yakıt ya da hasar olursa ücret çıkar.", "/Sayfa/kiralama-kosullari", "Kiralama koşulları", "ekstra ek ücret masraf komisyon");

        const string s = "Şartlar ve belgeler", si = "bi-card-checklist";
        Ekle(s, si, "Hangi belgeler gerekli?", "• Geçerli sürücü belgeniz\n• Kimliğiniz (yabancı misafirlerimiz için pasaport)\nAslını teslimde kontrol ederiz, kopyasını saklamayız.", null, null, "evrak ehliyet kimlik pasaport gerekli", true);
        Ekle(s, si, "Yaş ve ehliyet şartı nedir?", "Araç sınıfına göre en az yaş ve ehliyet süresi:\n{yas-listesi}", null, null, "yaşım kaç yaş genç sürücü ehliyet yılı 18 19 20 21");
        Ekle(s, si, "Ek sürücü ekleyebilir miyim?", "Evet, rezervasyon adımında \"Ek Sürücü\" hizmetini seçebilirsiniz. Ek sürücü de aynı yaş ve ehliyet şartlarına uymalıdır.", null, null, "ikinci sürücü eşim arkadaşım kullanabilir");
        Ekle(s, si, "Ek hizmetler neler?", "Rezervasyon adımında ekleyebilecekleriniz:\n{ekstra-listesi}", null, null, "bebek koltuğu çocuk navigasyon wifi zincir kasko");

        const string t = "Teslim ve iade", ti = "bi-geo-alt";
        Ekle(t, ti, "Şubeleriniz nerede?", "{sube-listesi}", "/#subeler", "Şubeler", "adres konum havalimanı ofis yeriniz", true);
        Ekle(t, ti, "Aracı başka şubeye bırakabilir miyim?", "Evet. Farklı şubeye iadede {tek-yon} tek yön ücreti alınır ve rezervasyon özetinde baştan gösterilir.", null, null, "tek yön farklı şehir bırakma");
        Ekle(t, ti, "Geç iade edersem ne olur?", "İade saatinden sonra {gecikme-tolerans} dakikaya kadar ek ücret alınmaz. Sonrasında başlayan her gün için günlük ücretin {gecikme-carpani} katı uygulanır. Gecikecekseniz lütfen haber verin.", null, null, "gecikme geciktim geç kaldım saat");
        Ekle(t, ti, "Yakıt kuralı nedir?", "Aracı teslim aldığınız yakıt seviyesiyle iade edersiniz. Eksik her çeyrek depo için {yakit-ucreti} alınır.", null, null, "benzin mazot depo dolu yakıt");
        Ekle(t, ti, "Çalışma saatleriniz nedir?", "Çalışma saatlerimiz: {saatler}", null, null, "açık mı kaçta kapanıyor mesai pazar");

        const string y = "Yolda", yi = "bi-cone-striped";
        Ekle(y, yi, "Kaza yaptım, ne yapmalıyım?", "Geçmiş olsun. Önce güvende olduğunuzdan emin olun; yaralı varsa 112'yi arayın.\n• Aracı güvenli bir yere alın, reflektör koyun.\n• Karşı tarafla tutanak düzenleyin, fotoğraf çekin.\n• Aracı bizden habersiz tamire vermeyin, hemen {telefon} numarasını arayın.", null, null, "çarptım hasar tutanak kaza çizik", true);
        Ekle(y, yi, "Araç arızalandı / yolda kaldım", "Aracı güvenli bir yere çekin ve {telefon} numarasını arayın; yol yardım yönlendirelim.", null, null, "arıza bozuldu lastik patladı çekici akü");
        Ekle(y, yi, "Kilometre sınırı var mı?", "Fiyat hesabımızda kilometre aşım ücreti yoktur. Çok uzun bir yol planlıyorsanız temsilcimize danışabilirsiniz.", null, null, "km limit kilometre aşım");
        Ekle(y, yi, "HGS ve trafik cezaları nasıl ödenir?", "Otoyol ve köprü geçişleri ile trafik cezaları, kiralama süresinde aracı kullanan kişiye yansıtılır.", null, null, "ogs otoyol köprü geçiş ceza radar");

        const string h = "Üyelik ve güvenlik", hi = "bi-person-lock";
        Ekle(h, hi, "Nasıl üye olurum?", "Üyelik ücretsizdir ve bir dakika sürer; kart bilgisi istenmez.", "/Hesap/Kayit", "Üye ol", "kayıt hesap açma üyelik");
        Ekle(h, hi, "Şifremi unuttum", "Giriş sayfasındaki \"Şifremi unuttum\" ile e-postanıza yenileme bağlantısı gönderebilirsiniz. Gelmezse gereksiz klasörüne bakın.", "/Hesap/SifremiUnuttum", "Şifremi yenile", "giremiyorum giriş yapamıyorum parola");
        Ekle(h, hi, "Kişisel verilerim güvende mi?", "Verileriniz yalnızca kiralama için kullanılır, satılmaz. Giriş yaptıktan sonra Hesabım → \"Verilerimi indir\" ile kopyasını alabilirsiniz.", "/Sayfa/kvkk", "Aydınlatma metni", "kvkk gizlilik çerez hesabımı sil veri");
        await vt.SaveChangesAsync();
        return $"{sira / 10} soru";
    }

    // ------------------------------------------------------------------ HAZIR YANITLAR
    private static async Task<string> HazirYanitlarAsync(VeriTabani vt)
    {
        if (await vt.HazirYanitlar.AnyAsync()) return "zaten var";
        var sira = 0;
        foreach (var (grup, baslik, metin) in new (string, string, string)[]
        {
            ("1. Karşılama", "Merhaba (adını biliyorum)", "Merhaba {isim}, {marka} ile iletişime geçtiğiniz için teşekkürler. Ben {temsilci}. Sizlere nasıl yardımcı olabilirim?"),
            ("1. Karşılama", "Merhaba (adını bilmiyorum)", "Merhabalar, {marka} ile iletişime geçtiğiniz için teşekkürler. Ben {temsilci}. İsminizi öğrenebilir miyim?"),
            ("1. Karşılama", "Tekrar merhaba", "Tekrar merhaba {isim}, ben {temsilci}. Yazışmanızı inceledim, hemen yardımcı oluyorum."),
            ("2. Görüşme", "Kontrol ediyorum", "Hemen kontrol ediyorum {isim}, bir dakikanızı rica edeceğim."),
            ("2. Görüşme", "Beklettiğim için özür", "Beklettiğim için özür dilerim {isim}, ilgileniyorum."),
            ("2. Görüşme", "Rezervasyon kodu iste", "Size yardımcı olabilmem için rezervasyon kodunuzu (RZ ile başlar) paylaşır mısınız?"),
            ("2. Görüşme", "Telefon / e-posta iste", "Sizi bilgilendirebilmemiz için size ulaşabileceğimiz bir telefon ya da e-posta paylaşır mısınız?"),
            ("2. Görüşme", "Özel bilgi yazmayın", "Güvenliğiniz için lütfen buraya T.C. kimlik numarası, kart bilgisi ya da şifre yazmayın. Bunları sizden hiçbir zaman istemeyiz."),
            ("3. Kiralama", "Gerekli belgeler", "Teslimde geçerli sürücü belgenizin ve kimliğinizin aslı yeterli. Yaş ve ehliyet süresi şartı araç sınıfına göre değişiyor; araç sayfasında \"Kiralama şartları\" bölümünde görebilirsiniz."),
            ("3. Kiralama", "İptal bilgisi", "Rezervasyonunuzu Hesabım sayfasından iptal edebilirsiniz. Ücretsiz iptal süresi ve koşullar Kiralama Koşulları sayfamızda yazıyor."),
            ("3. Kiralama", "Araç müsait değil", "Seçtiğiniz tarihlerde bu araç dolu görünüyor {isim}. Dilerseniz aynı sınıftan müsait araçları hemen sıralayayım."),
            ("3. Kiralama", "Uzatma talebi", "Süre uzatma talebinizi aldım. Aracın sonraki günlerdeki müsaitliğini kontrol edip size döneceğim."),
            ("3. Kiralama", "Kampanya bilgisi", "Meslek grubunuza özel indirim olabilir {isim}. Profilinizde Meslek alanını doldurursanız uygun kampanya otomatik uygulanır."),
            ("4. Acil", "Kaza / arıza", "Geçmiş olsun {isim}. Önce güvende olduğunuzdan emin olun; yaralı varsa 112'yi arayın. Lütfen aracı güvenli bir yere alın, kaza varsa tutanak düzenleyip fotoğraf çekin. Yol yardım için: {telefon}"),
            ("4. Acil", "Şikâyet", "Yaşadığınız durum için çok üzgünüm {isim}. Konuyu kayda aldım, yetkili arkadaşımla birlikte inceleyip size geri döneceğim."),
            ("5. Kapanış", "Başka bir konu?", "Yardımcı olabileceğim başka bir konu var mı {isim}?"),
            ("5. Kapanış", "İyi yolculuklar", "Bizi tercih ettiğiniz için teşekkürler {isim}. Güvenli ve keyifli yolculuklar dileriz!"),
            ("5. Kapanış", "Cevap gelmedi", "Uzun süredir yanıt alamadığım için görüşmeyi kapatıyorum {isim}. Yeni bir sorunuz olursa buraya yazmanız yeterli."),
        }) vt.HazirYanitlar.Add(new HazirYanit { Grup = grup, Baslik = baslik, Metin = metin, Sira = sira += 10 });
        await vt.SaveChangesAsync();
        return $"{sira / 10} metin";
    }

    // ------------------------------------------------------------------ YENİ ARAÇLAR
    // (marka, model, sınıf, koltuk, yakıt, vites, günlük fiyat, yıl, renk, km, şehir)
    // Fotoğraf: wwwroot/img/cars/Marka_Model.jpg · teknik bilgiler: Yardimcilar/AracKatalogu.cs
    public static readonly (string Marka, string Model, string Kategori, int Koltuk, string Yakit, string Vites, decimal Gunluk, int Yil, string Renk, int Km, string Sehir)[] YeniAraclar =
    [
        ("Renault", "Clio", "Ekonomi", 5, "Benzin", "Otomatik", 2150, 2025, "Kırmızı", 8_400, "Bursa"), ("Renault", "Clio", "Ekonomi", 5, "Benzin", "Manuel", 1850, 2023, "Beyaz", 41_200, "Ankara"),
        ("Renault", "Clio", "Ekonomi", 5, "Benzin", "Otomatik", 2050, 2024, "Gri", 22_700, "Antalya"), ("Renault", "Megane", "Orta Sınıf", 5, "Dizel", "Otomatik", 2650, 2024, "Beyaz", 26_300, "İzmir"),
        ("Renault", "Megane", "Orta Sınıf", 5, "Dizel", "Otomatik", 2550, 2023, "Lacivert", 48_900, "Bursa"), ("Renault", "Talisman", "Orta Sınıf", 5, "Dizel", "Otomatik", 3050, 2021, "Siyah", 73_400, "Ankara"),
        ("Fiat", "Egea", "Ekonomi", 5, "Dizel", "Manuel", 1800, 2025, "Beyaz", 6_900, "İstanbul"), ("Fiat", "Egea", "Ekonomi", 5, "Benzin", "Manuel", 1750, 2024, "Gümüş", 19_800, "Bursa"),
        ("Fiat", "Egea", "Ekonomi", 5, "Dizel", "Otomatik", 2000, 2025, "Gri", 11_200, "İzmir"), ("Fiat", "Doblo", "Ticari", 5, "Dizel", "Manuel", 2250, 2023, "Beyaz", 52_600, "Bursa"),
        ("Hyundai", "i20", "Ekonomi", 5, "Benzin", "Otomatik", 2050, 2025, "Mavi", 7_300, "Antalya"), ("Hyundai", "i20", "Ekonomi", 5, "Benzin", "Manuel", 1850, 2023, "Beyaz", 38_100, "İstanbul"),
        ("Hyundai", "Bayon", "SUV", 5, "Benzin", "Otomatik", 2900, 2025, "Kırmızı", 9_700, "Bursa"), ("Hyundai", "Tucson", "SUV", 5, "Hibrit", "Otomatik", 4400, 2025, "Siyah", 12_500, "İstanbul"),
        ("Hyundai", "Tucson", "SUV", 5, "Hibrit", "Otomatik", 4250, 2024, "Beyaz", 24_800, "Antalya"),
        ("Peugeot", "3008", "SUV", 5, "Dizel", "Otomatik", 4150, 2024, "Gri", 21_900, "Ankara"), ("Peugeot", "5008", "SUV", 7, "Dizel", "Otomatik", 4850, 2025, "Siyah", 10_400, "İstanbul"),
        ("Peugeot", "5008", "SUV", 7, "Dizel", "Otomatik", 4600, 2023, "Beyaz", 44_700, "Antalya"), ("Peugeot", "208", "Ekonomi", 5, "Elektrik", "Otomatik", 2500, 2024, "Mavi", 17_600, "İzmir"),
        ("Volkswagen", "Golf", "Orta Sınıf", 5, "Benzin", "Otomatik", 3050, 2024, "Beyaz", 23_500, "Bursa"), ("Volkswagen", "Golf", "Orta Sınıf", 5, "Benzin", "Otomatik", 2950, 2023, "Gri", 39_600, "Ankara"),
        ("Volkswagen", "Passat", "Orta Sınıf", 5, "Dizel", "Otomatik", 3500, 2023, "Siyah", 46_300, "İstanbul"), ("Volkswagen", "Tiguan", "SUV", 5, "Dizel", "Otomatik", 4550, 2025, "Beyaz", 9_100, "İzmir"),
        ("Volkswagen", "Tiguan", "SUV", 5, "Dizel", "Otomatik", 4400, 2024, "Lacivert", 27_300, "Bursa"), ("Volkswagen", "Polo", "Ekonomi", 5, "Benzin", "Otomatik", 2300, 2024, "Kırmızı", 20_100, "Antalya"),
        ("Volkswagen", "Transporter", "Ticari", 9, "Dizel", "Manuel", 4500, 2024, "Beyaz", 33_800, "Antalya"), ("Volkswagen", "Caddy", "Ticari", 5, "Dizel", "Manuel", 2500, 2024, "Gri", 29_400, "Bursa"),
        ("Audi", "A3", "Orta Sınıf", 5, "Benzin", "Otomatik", 3550, 2025, "Beyaz", 8_800, "İstanbul"), ("Audi", "A4", "Lüks", 5, "Dizel", "Otomatik", 5050, 2024, "Siyah", 19_900, "Ankara"),
        ("Audi", "A6", "Lüks", 5, "Dizel", "Otomatik", 7100, 2025, "Gri", 9_600, "Bursa"), ("Audi", "Q3", "SUV", 5, "Benzin", "Otomatik", 4750, 2024, "Mavi", 18_200, "İzmir"),
        ("Audi", "Q5", "SUV", 5, "Dizel", "Otomatik", 6100, 2025, "Siyah", 10_900, "İstanbul"), ("Audi", "Q7", "Lüks", 7, "Dizel", "Otomatik", 10_400, 2025, "Beyaz", 7_700, "Antalya"),
        ("Ford", "Focus", "Orta Sınıf", 5, "Dizel", "Otomatik", 2700, 2024, "Beyaz", 25_100, "İstanbul"), ("Ford", "Tourneo Courier", "Ticari", 5, "Dizel", "Manuel", 2400, 2025, "Gümüş", 9_900, "Ankara"),
        ("Ford", "Transit", "Ticari", 9, "Dizel", "Manuel", 4000, 2023, "Beyaz", 57_200, "Bursa"),
    ];

    private static async Task<string> FiloyuBuyutAsync(VeriTabani vt)
    {
        var markalar = await vt.Markalar.ToDictionaryAsync(m => m.Ad);
        var kategoriler = await vt.Kategoriler.ToDictionaryAsync(k => k.Ad);
        var yakitlar = await vt.YakitTurleri.ToDictionaryAsync(y => y.Ad);
        var vitesler = await vt.VitesTurleri.ToDictionaryAsync(v => v.Ad);
        var subeler = await vt.Subeler.OrderBy(s => s.Id).ToListAsync();
        if (subeler.Count == 0) return "şube yok";
        var plakalar = (await vt.Araclar.Select(a => a.Plaka).ToListAsync()).ToHashSet();
        var rastgele = new Random(2026);
        var eklenen = new List<Arac>();
        foreach (var y in YeniAraclar)
        {
            // Panelden silinmiş / adı değişmiş bir tanım varsa o araç atlanır (yarım kayıt oluşmaz)
            if (!markalar.TryGetValue(y.Marka, out var marka) || !kategoriler.TryGetValue(y.Kategori, out var kategori)
                || !yakitlar.TryGetValue(y.Yakit, out var yakit) || !vitesler.TryGetValue(y.Vites, out var vites)) continue;
            var adaylar = subeler.Where(s => s.Sehir == y.Sehir).ToList();
            var sube = adaylar.Count > 0 ? adaylar[eklenen.Count % adaylar.Count] : subeler[eklenen.Count % subeler.Count];
            eklenen.Add(new Arac
            {
                Marka = marka, Model = y.Model, Yil = y.Yil, Kategori = kategori, YakitTuru = yakit, VitesTuru = vites, KoltukSayisi = y.Koltuk, Renk = y.Renk, Kilometre = y.Km,
                GunlukFiyat = y.Gunluk, Depozito = kategori.VarsayilanDepozito, Sube = sube, Plaka = OrnekVeriler.PlakaUret(sube.Sehir, rastgele, plakalar),
                GorselAdresi = $"/img/cars/{y.Marka}_{y.Model.Replace(' ', '_')}.jpg",
                Aciklama = $"{y.Yil} model {y.Marka} {y.Model}; {y.Renk.ToLower(Bicim.Tr)} renk, {y.Vites.ToLower(Bicim.Tr)} vites, {kategori.Ad.ToLower(Bicim.Tr)} sınıfında konforlu ve bakımlı bir araç.",
            });
        }
        vt.Araclar.AddRange(eklenen);
        await vt.SaveChangesAsync();

        // Panelden eklenmiş hazır özellikler (motor hacmi, kasa...) yeni araçlarda da dolsun: filtreler eksiksiz çalışır
        foreach (var ozellik in await vt.AracOzellikleri.ToListAsync())
            if (AracKatalogu.Doldurabilir(AracKatalogu.SablonKodu(ozellik)))
                foreach (var arac in eklenen) await AracKatalogu.DoldurAsync(vt, ozellik, sadeceAracId: arac.Id);
        return $"{eklenen.Count} araç";
    }
}
