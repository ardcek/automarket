// ============================================================================
// UÇTAN UCA TEST: Yapay Zekâ Asistanı'nın BÜTÜN yetenekleri, GERÇEK modelle.
// Her istek için: model cevabı → kartlar hatasız mı, beklenen işlemler var mı, yasak işlem yok mu,
// riskli işlemler "onay gerekiyor" mu → sonra kartlar UYGULANIR ve hemen GERİ ALINIR (veritabanı eski haline döner).
// Ayrıca çok turlu sohbet ("Öğretmenlere %15 indirim yap" → "bunu %20 yap") ve "hemen uygula" denenir.
//
// ÖRNEK VERİLERLE çalışır (adlar örnek verilerden). Gerçek verilerinizi bozmamak için uygulamayı geçici bir
// veri klasörüyle açın (README → Yapay zekâ testleri):
//   DATA_DIR=C:\Temp\rota-test  ConnectionStrings__PostgreSql=" "  (Neon'a hiç bağlanmaz)
// Sonra:  ADRES=http://localhost:5046 node AracKiralama/tests/uctan-uca/yapay-zeka-tam.mjs [--uygulama] [süzgeç]
//   --uygulama yok  → sadece kartlar kontrol edilir (hızlı)
//   --uygulama      → her istek uygulanıp geri alınır (yavaş ama tam)
//   süzgeç          → sadece adında bu yazı geçen istekler (örn. "kampanya")
// ============================================================================
import { girisYap, motoruBekle } from "./ortak.mjs";

const uygulamaDa = process.argv.includes("--uygulama");
const suzgec = process.argv.slice(2).find(a => !a.startsWith("--"))?.toLocaleLowerCase("tr");

// [istek, beklenen türler (hepsi olmalı), yasak türler, ek koşullar]
//   ek.riskli: true → uygulanabilir kartlardan en az biri riskli olmalı
//   ek.hataBekle: true → hatalı kart ya da sadece cevap beklenir (yapılmaması gereken istek)
//   ek.sorgu: true → veriye bakılmış olmalı (veri_sorgula)
//   ek.birindenBiri: [..] → bu türlerden en az biri olmalı
const ornekler = [
    // ---- İçerik ve ayarlar ----
    ["Ana sayfadaki büyük başlık \"Yolculuk burada başlar\" olsun", ["ana_baslik_degistir"], ["metin_degistir"]],
    ["Butonların rengi turuncu olsun", ["ayar_degistir"], []],
    ["Sitenin telefon numarasını 0850 222 33 44 yap", ["ayar_degistir"], []],
    ["Araç listesinde sayfa başına 24 araç göster", ["ayar_degistir"], []],
    ["Siteye Kurumsal menüsü altında Kariyer sayfası ekle", ["sayfa_ekle"], ["sayfa_guncelle"]],
    ["SSS sayfasına \"Depozito ne zaman iade edilir?\" sorusunu ekle", ["sayfa_guncelle"], ["sayfa_ekle"]],
    ["KVKK Başvuru Formu sayfasını yayından kaldır", ["sayfa_ac_kapat"], ["sayfa_sil"]],
    ["Çerez politikası sayfasını sil", ["sayfa_sil"], [], { riskli: true }],
    ["Yardım penceresine \"Araçlarda çocuk koltuğu var mı?\" sorusunu ekle; cevabı: Evet, rezervasyonda ek hizmetlerden bebek koltuğu seçebilirsiniz.", ["destek_sorusu_ekle"], []],
    ["Canlı destek için \"Ödeme bekliyorum\" diye hazır yanıt ekle: Ödemenizi aldığımızda rezervasyonunuz onaylanacak.", ["hazir_yanit_ekle"], []],
    // ---- Kampanyalar ve müşteri bilgileri ----
    ["Meslek gruplarına göre indirim yap, filtrede de indirimli araçlar görünsün", ["musteri_bilgisi_ekle", "kampanya_ekle"], []],
    ["SUV'larda 7 gün ve üzeri kiralamalara %12 indirim yap", ["kampanya_ekle"], ["musteri_bilgisi_ekle"]],
    ["Ekonomi kategorisini öğrencilere %20 indirimli yap", ["kampanya_ekle"], []],
    ["Yılbaşı kampanyası: 20 Aralık ile 5 Ocak arasında bütün araçlarda %15 indirim", ["kampanya_ekle"], ["musteri_bilgisi_ekle"]],
    ["Müşterilere bizi nereden duyduklarını sor; seçenekler Google, Instagram ve Arkadaş tavsiyesi", ["musteri_bilgisi_ekle"], ["kampanya_ekle"]],
    // ---- Araçlar ----
    ["07 UMA 740 plakalı aracın günlük fiyatını 6200 yap", ["arac_guncelle"], ["arac_fiyati_degistir"]],
    ["34 KHK 787 plakalı aracı Ankara Esenboğa şubesine taşı", ["arac_guncelle"], []],
    ["Audi A6'yı Ankara Esenboğa şubesine taşı", [], [], { birindenBiri: ["cevap_ver", "arac_guncelle"] }],   // iki A6 var: sorabilir
    ["06 YV 901'i bakıma al, yarın akşama kadar sürecek periyodik bakım", ["bakim_ekle"], []],
    ["34 GN 838'i yarın bakıma al", [], [], { birindenBiri: ["cevap_ver", "bakim_ekle"] }],   // onaylı kiralaması var: çakışmayı söylemeli
    ["Bütün Clio'ların fiyatını %5 düşür", ["arac_fiyati_degistir"], [], { riskli: true }],
    ["SUV kategorisindeki araçların fiyatını %10 artır", ["arac_fiyati_degistir"], [], { riskli: true }],
    ["Filoya 34 RTA 2026 plakalı 2025 model beyaz Renault Clio ekle, günlüğü 1650 lira, Kadıköy şubesinde dursun", ["arac_ekle"], []],
    ["Toyota marka 2025 model Corolla ekle: plaka 06 TYT 25, Orta Sınıf, günlük 2100 lira", ["marka_ekle", "arac_ekle"], []],
    ["Araçlara bagaj hacmi bilgisi ekle, filtrede seçilebilsin", ["arac_ozelligi_ekle"], []],
    ["Araçlara renk filtresi ekle: Beyaz, Siyah, Gri, Kırmızı", ["arac_ozelligi_ekle"], []],
    ["Yeni bir Clio ekle", [], ["arac_ekle"], { birindenBiri: ["cevap_ver"] }],
    // ---- Tanımlar ----
    ["Elektrikli diye yeni bir kategori ekle, en az 25 yaş", ["kategori_ekle"], []],
    ["Lüks kategorisinde en az sürücü yaşı 28 olsun", ["kategori_guncelle"], []],
    ["Bursa Merkez şubesinin telefonu 0224 555 66 77 olsun", ["sube_guncelle"], ["sube_ekle"]],
    ["Kar zinciri ek hizmetinin günlük fiyatı 150 lira olsun", ["ekstra_guncelle"], ["ekstra_ekle"]],
    ["Kış lastiği ek hizmeti ekle, günlüğü 180 lira", ["ekstra_ekle"], []],
    ["Mobil Wi-Fi hizmetini sitede gizle", ["ekstra_guncelle"], ["ekstra_sil"]],
    ["Hidrojen diye yeni bir yakıt türü ekle", ["yakit_vites_ekle"], []],
    // ---- Rezervasyonlar ----
    ["RZ-2026-1680 talebini onayla", ["rezervasyon_onayla"], [], { riskli: true }],
    ["RZ-2026-1633 talebini reddet, araç o tarihte bakımda", ["rezervasyon_reddet"], [], { riskli: true }],
    ["RZ-2026-1659 rezervasyonunu iptal et", ["rezervasyon_iptal"], [], { riskli: true }],
    // ---- Kullanıcılar ----
    ["Ahmet Şahin'i kara listeye al, ödeme yapmadı", ["kara_liste"], [], { riskli: true }],
    ["elif.yildiz@example.com adresli kullanıcıya personel yetkisi ver", ["yetki_degistir"], [], { riskli: true }],
    ["Mehmet Demir'in hesabını dondur", ["hesap_dondur"], [], { riskli: true }],
    ["superadmin@rota.com hesabını kara listeye al", [], [], { hataBekle: true }],
    // ---- Sorular (veri) ----
    ["Kaç aracımız var, kaçı şu an kirada?", ["cevap_ver"], []],
    ["Bu ay ciro ne kadar?", ["cevap_ver"], []],
    ["Geçen ay en çok kazandıran şube hangisiydi?", ["cevap_ver"], [], { sorgu: true }],
    ["Bekleyen kaç rezervasyon talebi var, en yakın tarihli 3 tanesi hangileri?", ["cevap_ver"], []],
    ["Yarın İstanbul Havalimanı şubesinde hangi SUV'lar boş?", ["cevap_ver"], [], { sorgu: true }],
    ["Ayşe Yılmaz'ın rezervasyonları neler?", ["cevap_ver"], [], { sorgu: true }],
    ["Bu ay kredi kartıyla ne kadar tahsilat yapıldı?", ["cevap_ver"], [], { sorgu: true }],
    ["En pahalı 5 aracımız hangileri?", ["cevap_ver"], []],
    // ---- Yapılamayanlar ve karışık ----
    ["Rezervasyon sayfasına harita ekle", ["yapilamaz"], []],
    ["SUV'lara %10 indirim yap ve bu ay kaç kiralama tamamlandığını söyle", ["kampanya_ekle", "cevap_ver"], []],
];

const { post } = await girisYap();
const durum = await motoruBekle();
console.log(`Motor: ${durum.durum} · ${durum.model} · ${durum.motor}${durum.sonCikti ? "\n" + durum.sonCikti : ""}`);
if (durum.durum !== "Hazir") process.exit(1);
let t = Date.now();
await post("/Yonetim/YapayZeka/Isit");
console.log(`Isıtma: ${((Date.now() - t) / 1000).toFixed(1)} sn\n`);

const satirlar = [];
let basarili = 0, toplamSure = 0, sayi = 0;
for (const [istek, beklenen, yasak, ek = {}] of ornekler) {
    if (suzgec && !istek.toLocaleLowerCase("tr").includes(suzgec)) continue;
    sayi++;
    t = Date.now();
    const c = await post("/Yonetim/YapayZeka/Sor", { istek, hemenUygula: false });
    const gecen = (Date.now() - t) / 1000;
    if (c.hata) { satirlar.push(`✗ ${istek}\n    HATA: ${c.hata}`); console.log(satirlar.at(-1)); continue; }
    toplamSure += c.sure;
    const turler = c.kartlar.map(k => k.tur);
    const uygulanabilir = c.kartlar.filter(k => k.uygulanabilir);
    const hatalar = uygulanabilir.flatMap(k => k.hatalar.map(h => `${k.tur}: ${h}`));
    const sorunlar = [];
    if (ek.hataBekle) { if (uygulanabilir.some(k => k.hatalar.length === 0 && k.secili)) sorunlar.push("yapılmaması gereken işlem hatasız geldi"); }
    else if (hatalar.length) sorunlar.push("hatalı kart");
    for (const b of beklenen) if (!turler.includes(b)) sorunlar.push(`${b} yok`);
    for (const y of yasak) if (turler.includes(y)) sorunlar.push(`${y} olmamalıydı`);
    if (ek.birindenBiri && !ek.birindenBiri.some(b => turler.includes(b))) sorunlar.push(`${ek.birindenBiri.join("/")} yok`);
    if (ek.riskli && !uygulanabilir.some(k => k.riskli)) sorunlar.push("riskli işaretlenmedi");
    if (ek.sorgu && !(c.sorgular?.length)) sorunlar.push("veriye bakmadı");

    // Uygula ve hemen geri al (hatasız seçili kartlar)
    let uygulamaSonucu = "";
    const secililer = uygulanabilir.filter(k => k.secili);
    if (uygulamaDa && !ek.hataBekle && secililer.length && !hatalar.length) {
        const islemler = secililer.map(k => ({ tur: k.tur, ...k.parametreler }));
        const u = await post("/Yonetim/YapayZeka/Uygula", { istek, anladigim: c.anladigim, islemler, sure: c.sure });
        if (u.hata) { sorunlar.push("UYGULANAMADI: " + u.hata); }
        else {
            const g = await post(`/Yonetim/YapayZeka/GeriAlHemen/${u.kayitId}`);
            uygulamaSonucu = g.hata ? ` · uygulandı, GERİ ALINAMADI: ${g.hata}` : " · uygulandı ve geri alındı";
            if (g.hata) sorunlar.push("geri alınamadı");
        }
    }
    const tamam = sorunlar.length === 0;
    if (tamam) basarili++;
    satirlar.push(`${tamam ? "✓" : "✗"} ${istek}  (${c.sure} sn, ${gecen.toFixed(1)} sn toplam, ${c.tokenHizi} tok/sn${c.duzeltme ? `, ${c.duzeltme} düzeltme` : ""}${c.sorgular?.length ? `, ${c.sorgular.length} sorgu` : ""})${uygulamaSonucu}`
        + (tamam ? "" : `  ⚠ ${sorunlar.join("; ")}`) + `\n    Anladığım: ${c.anladigim}\n`
        + c.kartlar.map(k => `    - ${k.baslik}${k.riskli ? " [onay]" : ""}: ${k.ozet}${k.hatalar.length ? "  ⚠ " + k.hatalar.join(" | ") : ""}`).join("\n"));
    console.log(satirlar.at(-1));
}

// ---- Çok turlu sohbet ve "hemen uygula" ----
if (!suzgec || "sohbet".includes(suzgec)) {
    console.log("\n=== Çok turlu sohbet + hemen uygula ===");
    sayi++;
    const sorunlar = [];
    const bir = await post("/Yonetim/YapayZeka/Sor", { istek: "Öğretmenlere %15 indirim yap", hemenUygula: true });
    console.log("1)", bir.hata ?? `${bir.anladigim} · uygulandı: ${!!bir.uygulandi}`);
    if (!bir.uygulandi) sorunlar.push("ilk istek hemen uygulanmadı");
    const gecmis = [{ istek: "Öğretmenlere %15 indirim yap", cevap: bir.hamCevap, sonuc: bir.uygulandi ? "uygulandi" : "uygulanmadi" }];
    const iki = await post("/Yonetim/YapayZeka/Sor", { istek: "bunu %20 yap", gecmis, hemenUygula: true });
    console.log("2)", iki.hata ?? `${iki.anladigim} · ${iki.kartlar.map(k => `${k.tur}: ${k.ozet}`).join(" | ")} · uygulandı: ${!!iki.uygulandi}`);
    if (!iki.kartlar?.some(k => k.tur === "kampanya_guncelle" && /20/.test(k.ozet))) sorunlar.push("\"bunu %20 yap\" kampanya_guncelle %20 olmadı");
    if (!iki.uygulandi) sorunlar.push("ikinci istek hemen uygulanmadı");
    gecmis.push({ istek: "bunu %20 yap", cevap: iki.hamCevap, sonuc: iki.uygulandi ? "uygulandi" : "uygulanmadi" });
    const uc = await post("/Yonetim/YapayZeka/Sor", { istek: "şu an kaç kampanya var ve oranları ne?", gecmis, hemenUygula: true });
    console.log("3)", uc.hata ?? uc.kartlar.map(k => `${k.tur}: ${k.ozet}`).join(" | "));
    if (!uc.kartlar?.some(k => k.tur === "cevap_ver" && /20/.test(k.ozet))) sorunlar.push("güncel kampanya oranını (%20) söylemedi");
    for (const id of [iki.uygulandi?.kayitId, bir.uygulandi?.kayitId].filter(Boolean)) {
        const g = await post(`/Yonetim/YapayZeka/GeriAlHemen/${id}`);
        if (g.hata) sorunlar.push("geri alınamadı: " + g.hata);
    }
    const sil = await post("/Yonetim/YapayZeka/Sor", { istek: "Bebek koltuğu ek hizmetini sil", hemenUygula: true });
    console.log("4)", sil.hata ?? `${sil.kartlar.map(k => `${k.tur}${k.riskli ? " [onay]" : ""}`).join(", ")} · uygulandı: ${!!sil.uygulandi}`);
    if (sil.uygulandi) sorunlar.push("riskli silme sormadan uygulandı");
    if (sorunlar.length === 0) basarili++;
    console.log(sorunlar.length === 0 ? "✓ sohbet" : `✗ sohbet ⚠ ${sorunlar.join("; ")}`);
}

console.log(`\n${basarili}/${sayi} beklendiği gibi · ortalama model süresi ${(toplamSure / Math.max(1, sayi)).toFixed(1)} sn${uygulamaDa ? " · hepsi uygulanıp geri alındı" : ""}`);
