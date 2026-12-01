// ============================================================================
// KVKK METİNLERİ (6698 sayılı Kanun) — aydınlatma, çerez, politika, başvuru formu
// ----------------------------------------------------------------------------
// Bunlar BAŞLANGIÇ metinleridir: açılışta bir kez Sayfalar tablosuna yazılır (OrnekVeriler → KvkkSayfalariAsync),
// sonra Yönetim → Sayfalar'dan serbestçe değiştirilir; panelden değiştirilmiş metnin üzerine ASLA yazılmaz.
//
// Yazım biçimi (Bicim.Paragraflar): "## " başlık · "- " madde · "| a | b |" tablo satırı · "!! " bilgi kutusu ·
//   **kalın** · [yazı](/Sayfa/adres) bağlantı. {unvan} {adres} {eposta} {telefon} {firma} ayarlardan gelir.
//
// Dayanaklar (reports/Araç kiralama KVKK ve canlı destek.md): Kanun m.5, 8, 9, 10, 11, 13; Aydınlatma Tebliği
// (RG 30356); Kurul'un 2026/347 ilke kararı (aydınlatma ve açık rıza AYRI metin, "kabul ediyorum" kutusu YANLIŞ,
// muğlak hukuki sebep YANLIŞ); 1774 s.K. ek m.3; Çerez Rehberi. Metinlerde GERÇEK OLMAYAN iddia bulunmamalı
// (örn. imzalanmamış sözleşme, olmayan MERSİS / VERBİS kaydı): kod bir şeyi yapmıyorsa metne yazmayın.
// ============================================================================
using AracKiralama.Modeller;

namespace AracKiralama.Yardimcilar;

public static class KvkkMetinleri
{
    /// <summary>Kayıt sırasında okunan metnin sürümü (OnayKayitlari tablosuna yazılır). Metin değişince artırın.</summary>
    public const string Surum = "2026-12-01";

    /// <summary>Alt bilgideki "yasal" satırında görünen sayfalar (yayındaysa).</summary>
    public static readonly string[] YasalAdresler = ["kvkk", "destek-aydinlatma", "cerez-politikasi", "kvkk-politikasi", "acik-riza", "kvkk-basvuru"];

    /// <summary>
    /// 2 Aralık 2026: sohbet engelleme özelliği eklenince değişen cümleler (eski → yeni). Canlıdaki sayfada cümle aynen
    /// duruyorsa yenisiyle değiştirilir (Guncellemeler); panelden değiştirilmişse dokunulmaz.
    /// </summary>
    public static readonly (string Eski, string Yeni)[] EngelDegisiklikleri =
    [
        ("| IP adresi (geçici) | Spam ve kötüye kullanımı engellemek | (ç) veri güvenliği yükümlülüğü, (f) meşru menfaat |", "| IP adresi | Spam ve kötüye kullanımı engellemek; hakaret, tehdit ya da taciz hâlinde sohbete erişimi süreli veya süresiz kısıtlamak | (ç) veri güvenliği yükümlülüğü, (f) meşru menfaat, (e) hakkın korunması |"),
        ("- Yazışmaları yalnızca yetkili çalışanlarımız görür; reklam ya da yapay zekâ eğitimi için kullanılmaz.", "- Yazışmaları yalnızca yetkili çalışanlarımız görür; reklam ya da yapay zekâ eğitimi için kullanılmaz.\n- Hakaret, tehdit, taciz ya da spam hâlinde çalışanımız görüşmeyi sonlandırıp sohbete erişiminizi kısıtlayabilir. Karar otomatik değil, bir çalışan tarafından verilir; {eposta} adresinden itiraz edebilirsiniz."),
        ("Yazışmalar son mesajdan **180 gün** sonra kendiliğinden silinir;", "Yazışmalar (IP adresiyle birlikte) son mesajdan **180 gün** sonra, süreli kısıtlama kayıtları ise sürenin bitiminden 180 gün sonra kendiliğinden silinir;"),
        ("| Canlı destek yazışmaları | 180 gün | Amaçla sınırlı saklama |", "| Canlı destek yazışmaları | 180 gün | Amaçla sınırlı saklama |\n| Sohbet kısıtlama kayıtları | Kısıtlama süresi + 180 gün (süresiz kısıtlamada kaldırılana kadar) | Meşru menfaat, hakkın korunması |"),
    ];

    /// <summary>Eski (ilk kurulumdaki) kısa KVKK metni mi? Sadece o otomatik olarak yenisiyle değiştirilir.</summary>
    public static bool EskiMetinMi(string icerik) => icerik.Contains("Bu metin proje ödevi kapsamında örnek olarak hazırlanmıştır.");

    public static List<Sayfa> Sayfalar() =>
    [
        new() { Baslik = "KVKK Aydınlatma Metni", Adres = "kvkk", Sira = 10, AltBilgideGoster = false, Icerik = Aydinlatma },
        new() { Baslik = "Canlı Destek ve İletişim Aydınlatma Metni", Adres = "destek-aydinlatma", Sira = 11, AltBilgideGoster = false, Icerik = Destek },
        new() { Baslik = "Çerez Politikası", Adres = "cerez-politikasi", Sira = 12, AltBilgideGoster = false, Icerik = Cerez },
        new() { Baslik = "Kişisel Verilerin Korunması Politikası", Adres = "kvkk-politikasi", Sira = 13, AltBilgideGoster = false, Icerik = Politika },
        new() { Baslik = "Açık Rıza Bilgilendirmesi", Adres = "acik-riza", Sira = 14, AltBilgideGoster = false, Icerik = AcikRiza },
        new() { Baslik = "KVKK Başvuru Formu", Adres = "kvkk-basvuru", Sira = 15, AltBilgideGoster = false, Icerik = Basvuru },
    ];

    // ------------------------------------------------------------------ 1) ÜYE VE KİRACI AYDINLATMASI
    private const string Aydinlatma = """
        !! **Kısaca:** Verilerinizi araç kiralayabilmeniz için kullanırız, satmayız, reklam amacıyla kimseyle paylaşmayız. Kart bilgisi istemeyiz. Ehliyet ya da kimlik fotoğrafı toplamayız. Verilerinizin bir kopyasını Hesabım sayfasından istediğiniz an indirebilirsiniz.

        Bu metin, 6698 sayılı Kişisel Verilerin Korunması Kanunu'nun ("Kanun") 10. maddesi gereğince **üyelerimizi ve kiracılarımızı** bilgilendirmek için hazırlanmıştır. Bir sözleşme değildir ve onayınızı gerektirmez. Canlı destek ve iletişim için ayrı metnimiz: [Canlı Destek ve İletişim Aydınlatma Metni](/Sayfa/destek-aydinlatma).

        ## 1. Veri sorumlusu kim?
        Kişisel verileriniz, veri sorumlusu olarak **{unvan}** tarafından işlenir.
        | Adres | {adres} |
        | E-posta | {eposta} |
        | Telefon | {telefon} |
        | Metnin sürümü | {kvkk-surum} |

        ## 2. Hangi verinizi, neden ve hangi hukuki sebeple işliyoruz?
        | Veri | Neden işliyoruz? | Hukuki sebep (Kanun m.5/2) |
        | --- | --- | --- |
        | **Kimlik:** ad, soyad, doğum tarihi | Üyelik, sürücü yaşı şartının kontrolü, kira sözleşmesi | (c) sözleşmenin kurulması ve ifası |
        | **T.C. kimlik numarası** | Kira sözleşmesinin düzenlenmesi, mevzuatın öngördüğü bildirim ve fatura | (a) kanunlarda açıkça öngörülme, (ç) hukuki yükümlülük |
        | **Sürücü belgesi:** numara ve veriliş tarihi (belgenin görüntüsü değil) | Aracı kullanma yetkinizin ve ehliyet süresi şartının kontrolü | (c) sözleşmenin ifası, (ç) hukuki yükümlülük |
        | **İletişim:** e-posta, telefon | Rezervasyon, teslim ve iade bilgilendirmesi, şifre sıfırlama, destek | (c) sözleşmenin ifası |
        | **Kiralama:** araç, şube, tarih, kilometre, yakıt, hasar, ek hizmet, not | Kiralamanın yürütülmesi, ücretin hesaplanması, olası uyuşmazlıkların çözümü | (c) sözleşmenin ifası, (e) bir hakkın tesisi, kullanılması veya korunması |
        | **Ödeme:** tutar, yöntem, depozito (kart numarası tutulmaz) | Tahsilat, iade ve muhasebe | (c) sözleşmenin ifası, (ç) hukuki yükümlülük |
        | **İsteğe bağlı bilgiler:** meslek gibi sorular | Talep ettiğiniz indirimin uygulanması (örneğin meslek grubu indirimi) | (c) sözleşmenin ifası |
        | **İşlem güvenliği:** son giriş zamanı, IP adresi, şifrenizin geri döndürülemez özeti | Hesabınızın ve sistemin güvenliği, kötüye kullanımın önlenmesi | (ç) veri güvenliği yükümlülüğü, (f) meşru menfaat |
        | **Risk yönetimi:** ağır sözleşme ihlalinde şirket içi kayıt | Araç ve diğer müşterilerin güvenliği; kayıt insan tarafından değerlendirilir, başka şirketle paylaşılmaz | (f) meşru menfaat |

        Özel nitelikli kişisel veri (sağlık, din, biyometrik veri gibi) **talep etmiyoruz**. Lütfen form ve mesajlara bu tür bilgi yazmayın.

        ## 3. Verilerinizi nasıl topluyoruz?
        Üyelik ve profil formları, rezervasyon adımları ve site kullanımınız sırasında **elektronik ortamda, otomatik yollarla**; aracın teslimi ve iadesi sırasında şubede çalışanlarımız aracılığıyla, veri kayıt sisteminin parçası olarak topluyoruz. Sürücü belgenizin ve kimliğinizin **aslını teslimde kontrol ederiz, kopyasını saklamayız**. İnternet sitemiz konum bilginizi istemez ve işlemez.

        ## 4. Verilerinizi kimlere, neden aktarıyoruz?
        | Alıcı grubu | Amaç | Hukuki sebep (Kanun m.8 ve m.5/2) |
        | --- | --- | --- |
        | Yetkili kamu kurumları ve kolluk birimleri | Araç kiralama mevzuatındaki bildirim ve resmî talepler | (a) kanunlarda öngörülme, (ç) hukuki yükümlülük |
        | Yol yardım, sigorta ve ekspertiz hizmeti verenler | Arıza, kaza ve hasar süreçleri (yalnızca böyle bir olayda) | (c) sözleşmenin ifası, (e) hakkın korunması |
        | Mali müşavir ve vergi idaresi | Fatura ve muhasebe | (ç) hukuki yükümlülük |
        | Avukat, icra ve yargı makamları | Uyuşmazlık hâlinde hakların korunması | (e) hakkın tesisi, kullanılması, korunması |
        | Sunucu, veritabanı ve e-posta hizmeti sağlayıcıları | Sitenin çalışması ve bilgilendirme e-postaları (yurt dışı, aşağıya bakınız) | (c) sözleşmenin ifası, (f) meşru menfaat |

        Verilerinizi **satmayız, kiralamayız ve reklam amacıyla üçüncü kişilere vermeyiz**.

        ## 5. Yurt dışına aktarım var mı?
        Evet. Sitemizin sunucusu (Render) ve veritabanı (Neon) **Almanya'nın Frankfurt bölgesinde**, şifre sıfırlama gibi işlem e-postaları ise **Avrupa Birliği'nde** yerleşik bir hizmet sağlayıcı (Brevo) üzerinden yürütülmektedir; bu sağlayıcıların alt hizmet verenleri başka ülkelerde bulunabilir. Bu nedenle yukarıdaki veriler bu sağlayıcıların sistemlerinde barındırılır. Açık rızanız bu aktarımın dayanağı olarak **kullanılmaz ve istenmez**.

        !! **Proje notu:** Bu internet sitesi bir üniversite projesi kapsamında geliştirilmiştir. Gerçek ticari faaliyete geçilmeden önce Kanun'un 9. maddesinin 4. fıkrasındaki uygun güvencelerden biri (Kurul'un ilan ettiği standart sözleşme gibi) sağlanacak ve Kuruma bildirilecektir. O tarihe kadar **gerçek T.C. kimlik numarası ve sürücü belgesi bilgisi girmemenizi** öneririz.

        ## 6. Ne kadar süre saklıyoruz?
        | Veri | Süre |
        | --- | --- |
        | Üyelik ve profil bilgileri | Üyeliğiniz sürdüğü sürece; silme talebinizde yasal yükümlülük yoksa en geç 30 gün içinde silinir |
        | Kira sözleşmesi ve kiralama kayıtları | Kiralamanın bitiminden itibaren 10 yıl (Türk Ticaret Kanunu m.82) |
        | Fatura ve ödeme kayıtları | 10 yıl (Türk Ticaret Kanunu m.82; Vergi Usul Kanunu m.253'teki 5 yıldan az olamaz) |
        | Canlı destek yazışmaları | Son mesajdan 180 gün sonra kendiliğinden silinir |
        | Aydınlatma ve sözleşme beyanlarının kaydı | Üyelik süresince ve sona ermesinden sonra ispat için gereken süre boyunca |

        ## 7. Haklarınız ve başvuru
        Kanun'un 11. maddesindeki haklarınızı (bilgi alma, düzeltme, silme, itiraz gibi) kullanmak için [KVKK Başvuru Formu](/Sayfa/kvkk-basvuru) sayfamızdaki yollardan bize yazabilirsiniz. Başvurunuzu **en geç 30 gün içinde, yazılı ya da elektronik olarak ve ücretsiz** yanıtlarız. Haklarınızın tam listesi [Kişisel Verilerin Korunması Politikası](/Sayfa/kvkk-politikasi) sayfasındadır.

        Giriş yaptıktan sonra **Hesabım → Verilerimi indir** düğmesiyle hakkınızda tuttuğumuz kayıtların kopyasını anında alabilirsiniz.
        """;

    // ------------------------------------------------------------------ 2) ZİYARETÇİ, İLETİŞİM, CANLI DESTEK
    private const string Destek = """
        !! **Kısaca:** Sohbette önce otomatik bir asistan cevap verir (hazır bilgilerle çalışan bir yazılımdır, yapay zekâ değildir); isterseniz bir çalışanımıza bağlanırsınız. Adınızı söylemek zorunda değilsiniz. Yazışmalar 180 gün sonra silinir.

        Bu metin, Kanun'un 10. maddesi gereğince sitemizi **ziyaret eden, bizimle iletişime geçen ya da canlı destek kullanan** kişileri bilgilendirir. Üye ve kiracılarımız için: [KVKK Aydınlatma Metni](/Sayfa/kvkk).

        ## 1. Veri sorumlusu
        **{unvan}** · {adres} · {eposta} · {telefon}

        ## 2. Hangi veriler, neden, hangi sebeple?
        | Veri | Amaç | Hukuki sebep (Kanun m.5/2) |
        | --- | --- | --- |
        | Söylediğiniz ad (isteğe bağlı), mesajlarınız ve zamanı | Sorunuzu yanıtlamak, talebinizi sonuçlandırmak | Kiralama ya da teklif için: (c) sözleşme · Genel soru için: (f) meşru menfaat |
        | Üyeyseniz hesabınızla eşleşme | Rezervasyonunuzla ilgili doğru bilgi vermek | (c) sözleşmenin ifası |
        | Yazdığınız sayfanın adresi (örneğin araç sayfası) | Hangi araçtan söz ettiğinizi anlamak | (f) meşru menfaat |
        | Verdiğiniz puan ve not (isteğe bağlı) | Destek kalitesini artırmak | (f) meşru menfaat |
        | IP adresi | Spam ve kötüye kullanımı engellemek; hakaret, tehdit ya da taciz hâlinde sohbete erişimi süreli veya süresiz kısıtlamak | (ç) veri güvenliği yükümlülüğü, (f) meşru menfaat, (e) hakkın korunması |
        | Şikâyet ve hasar bildirimleri | Hakların korunması | (e) hakkın tesisi, kullanılması, korunması |

        ## 3. Nasıl toplanıyor?
        Sohbet penceresine yazdıklarınız ve bize gönderdiğiniz e-posta ya da telefon görüşmeniz yoluyla; sohbet otomatik, telefon otomatik olmayan yollarla. Sohbete **dosya yüklenemez**. Sohbete başlamadan hiçbir sohbet kaydı ya da sohbet çerezi oluşmaz.

        ## 4. Güvenliğiniz için
        - Sohbete **T.C. kimlik numarası, kart numarası, şifre ya da sağlık bilgisi yazmayın**. Yanlışlıkla yazılan kart ve kimlik numaraları sistem tarafından maskelenerek saklanır.
        - Çalışanlarımız sizden şifrenizi ya da kart bilginizi **asla istemez**.
        - Yazışmaları yalnızca yetkili çalışanlarımız görür; reklam ya da yapay zekâ eğitimi için kullanılmaz.
        - Hakaret, tehdit, taciz ya da spam hâlinde çalışanımız görüşmeyi sonlandırıp sohbete erişiminizi kısıtlayabilir. Karar otomatik değil, bir çalışan tarafından verilir; {eposta} adresinden itiraz edebilirsiniz.

        ## 5. Aktarım ve saklama
        Yazışmalar sitemizin barındırıldığı sunucu ve veritabanı sağlayıcılarının (Almanya, Frankfurt) sistemlerinde tutulur; yetkili makamların hukuka uygun talebi dışında kimseyle paylaşılmaz. Yurt dışı barındırmaya ilişkin açıklama: [KVKK Aydınlatma Metni, 5. bölüm](/Sayfa/kvkk). Yazışmalar (IP adresiyle birlikte) son mesajdan **180 gün** sonra, süreli kısıtlama kayıtları ise sürenin bitiminden 180 gün sonra kendiliğinden silinir; bir kiralama uyuşmazlığına ilişkin olanlar o uyuşmazlık için gereken süre saklanabilir.

        ## 6. Haklarınız
        Kanun'un 11. maddesindeki haklarınız için [KVKK Başvuru Formu](/Sayfa/kvkk-basvuru) sayfasını kullanabilirsiniz; en geç 30 gün içinde yazılı ya da elektronik olarak yanıtlarız.
        """;

    // ------------------------------------------------------------------ 3) ÇEREZ
    private const string Cerez = """
        !! **Kısaca:** Sitemizde reklam, izleme ya da analiz çerezi **yoktur**. Sadece giriş, güvenlik ve sohbet için zorunlu olanlar vardır; bu yüzden karşınıza çerez izin penceresi çıkmaz.

        ## Çerez nedir?
        Çerez, bir internet sitesinin tarayıcınıza bıraktığı küçük metin dosyasıdır. Benzer işi gören "yerel depolama" da bu politikanın kapsamındadır. Veri sorumlusu: **{unvan}** ({eposta}).

        ## Kullandıklarımız
        | Ad | Ne işe yarar? | Süre | Tür |
        | --- | --- | --- | --- |
        | .AspNetCore.Identity.Application | Giriş yaptığınızda oturumunuzu açık tutar | Tarayıcı kapanınca; "Beni hatırla" derseniz 7 gün | Zorunlu, birinci taraf |
        | .AspNetCore.Antiforgery | Formların sizin adınıza başkasınca gönderilmesini engeller | Oturum | Zorunlu, birinci taraf |
        | .AspNetCore.Mvc.CookieTempDataProvider | "Kaydedildi" gibi bir sonraki sayfada görünen bildirimi taşır | Oturum | Zorunlu, birinci taraf |
        | rota-sohbet | Sohbete siz başlarsanız oluşur; sayfa değiştirince sohbetinizin kaybolmamasını sağlar | 30 gün | Zorunlu (istediğiniz hizmet), birinci taraf |
        | tema (yerel depolama) | Açık / koyu tema tercihinizi hatırlar, kişisel veri içermez | Siz silene kadar | Tercih |
        | taslak-kayit (sekme depolaması) | Kayıt formunda yazdıklarınız sayfa yenilenince kaybolmasın diye; şifre saklanmaz | Sekme kapanınca | İşlevsel |

        ## Hukuki sebep
        Bu çerezler, Kanun'un 5. maddesinin 2. fıkrasındaki **(c) sözleşmenin kurulması veya ifası** ile **(f) meşru menfaat** (site güvenliği) sebeplerine dayanır ve talep ettiğiniz hizmetin çalışması için gereklidir; açık rıza gerektirmez.

        ## Üçüncü taraflar
        Yazı tipleri, ikonlar ve betikler **kendi sunucumuzdan** yüklenir; Google, Meta gibi üçüncü taraflara veri gitmez. İleride analiz ya da reklam çerezi eklenirse, bunlar **siz izin vermeden çalışmayacak** biçimde bir tercih paneliyle sunulacaktır.

        ## Çerezleri nasıl silerim?
        Tarayıcınızın **Ayarlar → Gizlilik → Çerezler** bölümünden silebilir ya da engelleyebilirsiniz. Zorunlu çerezleri engellerseniz giriş ve rezervasyon çalışmaz.
        """;

    // ------------------------------------------------------------------ 4) POLİTİKA
    private const string Politika = """
        Bu politika, **{unvan}** olarak kişisel verileri hangi ilkelerle işlediğimizi, nasıl koruduğumuzu ve ne zaman sildiğimizi anlatır. Aydınlatma metinlerinin yerine geçmez; onları tamamlar.

        ## 1. İlkelerimiz (Kanun m.4)
        - Hukuka ve dürüstlük kurallarına uygunluk
        - Doğru ve gerektiğinde güncel olma: profil bilgilerinizi dilediğiniz an düzeltebilirsiniz
        - Belirli, açık ve meşru amaçlarla işleme
        - Amaçla bağlantılı, sınırlı ve ölçülü olma: ehliyet ya da kimlik **görüntüsü** toplamayız, kart bilgisi istemeyiz
        - Gerektiği kadar saklama

        ## 2. Aldığımız teknik tedbirler
        - Bütün trafik **HTTPS** ile şifrelenir (HSTS).
        - Şifreler geri döndürülemez biçimde, tuzlanarak özetlenir; çalışanlarımız dahil **kimse şifrenizi göremez**.
        - Kolay tahmin edilen şifreler kabul edilmez; üst üste yanlış denemede hesap geçici olarak kilitlenir.
        - Veritabanı sorguları parametrelidir (SQL enjeksiyonuna karşı); sayfalara yazılan her değer zararsızlaştırılır (XSS'e karşı); formlar sahte isteklere karşı (CSRF) korunur; içerik güvenlik politikası (CSP) uygulanır.
        - Aşırı istekler hız sınırıyla durdurulur.
        - Yetki bazlı erişim: her çalışan yalnızca görevinin gerektirdiğini görür.
        - Canlı destekte yazılan kart ve T.C. kimlik numaraları maskelenerek saklanır.

        ## 3. Aldığımız idari tedbirler
        - Verilere erişim yetkileri kişi bazında verilir ve geri alınır.
        - Yeni bir veri toplanmadan önce gerçekten gerekip gerekmediği değerlendirilir.
        - Kişisel verilerin hukuka aykırı ele geçirildiği öğrenilirse, Kişisel Verileri Koruma Kuruluna **72 saat içinde** ve ilgili kişilere en kısa sürede bildirilir.

        ## 4. Saklama ve imha
        | Veri grubu | Saklama süresi | Dayanak |
        | --- | --- | --- |
        | Kira sözleşmesi ve kiralama kayıtları | 10 yıl | TTK m.82 |
        | Fatura, ödeme, muhasebe | 10 yıl (en az 5 yıl) | TTK m.82, VUK m.253 |
        | Üyelik ve profil | Üyelik süresince | Sözleşme ilişkisi |
        | Canlı destek yazışmaları | 180 gün | Amaçla sınırlı saklama |
        | Sohbet kısıtlama kayıtları | Kısıtlama süresi + 180 gün (süresiz kısıtlamada kaldırılana kadar) | Meşru menfaat, hakkın korunması |
        | Aydınlatma ve sözleşme beyanları | Üyelik + ispat için gereken süre | İspat yükü |
        | KVKK başvuruları ve cevapları | 3 yıl | İspat yükü |

        Süresi dolan ya da işlenme sebebi kalkan veriler silinir, yok edilir veya anonim hâle getirilir (Kanun m.7).

        ## 5. Haklarınız (Kanun m.11)
        - Kişisel verinizin işlenip işlenmediğini öğrenme, işlenmişse bilgi isteme
        - İşlenme amacını ve amacına uygun kullanılıp kullanılmadığını öğrenme
        - Yurt içinde veya yurt dışında aktarıldığı üçüncü kişileri bilme
        - Eksik ya da yanlış işlenmişse düzeltilmesini isteme
        - Kanun'daki şartlar çerçevesinde silinmesini ya da yok edilmesini isteme
        - Düzeltme ve silmenin, verinin aktarıldığı kişilere bildirilmesini isteme
        - Yalnızca otomatik sistemlerle yapılan analiz sonucu aleyhinize bir sonuç doğarsa buna itiraz etme
        - Hukuka aykırı işleme nedeniyle zarara uğrarsanız giderilmesini isteme

        ## 6. Başvuru
        [KVKK Başvuru Formu](/Sayfa/kvkk-basvuru) sayfasındaki yollardan başvurabilirsiniz. Cevabımızdan memnun kalmazsanız cevabı öğrendiğiniz tarihten itibaren **30 gün** ve her hâlde başvuru tarihinden itibaren **60 gün** içinde Kişisel Verileri Koruma Kuruluna şikâyette bulunabilirsiniz.

        ## 7. Güncelleme
        Bu politika {kvkk-surum} tarihinde güncellenmiştir. Önemli değişiklikler sitede duyurulur.
        """;

    // ------------------------------------------------------------------ 5) AÇIK RIZA
    private const string AcikRiza = """
        !! **Şu anda açık rızanıza dayanan bir veri işleme faaliyetimiz yoktur.** Üyelik ve kiralama için sizden açık rıza istemiyoruz; çünkü bu işlemlerin Kanun'da başka hukuki sebepleri var ([Aydınlatma Metni](/Sayfa/kvkk), 2. bölüm).

        ## Neden böyle?
        Kanun'a göre açık rıza; belirli bir konuya ilişkin, bilgilendirilmeye dayanan ve özgür iradeyle verilen onaydır. Başka bir hukuki sebep varken rıza istemek kişiyi yanıltır; hizmeti rızaya bağlamak da rızayı geçersiz kılar. Bu yüzden **üye olurken rıza kutusu görmezsiniz**.

        ## Kampanya iletileri
        Size reklam, kampanya ya da bülten e-postası ve SMS'i **göndermiyoruz**. Yalnızca şifre sıfırlama gibi işlemle ilgili bilgilendirmeler gönderilir. İleride kampanya iletisi gönderilecek olursa:
        - Onay ayrı, işaretsiz ve **tamamen isteğe bağlı** olacak; vermemeniz üyeliğinizi ya da kiralamanızı etkilemeyecek.
        - Kanal (e-posta, SMS, arama) tek tek seçilebilecek.
        - Dilediğiniz an gerekçe göstermeden geri alabileceksiniz; geri alma en geç 3 iş günü içinde uygulanacak.

        ## Sorularınız
        Veri sorumlusu **{unvan}** · {eposta} · [KVKK Başvuru Formu](/Sayfa/kvkk-basvuru)
        """;

    // ------------------------------------------------------------------ 6) BAŞVURU
    private const string Basvuru = """
        Kanun'un 11. maddesindeki haklarınızı kullanmak için bu sayfadaki yollardan birini seçebilirsiniz. Başvuru **ücretsizdir** ve **en geç 30 gün** içinde yazılı ya da elektronik olarak yanıtlanır.

        ## Hızlı yollar
        - **Verilerimin kopyasını istiyorum:** Giriş yapın → Hesabım → **Verilerimi indir**. Anında iner.
        - **Bilgilerim yanlış:** Giriş yapın → Profil ve Ehliyet → düzeltip kaydedin.
        - **Hesabım silinsin:** Aşağıdaki e-posta yolunu kullanın. Yasal olarak saklamak zorunda olduğumuz kiralama ve fatura kayıtları dışında her şey silinir.

        ## Başvuru yolları
        | Yol | Nasıl? |
        | --- | --- |
        | E-posta | Sistemimizde **kayıtlı e-posta adresinizden** {eposta} adresine, konu satırına "KVKK Başvurusu" yazarak |
        | Yazılı | Islak imzalı dilekçeyle: {adres} |
        | Elektronik imza | Güvenli elektronik imza ya da mobil imzayla imzalanmış belgeyi {eposta} adresine göndererek |

        ## Başvuruda bulunması gerekenler
        - Adınız ve soyadınız (yazılı başvuruda imzanız)
        - T.C. kimlik numaranız (yabancıysanız uyruğunuz ve pasaport numaranız)
        - Tebligata esas yerleşim yeri ya da iş yeri adresiniz
        - Varsa bildirime esas e-posta adresiniz ve telefonunuz
        - Talebinizin konusu; varsa ilgili bilgi ve belgeler

        ## Örnek başvuru metni
        "6698 sayılı Kanun'un 11. maddesi kapsamında, hakkımda işlenen kişisel verilerin neler olduğunu, işlenme amacını ve kimlere aktarıldığını öğrenmek istiyorum. / … bilgisinin düzeltilmesini istiyorum. / … verimin silinmesini istiyorum. Cevabın e-posta adresime gönderilmesini rica ederim. Ad soyad, T.C. kimlik no, adres, tarih."

        ## Sonuç
        Talebiniz kabul edilirse gereği yapılır ve size bildirilir. Reddedilirse **gerekçesi açıklanır**. Cevabı öğrendiğiniz tarihten itibaren 30 gün, her hâlde başvurudan itibaren 60 gün içinde Kişisel Verileri Koruma Kuruluna şikâyette bulunabilirsiniz.
        """;
}
