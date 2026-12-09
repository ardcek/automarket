# Kod Haritası: hangi dosya ne zaman çalışır?

Kodu satır satır ezberlemenize gerek yok. Bir şeyin nerede yapıldığını bulmak için **"kullanıcı neye bastı → hangi dosyalar sırayla çalıştı"** sorusunu sormak yeterli. Bu sayfa en önemli 6 akışı gösterir.

Bütün yollar `src/AracKiralama.Web/` klasörüne göredir.

---

## Önce: her klasör tek cümleyle

| Klasör | Görevi | Bir benzetme |
|---|---|---|
| `Program.cs` | Uygulama açılırken bir kez çalışır: veritabanını seçer, servisleri tanıtır, adresleri tanımlar. | Dükkânın açılış hazırlığı |
| `Modeller/` | Veritabanı tabloları. Her sınıf bir tablo, her özellik bir sütun. | Dosya dolabındaki formlar |
| `Veri/` | `VeriTabani.cs` veritabanıyla konuşur; `OrnekVeriler.cs` ilk açılışta örnek veri yükler. | Arşiv memuru |
| `Servisler/` | **İş kuralları.** Fiyat nasıl hesaplanır, araç boş mu, rezervasyon onaylanabilir mi... | Şube müdürü |
| `Controllers/` | Gelen isteği karşılar, ilgili servisi çağırır, sonucu bir sayfayla gösterir. | Danışma görevlisi |
| `Areas/Yonetim/` | Yönetim panelinin controller'ları ve sayfaları (sadece Admin / Personel). | Personel odası |
| `Views/` | Sayfaların HTML şablonları (Razor, `.cshtml`). | Vitrin |
| `FormModelleri/` | Formlardan gelen verinin şekli ve kuralları (zorunlu alan, aralık...). | Başvuru formları |
| `Yardimcilar/` | Her yerde kullanılan küçük araçlar: para / tarih biçimi, T.C. ve plaka doğrulama, varsayılan site yazıları, güvenlik. | Alet çantası |
| `wwwroot/` | Tarayıcıya olduğu gibi gönderilen dosyalar: CSS, JavaScript, araç fotoğrafları. | Tabela ve broşürler |

**Altın kural:** Controller **düşünmez**, sadece yönlendirir. **Karar veren her şey `Servisler/` içindedir.** Bir kuralı arıyorsanız önce oraya bakın.

---

## Akış 1: Müşteri "Araç Bul"a basıyor

```
Tarayıcı: GET /Araclar?Baslangic=...&Bitis=...&KategoriId=2
   │
   ▼
Controllers/AraclarController.cs → Index(AracFiltresi filtre)
   │   ASP.NET adres çubuğundaki değerleri AracFiltresi'ne kendisi doldurur
   │   (FormModelleri/SiteModelleri.cs)
   │
   ├─ her dolu filtre için bir "if" → sorguya Where(...) eklenir
   ├─ tarih seçildiyse → Servisler/MusaitlikServisi.cs → SadeceMusaitler(...)
   │                     (o tarihlerde onaylı / kiradaki rezervasyonu veya bakımı olanları çıkarır)
   ├─ sıralama → switch (fiyat-artan, yeni, km, ad...)
   └─ sayfalama → Yardimcilar/Genel.cs → SayfaListesi
   │
   ▼
Views/Araclar/Index.cshtml
   ├─ filtre paneli: Icerik.Ayarlar.FiltreMarka gibi ayarlara göre kutuları gösterir / gizler
   └─ her araç için → Views/Shared/_AracKarti.cshtml
```

**Buradan ne öğreniriz?** Yeni filtre = `AracFiltresi`'ne bir özellik + controller'a bir `if` + view'a bir kutu ([rehber §1](GELISTIRICI-REHBERI.md#1-araç-listesine-yeni-filtre)).

---

## Akış 2: Araç detayında fiyat anında değişiyor

```
Kullanıcı tarih / şube / ekstra değiştirir
   │
   ▼
wwwroot/js/fiyat-hesapla.js → fetch("/api/fiyat", { aracId, baslangic, bitis, ... })
   │
   ▼
Controllers/Api/ApiController.cs → Fiyat(FiyatIstegi)
   │
   ▼
Servisler/RezervasyonServisi.cs → TeklifAsync(...)          (aracı ve ekstraları veritabanından alır)
   │
   ▼
Servisler/FiyatServisi.cs → Hesapla(...)
   │   gün sayısı → kira tutarı → indirim (Ayarlar'daki oranlar) → ekstralar → tek yön ücreti → toplam
   ▼
JSON cevap → fiyat-hesapla.js dökümü sayfaya yazar
```

**Buradan ne öğreniriz?** Fiyatla ilgili her şey **tek bir yerde**: `FiyatServisi.Hesapla`. Rezervasyon kaydı, PDF sözleşme ve API aynı metodu kullanır; bir yerde değiştirmek her yeri değiştirir.

---

## Akış 3: Müşteri rezervasyon talebini gönderiyor

```
Tarayıcı: POST /Rezervasyon/Yeni   (3 adımlı form: wwwroot/js/rezervasyon-adimlari.js)
   │
   ▼
Controllers/RezervasyonController.cs → Yeni(RezervasyonFormu form)
   │   form kuralları geçerli mi? (FormModelleri/SiteModelleri.cs → RezervasyonFormu)
   ▼
Servisler/RezervasyonServisi.cs → OlusturAsync(...)
   ├─ rezervasyon alımı açık mı?                   (Ayarlar → Rezervasyon)
   ├─ TarihHatalari: geçmiş tarih, en uzun süre
   ├─ SurucuHatalari: kara liste, yaş, ehliyet yılı (kategorinin şartları)
   ├─ MusaitlikServisi.MusaitMiAsync: araç boş mu?
   ├─ aynı müşterinin aynı tarihte bekleyen talebi var mı?
   ├─ FiyatServisi ile teklif → rezervasyona kopyalanır (TeklifiUygula)
   └─ kayıt → durum "Onay Bekliyor" (otomatik onay açıksa "Onaylandı")
   │
   ├─ kural çiğnendiyse → IsKuraliHatasi("Türkçe mesaj") → controller formun üstünde gösterir
   ▼
RedirectToAction("Tamamlandi") → Views/Rezervasyon/Tamamlandi.cshtml (rezervasyon kodu)
```

**Buradan ne öğreniriz?** Yeni bir rezervasyon kuralı = `OlusturAsync` içine bir `if` + `throw new IsKuraliHatasi(...)` ([rehber §5](GELISTIRICI-REHBERI.md#5-yeni-iş-kuralı)).

---

## Akış 4: Personel "Onayla"ya basıyor

```
Tarayıcı: POST /Yonetim/Rezervasyonlar/Onayla/42
   │
   ▼
Areas/Yonetim/Controllers/RezervasyonControllerlari.cs → Onayla(id)
   │   bütün tek tıklık işlemler (Onayla, Reddet, IptalEt, OdemeEkle) aynı kalıp:
   │   CalistirAsync → servisi çağır → başarılıysa yeşil, hatalıysa kırmızı bildirim → detaya dön
   ▼
Servisler/RezervasyonServisi.cs → OnaylaAsync(id, personelId)
   ├─ transaction başlar (kontrol ve kayıt arasında başkası araya giremesin)
   ├─ GecisiKontrolEt: "Onay Bekliyor" → "Onaylandı" geçişine izin var mı? (Gecisler tablosu)
   ├─ araç hâlâ boş mu? (MusaitlikServisi)
   ├─ durum = Onaylandı
   ├─ aynı araca çakışan diğer bekleyen talepler → Reddedildi
   └─ transaction tamamlanır
```

Teslim et ve İade al da aynı servis dosyasındadır (`TeslimEtAsync`, `IadeAlAsync`). İadede gecikme / yakıt ücreti yine `FiyatServisi`'nden gelir.

**Durum makinesi** (hangi durumdan hangisine geçilebilir) `RezervasyonServisi.cs`'in en üstündeki `Gecisler` sözlüğündedir; tabloya bakan kişi bütün akışı görür.

---

## Akış 5: Admin Ayarlar'dan ana rengi değiştiriyor

```
Tarayıcı: GET /Yonetim/Ayarlar
   │
   ▼
Areas/Yonetim/Controllers/IcerikControllerlari.cs → AyarlarController.Index()
   │   Modeller/SiteAyarlari.cs içindeki [Ayar("Görünüm", "Ana renk", Renk = true)] etiketli
   │   her özelliği okuyup bir alan listesi yapar (reflection)
   ▼
Areas/Yonetim/Views/Ayarlar/Index.cshtml → her alanın türüne göre kutu çizer
   (bool → açma/kapama, Renk → renk seçici, Secenekler → açılır liste, sayı → sayı kutusu)

Kullanıcı "Kaydet"e basar: POST /Yonetim/Ayarlar
   │
   ▼
AyarlarController.Index(SiteAyarlari form)
   ├─ formdaki değerler veritabanındaki tek satıra kopyalanır
   └─ Servisler/IcerikServisi.cs → Yenile()   (bellekteki ayarlar tazelenir)
   │
   ▼
Sonraki her sayfada: Views/Shared/_Head.cshtml
   :root { --ana: @Icerik.Ayarlar.AnaRenk; ... }   → wwwroot/css/stil.css bu değişkeni her yerde kullanır
```

**Buradan ne öğreniriz?** Yeni ayar = `SiteAyarlari.cs`'e **tek satır**; form kendiliğinden oluşur ([rehber §4](GELISTIRICI-REHBERI.md#4-panele-yeni-ayar-ve-fiyatta-kullanmak)). Her view'da `Icerik` hazırdır (`Views/_ViewImports.cshtml` → `@inject IcerikServisi Icerik`).

Site yazıları da aynı servisle gelir: `@Icerik.Metin("menu.araclar")` → önce veritabanındaki (panelde değiştirilmiş) hali, yoksa `Yardimcilar/VarsayilanMetinler.cs`'teki varsayılan.

---

## Akış 6: Uygulama açılıyor

```
dotnet run
   │
   ▼
Program.cs
   1) Veritabanı seçimi: ConnectionStrings:PostgreSql dolu mu?
        evet → PostgreSQL (canlı site, Neon)      hayır → SQLite dosyası (arackiralama.db)
   2) Giriş sistemi (Identity): şifre kuralları, Türkçe hata mesajları, roller
   3) Servisler: IcerikServisi (tek kopya, bellekte), FiyatServisi, MusaitlikServisi,
      RezervasyonServisi, RaporServisi, SozlesmeServisi, GorselServisi (her istekte yeni)
      GecikmeKontrolu (arka planda saatte bir gecikmeleri işaretler)
   4) Veri/OrnekVeriler.cs → YukleAsync: tablolar yoksa oluşturur (EnsureCreated),
      boşsa örnek verileri yükler
   5) Güvenlik başlıkları (Yardimcilar/Altyapi.cs), adresler:
        /Yonetim/{controller}/{action}/{id}   → Areas/Yonetim
        /{controller}/{action}/{id}           → Controllers  (varsayılan: AnaSayfa/Index)
```

---

## Akış 7: Yapay Zekâ Asistanı'na "meslek gruplarına indirim yap" yazılıyor

```
Tarayıcı (wwwroot/js/yapay-zeka.js) ── POST /Yonetim/YapayZeka/Sor { istek, gecmis (sohbetin önceki turları), hemenUygula }
  │
  ▼
Areas/Yonetim/Controllers/YapayZekaController.cs → Sor()
  │  1) YapayZekaBaglami.PanelSistemiAsync()   modele talimat: kurallar + 52 işlem + örnekler (hiç değişmez, başta)
  │                                            + AYARLAR + YAZILAR + SİTENİN DURUMU + ÖZET + bekleyen talepler (sonda)
  │  2) PanelIslemleri.Sema()                  cevabın uyması gereken JSON şeması {dusunce, anladigim, islemler[]}
  │  3) YapayZekaServisi.SorAsync()            → http://127.0.0.1:8089/v1/chat/completions (cache_prompt: baş kısım önbellekten)
  │        └─ motor: llama-server.exe (YapayZekaSunucusu açtı) + .gguf model, bu bilgisayarda, internetsiz
  │  4) "veri_sorgula" istediyse → VeriSorgulari.CalistirAsync() (ciro, rezervasyonlar, müsait araçlar...) → sonuç modele, model cevabı tamamlar (en çok 3 kez)
  │  5) PanelIslemleri.DogrulaAsync()          her işlemi kontrol eder, adları düzeltir ("luks" → "Lüks"), kart hazırlar (hiçbir şey değişmez)
  │        hata varsa → modele hataları gösterip düzelttirir (en çok 2 kez, en az hatalı cevap seçilir)
  │  6) hemenUygula açık + kartlar hatasız + hiçbiri riskli değilse → PanelIslemleri.UygulaAsync() hemen
  ▼
Tarayıcı (sohbet balonu): "Anladığım: …" + kartlar (Müşteri bilgisi ekle · Kampanya ekle ×3 · Ayarı değiştir)
  │  uygulandıysa: "Uygulandı" + linkler + Geri al (POST /GeriAlHemen/5)
  │  riskliyse (silme, toplu fiyat, rezervasyon, kullanıcı): kartlar + "Seçilenleri uygula"
  ▼
POST /Yonetim/YapayZeka/Uygula → PanelIslemleri.UygulaAsync()
  │  tek transaction: her işlemin UygulaAsync'i (INSERT MusteriAlanlari, INSERT Kampanyalar, UPDATE SiteAyarlari)
  │  eski değerler → YapayZekaKayitlari.GeriAlmaJson   ("Geri al" bunları kullanır; silinen kayıt aynı numarasıyla geri gelir: Anlik)
  ▼
Sitede: araç listesinde İndirimler filtresi, kartlarda rozet (KampanyaServisi)
```

İşlemler `Servisler/YapayZeka/Islemler/` klasöründe konularına göre: `IcerikIslemleri.cs` (yazı, ayar, sayfa, yardım soruları, hazır yanıtlar), `KampanyaIslemleri.cs`, `AracIslemleri.cs` (araç, toplu fiyat, özellik/filtre, bakım), `TanimIslemleri.cs` (kategori, marka, şube, ek hizmet, yakıt/vites), `RezervasyonIslemleri.cs` (onayla/reddet/iptal), `KullaniciIslemleri.cs` (kara liste, yetki, dondurma; Süper Admin'e dokunmaz), `SohbetIslemleri.cs` (cevap, veri sorgusu, yapılamaz).

Kod modunda aynı sayfa `KodModu.cs`'i kullanır: `DosyaSecAsync` → `OnerAsync` → `DeneAsync` (%TEMP%'te kopya + `dotnet build`) → `UygulaAsync` (yedek: `.yapay-zeka-yedek/`) → `YenidenBaslat` (çıkış kodu 42, `BASLAT.bat` yeniden açar).

---

## Bir adresin hangi dosyaya gittiğini bulmak

Adres kalıbı: `/{Controller}/{Aksiyon}/{id}`. Yönetim panelinde başına `/Yonetim` gelir.

| Adres | Controller dosyası | Metot | Sayfa |
|---|---|---|---|
| `/` | `Controllers/AnaSayfaController.cs` | `Index` | `Views/AnaSayfa/Index.cshtml` (Garaj: en çok kiralananlar `Yardimcilar/GarajSecimi.cs` → `_GarajAdimi.cshtml`; altta beliren arama: `_HizliKirala.cshtml`) |
| `/Araclar/Detay/5` | `Controllers/AraclarController.cs` | `Detay(5)` | `Views/Araclar/Detay.cshtml` |
| `/Sayfa/kvkk` | `Controllers/AnaSayfaController.cs` | `Sayfa("kvkk")` | `Views/AnaSayfa/Sayfa.cshtml` |
| `/Profil` | `Controllers/ProfilController.cs` | `Index` | `Views/Profil/Index.cshtml` |
| `/Yonetim/Araclar/Duzenle/5` | `Areas/Yonetim/Controllers/AracControllerlari.cs` | `AraclarController.Duzenle(5)` | `Areas/Yonetim/Views/Araclar/Form.cshtml` |
| `/Yonetim/Kategoriler` | `Areas/Yonetim/Controllers/TanimControllerlari.cs` | `KategorilerController.Index` | `Areas/Yonetim/Views/Kategoriler/Index.cshtml` |
| `/api/fiyat` | `Controllers/Api/ApiController.cs` | `Fiyat` | (JSON) |

| `/Yonetim/Kampanyalar` | `Areas/Yonetim/Controllers/KampanyaControllerlari.cs` | `KampanyalarController.Index` | `Areas/Yonetim/Views/Kampanyalar/Index.cshtml` |
| `/Yonetim/YapayZeka` | `Areas/Yonetim/Controllers/YapayZekaController.cs` | `Index` | `Areas/Yonetim/Views/YapayZeka/Index.cshtml` |
| `/Hesap/SifremiUnuttum` · `/Hesap/SifreSifirla` · `/Hesap/YeniSifre` | `Controllers/HesapController.cs` | aynı adlı metotlar | `Views/Hesap/...` (e-posta: `Servisler/EpostaServisi.cs`) |
| `/Profil/Sifre` | `Controllers/ProfilController.cs` | `Sifre` | `Views/Profil/Sifre.cshtml` |
| `/Yonetim/Musteriler/Detay/{id}` | `Areas/Yonetim/Controllers/KullaniciControllerlari.cs` | `MusterilerController.Detay` | `Areas/Yonetim/Views/Musteriler/Detay.cshtml` (geçmiş, ödemeler, hasarlar, hesap işlemleri) |
| `/Yonetim/Personel/GeciciSifre/{id}` · `SifirlamaGonder` · `Dondur` · `Sil` · `RolDegistir` · `EpostaDene` | `Areas/Yonetim/Controllers/KullaniciControllerlari.cs` | `PersonelController` | müşteri detayındaki "Hesap işlemleri" kartı |
| `/Yonetim/Rezervasyonlar/TeslimEt/{id}` · `IadeAl/{id}` | `Areas/Yonetim/Controllers/RezervasyonControllerlari.cs` | `TeslimEt` / `IadeAl` | km kutusu "82.450" yazılır (`Yardimcilar/KmBaglayici.cs`, `genel.js` → data-km); teslimdekinden az km girilemez |
| `/Yonetim/Ozellikler/Ekle?sablon=klima` | `Areas/Yonetim/Controllers/OzelliklerController.cs` | `Ekle` | şablonlar: `Yardimcilar/OzellikSablonlari.cs`; araçların değerleri kaydedince `Yardimcilar/AracKatalogu.cs`'ten dolar (`KatalogdanDoldur`) |
| `/Yonetim/Panel/Ikonlar` | `Areas/Yonetim/Controllers/PanelControllerlari.cs` | `PanelController.Ikonlar` | (JSON, ikon seçici: `wwwroot/js/genel.js`) |
| `/Yonetim/Destek` | `Areas/Yonetim/Controllers/DestekControllerlari.cs` | `Index`, `Gorusme`, `Mesaj` | canlı destek gelen kutusu: `wwwroot/js/destek.js`; kurallar `Servisler/Sohbet/SohbetServisi.cs` |
| `/Yonetim/Destek` → Engelle | `Areas/Yonetim/Controllers/DestekControllerlari.cs` | `Engelle`, `EngelKaldir`, `Yasaklar` | kurallar `Servisler/Sohbet/YasakServisi.cs` |
| `/Yonetim/DestekSorulari` | `Areas/Yonetim/Controllers/DestekControllerlari.cs` | `DestekSorulariController` | yardım penceresinde basılan sorular |
| `/Yonetim/HazirYanitlar` | `Areas/Yonetim/Controllers/DestekControllerlari.cs` | `HazirYanitlarController` | temsilcinin tek tıkla yazdığı metinler |
| `/Sohbet/Mesaj` (POST) | `Controllers/SohbetController.cs` | `Mesaj` | asistan: `Servisler/Sohbet/AsistanServisi.cs` |
| `/Profil/Verilerim` | `Controllers/ProfilController.cs` | `Verilerim` | KVKK: kişinin verilerinin kopyası (JSON) |

> Yönetim controller'ları konularına göre birkaç dosyada toplanmıştır: `TanimControllerlari.cs` (Şube, Ekstra, Marka, Kategori, Seçenek), `IcerikControllerlari.cs` (Ayarlar, Sayfalar, Metinler, Görseller), `RezervasyonControllerlari.cs` (Rezervasyonlar, Ödemeler), `AracControllerlari.cs` (Araçlar, Bakım), `PanelControllerlari.cs` (Panel, Takvim, Raporlar), `KullaniciControllerlari.cs` (Müşteriler ve kullanıcılar, Personel: yetki / geçici şifre / dondur / sil), `KampanyaControllerlari.cs` (Kampanyalar, Müşteri Bilgileri). Bir dosyada `class XController` diye arayın.

---

## JavaScript nerede?

Sayfalarda hiç `<script>` kodu yoktur (güvenlik politikası). Davranışlar HTML'e yazılan `data-...` öznitelikleriyle bağlanır, kodları `wwwroot/js/` altındadır:

| Dosya | Ne yapar? | Nasıl bağlanır? |
|---|---|---|
| `genel.js` | Silmeden önce onay sorusu, filtre değişince formu gönderme, tema butonu, alış / iade tarihlerini eşleme, görsel ve ikon önizleme, demo hesabı doldurma, telefonda tabloları karta çevirme (tam liste dosyanın başında) | `data-onay="..."`, `data-otomatik-gonder`, `data-tema-degistir`, `data-gorsel-onizle`... |
| `fiyat-hesapla.js` | Araç detayında canlı fiyat | detay sayfasındaki fiyat formu |
| `rezervasyon-adimlari.js` | Rezervasyonun 3 adımı arasında geçiş | rezervasyon formu |
| `grafikler.js` | Gösterge paneli ve rapor grafikleri (Chart.js) | `<script type="application/json" id="grafik-verisi">` bloğu |
| `tema.js` | Sayfa açılmadan koyu / açık temayı uygular (beyaz yanıp sönme olmasın); cihazda "hareketi azalt" kapalıysa `<html>`'e `animasyon` sınıfını ekler | `<head>` içinde |
| `efektler.js` | Müşteri sitesinin fareyle / görünürlükle çalışan hareketleri: kaydırınca belirme, sayaçlar, kartın fareyle eğilmesi, koyu bölümlerde fareyle derinlik, ekranda olmayan hareketleri durdurma, üst menünün saydam → buzlu cam olması, telefondaki alt rezervasyon çubuğu. Görünümü ve kaydırmaya bağlı paralaks `wwwroot/css/vitrin.css`'te (JavaScript'siz) | `data-goster`, `data-sayac="1481"`, `data-egim`, `data-sahne` + `data-derinlik` / `data-dondur`, `data-duraklat`, `data-miknatis`, `data-mobil-cubuk="#id"`, `data-gizle-gorunce`, `data-imlec-yazi`, `data-perde`, `data-gaz` (tam liste dosyanın başında) |
| `yapay-zeka.js` | Yapay Zekâ Asistanı: durum çubuğu, sohbet (önceki turlar, hemen uygula, geri al), işlem kartları, önizleme, kod modu (otomatik hazırla) | `/Yonetim/YapayZeka` sayfası |
| `duzenleyici.js` | Site Düzenleyici: yazdıkça taslak, sağda canlı önizleme | `/Yonetim/Duzenleyici` sayfası |
