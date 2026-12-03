// =====================================================================================================================
// SERVICE WORKER: siteyi cihaza indirir → tıklamalar beklemeden açılır, internet giderse de site gezilebilir.
//
// Nasıl çalışır?
//   1) Siteye ilk girişte açılış ekranı (js/tema.js) bu dosyayı kaydeder ve "indir" der.
//   2) Burası /onbellek-listesi'nden herkese açık sayfaların listesini alır (Controllers/OnbellekController.cs),
//      her sayfayı indirir, sayfanın içindeki fotoğrafları, stilleri, yazı tiplerini bulup onları da indirir.
//      İlerlemeyi açılış ekranına bildirir (yüzde). Bitince açılış ekranı kalkar.
//   3) Sonra:
//        • Sayfalar (/, /Araclar, /Araclar/Detay/.., /Sayfa/..): önce CİHAZDAKİ kopya gösterilir (anında), arkada sunucudan
//          tazesi alınır ve kopya güncellenir. Kopya yoksa sunucudan gelir. İnternet yoksa ve kopya da yoksa "bağlantı yok" sayfası.
//        • Dosyalar (/css, /js, /lib, /img, /gorsel): cihazda varsa oradan, yoksa sunucudan alınıp saklanır.
//          css/js adresleri sürüm damgalı (?v=...) olduğu için yeni sürüm yayınlanınca kendiliğinden yenisi iner.
//        • Giriş, kayıt, profil, rezervasyon, yönetim paneli, sohbet, api: ASLA saklanmaz, hep sunucudan gelir.
//   4) Form gönderilince (giriş, çıkış, rezervasyon...) saklanan sayfalar silinir: ekranda eski oturum bilgisi kalmaz.
//      Silinen sayfalar sonraki sayfa açılışında arkada yeniden indirilir.
// Bu dosya değişince tarayıcılar kendiliğinden yenisine geçer. Önbelleği tamamen sıfırlamak için SURUM'u artırın.
// =====================================================================================================================
const SURUM = 1;
const SAYFALAR = "rota-sayfalar-" + SURUM, DOSYALAR = "rota-dosyalar-" + SURUM, BILGI = "rota-bilgi";
const SAYFA_YOLU = /^\/($|araclar\/?$|araclar\/(index|detay\/\d+)$|sayfa\/[a-z0-9-]+$)/i;   // saklanabilecek (herkese açık) sayfalar
const DOSYA_YOLU = /^\/(css|js|lib|img|gorsel)\//i;
const EN_FAZLA_SAYFA = 160;                // sayfalardaki filtre bağlantılarıyla birlikte üst sınır
const YENIDEN_TARA = 6 * 60 * 60 * 1000;   // 6 saatte bir arkada tazele (ziyaret edilen sayfalar zaten her açılışta tazelenir)

let sonOzelGezinti = 0;            // son form gönderimi / özel sayfa: hemen ardından gelen sayfa sunucudan TAZE alınır
let temizlik = Promise.resolve();  // form gönderilince sayfa kopyalarının silinmesi (bitmeden kopya gösterilmez)
let tarama = null;                 // süren indirme (aynı anda bir tane)

self.addEventListener("install", () => self.skipWaiting());
self.addEventListener("activate", olay => olay.waitUntil((async () => {
    for (const ad of await caches.keys())
        if (ad.startsWith("rota-") && ![SAYFALAR, DOSYALAR, BILGI].includes(ad)) await caches.delete(ad);
    await self.clients.claim();
})()));

// ---------------------------------------------------------------- istekler
self.addEventListener("fetch", olay => {
    const istek = olay.request, url = new URL(istek.url);
    if (url.origin !== location.origin) return;

    if (istek.mode === "navigate") {
        if (istek.method !== "GET") {   // form gönderildi: oturum / veri değişmiş olabilir
            sonOzelGezinti = Date.now();
            temizlik = caches.delete(SAYFALAR).catch(() => { });
            return;                     // isteğe dokunulmaz, tarayıcı normal gönderir
        }
        if (SAYFA_YOLU.test(url.pathname)) { olay.respondWith(sayfaGetir(istek, url, olay)); return; }
        // Giriş, profil, panel...: saklanmaz. Hemen sonra açılan sayfa (yönlendirme, bildirim) taze gelsin.
        sonOzelGezinti = Date.now();
        if (/^\/(yonetim|api|swagger|openapi)(\/|$)/i.test(url.pathname)) return;   // panele hiç karışılmaz
        olay.respondWith(fetch(istek).catch(() => cevrimdisiSayfa()));   // internet yoksa anlaşılır bir sayfa
        return;
    }
    if (istek.method === "GET" && DOSYA_YOLU.test(url.pathname)) olay.respondWith(dosyaGetir(istek));
});

async function sayfaGetir(istek, url, olay) {
    await temizlik;
    const taze = Date.now() - sonOzelGezinti < 10000;
    if (taze) sonOzelGezinti = 0;
    const anahtar = url.origin + url.pathname + url.search;
    const kutu = await caches.open(SAYFALAR);
    const sunucudan = fetch(istek).then(async cevap => {
        if (saklanir(cevap)) await kutu.put(anahtar, cevap.clone());
        return cevap;
    });
    const kopya = taze ? null : await kutu.match(anahtar);
    if (kopya) {
        olay.waitUntil(sunucudan.catch(() => { }));   // arkada tazele
        return kopya;
    }
    try { return await sunucudan; }
    catch { return (await kutu.match(anahtar)) ?? cevrimdisiSayfa(); }
}

async function dosyaGetir(istek) {
    const kutu = await caches.open(DOSYALAR);
    const kopya = await kutu.match(istek);
    if (kopya) return kopya;
    const cevap = await fetch(istek);
    if (cevap.ok && cevap.type === "basic" && cevap.status === 200) kutu.put(istek, cevap.clone()).catch(() => { });
    return cevap;
}

// Sunucu "saklama" dediyse (Cache-Control: no-store; örn. ekranda bildirim varsa) ya da yönlendirme / hata ise saklanmaz
function saklanir(cevap) {
    return cevap.ok && cevap.status === 200 && cevap.type === "basic" && !cevap.redirected
        && (cevap.headers.get("content-type") ?? "").includes("text/html")
        && !/no-store/i.test(cevap.headers.get("cache-control") ?? "");
}

function cevrimdisiSayfa() {
    const html = `<!DOCTYPE html><html lang="tr"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>İnternet bağlantısı yok</title><style>body{margin:0;min-height:100vh;display:grid;place-items:center;font-family:Inter,system-ui,sans-serif;background:#0f172a;color:#fff;text-align:center;padding:24px}
.k{max-width:420px}.i{font-size:48px}h1{font-size:1.4rem;margin:.5rem 0}p{color:#cbd5e1;line-height:1.5}a{display:inline-block;margin-top:1rem;padding:.7rem 1.3rem;border-radius:12px;background:#2563eb;color:#fff;text-decoration:none;font-weight:600}</style></head>
<body><div class="k"><div class="i">📡</div><h1>İnternet bağlantısı yok</h1><p>Bu sayfa (giriş, rezervasyon, hesap işlemleri gibi) için internet gerekiyor.
Araçları ve diğer sayfaları internetsiz de gezebilirsiniz.</p><a href="/">Ana sayfaya dön</a></div></body></html>`;
    return new Response(html, { status: 503, headers: { "Content-Type": "text/html; charset=utf-8", "Cache-Control": "no-store" } });
}

// ---------------------------------------------------------------- sayfadan gelen mesajlar
//   { tur: "indir" }  → açılış ekranı: her şeyi indir, ilerlemeyi bildir
//   { tur: "tazele" } → her sayfa açılışında: kopyalar boşsa ya da eskidiyse arkada yeniden indir
self.addEventListener("message", olay => {
    const tur = olay.data?.tur;
    if (tur === "indir") olay.waitUntil(tara({ ilerleme: true, hafif: !!olay.data.hafif }));
    else if (tur === "tazele") olay.waitUntil((async () => {
        await temizlik;
        const bos = (await (await caches.open(SAYFALAR)).keys()).length < 2;
        const son = Number(await (await (await caches.open(BILGI)).match("/__son-tarama"))?.text() ?? 0);
        if (bos || Date.now() - son > YENIDEN_TARA) await tara({ ilerleme: false, hafif: !!olay.data.hafif });
    })());
});

async function bildir(mesaj) {
    for (const pencere of await self.clients.matchAll({ type: "window", includeUncontrolled: true })) pencere.postMessage(mesaj);
}

// ---------------------------------------------------------------- her şeyi indir
function tara(secenek) {
    if (!tarama) tarama = taramaYap(secenek).catch(() => { }).finally(() => { tarama = null; });
    else if (secenek.ilerleme) bildir({ tur: "indirme-suruyor" });
    return tarama;
}

async function taramaYap({ ilerleme, hafif }) {
    await temizlik;
    const sayfaKutusu = await caches.open(SAYFALAR), dosyaKutusu = await caches.open(DOSYALAR);
    const liste = await (await fetch("/onbellek-listesi", { cache: "no-store", credentials: "same-origin" })).json();

    const sayfalar = new Set(), dosyalar = new Set(), kuyruk = [], dosyaKuyrugu = [];
    let bitenSayfa = 0, bitenDosya = 0, gosterilen = 0, sonBildirim = 0, tamam = true;
    const sayfaEkle = yol => { if (sayfalar.size < EN_FAZLA_SAYFA && !sayfalar.has(yol)) { sayfalar.add(yol); kuyruk.push(yol); } };
    const dosyaEkle = adres => { if (!dosyalar.has(adres)) { dosyalar.add(adres); dosyaKuyrugu.push(adres); } };
    liste.sayfalar.forEach(sayfaEkle);

    const ilerlet = (zorla) => {
        if (!ilerleme) return;
        // Sayfalar işin %30'u, dosyalar %70'i. Yüzde hiç geri gitmez (yeni dosyalar bulundukça toplam büyür).
        const oran = .3 * bitenSayfa / Math.max(1, sayfalar.size) + .7 * bitenDosya / Math.max(1, dosyalar.size);
        gosterilen = Math.max(gosterilen, Math.min(.99, oran));
        const simdi = Date.now();
        if (zorla || simdi - sonBildirim > 120) { sonBildirim = simdi; bildir({ tur: "ilerleme", oran: gosterilen }); }
    };

    // Bir sayfanın içindeki dosyaları ve site içi bağlantıları bul
    const sayfayiOku = (html, temel) => {
        for (const [, , adres] of html.matchAll(/\b(src|href|data-src|poster)="([^"]+)"/gi)) adresIsle(adres, temel);
        for (const [, , deger] of html.matchAll(/\b(srcset|data-srcset)="([^"]+)"/gi))
            deger.split(",").map(p => p.trim().split(/\s+/)).forEach(([adres, genislik]) => {
                if (hafif && parseInt(genislik) > 900) return;   // tasarruf modunda büyük fotoğraflar inmez (küçükleri yeter)
                adresIsle(adres, temel);
            });
        for (const [, adres] of html.matchAll(/url\(\s*['"]?([^'")]+)['"]?\s*\)/gi)) adresIsle(adres, temel);
    };
    const adresIsle = (adres, temel) => {
        if (!adres || adres.startsWith("data:") || adres.startsWith("#") || adres.startsWith("mailto:") || adres.startsWith("tel:")) return;
        let u; try { u = new URL(adres.replaceAll("&amp;", "&"), temel); } catch { return; }
        if (u.origin !== location.origin) return;
        if (DOSYA_YOLU.test(u.pathname)) dosyaEkle(u.pathname + u.search);
        else if (SAYFA_YOLU.test(u.pathname) && takipEdilir(u)) sayfaEkle(u.pathname + u.search);
    };
    // Sayfalardaki bağlantılardan sadece tıklanan tek filtreli araç listeleri (marka, kategori, şube; sayfa numarasıyla)
    // eklenir; filtre kombinasyonları (marka × şube × sıralama...) binlerce olabilir, onlar tıklanınca sunucudan gelir.
    const takipEdilir = u => {
        if (!u.search) return true;
        if (!/^\/araclar$/i.test(u.pathname)) return false;
        return [...u.searchParams.keys()].filter(k => !/^(sayfa|siralama)$/i.test(k)).length <= 1;
    };

    const sayfaIndir = async yol => {
        try {
            const cevap = await fetch(yol, { credentials: "same-origin", headers: { "X-Onbellek": "1" } });
            if (saklanir(cevap)) {
                await sayfaKutusu.put(location.origin + yol, cevap.clone());
                sayfayiOku(await cevap.text(), location.origin + yol);
            } else if (cevap.status === 429) tamam = false;
        } catch { tamam = false; }
        bitenSayfa++; ilerlet();
    };
    const dosyaIndir = async adres => {
        try {
            if (!(await dosyaKutusu.match(adres))) {
                const cevap = await fetch(adres, { credentials: "same-origin" });
                if (cevap.ok && cevap.status === 200) {
                    // Stil dosyalarının içindeki yazı tipleri / arka plan görselleri de insin
                    if ((cevap.headers.get("content-type") ?? "").includes("text/css")) sayfayiOku(await cevap.clone().text(), location.origin + adres);
                    await dosyaKutusu.put(adres, cevap);
                } else tamam = false;
            }
        } catch { tamam = false; }
        bitenDosya++; ilerlet();
    };

    // Aynı anda 6 sayfa + 6 dosya (sunucu sayfaları bellekten verir: Yardimcilar/VitrinOnbellegi.cs). İndirilen sayfa yeni sayfa / dosya bulabilir:
    // işçi, kuyruk boşsa ve hâlâ inen bir sayfa varsa biraz bekleyip tekrar bakar.
    let inenSayfa = 0, sayfaIsiBitti = false;
    const calis = async (kuyrugu, isi, adet, bekleMi) => {
        const isci = async () => {
            for (; ;) {
                const sonraki = kuyrugu.shift();
                if (sonraki !== undefined) { await isi(sonraki); continue; }
                if (!bekleMi()) return;
                await new Promise(r => setTimeout(r, 40));
            }
        };
        await Promise.all(Array.from({ length: adet }, isci));
    };
    const sayfaIsi = async yol => { inenSayfa++; try { await sayfaIndir(yol); } finally { inenSayfa--; } };
    await Promise.all([
        calis(kuyruk, sayfaIsi, 6, () => inenSayfa > 0).then(() => { sayfaIsiBitti = true; }),
        calis(dosyaKuyrugu, dosyaIndir, 6, () => !sayfaIsiBitti),
    ]);

    // Eski sürüm dosyaları (artık hiçbir sayfanın kullanmadığı css/js kopyaları) silinir: önbellek şişmez
    if (tamam && !hafif)
        for (const k of await dosyaKutusu.keys()) { const u = new URL(k.url); if (!dosyalar.has(u.pathname + u.search)) await dosyaKutusu.delete(k); }

    await (await caches.open(BILGI)).put("/__son-tarama", new Response(String(Date.now())));
    if (ilerleme) { gosterilen = 1; bildir({ tur: "bitti", sayfa: sayfalar.size, dosya: dosyalar.size }); }
}
