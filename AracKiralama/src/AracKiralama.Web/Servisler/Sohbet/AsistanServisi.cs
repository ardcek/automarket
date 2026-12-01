// ============================================================================
// SİTE ASİSTANI: müşterinin yazdığını anlayıp cevap hazırlar. Yapay zekâ DEĞİLDİR, internete / dış servise gitmez.
// Sıra: 1) ad söyledi mi  2) konu listesi (Konular)  3) araç araması ("7 kişilik otomatik", "en ucuz")
//       4) Hazır sorular (Yönetim → Canlı Destek → Hazır sorular) ve Sıkça Sorulan Sorular sayfası
//       5) yakın sorular varsa "Bunu mu demek istediniz?"  6) anlaşılmadı → ilkinde yeniden sorar, ikincisinde temsilci
// Tek harf hatası tolere edilir: "depzito", "rezarvasyon" (Yakin).
// Fiyat, yaş, depozito, şube gibi bilgiler HEP veritabanından / ayarlardan okunur; koda sayı yazılmaz.
//
// Yeni konu eklemek: Konular listesine bir satır. "a+b" = ikisi birden geçsin. Kelimeler KÖK yazılır ("iptal" → "iptali").
// ============================================================================
using System.Text;
using System.Text.RegularExpressions;
using AracKiralama.Modeller;
using AracKiralama.Veri;
using AracKiralama.Yardimcilar;
using Microsoft.EntityFrameworkCore;

namespace AracKiralama.Servisler;

public class AsistanCevabi
{
    public string Metin { get; init; } = "";
    public List<SohbetDugmesi> Dugmeler { get; init; } = new();
    public bool TemsilciIstendi { get; init; }
    public bool Anlasilmadi { get; init; }
    public string? YeniAd { get; init; }
}

public class AsistanServisi(VeriTabani vt, IcerikServisi icerik, SiteAyarlari ayar, DestekSorulari sorular)
{
    private static readonly SohbetDugmesi Temsilci = new("Temsilciye bağlan", Mesaj: "Temsilciye bağlanmak istiyorum");

    /// <summary>Pencere ilk açıldığında ve "anlamadım"da görünen hızlı sorular.</summary>
    public static readonly List<SohbetDugmesi> HizliSorular =
    [
        new("Araçları gör", Adres: "/Araclar"), new("En uygun fiyatlı araçlar", Mesaj: "En ucuz araçlar hangileri?"),
        new("Hangi belgeler gerekli?", Mesaj: "Hangi belgeler gerekli?"), new("Depozito ne kadar?", Mesaj: "Depozito ne kadar?"),
        new("İptal koşulları", Mesaj: "İptal edebilir miyim?"), Temsilci
    ];

    public async Task<AsistanCevabi> CevapAsync(SohbetGorusmesi g, string metin)
    {
        var sade = Sadelestir(metin);
        var kelimeler = sade.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        // 1) Adını söyledi mi? (ziyaretçi, adı henüz bilinmiyor)
        // "adım Ahmet" her zaman; tek başına "Ahmet" sadece ad sorulduktan sonraki ilk cevapsa (yoksa "aynen" de ad sanılırdı)
        if (g.Kullanici == null && string.IsNullOrEmpty(g.Ad) && AdBul(metin, kelimeler) is { } ad
            && (kelimeler.Any(k => k is "ben" or "adim" or "ismim") || (g.Konu == null && await AracAraAsync(kelimeler, sade) == null)))
            return new() { YeniAd = ad, Metin = $"Memnun oldum {ad}! Size nasıl yardımcı olabilirim?", Dugmeler = HizliSorular };

        var hitap = (g.Kullanici?.Ad ?? g.Ad)?.Trim();

        // Hazır sorunun kendisi yazıldıysa / basıldıysa doğrudan cevabı
        var hazir = await sorular.AraAsync(kelimeler);
        if (hazir.FirstOrDefault(h => Sadelestir(h.Soru.Soru) == sade) is { Soru: { } tam }) return SoruCevabi(tam);

        // 2) Konular: en yüksek puanlı konu
        var (konu, puan) = KonuBul(kelimeler);
        // 3) Araç araması: marka / sınıf / vites / yakıt / koltuk / bütçe geçiyorsa. Fiyat sorusu + araç adı da buradan cevaplanır.
        if (konu is null or "fiyat" or "arac" or "selam" && await AracAraAsync(kelimeler, sade) is { } arac) return arac;
        if (konu != null && puan > 0) return await KonuCevabiAsync(konu, g, hitap);

        // 4) Sıkça Sorulan Sorular (panelden yazılan sayfa)
        if (SssBul(kelimeler) is { } sss)
            return new() { Metin = sss, Dugmeler = [new("Tüm sorular", Adres: "/Sayfa/sss"), Temsilci] };

        if (hazir.Count > 0 && hazir[0].Puan >= .6) return SoruCevabi(hazir[0].Soru, hazir.Skip(1).Where(h => h.Puan >= .5).Select(h => h.Soru).Take(2));
        // 5) Yakın sorular
        if (hazir.Count > 0)
            return new()
            {
                Anlasilmadi = g.AnlasilmayanSayisi > 0, Metin = "Bunlardan birini mi soruyorsunuz? Değilse biraz daha ayrıntı yazabilir ya da temsilcimize bağlanabilirsiniz.",
                Dugmeler = hazir.Take(3).Select(h => new SohbetDugmesi(h.Soru.Soru, Mesaj: h.Soru.Soru)).Append(Temsilci).ToList()
            };

        // 6) Anlaşılmadı
        return new()
        {
            Anlasilmadi = true,
            Metin = "Bunu tam anlayamadım. Başka kelimelerle yazabilir misiniz ya da aşağıdakilerden birini seçebilir misiniz? İsterseniz sizi bir temsilcimize bağlayayım.",
            Dugmeler = HizliSorular
        };
    }

    private static AsistanCevabi SoruCevabi(DestekSorusu s, IEnumerable<DestekSorusu>? benzer = null)
    {
        var d = new List<SohbetDugmesi>();
        if (!string.IsNullOrEmpty(s.DugmeAdres)) d.Add(new(s.DugmeYazi ?? "Aç", Adres: s.DugmeAdres));
        d.AddRange((benzer ?? []).Select(b => new SohbetDugmesi(b.Soru, Mesaj: b.Soru)));
        d.Add(Temsilci);
        return new() { Metin = s.Cevap, Dugmeler = d };
    }

    /// <summary>Kelime köke uyuyor mu? Türkçe ekler ("iptali") ve 5+ harfte tek harf hatası ("depzito") sayılır.</summary>
    public static bool Yakin(string kelime, string kok)
    {
        if (kok.Length <= 3 || kelime.Length <= 3) return kelime == kok;
        var ortak = Math.Min(kelime.Length, kok.Length);
        if (kelime.StartsWith(kok, StringComparison.Ordinal) || (kelime.Length >= 4 && kok.StartsWith(kelime, StringComparison.Ordinal))) return true;
        if (kok.Length >= 6 && kelime.Length >= 6 && kelime[..5] == kok[..5]) return true;          // "kiralama" ~ "kiralayabilir"
        return YazimHatasi(kelime, kok);
    }

    private static bool YazimHatasi(string kelime, string kok)
    {
        if (kok.Length < 5 || kelime.Length < 5) return false;
        // Tek harf hatası: eksik, fazla ya da yanlış harf (kelimenin kök uzunluğundaki başına bakılır)
        foreach (var uzunluk in new[] { kok.Length - 1, kok.Length, kok.Length + 1 })
            if (uzunluk <= kelime.Length && kelime[0] == kok[0] && Fark(kelime[..uzunluk], kok) <= 1) return true;
        return false;
    }

    private static int Fark(string a, string b)
    {
        var d = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var onceki = d[0];
            d[0] = i;
            for (var j = 1; j <= b.Length; j++)
                (onceki, d[j]) = (d[j], Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), onceki + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return d[b.Length];
    }

    // ================================================================== KONULAR
    private static readonly (string Kod, int Agirlik, string[] Anahtarlar)[] Konular =
    [
        ("kaza",        5, ["kaza", "carpis", "carptim", "yolda+kal", "ariza", "bozul", "lastik+patla", "yanma", "cekici"]),
        ("temsilci",    5, ["temsilci", "canli+destek", "gercek+insan", "insanla", "musteri+hizmet", "yetkili", "biriyle+gorus", "operator", "birine+baglan"]),
        ("sikayet",     4, ["sikayet", "memnun+degil", "rezalet", "magdur", "iade+para", "param+geri"]),
        ("iptal",       4, ["iptal", "vazgec", "cayma"]),
        ("rezervasyonum", 4, ["rezervasyonum", "rezervasyonlarim", "kiralamam", "sozlesmem", "sozlesmemi", "talebim"]),
        ("sifre",       4, ["sifremi", "sifre+unut", "giremiyorum", "giris+yapamiyor", "hesabima+gir"]),
        ("depozito",    4, ["depozito", "provizyon", "teminat", "bloke"]),
        ("belge",       3, ["belge", "evrak", "ne+gerek", "kimlik", "pasaport", "ne+lazim", "istenen"]),
        ("yas",         3, ["yasim", "yasinda", "yas+sinir", "kac+yas", "yas+sart", "genc+surucu", "ehliyet+yil", "ehliyetim+yeni", "kac+yillik"]),
        ("yakit",       3, ["yakit", "benzin+kim", "depo+dolu", "depoyu", "mazot"]),
        ("km",          3, ["kilometre", "km", "km+sinir"]),
        ("gec",         3, ["gec+iade", "gec+getir", "gecik", "saat+gec", "uzat"]),
        ("tekyon",      3, ["farkli+sube", "baska+sehir", "baska+sube", "tek+yon", "birakabilir"]),
        ("eksurucu",    3, ["ek+surucu", "ikinci+surucu", "esim+kullan", "arkadasim+kullan", "baskasi+kullan"]),
        ("sigorta",     3, ["kasko", "sigorta", "hasar", "cizik", "muafiyet"]),
        ("ekstra",      3, ["bebek+koltu", "cocuk+koltu", "navigasyon", "wifi", "wi", "zincir", "ek+hizmet", "ekstra"]),
        ("hgs",         3, ["hgs", "ogs", "otoyol", "kopru", "gecis+ucret", "trafik+ceza"]),
        ("kampanya",    3, ["kampanya", "indirim", "ogretmen", "ogrenci", "memur", "emekli", "promosyon", "kupon"]),
        ("odeme",       3, ["odeme", "kredi+kart", "kart", "nakit", "taksit", "havale", "fatura"]),
        ("sure",        3, ["kac+gun", "en+fazla+gun", "aylik", "haftalik", "uzun+donem", "uzun+sure"]),
        ("sube",        2, ["sube", "adres", "nerede", "neredesiniz", "konum", "havaliman", "sehir", "ofis"]),
        ("saat",        3, ["calisma+saat", "kacta+ac", "kacta+kap", "acik+mi", "mesai", "kaca+kadar"]),
        ("iletisim",    2, ["telefon", "numara", "ara", "mail", "eposta", "iletisim", "whatsapp"]),
        ("nasil",       2, ["nasil+kirala", "rezervasyon+yap", "nasil+rezervasyon", "kiralamak+ist", "nasil+calis"]),
        ("uyelik",      2, ["uye", "kayit+ol", "hesap+ac", "uyelik"]),
        ("kvkk",        3, ["kvkk", "kisisel+veri", "gizlilik", "cerez", "verilerim", "hesabimi+sil"]),
        ("fiyat",       2, ["fiyat", "ucret", "kac+para", "ne+kadar", "gunluk", "kaca"]),
        ("arac",        1, ["arac", "araba", "oto", "filo", "model"]),
        ("botmu",       3, ["bot+mu", "robot", "yapay+zeka", "insan+mi", "gercek+mi", "sen+kim"]),
        ("tesekkur",    2, ["tesekkur", "sagol", "sag+ol", "eyvallah", "tsk"]),
        ("veda",        2, ["gorusuruz", "hosca", "iyi+gunler", "iyi+aksam", "bay"]),
        ("selam",       1, ["merhaba", "selam", "slm", "mrb", "gunaydin", "iyi+gun", "hey", "nasilsin"]),
        ("olumlu",      1, ["tamam", "peki", "olur", "anladim", "super", "harika"]),
    ];

    private static (string? Konu, int Puan) KonuBul(string[] kelimeler)
    {
        string? en = null;
        var enPuan = 0;
        foreach (var (kod, agirlik, anahtarlar) in Konular)
        {
            var puan = 0;
            foreach (var anahtar in anahtarlar)
            {
                var parcalar = anahtar.Split('+');
                // Kısa kökler ("km", "ara", "kart") tam kelime ister: "ara" → "araba" ile karışmasın
                if (parcalar.All(p => kelimeler.Any(k => p.Length <= 3 ? k == p || (p == "kac" && k == "kaca") : k.StartsWith(p, StringComparison.Ordinal) || (p.Length >= 5 && YazimHatasi(k, p)))))
                    puan = Math.Max(puan, agirlik * 10 + parcalar.Length * 6 + anahtar.Length);
            }
            if (puan > enPuan) (en, enPuan) = (kod, puan);
        }
        return (en, enPuan);
    }

    private async Task<AsistanCevabi> KonuCevabiAsync(string konu, SohbetGorusmesi g, string? hitap)
    {
        var sayin = string.IsNullOrEmpty(hitap) ? "" : $" {hitap}";
        SohbetDugmesi araclar = new("Araçları gör", Adres: "/Araclar"), kosullar = new("Kiralama koşulları", Adres: "/Sayfa/kiralama-kosullari");
        static AsistanCevabi C(string metin, params SohbetDugmesi[] d) => new() { Metin = metin, Dugmeler = d.ToList() };
        string D(string m) => icerik.YerTutuculariDoldur(m);

        switch (konu)
        {
            case "kaza":
                return new() { TemsilciIstendi = true, Metin = D("Geçmiş olsun, önce güvende olduğunuzdan emin olun. Yaralı varsa hemen 112'yi arayın.\n• Aracı güvenli bir yere alın, üçgen reflektör koyun.\n• Kazada karşı tarafla tutanak düzenleyin, fotoğraf çekin; aracı bizden habersiz tamire vermeyin.\n• Yol yardım ve destek: {telefon}"), Dugmeler = [new("Hemen ara", Adres: "tel:" + ayar.Telefon.Replace(" ", ""))] };
            case "temsilci": return new() { TemsilciIstendi = true };
            case "sikayet": return new() { TemsilciIstendi = true, Metin = $"Yaşadığınız durum için üzgünüm{sayin}. Bunu bir temsilcimizin ele almasını istiyorum." };
            case "iptal":
                return C(D("Alışa {iptal-saati} saatten fazla varken iptal ücretsizdir; daha geç iptalde 1 günlük ücret kesilir. İptali Hesabım sayfanızdan tek tıkla yapabilirsiniz."), new("Rezervasyonlarım", Adres: "/Profil"), kosullar);
            case "rezervasyonum": return await RezervasyonlarAsync(g);
            case "sifre": return C("Giriş sayfasındaki \"Şifremi unuttum\" ile e-postanıza yenileme bağlantısı gönderebilirsiniz. E-posta birkaç dakika içinde gelmezse gereksiz klasörüne bakın.", new("Şifremi unuttum", Adres: "/Hesap/SifremiUnuttum"), Temsilci);
            case "depozito":
            {
                var k = await vt.Kategoriler.OrderBy(x => x.Sira).AsNoTracking().ToListAsync();
                return C("Depozito teslimde alınır, araç sorunsuz iade edilince geri verilir. Sınıfa göre:\n" + string.Join("\n", k.Select(x => $"• {x.Ad}: {Bicim.Para(x.VarsayilanDepozito)}")) + "\nAracın kendi depozitosu araç sayfasında yazar.", araclar);
            }
            case "belge": return C("Geçerli sürücü belgeniz ve kimliğiniz (yabancı misafirlerimiz için pasaport) yeterli. Ehliyet bilgilerinizi üye olduktan sonra profilinize bir kez girersiniz; aslını teslimde kontrol ederiz, kopyasını saklamayız.", new("Üye ol", Adres: "/Hesap/Kayit"), new("Yaş şartı nedir?", Mesaj: "Yaş şartı nedir?"));
            case "yas":
            {
                var k = await vt.Kategoriler.OrderBy(x => x.Sira).AsNoTracking().ToListAsync();
                return C("En az sürücü yaşı ve ehliyet süresi araç sınıfına göre değişir:\n" + string.Join("\n", k.Select(x => $"• {x.Ad}: {x.MinYas} yaş, {x.MinEhliyetYili} yıllık ehliyet")), araclar);
            }
            case "yakit": return C(D("Aracı teslim aldığınız yakıt seviyesiyle iade edersiniz. Eksik her çeyrek depo için {yakit-ucreti} alınır."), kosullar);
            case "km": return C("Fiyat hesabımızda kilometre aşım ücreti yoktur; toplam tutar rezervasyon özetinde baştan görünür. Çok uzun bir yol planlıyorsanız temsilcimize danışabilirsiniz.", araclar, Temsilci);
            case "gec": return C(D("Planlanan iade saatinden sonra {gecikme-tolerans} dakikaya kadar ek ücret alınmaz. Sonrasında başlayan her gün için günlük ücretin {gecikme-carpani} katı uygulanır. Süreyi uzatmak isterseniz iade saatinden önce bize haber verin; araç müsaitse uzatırız."), Temsilci);
            case "tekyon": return C(D("Evet, aracı farklı bir şubeye bırakabilirsiniz. Tek yön ücreti {tek-yon} ve rezervasyon özetinde baştan gösterilir."), new("Şubelerimiz", Mesaj: "Şubeleriniz nerede?"), araclar);
            case "eksurucu":
            case "ekstra":
            {
                var e = await vt.Ekstralar.Where(x => x.Aktif).OrderBy(x => x.GunlukFiyat).AsNoTracking().ToListAsync();
                return C((konu == "eksurucu" ? "Evet, rezervasyona ek sürücü ekleyebilirsiniz; ek sürücü de aynı yaş ve ehliyet şartlarına uymalıdır. " : "") + "Ek hizmetlerimiz (günlük):\n" + string.Join("\n", e.Select(x => $"• {x.Ad}: {Bicim.Para(x.GunlukFiyat)}")) + "\nRezervasyon adımında seçebilirsiniz.", araclar);
            }
            case "sigorta":
            {
                var kasko = await vt.Ekstralar.AsNoTracking().FirstOrDefaultAsync(x => x.Aktif && x.Ad.Contains("Kasko"));
                return C(kasko == null ? "Sigorta ve kasko seçenekleri rezervasyon adımında listelenir. Hasar durumunda kaza tutanağı gerekir." : $"{kasko.Ad} paketi günlük {Bicim.Para(kasko.GunlukFiyat)}. {kasko.Aciklama} Hasar durumunda kaza tutanağı düzenlenmesi gerekir.", new("Kaza yaptım", Mesaj: "Kaza yaptım ne yapmalıyım?"), kosullar);
            }
            case "hgs": return C("Otoyol ve köprü geçişleri ile trafik cezaları, kiralama süresinde aracı kullanan kişiye yansıtılır. Ayrıntı için temsilcimize sorabilirsiniz.", kosullar, Temsilci);
            case "kampanya":
            {
                var k = await vt.Kampanyalar.Include(x => x.MusteriAlani).Include(x => x.Kategori).Include(x => x.Marka).Where(x => x.Aktif).OrderByDescending(x => x.IndirimOrani).AsNoTracking().ToListAsync();
                var bugun = DateTime.Today;
                k = k.Where(x => (x.BaslangicTarihi == null || x.BaslangicTarihi <= bugun) && (x.BitisTarihi == null || x.BitisTarihi >= bugun)).Take(5).ToList();
                var uzun = D("{haftalik-gun} gün ve üzerinde {haftalik-indirim}, {aylik-gun} gün ve üzerinde {aylik-indirim} indirim kendiliğinden uygulanır.");
                return C((k.Count == 0 ? "" : "Şu anki kampanyalarımız:\n" + string.Join("\n", k.Select(x => $"• {x.Ad}: {Bicim.Yuzde(x.IndirimOrani)}")) + "\n") + uzun, new SohbetDugmesi("İndirimli araçlar", Adres: "/Araclar?SadeceIndirimli=true"));
            }
            case "odeme": return C("Üyelik ve rezervasyon sırasında kart bilgisi istemiyoruz. Ödeme şubede nakit, kart ya da havale ile yapılır; fiyatın tamamını rezervasyon özetinde baştan görürsünüz.", araclar, Temsilci);
            case "sure": return C(D("En fazla {en-uzun} gün kiralayabilirsiniz. {haftalik-gun} gün ve üzerinde {haftalik-indirim}, {aylik-gun} gün ve üzerinde {aylik-indirim} indirim uygulanır."), araclar);
            case "sube":
            {
                var s = await vt.Subeler.OrderBy(x => x.Sehir).AsNoTracking().ToListAsync();
                return C("Şubelerimiz:\n" + string.Join("\n", s.Select(x => $"• {x.Ad} ({x.Sehir}): {x.Adres} · {x.Telefon}")), new SohbetDugmesi("Listede gör", Adres: "/#subeler"));
            }
            case "saat": return C($"Çalışma saatlerimiz: {ayar.CalismaSaatleri}. Canlı destek {ayar.DestekBaslangicSaati:00}:00 – {ayar.DestekBitisSaati:00}:00 arasında.", new SohbetDugmesi("Şubelerimiz", Mesaj: "Şubeleriniz nerede?"));
            case "iletisim": return C(D("Bize {telefon} numarasından ya da {eposta} adresinden ulaşabilirsiniz."), new("Ara", Adres: "tel:" + ayar.Telefon.Replace(" ", "")), Temsilci);
            case "nasil": return C("Çok kolay: 1) Tarih ve şube seçip aracı bulun. 2) Üye olun, ehliyet bilgilerinizi bir kez girin. 3) Talebi gönderin; onaylanınca şubeden teslim alın.", araclar, new("Üye ol", Adres: "/Hesap/Kayit"));
            case "uyelik": return C("Üyelik ücretsizdir ve bir dakika sürer; kart bilgisi istenmez.", new("Üye ol", Adres: "/Hesap/Kayit"), new("Giriş yap", Adres: "/Hesap/Giris"));
            case "kvkk": return C("Kişisel verileriniz yalnızca kiralama için kullanılır. Giriş yaptıktan sonra Hesabım → \"Verilerimi indir\" ile kayıtlarınızın kopyasını alabilirsiniz.", new("Aydınlatma metni", Adres: "/Sayfa/kvkk"), new("Başvuru formu", Adres: "/Sayfa/kvkk-basvuru"));
            case "fiyat":
            case "arac":
            {
                var sayi = await vt.Araclar.CountAsync(a => a.Durum != AracDurumu.Pasif);
                var enUcuz = sayi == 0 ? 0 : (await vt.Araclar.Where(a => a.Durum != AracDurumu.Pasif).Select(a => a.GunlukFiyat).ToListAsync()).Min();
                return C($"Filomuzda {sayi} araç var, günlük fiyatlar {Bicim.Para(enUcuz)}'den başlıyor. Nasıl bir araç düşünüyorsunuz? Örneğin \"7 kişilik otomatik\", \"elektrikli\" ya da \"2500 liranın altında\" yazabilirsiniz.",
                    new("En uygun fiyatlılar", Mesaj: "En ucuz araçlar hangileri?"), new("SUV'ler", Mesaj: "SUV araçlar"), new("Otomatikler", Mesaj: "Otomatik araçlar"), araclar);
            }
            case "botmu": return C($"Ben {ayar.DestekMarkasi} sanal asistanı {ayar.AsistanAdi}. Hazır bilgilerle cevap veren bir yazılımım; isterseniz sizi gerçek bir temsilcimize bağlarım.", Temsilci);
            case "tesekkur": return C($"Rica ederim{sayin}! Başka bir konuda yardımcı olabilir miyim?", araclar, Temsilci);
            case "veda": return C($"Görüşmek üzere{sayin}, iyi yolculuklar!");
            case "olumlu": return C("Başka bir sorunuz varsa yazmanız yeterli.", HizliSorular.ToArray());
            default: return C($"Merhaba{sayin}! Size nasıl yardımcı olabilirim?", HizliSorular.ToArray());
        }
    }

    private async Task<AsistanCevabi> RezervasyonlarAsync(SohbetGorusmesi g)
    {
        if (g.KullaniciId == null)
            return new() { Metin = "Rezervasyonunuzu gösterebilmem için giriş yapmanız gerekiyor. Güvenliğiniz için sohbetten rezervasyon bilgisi paylaşmıyorum.", Dugmeler = [new("Giriş yap", Adres: "/Hesap/Giris?donusAdresi=/Profil"), Temsilci] };
        var aktif = new[] { RezervasyonDurumu.OnayBekliyor, RezervasyonDurumu.Onaylandi, RezervasyonDurumu.Kirada };
        var liste = await vt.Rezervasyonlar.Where(r => r.MusteriId == g.KullaniciId && aktif.Contains(r.Durum)).Include(r => r.Arac).ThenInclude(a => a!.Marka)
            .OrderBy(r => r.BaslangicTarihi).Take(5).AsNoTracking().ToListAsync();
        return new()
        {
            Metin = liste.Count == 0 ? "Şu anda aktif rezervasyonunuz görünmüyor." : "Aktif rezervasyonlarınız:\n" + string.Join("\n", liste.Select(r => $"• {r.Kod}: {r.Arac!.TamAd}, {Bicim.Tarih(r.BaslangicTarihi)} – {Bicim.Tarih(r.BitisTarihi)} ({r.Durum.Ad()})")),
            Dugmeler = [new("Rezervasyonlarım", Adres: "/Profil"), Temsilci]
        };
    }

    // ================================================================== ARAÇ ARAMASI
    private async Task<AsistanCevabi?> AracAraAsync(string[] kelimeler, string sade)
    {
        bool Gecer(string ad) => Sadelestir(ad).Split(' ') is var p && p.All(x => x.Length <= 2 ? kelimeler.Contains(x) : kelimeler.Any(k => k == x || (x.Length >= 3 && k.StartsWith(x, StringComparison.Ordinal))));
        var markalar = await vt.Markalar.AsNoTracking().ToListAsync();
        var kategoriler = await vt.Kategoriler.AsNoTracking().ToListAsync();
        var yakitlar = await vt.YakitTurleri.AsNoTracking().ToListAsync();
        var vitesler = await vt.VitesTurleri.AsNoTracking().ToListAsync();

        var marka = markalar.FirstOrDefault(m => Gecer(m.Ad)) ?? (kelimeler.Any(k => k is "vw" or "volkswagen" or "wosvos") ? markalar.FirstOrDefault(m => m.Ad == "Volkswagen") : null);
        var kategori = kategoriler.FirstOrDefault(k => Gecer(k.Ad)) ?? (kelimeler.Any(k => k is "jip" or "jeep" or "arazi") ? kategoriler.FirstOrDefault(k => k.Ad == "SUV") : null);
        // "ekonomik" → "Ekonomi", "luks" → "Lüks" zaten kökten eşleşir
        var yakit = yakitlar.FirstOrDefault(y => Gecer(y.Ad));
        var vites = vitesler.FirstOrDefault(v => Gecer(v.Ad));
        int? koltuk = Regex.Match(sade, @"\b(\d{1,2}) ?(?:kisi|koltuk)") is { Success: true } m1 ? int.Parse(m1.Groups[1].Value) : kelimeler.Any(k => k.StartsWith("minibus") || k.StartsWith("kalabalik")) ? 7 : null;
        decimal? butce = Regex.Match(sade.Replace(".", ""), @"\b(\d{3,6}) ?(?:tl|lira|liranin)") is { Success: true } m2 ? decimal.Parse(m2.Groups[1].Value) : null;
        bool ucuz = kelimeler.Any(k => k.StartsWith("ucuz") || k.StartsWith("uygun") || k.StartsWith("hesapli")), pahali = kelimeler.Any(k => k.StartsWith("pahali") || k.StartsWith("gosterisli"));

        var hepsi = await vt.Araclar.Include(a => a.Marka).Include(a => a.Kategori).Where(a => a.Durum != AracDurumu.Pasif).AsNoTracking().ToListAsync();
        // Model adı ("clio", "a6", "egea") — iki harften uzun ya da harf+rakam olan modeller
        var model = hepsi.Select(a => a.Model).Distinct().OrderByDescending(x => x.Length)
            .FirstOrDefault(x => Sadelestir(x) is { Length: >= 2 } s && s.Split(' ').All(p => kelimeler.Any(k => k == p || (p.Length >= 4 && k.StartsWith(p, StringComparison.Ordinal)))) && (s.Any(char.IsLetter) || marka != null));

        if (marka == null && kategori == null && yakit == null && vites == null && koltuk == null && butce == null && model == null && !ucuz && !pahali) return null;

        var sonuc = hepsi.Where(a => (marka == null || a.MarkaId == marka.Id) && (kategori == null || a.KategoriId == kategori.Id) && (yakit == null || a.YakitTuruId == yakit.Id)
            && (vites == null || a.VitesTuruId == vites.Id) && (koltuk == null || a.KoltukSayisi >= koltuk) && (butce == null || a.GunlukFiyat <= butce) && (model == null || a.Model == model));
        var liste = (pahali ? sonuc.OrderByDescending(a => a.GunlukFiyat) : sonuc.OrderBy(a => a.GunlukFiyat)).DistinctBy(a => model != null ? $"{a.TamAd} {a.Yil}" : a.TamAd).Take(4).ToList();

        var adres = "/Araclar?" + string.Join("&", new[]
        {
            marka == null ? null : $"MarkaId={marka.Id}", kategori == null ? null : $"KategoriId={kategori.Id}", yakit == null ? null : $"YakitTuruId={yakit.Id}",
            vites == null ? null : $"VitesTuruId={vites.Id}", koltuk == null ? null : $"EnAzKoltuk={koltuk}", butce == null ? null : $"EnYuksekFiyat={butce:0}",
            model == null ? null : $"Arama={Uri.EscapeDataString(model)}", ucuz ? "Siralama=fiyat-artan" : pahali ? "Siralama=fiyat-azalan" : null
        }.Where(x => x != null));

        if (liste.Count == 0)
            return new() { Metin = "Bu özelliklere uyan bir araç şu anda filomuzda görünmüyor. Biraz daha genel arayabilir ya da temsilcimize danışabilirsiniz.", Dugmeler = [new("Tüm araçlar", Adres: "/Araclar"), Temsilci] };
        return new()
        {
            Metin = "Size uygun olabilecekler (günlük fiyat):\n" + string.Join("\n", liste.Select(a => $"• {a.TamAd} {a.Yil}: {Bicim.Para(a.GunlukFiyat)}")) + "\nMüsaitlik için araç sayfasında tarih seçebilirsiniz.",
            Dugmeler = liste.Select(a => new SohbetDugmesi(model != null ? $"{a.TamAd} {a.Yil}" : a.TamAd, Adres: $"/Araclar/Detay/{a.Id}")).Append(new("Hepsini gör", Adres: adres)).ToList()
        };
    }

    // ================================================================== SSS SAYFASI
    private string? SssBul(string[] kelimeler)
    {
        var sayfa = icerik.Sayfalar.FirstOrDefault(s => s.SoruCevapDuzeni);
        if (sayfa == null) return null;
        var (_, sorular) = Bicim.SoruCevaplar(icerik.YerTutuculariDoldur(sayfa.Icerik));
        var kokler = kelimeler.Where(k => k.Length >= 4 && !Dolgu.Contains(k)).Select(Kok).Distinct().ToList();
        if (kokler.Count == 0) return null;
        var en = sorular.Select(s => (s.Cevap, Puan: Sadelestir(s.Soru).Split(' ').Where(k => k.Length >= 4 && !Dolgu.Contains(k)).Select(Kok).Distinct().Count(kokler.Contains)))
            .OrderByDescending(x => x.Puan).FirstOrDefault();
        return en.Puan >= Math.Max(2, (kokler.Count + 1) / 2) || (en.Puan == 1 && kokler.Count == 1) ? en.Cevap.Replace("**", "").Trim() : null;
    }

    public static readonly HashSet<string> Dolgu = ["nasil", "neden", "hangi", "acaba", "musunuz", "misiniz", "istiyorum", "bana", "sizin", "icin", "gibi", "daha", "olur", "olan", "kadar", "arac", "araba", "nedir", "neler", "var", "mi", "ne", "bir", "icin", "gerek", "gerekiyor", "lazim", "yapmam", "yapabilir", "miyim"];
    private static string Kok(string k) => k.Length > 5 ? k[..5] : k;

    // ================================================================== YARDIMCILAR
    /// <summary>Küçük harf, Türkçe harfler sade, noktalama boşluk: "Şube'niz NEREDE?" → "sube niz nerede"</summary>
    public static string Sadelestir(string metin)
    {
        const string tr = "çğıöşüâîû", en = "cgiosuaiu";
        var s = new StringBuilder(metin.Length);
        foreach (var c in metin.ToLower(Bicim.Tr))
        {
            var i = tr.IndexOf(c);
            var h = i >= 0 ? en[i] : c;
            s.Append(char.IsAsciiLetterOrDigit(h) ? h : ' ');
        }
        return Regex.Replace(s.ToString(), " +", " ").Trim();
    }

    /// <summary>
    /// "Ahmet", "ben Ayşe", "adım Mehmet Ali", "ismim Zeynep" → ad. Soru ya da konu içeriyorsa ad sayılmaz
    /// ("merhaba", "fiyat" yazan kişiye "Memnun oldum Fiyat" denmesin).
    /// </summary>
    public static string? AdBul(string metin, string[] kelimeler)
    {
        var e = Regex.Match(metin.Trim(), @"\b(?:ben|adım|adim|ismim|isim|ad)\s*[:,]?\s+([\p{L}]{2,20}(?:\s+[\p{L}]{2,20})?)\s*[.!]?$", RegexOptions.IgnoreCase);
        var aday = e.Success ? e.Groups[1].Value : metin.Trim().TrimEnd('.', '!', ',');
        var parcalar = aday.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parcalar.Length is 0 or > 3 || parcalar.Any(p => p.Length is < 2 or > 20 || !p.All(char.IsLetter))) return null;
        var sade = parcalar.Select(Sadelestir).ToArray();
        if (KonuBul(sade).Konu != null || KonuBul(kelimeler).Konu is not null and not "selam" || sade.Any(AdOlamaz.Contains)) return null;
        return string.Join(" ", parcalar.Select(p => p[..1].ToUpper(Bicim.Tr) + p[1..].ToLower(Bicim.Tr)));
    }

    private static readonly HashSet<string> AdOlamaz =
    [
        "evet", "hayir", "yok", "var", "ok", "hi", "hello", "alo", "soylemem", "istemiyorum", "bilmiyorum", "neden", "niye", "nasil", "kim", "ne", "bir", "soru", "sorum", "yardim", "istiyorum",
        "hangi", "nerede", "suv", "otomatik", "manuel", "dizel", "benzin", "elektrikli", "hibrit", "luks", "ucuz", "ekonomi", "ekonomik", "ticari", "minibus", "audi", "fiat", "ford", "hyundai", "peugeot", "renault", "volkswagen", "bmw", "mercedes", "clio", "egea", "golf", "bugun", "yarin", "lazim"
    ];
}
