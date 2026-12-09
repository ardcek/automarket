# Yapay Zekâ Asistanı — internetsiz kurulum ve kullanım

Yönetim panelindeki **Yapay Zekâ Asistanı** (`/Yonetim/YapayZeka`), siteyi Türkçe yazarak değiştirmenizi sağlar:

> "Meslek gruplarına göre indirim yap, filtrede de indirimli araçlar görünsün"

Model **bu bilgisayarda** çalışır; internet gerekmez. USB'den her bilgisayara tek tıkla kurulur: **USB'deki `ROTA-KUR.bat`'a çift tıklayın** (bkz. 3. bölüm).

## İki mod

| Mod | Ne yapar | Ne zaman |
|---|---|---|
| **Panel modu** (sohbet) | Yapay zekâ kod yazmaz. İsteği panelin yapabildiği 52 işleme çevirir: araç ekle / düzenle / sil / bakıma al, toplu fiyat, kampanya, müşteri bilgisi, yazı, ayar, filtre/özellik, kategori, marka, şube, ek hizmet, sayfa, yardım penceresi soruları, hazır yanıtlar, rezervasyon onayla / reddet / iptal, kara liste, yetki, hesap dondurma. **Sorulara** ("bu ay ciro ne?", "yarın hangi SUV'lar boş?") veritabanına bakarak cevap verir. Önceki mesajları hatırlar ("bunu %20 yap"). Hatasız ve risksiz değişiklikler **hemen uygulanır**; silme, toplu fiyat, rezervasyon ve kullanıcı işlemlerinde kartları gösterip onay bekler. | Çoğu istek. Hızlı ve güvenli; her değişiklik tek tıkla geri alınır. |
| **Kod modu** (deneysel) | Yapay zekâ kod dosyalarını değiştirir. Önce dosyaları seçer, değişikliği yazar, **geçici bir kopyada derleyip dener**. Siz onaylarsanız dosyalar yedeklenip değiştirilir. | Panelin yapamadığı istekler (yeni bir sayfa düzeni, yeni bir hesap kuralı…). |

> Küçük yerel modeller 1-3 dosyalık değişikliklerde iyidir, büyük özelliklerde sık hata yapar. Kod modunda "Uygula"dan önce kırmızı/yeşil farkı mutlaka okuyun.

---

## 1) Bir kez, internetli bilgisayarda: yapay zekâ dosyalarını indirmek

**Gerekenler:** Windows 10/11, ~12 GB boş alan, internet.

1. `AracKiralama\yapay-zeka\HAZIRLA.bat -Hedef C:\Users\<ad>\rota-yapay-zeka` (proje OneDrive / Masaüstü'ndeyse modelleri oraya indirmeyin: OneDrive ~9 GB'ı buluta yüklemeye çalışır).
2. Şunlar iner (indirme yarıda kalırsa tekrar çalıştırın, kaldığı yerden devam eder):

| Klasör | İçerik | Boyut |
|---|---|---|
| `motor\vulkan`, `motor\cpu` | llama.cpp motoru (`llama-server.exe`). Kurulum istemez. | ~165 MB |
| `modeller\` | Küçük model (Qwen3.5-4B) ve orta model (Qwen3.5-9B) | ~8 GB |
| `araclar\dotnet` | Kurulumsuz .NET 10 SDK (sadece kod modu için) | ~300 MB |
| `araclar\nuget` | Projenin paketleri (kod modunda internetsiz derleme için) | ~300 MB |

## 2) USB'yi hazırlamak (her yeni sürümde, geliştirici bilgisayarında)

1. USB'yi takın. **exFAT ya da NTFS** olmalı (FAT32 4 GB'tan büyük dosyayı almaz; orta model 5,3 GB). 16 GB'lık USB yeter.
2. `AracKiralama\usb\USB-HAZIRLA.bat` → takılı USB'yi bulur, onay ister, hazırlar (~2 dakika + kopyalama).
   Önce bir klasöre hazırlamak için: `USB-HAZIRLA.bat -Hedef C:\RotaUSB` (sonra içini USB'ye kopyalayın).
   Sadece küçük model (~4 GB, FAT32'ye de sığar): `-SadeceKucuk`.
3. USB'de şunlar olur: **`ROTA-KUR.bat`** (tek düğme), `OKU-BENI.txt` ve `rota\` klasörü
   (hazır derlenmiş uygulama + kaynak kod + motor `program.tar`, kod modu araçları `araclar.tar`, modeller).

Neden böyle: laboratuvarda **derleme yapılmaz** (eski kurulumdaki "Derleme başarısız" hatası buradan çıkıyordu),
**.NET kurmak gerekmez** (uygulama .NET'i içinde taşır), zip açılmaz (tar tek parça okunur). Yapay zekâ motorunun
ihtiyaç duyduğu Visual C++ dosyaları motorun yanına konur: bilgisayarda yüklü olmasa da açılır.

## 3) Her bilgisayarda: tek tıkla kurmak ve açmak (internetsiz)

1. USB'yi takın, **`ROTA-KUR.bat`'a çift tıklayın.** Yönetici izni, internet, .NET, Visual Studio gerekmez.
2. Program `C:\Rota`'ya açılır (~15 sn; C:\ yazılamıyorsa kullanıcının kendi klasörüne), masaüstüne **"Rota Araç Kiralama"**
   kısayolu konur ve **site hemen tarayıcıda açılır**. Bu sırada pencere yapay zekâ modellerini kopyalar
   (küçük model her zaman, bellek 14 GB ve üzeriyse orta model de); bitince asistan kendiliğinden çalışır.
3. Sonraki açılışlar: masaüstündeki **"Rota Araç Kiralama"** simgesi. Kapatmak: siyah pencereyi kapatın
   (yapay zekâ motoru da kapanır).
4. Giriş: `superadmin@rota.com` / `Rota123!` (asistan sadece Süper Admin'e açıktır). Panel → **Yapay Zekâ Asistanı**.
5. İsteğinizi yazın → **Enter**. Hatasız ve risksizse hemen uygulanır ("Uygulandı" + bakılacak sayfanın linki). Riskliyse kartları okuyun → gerekirse **Değerleri düzenle** → **Seçilenleri uygula**.
6. Beğenmediyseniz cevabın altındaki **Geri al** (ya da sayfanın altındaki **Geçmiş**). Devamını aynı sohbette isteyin ("bunu %20 yap"); konu değişince **Yeni sohbet**.

- **Güncellemek:** yeni USB paketiyle `ROTA-KUR.bat`'ı tekrar çalıştırın. Veritabanı (`C:\Rota\veri`) korunur, aynı modeller yeniden kopyalanmaz.
- **Kaldırmak:** `C:\Rota\ROTA-KALDIR.bat`.
- **Veritabanı:** her bilgisayarın kendi örnek verileri (`C:\Rota\veri\arackiralama.db`). Canlı siteye (Neon) asla bağlanılmaz.
- **Port:** 5046 doluysa (örneğin BASLAT.bat ile ikinci bir kopya açıksa) 5047, 5048… kendiliğinden seçilir.
- **Kod modu** için `C:\Rota\ROTA-KOD-MODU.bat` (kaynak koddan açar, ilk açılışta 1-2 dakika derler). Proje klasörüyle çalışan geliştiriciler eskisi gibi `AracKiralama\yapay-zeka\BASLAT.bat` kullanabilir.
- Kurulum hata verirse USB'ye `rota-teshis-<bilgisayar>.txt` yazılır (Windows, bellek, disk, ekran kartı ve kurulum çıktısı).

### Model seçimi ve hız

Model kendiliğinden seçilir: **bu bilgisayarın belleğine (RAM + ekran kartı) sığan en büyük model.** Proje klasöründeki `modeller\` dışında her diskteki `\YerelAsistan\modeller\` klasörü de taranır (oradaki büyük model ve NVIDIA için CUDA motoru da kullanılır). Durum çubuğundan elle değiştirebilirsiniz (**Başlat**).

| Bilgisayar | Seçilen model |
|---|---|
| 32 GB RAM + 8 GB NVIDIA ekran kartı (bu dizüstü) | Qwen3.6-35B-A3B (22 GB; `D:\YerelAsistan\modeller`) |
| 16 GB RAM (ekran kartı olsun olmasın) | Qwen3.5-9B |
| 8 GB RAM | Qwen3.5-4B |

Ölçülen süreler (2026-12-03, i7-12650H dizüstü, 32 GB RAM, RTX 4060 8 GB, CUDA motoru):

| Model | Motorun açılması | Kuralları önceden okuma (sayfa açılınca, arka planda) | Cevap (ortanca / en uzun) | Yazma hızı | 52 senaryoluk test |
|---|---|---|---|---|---|
| 35B-A3B (otomatik) | ~16 sn | ~30 sn | 6,7 sn / 36 sn | ~30 token/sn | **52/52** |
| 9B | ~10 sn | ~13 sn | ~8 sn | ~35 token/sn | 50/52 (iki hata da sonra kurallarla giderildi) |

- **Sayfa açılınca** model belleğe yüklenir ve asistanın kuralları + sitenin durumu (~20 bin token) önceden okunur; siz yazarken bu iş biter. Bir değişiklikten sonra sadece değişen kısım yeniden okunur.
- 35B ekran kartına sığmaz: 40 katmanın 33'ünün "uzman" ağırlıkları RAM'de, gerisi ekran kartında çalışır (`--n-cpu-moe 33`, 2048'lik parti). `llama-bench` ile ölçüldü: 30 → istem okuma 460 token/sn, 33 → 950, 34 → 850; 27'de kart taşıyor (45). Farklı ekran kartında sayı bellekten hesaplanır; elle vermek için `appsettings.json` → `YapayZeka:CpuMoeKatmani`.
- Ekran kartı yoksa motor işlemciyle çalışır ve asistan **kısa bağlam** kullanır (sadece istekle ilgili yazı / ayar satırları); yine de ilk cevap 1-3 dakika sürebilir. Küçük model seçmek hızlandırır.
- Laboratuvar bilgisayarının işlemcisi daha zayıfsa süreler 2-3 katı olabilir.

**Doğruluk testi:** `tests/uctan-uca/yapay-zeka-tam.mjs --uygulama` → 52 senaryo (içerik, kampanya, araç, tanım, rezervasyon, kullanıcı, veri soruları, yapılamayanlar, çok turlu sohbet); her biri uygulanıp hemen geri alınır. Örnek verilerle ve geçici bir veri klasörüyle çalıştırın (gerçek verilere ve Neon'a dokunmaz):

```
set DATA_DIR=C:\Temp\rota-test
set "ConnectionStrings__PostgreSql= "
yapay-zeka\BASLAT.bat
node tests\uctan-uca\yapay-zeka-tam.mjs --uygulama
```

Her durumda kartları okuyup öyle uygulayın; yanlışsa **Geri al**.

---

## Kod modu nasıl kullanılır?

1. **Kod modu** sekmesi → isteği yazın → **1) Dosyaları bul**. Listeye dosya ekleyip çıkarabilirsiniz.
2. **2) Değişikliği hazırla** → kırmızı (silinen) ve yeşil (eklenen) parçaları okuyun.
3. **3) Dene** → değişiklik geçici bir kopyada derlenir. Gerçek dosyalar değişmez. Hata çıkarsa **Hataları yapay zekâya düzelt**.
4. **4) Uygula** → dosyaların eski hali `AracKiralama\.yapay-zeka-yedek\<tarih>\` klasörüne yedeklenir, sonra değiştirilir.
5. **Şimdi yeniden başlat** → `BASLAT.bat` projeyi yeniden derleyip açar, sayfa kendini yeniler.

- Bir **model dosyası** (Modeller/ ya da Veri/) değiştiyse açılışta yerel veritabanının (`arackiralama.db`) yedeği alınır ve yeni alanlar / tablolar mevcut verilerin üstüne eklenir; **kayıtlı veriler korunur**. Kod modu var olan bir alanı silemez, adını ya da türünü değiştiremez (veri bozulur); bunu bir geliştirici elle yapar.
- **Uygulama açılmazsa:** `BASLAT.bat` "G" tuşuyla son değişikliği geri almayı teklif eder. Ya da `GERI-AL.bat`'a çift tıklayın.
- **Otomatik hazırla** düğmesi dosya bulma → değişiklik → deneme derlemesini kendisi yapar; derleme hatası çıkarsa hataları modele gösterip en çok 3 kez düzelttirir. Uygulamayı yine siz onaylarsınız.
- Denendi (35B, 2026-12-03): "Araç kartında kilometre de görünsün" (42 sn) ve "Araç detay sayfasında plaka gösterilsin" (31 sn) ilk denemede derlendi. Derlemenin yakalayamadığı Razor biçim hatası (`@a.Kilometre:N0` sayfaya ":N0" basar) artık otomatik yakalanır.
- Daha önce (9B, 2026-11-11): aynı iki istek dosya seçiminden geri almaya kadar 9 adımın hepsini geçti. Bir denemede model olmayan bir alan adı uydurdu; deneme derlemesi bunu yakaladı, gerçek dosyalara dokunulmadı.
- İstekte hangi sayfa olduğunu açık yazın: "müşterinin gördüğü araç detay sayfası" ya da "yönetim panelindeki araç detayı".
- Kod modu sadece **Admin** hesabıyla ve proje kaynak koddan çalışırken açıktır. Canlı sitede (Render) kapalıdır.

---

## Sık sorunlar

| Sorun | Çözüm |
|---|---|
| "Bu bilgisayarda yapay zekâ kurulu değil" | `HAZIRLA.bat` çalıştırılmamış ya da `motor` / `modeller` klasörleri kopyalanmamış. |
| Durum "Hata", motor açılamadı | Durum çubuğunun altındaki kırmızı satırları okuyun. Bellek yetmiyorsa küçük modeli seçip **Başlat**. Antivirüs `llama-server.exe`'yi engellemiş olabilir. |
| Çok yavaş | Küçük modeli seçin. İstekleri kısa ve tek konulu yazın. |
| ".NET bulunamadı" | `HAZIRLA.bat` `-DotnetYok` olmadan çalıştırılmalı (taşınabilir .NET `araclar\dotnet` klasörüne iner). |
| Paket hatası (NU1101, NU1301) | `araclar\nuget` klasörü eksik. Evde `HAZIRLA.bat`'ı yeniden çalıştırın. |
| Port 5046 kullanımda | Önceki pencere açık kalmış; kapatın. Gerekirse Görev Yöneticisi'nden `AracKiralama.Web` işlemini sonlandırın. |
| Yapay zekâ yanlış anladı | Kartın işaretini kaldırın ya da değerini düzeltin. İsteği daha açık yazın ("SUV kategorisindeki araçlara %10 indirim"). |

## Ollama ya da LM Studio kullanmak

Bilgisayarda zaten Ollama / LM Studio varsa `src\AracKiralama.Web\appsettings.json` → `"YapayZeka"` → `"Adres"` satırına adresini yazın
(Ollama: `http://127.0.0.1:11434`, LM Studio: `http://127.0.0.1:1234`). O zaman uygulama kendi motorunu açmaz.

## Nasıl çalışıyor? (kod)

| Dosya | Görevi |
|---|---|
| `Servisler/YapayZeka/YapayZekaSunucusu.cs` | `llama-server.exe`'yi açar / kapatır, modeli seçer |
| `Servisler/YapayZeka/YapayZekaServisi.cs` | Modele soru sorar (cevap JSON şemasına uymak zorunda) |
| `Servisler/YapayZeka/YapayZekaBaglami.cs` | Modele gönderilen talimat: kurallar + sitenin durumu + örnekler |
| `Servisler/YapayZeka/PanelIslemleri.cs` | İşlemlerin altyapısı (doğrula / uygula / geri al, esnek ad eşleştirme, riskli işlem) ve `Hepsi` listesi |
| `Servisler/YapayZeka/Islemler/*.cs` | Asistanın yapabildiği 52 işlem, konularına göre. **Yeni yetenek = ilgili dosyaya yeni sınıf + `Hepsi`'ne bir satır.** |
| `Servisler/YapayZeka/VeriSorgulari.cs` | "veri_sorgula": ciro, rezervasyonlar, müsait araçlar, müşteriler, ödemeler, bakımlar, kampanya kullanımı |
| `Servisler/YapayZeka/KodModu.cs` | Kod modu: dosya seçimi, öneri, deneme derlemesi, yedekli uygulama |
| `Areas/Yonetim/Controllers/YapayZekaController.cs` | Sayfa ve uç noktalar |
| `wwwroot/js/yapay-zeka.js` | Sayfanın davranışı |

> Sınavda ya da bir değerlendirmede kullanmadan önce hocanıza sorun.
