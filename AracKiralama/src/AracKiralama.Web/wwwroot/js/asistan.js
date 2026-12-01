// =====================================================================
// YARDIM PENCERESİ (Views/Shared/_Asistan.cshtml)
//   1) Hazır sorular: konu → soru → cevap → "İşinize yaradı mı?" (veriler /Sohbet/Sorular'dan bir kez gelir)
//   2) Sanal asistan: yazılan soruyu cevaplar   3) Temsilci: canlı yazışma
//   [data-asistan-ac] olan her düğme pencereyi açar (sağ alttaki düğme, telefon menüsü...).
// Sunucu: mesaj POST edilir, asistanın cevabı aynı yanıtla gelir. Temsilci devreye girince /Sohbet/Bekle ile yeni
//   mesaj beklenir (25 sn'lik uzun bekleme). Sorular gezilirken sohbet kaydı / çerezi oluşmaz.
// Güvenlik: gelen yazılar textContent ile basılır (HTML çalışmaz); düğmeler sadece site içi adrese ya da tel:'e gider.
// Engelli kişi (403 + yasak): soruları okur, yazamaz; sebebi ve süresi pencerede görünür.
// =====================================================================
(function () {
    const pencere = document.querySelector("[data-asistan]");
    if (!pencere) return;
    const $ = s => pencere.querySelector(s);
    const liste = $(".asistan-mesajlar"), oneriler = $(".asistan-oneriler"), form = $(".asistan-yaz"), kutu = $("textarea"), gonder = form.querySelector("button");
    const acButon = document.querySelector(".asistan-ac"), rozet = acButon.querySelector(".asistan-rozet");
    const baslik = $("[data-asistan-baslik]"), durumYazi = $("[data-asistan-durum]"), temsilciBtn = $("[data-asistan-temsilci]"), bitirBtn = $("[data-asistan-bitir]"), baglanti = $(".asistan-baglanti");
    const sss = $("[data-asistan-sss]"), sssAlt = $("[data-asistan-sss-alt]"), geriBtn = $("[data-asistan-geri]"), engelKutu = $("[data-asistan-engel]"), yeniKutu = $("[data-asistan-yeni]");
    const asistanAdi = pencere.dataset.ad, marka = pencere.dataset.marka, uye = !!pencere.dataset.uye;
    const sakin = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const telefon = matchMedia("(max-width: 575.98px)");
    const sakla = { al: k => { try { return sessionStorage.getItem(k); } catch { return null; } }, yaz: (k, v) => { try { v == null ? sessionStorage.removeItem(k) : sessionStorage.setItem(k, v); } catch { } } };
    const oge = (etiket, sinif, yazi) => { const e = document.createElement(etiket); if (sinif) e.className = sinif; if (yazi != null) e.textContent = yazi; return e; };
    const ikonlu = (ikon) => oge("i", "bi " + (/^bi-[a-z0-9-]+$/.test(ikon || "") ? ikon : "bi-question-circle"));

    let acik = false, basladi = false, durum = null, surum = 0, son = 0, no = null, bekliyor = false, okunmamis = 0, sonGun = "", gonderiliyor = false, oncekiOdak = null, karsilandi = false;
    let gorunum = "sss", konular = null, sonSoru = null, yasak = null, ad = null;

    // ---------------------------------------------------------------- sunucu
    async function iste(yol, govde, yontem = "POST") {
        const c = await fetch("/Sohbet/" + yol, {
            method: yontem, credentials: "same-origin",
            headers: yontem === "POST" ? { "X-Sohbet": "1", "Content-Type": "application/json" } : {},
            body: yontem === "POST" ? JSON.stringify(govde ?? {}) : undefined
        });
        if (c.status === 204) return null;
        const json = (c.headers.get("content-type") || "").includes("json") ? await c.json() : {};
        if (!c.ok) {
            if (json.yasak) engelGoster(json.hata);
            throw Object.assign(new Error(json.hata || "Şu anda bağlanılamadı."), { kod: c.status, anlasilir: !!json.hata, yasak: json.yasak });
        }
        return json;
    }

    function engelGoster(mesaj) {
        yasak = mesaj || null;
        engelKutu.hidden = !yasak;
        engelKutu.textContent = yasak || "";
        pencere.classList.toggle("engelli", !!yasak);
    }

    // ---------------------------------------------------------------- görünüm: "sss" (hazır sorular) ya da "sohbet"
    function gorunumAyarla(yeni) {
        gorunum = yeni;
        pencere.dataset.gorunum = yeni;
        ustYaz();
        if (yeni === "sohbet") { enAlta(false); if (!telefon.matches) kutu.focus({ preventScroll: true }); }
    }
    function ustYaz(v) {
        if (gorunum === "sss") {
            [baslik.textContent, durumYazi.textContent] = [marka + " Yardım", "Size yardımcı olalım"];
            temsilciBtn.hidden = bitirBtn.hidden = true;
            geriBtn.hidden = !sss.dataset.seviye || sss.dataset.seviye === "0";
            yeniKutu.hidden = true;
            return;
        }
        const yazilar = { asistan: [asistanAdi, marka + " sanal asistanı"], bekliyor: ["Temsilci bekleniyor", "Sıradasınız, yazabilirsiniz"], canli: [temsilciAdi || "Temsilci", "Canlı görüşme"], kapali: ["Görüşme sonlandı", "Yeni görüşme başlatabilirsiniz"] };
        [baslik.textContent, durumYazi.textContent] = yazilar[durum] || yazilar.asistan;
        pencere.dataset.durum = durum || "asistan";
        geriBtn.hidden = false;
        temsilciBtn.hidden = !!yasak || durum === "bekliyor" || durum === "canli" || durum === "kapali";
        bitirBtn.hidden = !(durum === "bekliyor" || durum === "canli");
        const kapali = durum === "kapali";
        form.hidden = kapali || !!yasak;
        yeniKutu.hidden = !kapali || !!yasak;
        if (!kapali) liste.querySelector(".as-puan")?.remove();
    }
    let temsilciAdi = null;

    // ================================================================ 1) HAZIR SORULAR
    async function sorulariAl() {
        if (konular) return konular;
        const c = await fetch("/Sohbet/Sorular", { credentials: "same-origin" });
        if (!c.ok) throw new Error();
        return konular = await c.json();
    }
    const sade = s => (s || "").toLocaleLowerCase("tr").replace(/ç/g, "c").replace(/ğ/g, "g").replace(/ı/g, "i").replace(/ö/g, "o").replace(/ş/g, "s").replace(/ü/g, "u");

    function ekran(seviye, ...parcalar) {
        sss.dataset.seviye = seviye;
        sss.replaceChildren(...parcalar);
        sss.scrollTop = 0;
        if (!sakin) { sss.classList.remove("gir"); void sss.offsetWidth; sss.classList.add("gir"); }
        ustYaz();
    }
    const soruDugmesi = s => {
        const b = oge("button", "as-soru"); b.type = "button";
        b.append(oge("span", "", s.soru), oge("i", "bi bi-chevron-right"));
        b.addEventListener("click", () => cevapEkrani(s));
        return b;
    };

    async function anaEkran() {
        sonSoru = null;
        const ust = oge("div", "as-karsila");
        ust.append(oge("h2", "", ad ? `Merhaba ${ad}!` : "Merhaba!"), oge("p", "", "Nasıl yardımcı olabiliriz? Bir konu seçin ya da arayın."));
        const ara = oge("input", "form-control as-ara"); ara.type = "search"; ara.placeholder = "Sorunuzu arayın: iptal, depozito…"; ara.setAttribute("aria-label", "Sorularda ara"); ara.maxLength = 80;
        const sonuc = oge("div", "as-sonuc");
        ekran(0, ust, ara, sonuc);
        const yukleniyor = oge("div", "as-yukleniyor"); yukleniyor.append(oge("span", "spinner-border spinner-border-sm")); sonuc.append(yukleniyor);
        try { await sorulariAl(); } catch {
            sonuc.replaceChildren(oge("p", "text-muted", "Sorular şu anda yüklenemedi. Aşağıdan bize yazabilirsiniz."));
            return;
        }
        const hepsi = konular.flatMap(k => k.sorular);
        const normal = () => {
            const parcalar = [];
            if (basladi && durum && durum !== "kapali") {
                const d = oge("button", "as-devam"); d.type = "button";
                const y = oge("span"); y.append(oge("b", "", durum === "asistan" ? "Süren bir yazışmanız var" : durum === "bekliyor" ? "Temsilci bekleniyor" : "Temsilciyle görüşmeniz sürüyor"), oge("small", "", "Kaldığınız yerden devam edin"));
                d.append(oge("i", "bi bi-chat-dots-fill"), y, oge("i", "bi bi-arrow-right"));
                d.addEventListener("click", () => gorunumAyarla("sohbet"));
                parcalar.push(d);
            }
            const izgara = oge("div", "as-konular");
            konular.forEach(k => {
                const b = oge("button", "as-konu"); b.type = "button";
                b.append(ikonlu(k.ikon), oge("span", "", k.grup));
                b.addEventListener("click", () => konuEkrani(k));
                izgara.append(b);
            });
            const one = hepsi.filter(s => s.one).slice(0, 5);
            parcalar.push(izgara);
            if (one.length) { const k = oge("div", "as-sorular"); one.forEach(s => k.append(soruDugmesi(s))); parcalar.push(oge("h3", "as-altbaslik", "Çok sorulanlar"), k); }
            sonuc.replaceChildren(...parcalar);
        };
        normal();
        ara.addEventListener("input", () => {
            const kelimeler = sade(ara.value).split(/\s+/).filter(k => k.length > 1);
            if (!kelimeler.length) return normal();
            const bulunan = hepsi.map(s => {
                const b = sade(s.soru), c = sade((s.es || "") + " " + s.cevap);
                return { s, p: kelimeler.reduce((t, k) => t + (b.includes(k) ? 3 : sade(s.es).includes(k) ? 2 : c.includes(k) ? 1 : 0), 0) };
            }).filter(x => x.p > 0).sort((x, y) => y.p - x.p).slice(0, 7).map(x => x.s);
            const kutuE = oge("div", "as-sorular");
            bulunan.forEach(s => kutuE.append(soruDugmesi(s)));
            const yazdir = oge("button", "as-soru as-soru-yaz"); yazdir.type = "button";
            yazdir.append(oge("span", "", `"${ara.value.trim()}" diye asistana sor`), oge("i", "bi bi-send"));
            yazdir.addEventListener("click", () => asistanaGec(ara.value));
            if (!yasak) kutuE.append(yazdir);
            sonuc.replaceChildren(oge("h3", "as-altbaslik", bulunan.length ? "Bulunan sorular" : "Hazır soru bulunamadı"), kutuE);
        });
        ara.addEventListener("keydown", o => { if (o.key === "Enter") { o.preventDefault(); (sonuc.querySelector(".as-soru"))?.click(); } });
    }

    function konuEkrani(k) {
        sonSoru = null;
        const b = oge("div", "as-karsila kisa"); b.append(ikonlu(k.ikon), oge("h2", "", k.grup));
        const s = oge("div", "as-sorular"); k.sorular.forEach(x => s.append(soruDugmesi(x)));
        ekran(1, b, s);
        sss.dataset.konu = k.grup;
    }

    function metinCiz(kap, metin) {   // "• " satırları liste, diğerleri paragraf. Hepsi textContent: HTML çalışmaz.
        let ul = null;
        (metin || "").split("\n").forEach(satir => {
            if (satir.startsWith("• ")) {
                if (!ul) { ul = oge("ul"); kap.append(ul); }
                ul.append(oge("li", "", satir.slice(2)));
            } else if (satir.trim()) { ul = null; kap.append(oge("p", "", satir)); }
        });
    }
    const guvenliAdres = a => a && (/^\/(?!\/)/.test(a) || /^tel:[\d+]+$/.test(a));

    function cevapEkrani(s) {
        sonSoru = s;
        const konu = konular.find(k => k.sorular.includes(s));
        if (konu) sss.dataset.konu = konu.grup;
        const kart = oge("article", "as-cevap");
        kart.append(oge("h2", "", s.soru));
        const g = oge("div", "as-cevap-metin"); metinCiz(g, s.cevap); kart.append(g);
        if (guvenliAdres(s.adres)) { const a = oge("a", "btn btn-primary btn-sm", s.adresYazi || "Aç"); a.href = s.adres; kart.append(a); }

        const oy = oge("div", "as-oy"); oy.append(oge("span", "", "İşinize yaradı mı?"));
        const evet = oge("button", "", "Evet"), hayir = oge("button", "", "Hayır"); evet.type = hayir.type = "button";
        evet.prepend(oge("i", "bi bi-hand-thumbs-up")); hayir.prepend(oge("i", "bi bi-hand-thumbs-down"));
        oy.append(evet, hayir);
        const sonra = oge("div", "as-sonra"); sonra.setAttribute("aria-live", "polite");
        const oyla = e => iste(`Oy?id=${s.id}&evet=${e}`).catch(() => { });
        evet.addEventListener("click", () => { oyla(true); oy.replaceChildren(oge("span", "", "Sevindik! Başka bir sorunuz var mı?")); digerleri(); });
        hayir.addEventListener("click", () => {
            oyla(false);
            oy.replaceChildren(oge("span", "", yasak ? "Anladık." : "Anladık, o zaman şöyle devam edelim:"));
            if (!yasak) {
                const k = oge("div", "as-devamlar");
                const yazB = oge("button", "btn btn-sade", " Sanal asistana sor"), insanB = oge("button", "btn btn-primary", " Temsilciye bağlan"); yazB.type = insanB.type = "button";
                yazB.prepend(oge("i", "bi bi-chat-text")); insanB.prepend(oge("i", "bi bi-headset"));
                yazB.addEventListener("click", () => asistanaGec());
                insanB.addEventListener("click", temsilciIste);
                k.append(yazB, insanB);
                sonra.replaceChildren(k);
            } else digerleri();
        });
        function digerleri() {
            const k = oge("div", "as-sorular");
            (konu?.sorular || []).filter(x => x !== s).slice(0, 4).forEach(x => k.append(soruDugmesi(x)));
            sonra.replaceChildren(oge("h3", "as-altbaslik", "Benzer sorular"), k);
        }
        ekran(2, kart, oy, sonra);
    }

    geriBtn.addEventListener("click", () => {
        if (gorunum === "sohbet") { gorunumAyarla("sss"); anaEkran(); return; }
        const konu = sss.dataset.seviye === "2" && konular?.find(k => k.grup === sss.dataset.konu);
        konu ? konuEkrani(konu) : anaEkran();
    });

    // ================================================================ 2-3) YAZIŞMA
    async function asistanaGec(ilkMesaj) {
        if (yasak) return;
        if (durum === "kapali") await yeniGorusme(false);
        gorunumAyarla("sohbet");
        if (!basladi) await karsila();
        if (ilkMesaj?.trim()) mesajGonder(ilkMesaj);
    }
    $("[data-asistan-yaz]").addEventListener("click", () => asistanaGec());
    $("[data-asistan-insan]").addEventListener("click", temsilciIste);

    async function karsila() {
        if (karsilandi || basladi) return;
        karsilandi = true;
        liste.replaceChildren(); sonGun = "";
        yaziyorGoster(true);
        try {
            const v = await iste("Durum", null, "GET");
            yaziyorGoster(false);
            if (v.basladi) { await uygula(v); if (durum === "kapali") await yeniGorusme(false); return; }
            engelGoster(v.yasak);
            balon({ kim: "asistan", metin: v.karsilama });
            if (v.adSor) kutu.placeholder = "Adınızı ya da sorunuzu yazın…";
        } catch {
            karsilandi = false;
            yaziyorGoster(false);
            balon({ kim: "sistem", metin: "Sunucuya bağlanılamadı, lütfen tekrar deneyin." });
        }
    }

    function balon(m) {
        if (m.gun && m.gun !== sonGun) {
            sonGun = m.gun;
            if (liste.childElementCount) liste.append(oge("div", "as-gun", m.gun));
        }
        const d = oge("div", "as-mesaj k-" + m.kim);
        if (m.kim === "sistem") { d.textContent = m.metin; liste.append(d); return d; }
        const govde = oge("div", "as-balon");
        metinCiz(govde, m.metin);
        if (m.kim !== "musteri") d.append(oge("span", "as-kim", m.kim === "temsilci" ? m.ad || "Temsilci" : asistanAdi));
        d.append(govde, oge("time", "", m.saat || ""));
        liste.append(d);
        return d;
    }

    function dugmeleriCiz(dizi) {
        oneriler.replaceChildren();
        (dizi || []).forEach(x => {
            if (x.adres && !guvenliAdres(x.adres)) return;
            const e = oge(x.adres ? "a" : "button", "as-cip", x.yazi);
            if (x.adres) { e.href = x.adres; if (!x.adres.startsWith("tel:")) { e.append(" "); e.append(oge("i", "bi bi-arrow-up-right")); } }
            else { e.type = "button"; e.addEventListener("click", () => x.mesaj === "Temsilciye bağlanmak istiyorum" ? temsilciIste() : mesajGonder(x.mesaj)); }
            oneriler.append(e);
        });
    }

    const enAlta = (yumusak = true) => liste.scrollTo({ top: liste.scrollHeight, behavior: yumusak && !sakin ? "smooth" : "instant" });

    function yaziyorGoster(goster) {
        let y = liste.querySelector(".as-yaziyor");
        if (!goster) { y?.remove(); return; }
        if (!y) { y = oge("div", "as-mesaj k-asistan as-yaziyor"); y.innerHTML = '<div class="as-balon" aria-label="Yazıyor"><i></i><i></i><i></i></div>'; }
        liste.append(y);
        enAlta();
    }

    const bekle = ms => new Promise(r => setTimeout(r, ms));
    let sira = Promise.resolve();   // mesajlar karışmasın: gelenler sırayla çizilir
    const uygula = (veri, gecikmeli) => sira = sira.then(() => uygulaSimdi(veri, gecikmeli)).catch(() => { });

    async function uygulaSimdi(veri, gecikmeli) {
        if (!veri) return;
        if (no !== null && veri.no !== no) { liste.querySelectorAll(".as-mesaj:not(.as-gecici), .as-gun, .as-puan").forEach(e => e.remove()); son = 0; sonGun = ""; }   // yeni görüşme
        no = veri.no;
        const ilk = !basladi;
        basladi = true;
        sakla.yaz("sohbet", "1");
        surum = veri.surum;
        durum = veri.durum;
        temsilciAdi = veri.temsilci;
        if (veri.ad) ad = veri.ad;
        engelGoster(veri.yasak);
        sakla.yaz("sohbet-durum", durum);
        ustYaz();
        const yeniler = veri.mesajlar.filter(m => m.id > son);
        if (ilk && !gecikmeli) liste.replaceChildren();
        else if (ilk) liste.querySelectorAll(".as-mesaj:not(.as-gecici)").forEach(e => e.remove());   // karşılamanın geçici hâli yerine kayıtlısı gelir
        let sonDugmeler = null;
        const karsilamaVar = ilk && gecikmeli;
        for (const [i, m] of yeniler.entries()) {
            son = Math.max(son, m.id);
            const gecici = m.kim === "musteri" ? liste.querySelector(".as-gecici") : null;
            if (gecikmeli && m.kim === "asistan" && !sakin && !(karsilamaVar && i === 0)) { yaziyorGoster(true); await bekle(Math.min(1100, 350 + m.metin.length * 4)); }
            yaziyorGoster(false);
            const b = balon(m);
            if (gecici) { liste.insertBefore(b, gecici); gecici.remove(); }
            else if (karsilamaVar && i === 0) liste.prepend(b);
            if (m.kim !== "musteri") sonDugmeler = m.dugmeler || [];
            if (m.kim !== "musteri" && !acik && !ilk) { okunmamis++; rozetCiz(); }
        }
        if (sonDugmeler) dugmeleriCiz(durum === "asistan" ? sonDugmeler : durum === "kapali" ? [] : sonDugmeler.filter(x => x.adres));
        yaziyorGoster(veri.yaziyor);
        if (veri.yaziyor) setTimeout(() => yaziyorGoster(false), 6000);
        if (yeniler.length) enAlta(!ilk);
        if (durum === "kapali" && !yasak) puanIste(veri.puan);
        if (durum === "bekliyor" || durum === "canli") dinle();
    }

    function rozetCiz() {
        rozet.hidden = okunmamis === 0;
        rozet.textContent = okunmamis > 9 ? "9+" : okunmamis;
        document.title = document.title.replace(/^\(\d+\+?\) /, "");
        if (okunmamis) document.title = `(${okunmamis}) ` + document.title;
    }

    function puanIste(verilen) {
        if (liste.querySelector(".as-puan")) return;
        const k = oge("div", "as-puan");
        if (verilen) { k.textContent = `Puanınız: ${"★".repeat(verilen)} Teşekkürler!`; liste.append(k); return; }
        k.append(oge("p", "", "Görüşmeyi nasıl buldunuz?"));
        const grup = oge("div", "as-yildizlar"); grup.setAttribute("role", "group"); grup.setAttribute("aria-label", "Puan verin");
        for (let i = 1; i <= 5; i++) {
            const b = oge("button", "", "★"); b.type = "button"; b.setAttribute("aria-label", i + " yıldız");
            b.addEventListener("click", async () => {
                try { await iste("Puan", { puan: i }); k.textContent = `Puanınız: ${"★".repeat(i)} Teşekkürler!`; } catch { k.textContent = "Puan gönderilemedi."; }
            });
            b.addEventListener("pointerenter", () => [...grup.children].forEach((x, n) => x.classList.toggle("dolu", n < i)));
            grup.append(b);
        }
        k.append(grup);
        liste.append(k);
        enAlta();
    }

    // ---------------------------------------------------------------- yeni mesaj dinleme (temsilci devredeyken)
    async function dinle() {
        if (bekliyor) return;
        bekliyor = true;
        let hata = 0, gizliBas = 0;
        while (durum === "bekliyor" || durum === "canli") {
            if (document.hidden) {   // sekme uzun süre arkada kaldıysa dinleme durur, sekmeye dönünce sürer
                gizliBas ||= Date.now();
                if (Date.now() - gizliBas > 15 * 60_000) await new Promise(r => document.addEventListener("visibilitychange", r, { once: true }));
            } else gizliBas = 0;
            try {
                const v = await iste(`Bekle?surum=${surum}&son=${son}`, null, "GET");
                hata = 0;
                baglanti.hidden = true;
                if (v) await uygula(v);
            } catch (h) {
                if (h.kod === 404) { sifirla(); break; }
                hata++;
                baglanti.hidden = hata < 2;
                await bekle(Math.min(30_000, 1500 * 2 ** Math.min(hata, 5)));
            }
        }
        bekliyor = false;
    }

    function sifirla() {
        basladi = false; karsilandi = false; durum = null; son = 0; surum = 0; sonGun = ""; no = null; temsilciAdi = null;
        sakla.yaz("sohbet", null); sakla.yaz("sohbet-durum", null);
        liste.replaceChildren(); dugmeleriCiz([]);
        ustYaz();
    }

    async function yeniGorusme(anaSayfa = true) {
        try { await iste("Yeni"); } catch { return; }
        sifirla();
        if (anaSayfa) { gorunumAyarla("sss"); anaEkran(); }
    }
    yeniKutu.querySelector("button").addEventListener("click", () => yeniGorusme());

    // ---------------------------------------------------------------- gönderme
    async function mesajGonder(metin) {
        metin = (metin || "").trim();
        if (!metin || gonderiliyor || yasak) return;
        gonderiliyor = true;
        gonder.disabled = true;
        dugmeleriCiz([]);
        const gecici = balon({ kim: "musteri", metin, saat: new Date().toLocaleTimeString("tr-TR", { hour: "2-digit", minute: "2-digit" }) });
        gecici.classList.add("as-gecici");
        enAlta();
        if (durum !== "canli" && durum !== "bekliyor") yaziyorGoster(true);
        try {
            const v = await iste(`Mesaj?son=${son}`, { metin, sayfa: location.pathname });
            yaziyorGoster(false);
            await uygula(v, true);
        } catch (h) {
            yaziyorGoster(false);
            if (h.yasak) { gecici.remove(); ustYaz(); return; }
            gecici.classList.remove("as-gecici");
            gecici.classList.add("hatali");
            const b = oge("button", "as-tekrar", (h.anlasilir ? h.message : "Gönderilemedi.") + " Tekrar dene"); b.type = "button";
            b.addEventListener("click", () => { gecici.remove(); mesajGonder(metin); });
            gecici.append(b);
            enAlta();
        } finally { gonderiliyor = false; gonder.disabled = !kutu.value.trim(); }
    }

    async function temsilciIste() {
        if (yasak) return;
        if (durum === "kapali") await yeniGorusme(false);
        gorunumAyarla("sohbet");
        if (durum === "bekliyor" || durum === "canli") return;
        dugmeleriCiz([]);
        yaziyorGoster(true);
        try { const v = await iste(`Temsilci?son=${son}`, { soru: sonSoru?.soru, sayfa: location.pathname }); yaziyorGoster(false); sonSoru = null; await uygula(v, true); }
        catch (h) { yaziyorGoster(false); if (h.yasak) { ustYaz(); return; } balon({ kim: "sistem", metin: h.anlasilir ? h.message : "Şu anda bağlanılamadı, lütfen tekrar deneyin." }); enAlta(); }
    }

    // ---------------------------------------------------------------- aç / kapat
    async function ilkAcilis() {
        if (sss.dataset.seviye === undefined) anaEkran();
        // Üyeyse adı, sohbeti varsa durumu öğrenilir; ikisi de yoksa sunucuya sorulmaz
        if ((uye || sakla.al("sohbet")) && !basladi) {
            try {
                const v = await iste("Durum", null, "GET");
                if (v.basladi) { await uygula(v); if (durum === "bekliyor" || durum === "canli") gorunumAyarla("sohbet"); }
                else { ad = v.ad; engelGoster(v.yasak); sakla.yaz("sohbet", null); }
                if (gorunum === "sss" && sss.dataset.seviye === "0") anaEkran();
            } catch { }
        } else if (durum === "bekliyor" || durum === "canli") gorunumAyarla("sohbet");
    }

    function ac() {
        if (acik) return;
        acik = true;
        oncekiOdak = document.activeElement;
        pencere.hidden = false;
        requestAnimationFrame(() => pencere.classList.add("acik"));
        document.documentElement.classList.add("asistan-acik");
        acButon.setAttribute("aria-expanded", "true");
        document.querySelector(".asistan-ipucu")?.remove();
        if (okunmamis) gorunumAyarla("sohbet");
        okunmamis = 0; rozetCiz();
        ilkAcilis();
        sss.focus({ preventScroll: true });
        boyutla();
    }
    function kapat() {
        if (!acik) return;
        acik = false;
        pencere.classList.remove("acik");
        document.documentElement.classList.remove("asistan-acik");
        acButon.setAttribute("aria-expanded", "false");
        setTimeout(() => { if (!acik) pencere.hidden = true; }, sakin ? 0 : 320);
        (oncekiOdak?.isConnected ? oncekiOdak : acButon).focus?.({ preventScroll: true });
    }
    document.addEventListener("click", o => { if (o.target.closest("[data-asistan-ac]")) acik && o.target.closest(".asistan-ac") ? kapat() : ac(); });
    $("[data-asistan-kapat]").addEventListener("click", kapat);
    pencere.addEventListener("keydown", o => {
        if (o.key === "Escape") kapat();
        if (o.key === "Tab" && telefon.matches) {   // tam ekranken odak pencerede kalsın
            const e = [...pencere.querySelectorAll("button:not([disabled]), a[href], textarea, input")].filter(x => x.offsetParent);
            if (!e.length) return;
            if (o.shiftKey && document.activeElement === e[0]) { e.at(-1).focus(); o.preventDefault(); }
            else if (!o.shiftKey && document.activeElement === e.at(-1)) { e[0].focus(); o.preventDefault(); }
        }
    });
    temsilciBtn.addEventListener("click", temsilciIste);
    bitirBtn.addEventListener("click", async () => {
        if (!confirm("Görüşmeyi bitirmek istiyor musunuz?")) return;
        try { await uygula(await iste(`Bitir?son=${son}`)); } catch { }
    });

    // ---------------------------------------------------------------- yazı kutusu
    let sonYaziyor = 0;
    const uza = () => { kutu.style.height = "auto"; kutu.style.height = Math.min(120, kutu.scrollHeight) + "px"; };
    kutu.addEventListener("input", () => {
        uza();
        gonder.disabled = !kutu.value.trim() || gonderiliyor;
        if (durum === "canli" && Date.now() - sonYaziyor > 4000) { sonYaziyor = Date.now(); iste("Yaziyor").catch(() => { }); }
    });
    kutu.addEventListener("keydown", o => { if (o.key === "Enter" && !o.shiftKey && !o.isComposing) { o.preventDefault(); form.requestSubmit(); } });
    form.addEventListener("submit", o => {
        o.preventDefault();
        const m = kutu.value;
        if (!m.trim() || gonderiliyor) return;
        kutu.value = ""; uza();
        kutu.placeholder = "Mesajınızı yazın…";
        mesajGonder(m);
        kutu.focus({ preventScroll: true });
    });

    // Telefonda klavye açılınca pencere görünen alana sığsın
    const gorunen = window.visualViewport;
    function boyutla() {
        if (!gorunen || !telefon.matches || !acik) { pencere.style.removeProperty("--gy"); pencere.style.removeProperty("--gt"); return; }
        pencere.style.setProperty("--gy", gorunen.height + "px");
        pencere.style.setProperty("--gt", gorunen.offsetTop + "px");
        if (gorunum === "sohbet") enAlta(false);
    }
    gorunen?.addEventListener("resize", boyutla);
    gorunen?.addEventListener("scroll", () => acik && telefon.matches && pencere.style.setProperty("--gt", gorunen.offsetTop + "px"));

    // Başka sayfaya geçilse de temsilcinin cevabı kaçmasın: görüşme sürüyorsa arka planda dinle
    if (["bekliyor", "canli"].includes(sakla.al("sohbet-durum"))) iste("Durum", null, "GET").then(v => v.basladi ? uygula(v) : sakla.yaz("sohbet-durum", null)).catch(() => { });

    // Küçük davet (oturumda bir kez, ana sayfa ve araç sayfalarında)
    if (!sakla.al("ipucu") && !sakla.al("sohbet") && /^\/($|Araclar)/.test(location.pathname)) setTimeout(() => {
        if (acik || document.hidden) return;
        sakla.yaz("ipucu", "1");
        const i = oge("button", "asistan-ipucu", "Aklınıza takılan bir şey mi var? Hazır cevaplara göz atın.");
        i.type = "button"; i.dataset.asistanAc = "";
        document.body.append(i);
        setTimeout(() => i.remove(), 9000);
    }, 14000);
})();
