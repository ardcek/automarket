// =====================================================================
// YAPAY ZEKÂ ASİSTANI sayfası (Areas/Yonetim/Views/YapayZeka/Index.cshtml)
// Sunucu tarafı: Areas/Yonetim/Controllers/YapayZekaController.cs
//
//  • Durum çubuğu : motor hazır mı? (açılırken 2, sonra 10 saniyede bir sorar). Hazır olunca /Isit
//                   ile kurallar motora önceden okutulur (ilk cevap hızlı gelsin).
//  • Panel modu   : SOHBET. istek (+ önceki turlar) → /Sor → cevap, sorgu sonuçları, işlem kartları.
//                   "Hatasızsa hemen uygula" açıksa ve risk yoksa sunucu hemen uygular; değilse kartlar
//                   düzenlenir / kontrol edilir / önizlenir → /Uygula. Her turda "Geri al" (/GeriAlHemen).
//                   Sohbet, sekme kapanana kadar tarayıcıda (sessionStorage) saklanır.
//  • Kod modu     : istek → /KodDosyaSec → /KodOner → /KodDene → (hata varsa düzelt, tekrar dene) → /KodUygula
// Sayfada <script> yazılamadığı (güvenlik kuralı) için bütün davranış bu dosyada.
// Ekrana yazılan her şey textContent ile yazılır (modelin cevabı HTML olarak çalıştırılmaz).
// =====================================================================
(function () {
    const $ = secici => document.querySelector(secici);
    if (!$("#yz-durum-karti")) return;

    // ---------------- Küçük yardımcılar ----------------
    /** Element oluşturur: el("div", { class: "x" }, "yazı", altEleman) */
    function el(etiket, ozellikler = {}, ...cocuklar) {
        const e = document.createElement(etiket);
        for (const [ad, deger] of Object.entries(ozellikler)) {
            if (ad === "class") e.className = deger;
            else if (ad.startsWith("on")) e.addEventListener(ad.slice(2), deger);
            else if (deger === true) e.setAttribute(ad, "");
            else if (deger !== false && deger != null) e.setAttribute(ad, deger);
        }
        for (const c of cocuklar.flat()) if (c != null && c !== false) e.append(c instanceof Node ? c : document.createTextNode(String(c)));
        return e;
    }
    const goster = (e, acik = true) => e?.classList.toggle("d-none", !acik);
    const anahtar = () => document.querySelector('input[name="__RequestVerificationToken"]').value;

    /** JSON gönderir; sunucu { hata } döndürürse hata fırlatır. */
    async function gonder(adres, govde = {}, sinyal) {
        const cevap = await fetch(adres, {
            method: "POST", signal: sinyal,
            headers: { "Content-Type": "application/json", "RequestVerificationToken": anahtar() },
            body: JSON.stringify(govde),
        });
        const json = await cevap.json().catch(() => ({ hata: `Sunucu hatası (${cevap.status})` }));
        if (!cevap.ok || json.hata) throw new Error(json.hata || `Sunucu hatası (${cevap.status})`);
        return json;
    }

    /** "Düşünüyor… 12 sn" sayacı; durdurmak için dönen fonksiyonu çağır. */
    function sayac(yer, yazi = "Düşünüyor") {
        const bas = Date.now();
        const yaz = () => { yer.textContent = `${yazi}… ${Math.round((Date.now() - bas) / 1000)} sn`; };
        yaz();
        const id = setInterval(yaz, 1000);
        return () => { clearInterval(id); yer.textContent = ""; };
    }

    function hataKutusu(mesaj) {
        return el("div", { class: "alert alert-danger small mb-0" }, el("i", { class: "bi bi-exclamation-triangle me-1" }), mesaj);
    }

    // Örnek isteklere tıklayınca yazı kutusuna kopyala
    document.querySelectorAll(".yz-ornek").forEach(b => b.addEventListener("click", () => {
        const hedef = $(b.dataset.hedef);
        hedef.value = b.textContent.trim();
        hedef.focus();
    }));

    // =====================================================================
    // DURUM ÇUBUĞU
    // =====================================================================
    const durumYazilari = { Yok: "Kurulu değil", Kapali: "Kapalı", Aciliyor: "Açılıyor", Hazir: "Hazır", Hata: "Hata" };
    let sonDurum = null, isitildi = false, isiniyor = false;

    async function durumuYenile() {
        try {
            const d = await (await fetch($("#yz-durum-karti").dataset.durumAdresi, { cache: "no-store" })).json();
            if (d.durum === "Hazir" && !isitildi) { isitildi = true; isit(); }
            if (d.durum !== "Hazir") isitildi = false;
            sonDurum = d.durum;
            isiniyor = d.isinma != null;
            $(".yz-isik").dataset.durum = d.durum;
            $(".yz-isik").title = durumYazilari[d.durum] ?? d.durum;
            // Kurallar önceden okunuyorsa söyle (işlemcide birkaç dakika sürer; o sırada gelen soru bunun bitmesini bekler)
            $("#yz-durum-yazi").textContent = d.isinma != null
                ? `Hazırlanıyor: asistanın kuralları ve sitenin durumu okunuyor (${d.isinma} sn${d.tamBaglam ? "" : "; ekran kartı olmadığı için 2-3 dakika sürebilir"}). Bitince cevaplar hızlı gelir.`
                : d.mesaj;
            $(".yz-isik").dataset.durum = d.isinma != null ? "Aciliyor" : d.durum;
            if (d.model) $("#yz-model").textContent = d.model;
            $("#yz-motor").textContent = d.motor ?? "";
            const cikti = $("#yz-son-cikti");
            cikti.textContent = d.sonCikti ?? "";
            goster(cikti, !!d.sonCikti);
        } catch { /* sunucu yeniden başlıyor olabilir */ }
        setTimeout(durumuYenile, sonDurum === "Aciliyor" || $(".yz-isik").dataset.durum === "Aciliyor" ? 2000 : 10000);
    }
    durumuYenile();

    /** Kuralları ve sitenin durumunu motora önceden okutur (arka planda; hata önemsiz). */
    function isit() { gonder("/Yonetim/YapayZeka/Isit").catch(() => { }); }

    $("#yz-baslat")?.addEventListener("click", async () => {
        await gonder("/Yonetim/YapayZeka/Baslat", { model: $("#yz-model-sec").value }).catch(h => alert(h.message));
        sonDurum = "Aciliyor"; isitildi = false;
        setTimeout(durumuYenile, 500);
    });
    $("#yz-durdur")?.addEventListener("click", async () => {
        await gonder("/Yonetim/YapayZeka/Durdur").catch(h => alert(h.message));
        durumuYenile();
    });

    // =====================================================================
    // PANEL MODU: SOHBET
    // =====================================================================
    const SAKLAMA = "yz-sohbet-v2";
    /** Sohbetin turları: { istek, cevap (sunucunun yanıtı), sonuc: "uygulandi" | "uygulanmadi" | "soru" | "geri_alindi", kayitId } */
    let turlar = [];
    try { turlar = JSON.parse(sessionStorage.getItem(SAKLAMA) || "[]"); } catch { turlar = []; }
    const sakla = () => { try { sessionStorage.setItem(SAKLAMA, JSON.stringify(turlar.slice(-20))); } catch { /* dolu */ } };

    const hemen = $("#yz-hemen");
    hemen.checked = localStorage.getItem("yz-hemen") !== "0";
    hemen.addEventListener("change", () => localStorage.setItem("yz-hemen", hemen.checked ? "1" : "0"));

    let iptalDenetcisi = null;
    const sohbet = $("#yz-sohbet");
    const enAlta = () => { sohbet.scrollTop = sohbet.scrollHeight; };

    /** Modelin "önceki konuşma" olarak göreceği turlar (son 6). */
    const gecmis = () => turlar.filter(t => t.cevap?.hamCevap).slice(-6).map(t => ({ istek: t.istek, cevap: t.cevap.hamCevap, sonuc: t.sonuc }));

    function sohbetiCiz() {
        sohbet.replaceChildren(...turlar.map((t, i) => turCiz(t, i === turlar.length - 1)));
        goster($("#yz-bos"), turlar.length === 0);
        enAlta();
    }

    $("#yz-yeni-sohbet").addEventListener("click", () => {
        turlar = []; sakla(); sohbetiCiz();
        goster($("#yz-onizleme-karti"), false);
        $("#yz-istek").focus();
    });

    async function istekGonder() {
        const istek = $("#yz-istek").value.trim();
        if (!istek) { $("#yz-istek").focus(); return; }
        // Önceki turun bekleyen kartları artık uygulanmadı sayılır (sadece son tur düzenlenebilir)
        const son = turlar.at(-1);
        if (son && son.sonuc === "bekliyor") son.sonuc = "uygulanmadi";

        const tur = { istek, cevap: null, sonuc: "bekliyor" };
        const onceki = gecmis();
        turlar.push(tur);
        $("#yz-istek").value = "";
        sohbetiCiz();
        // Asistan balonunda "düşünüyor" sayacı
        const bekleme = el("div", { class: "yz-balon yz-asistan" }, el("span", { class: "spinner-border spinner-border-sm me-2" }), el("span", { class: "yz-sayac-yazi" }));
        sohbet.lastElementChild.append(bekleme);
        enAlta();
        const dur = sayac(bekleme.querySelector(".yz-sayac-yazi"), isiniyor ? "Kurallar okunuyor (işlemcide birkaç dakika), sonra düşünecek" : sonDurum === "Hazir" ? "Düşünüyor" : "Model yükleniyor, sonra düşünecek");

        $("#yz-gonder").disabled = true; goster($("#yz-iptal"));
        iptalDenetcisi = new AbortController();
        try {
            tur.cevap = await gonder("/Yonetim/YapayZeka/Sor", { istek, gecmis: onceki, hemenUygula: hemen.checked }, iptalDenetcisi.signal);
            const uygulanabilir = tur.cevap.kartlar.some(k => k.uygulanabilir);
            if (tur.cevap.uygulandi) { tur.sonuc = "uygulandi"; tur.kayitId = tur.cevap.uygulandi.kayitId; isit(); }
            else tur.sonuc = uygulanabilir ? "bekliyor" : "soru";
        } catch (hata) {
            tur.sonuc = "hata";
            tur.hata = hata.name === "AbortError" ? "İptal edildi." : hata.message;
        } finally {
            dur(); $("#yz-gonder").disabled = false; goster($("#yz-iptal"), false);
            sakla(); sohbetiCiz();
            $("#yz-istek").focus();
        }
    }
    $("#yz-gonder").addEventListener("click", istekGonder);
    $("#yz-iptal").addEventListener("click", () => iptalDenetcisi?.abort());
    // Enter = gönder, Shift+Enter = yeni satır
    $("#yz-istek").addEventListener("keydown", e => { if (e.key === "Enter" && !e.shiftKey && !e.isComposing) { e.preventDefault(); istekGonder(); } });

    /** Bir tur: kullanıcının balonu + asistanın cevabı. */
    function turCiz(t, sonTur) {
        const kutu = el("div", { class: "d-grid gap-2" }, el("div", { class: "yz-balon yz-kullanici" }, t.istek));
        if (t.sonuc === "hata") { kutu.append(el("div", { class: "yz-balon yz-asistan" }, hataKutusu(t.hata))); return kutu; }
        if (!t.cevap) return kutu;
        const c = t.cevap;
        const balon = el("div", { class: `yz-balon yz-asistan${sonTur && t.sonuc === "bekliyor" ? "" : " yz-salt-okunur"}` });

        // Cevaplar (cevap_ver) ve "panelden yapılamıyor" kutuları
        const cevaplar = c.kartlar.filter(k => k.tur === "cevap_ver");
        const yapilamazlar = c.kartlar.filter(k => k.tur === "yapilamaz");
        const islemler = c.kartlar.filter(k => k.uygulanabilir);
        if (cevaplar.length) cevaplar.forEach(k => balon.append(el("div", { class: "yz-cevap mb-2" }, k.ozet)));
        if (!cevaplar.length || islemler.length) balon.append(el("div", { class: "small mb-2" }, el("b", {}, "Anladığım: "), c.anladigim ?? ""));

        // Veriye bakıldıysa: sonuçlar açılır kutuda
        (c.sorgular ?? []).forEach(s => balon.append(el("details", { class: "yz-sorgu mb-2" },
            el("summary", {}, el("i", { class: "bi bi-database me-1" }), "Veriye bakıldı: ", s.baslik), el("pre", {}, s.sonuc))));

        yapilamazlar.forEach(k => balon.append(el("div", { class: "alert alert-warning small mb-2" }, el("i", { class: "bi bi-code-slash me-1" }), el("b", {}, "Panelden yapılamıyor: "), k.ozet,
            // Kod modu bu kopyada açıksa istek oraya taşınır; kapalıysa (hazır derlenmiş kurulum) sekmede nasıl açılacağı yazar
            el("button", { type: "button", class: "btn btn-sm btn-sade ms-2", onclick: () => kodaGec(t.istek) }, $("#yz-kod-istek") ? "Kod modunda yap" : "Kod modu nasıl açılır?"))));

        if (islemler.length) {
            const kartYeri = el("div", { class: "d-grid gap-2 mb-2" });
            kartlariCiz(kartYeri, c.kartlar, t.secimler);
            balon.append(kartYeri);
            balon.append(sonucBolumu(t, kartYeri, sonTur));
        }
        balon.append(el("div", { class: "yz-meta mt-1" }, meta(c)));
        kutu.append(balon);
        return kutu;
    }

    function meta(c) {
        const parcalar = [`${c.sure} sn`];
        if (c.tokenHizi) parcalar.push(`${c.tokenHizi} token/sn`);
        if (c.istemToken) parcalar.push(`okunan ${c.istemToken} token${c.onbellektenToken ? ` (${c.onbellektenToken} önbellekten)` : ""}`);
        if (c.model) parcalar.push(c.model);
        if (c.duzeltme) parcalar.push(`hatalar ${c.duzeltme} kez kendiliğinden düzeltildi`);
        return parcalar.join(" · ");
    }

    /** Kartların altındaki bölüm: uygulandıysa özet + linkler + geri al; değilse Uygula / Kontrol / Önizle. */
    function sonucBolumu(t, kartYeri, sonTur) {
        const c = t.cevap;
        if (t.sonuc === "uygulandi" || t.sonuc === "geri_alindi") {
            const u = t.uygulandi ?? c.uygulandi;
            const kutu = el("div", { class: `alert ${t.sonuc === "geri_alindi" ? "alert-secondary" : "alert-success"} small mb-0` },
                el("div", { class: "fw-semibold mb-1" }, el("i", { class: `bi ${t.sonuc === "geri_alindi" ? "bi-arrow-counterclockwise" : "bi-check-circle"} me-1` }),
                    t.sonuc === "geri_alindi" ? "Uygulanmıştı, geri alındı." : "Uygulandı. Değişiklikler sitede şimdi geçerli."),
                u?.ozet ? el("div", { class: "yz-ozet mb-2" }, u.ozet) : null);
            if (t.sonuc === "uygulandi") kutu.append(el("div", { class: "d-flex flex-wrap gap-2" },
                (u?.linkler ?? []).map(l => el("a", { class: "btn btn-sm btn-sade", href: l, target: "_blank" }, el("i", { class: "bi bi-box-arrow-up-right me-1" }), l)),
                el("button", { type: "button", class: "btn btn-sm btn-sade text-danger", onclick: e => geriAl(t, e.currentTarget) }, el("i", { class: "bi bi-arrow-counterclockwise me-1" }), "Geri al")));
            return kutu;
        }
        if (!sonTur || t.sonuc !== "bekliyor") return el("div", { class: "small text-muted" }, el("i", { class: "bi bi-dash-circle me-1" }), "Uygulanmadı.");

        const riskli = c.kartlar.some(k => k.uygulanabilir && k.riskli);
        const hatali = c.kartlar.some(k => k.uygulanabilir && k.hatalar.length);
        const aciklama = c.uygulamaHatasi ? hataKutusu("Uygulanamadı: " + c.uygulamaHatasi)
            : hatali ? el("div", { class: "small text-danger mb-2" }, el("i", { class: "bi bi-exclamation-circle me-1" }), "Kırmızı kartlardaki sorunları düzelt (\"Değerleri düzenle\") ya da işaretini kaldır, sonra uygula.")
            : riskli ? el("div", { class: "small mb-2", style: "color:var(--turuncu)" }, el("i", { class: "bi bi-shield-exclamation me-1" }), "Bu işlemler geri alınabilir ama önemli olduğu için onayını bekliyorum.")
            : !hemen.checked ? el("div", { class: "small text-muted mb-2" }, "\"Hatasızsa hemen uygula\" kapalı: kontrol edip uygula.") : null;
        const uygula = el("button", { type: "button", class: "btn btn-primary btn-sm" }, el("i", { class: "bi bi-check2-circle me-1" }), "Seçilenleri uygula");
        uygula.addEventListener("click", () => uygulaTiklandi(t, kartYeri, uygula));
        const onizlemeVar = c.kartlar.some(k => k.onizlemeVar);
        return el("div", {}, aciklama,
            el("div", { class: "d-flex flex-wrap gap-2 mt-2" }, uygula,
                el("button", { type: "button", class: "btn btn-sade btn-sm", onclick: () => kontrolEt(t, kartYeri) }, el("i", { class: "bi bi-arrow-repeat me-1" }), "Düzenlediklerimi kontrol et"),
                onizlemeVar ? el("button", { type: "button", class: "btn btn-sade btn-sm", onclick: () => onizle(kartYeri) }, el("i", { class: "bi bi-eye me-1" }), "Önizle") : null,
                el("button", { type: "button", class: "btn btn-sade btn-sm text-danger", onclick: () => { t.sonuc = "uygulanmadi"; sakla(); sohbetiCiz(); } }, "Vazgeç")));
    }

    /** Her işlem için bir kart: işaret kutusu, başlık, özet, hatalar, risk rozeti ve "değerleri düzenle". */
    function kartlariCiz(yer, kartlar, oncekiSecimler) {
        yer.replaceChildren();
        const kimlik = Math.random().toString(36).slice(2, 8);
        kartlar.forEach((k, sira) => {
            if (!k.uygulanabilir) return;   // cevap / sorgu / yapılamaz balonda ayrıca gösterilir
            const hatali = k.hatalar.length > 0;
            const secili = oncekiSecimler ? (oncekiSecimler[sira] ?? k.secili) : k.secili;
            const kutuId = `yz-kart-${kimlik}-${sira}`;
            yer.append(el("div", { class: `card yz-kart ${hatali ? "border-danger" : ""}`, "data-tur": k.tur, "data-sira": sira },
                el("div", { class: "card-body py-2" },
                    el("div", { class: "d-flex gap-2 align-items-start" },
                        el("input", { class: "form-check-input mt-1", type: "checkbox", id: kutuId, checked: secili }),
                        el("label", { class: "flex-grow-1", for: kutuId },
                            el("div", { class: "fw-semibold d-flex flex-wrap align-items-center gap-2" }, el("span", {}, el("i", { class: `bi ${k.ikon} me-1 metin-ana` }), k.baslik),
                                k.riskli ? el("span", { class: "yz-riskli" }, "onay gerekiyor") : null),
                            el("div", { class: "small yz-ozet" }, k.ozet),
                            k.hatalar.map(h => el("div", { class: "small text-danger" }, el("i", { class: "bi bi-x-circle me-1" }), h))),
                        el("button", { type: "button", class: "btn btn-sm btn-sade", "data-bs-toggle": "collapse", "data-bs-target": `#${kutuId}-ayrinti` }, "Değerleri düzenle")),
                    el("div", { class: "collapse mt-2", id: `${kutuId}-ayrinti` }, parametreKutulari(k.parametreler)))));
        });
    }

    /** Parametreleri türüne göre düzenlenebilir kutulara çevirir (yazı, sayı, evet/hayır, liste). "_" ile başlayanlar iç bilgidir, gösterilmez. */
    function parametreKutulari(parametreler) {
        const satir = el("div", { class: "row g-2" });
        for (const [ad, deger] of Object.entries(parametreler)) {
            if (ad.startsWith("_")) continue;
            const etiket = el("label", { class: "form-label small mb-0 text-muted" }, ad.replaceAll("_", " "));
            let kutu;
            if (typeof deger === "boolean") {
                kutu = el("div", { class: "form-check form-switch" }, el("input", { class: "form-check-input", type: "checkbox", "data-ad": ad, "data-tur": "bool", checked: deger }));
            } else if (typeof deger === "number") {
                kutu = el("input", { class: "form-control form-control-sm", type: "number", step: "any", value: deger, "data-ad": ad, "data-tur": "sayi" });
            } else if (Array.isArray(deger)) {
                kutu = el("textarea", { class: "form-control form-control-sm", rows: Math.min(6, deger.length + 1), "data-ad": ad, "data-tur": "liste" });
                kutu.value = deger.join("\n");
            } else {
                const uzun = String(deger ?? "").length > 70 || ad === "icerik" || ad === "icerige_ekle" || ad === "cevap";
                kutu = el(uzun ? "textarea" : "input", { class: "form-control form-control-sm", rows: uzun ? 5 : null, "data-ad": ad, "data-tur": "yazi" });
                kutu.value = deger ?? "";
            }
            satir.append(el("div", { class: Array.isArray(deger) || typeof deger === "string" && String(deger).length > 70 ? "col-12" : "col-md-6" }, etiket, kutu));
        }
        return satir;
    }

    /** Kartlardaki (düzenlenmiş) değerlerden işlem listesini yeniden oluşturur. */
    function islemleriTopla(yer, sadeceSecililer) {
        const islemler = [], secimler = {};
        yer.querySelectorAll(":scope > [data-tur]").forEach(kart => {
            const kutu = kart.querySelector(":scope > .card-body > div > input[type=checkbox]");
            secimler[kart.dataset.sira] = kutu.checked;
            if (sadeceSecililer && !kutu.checked) return;
            const islem = { tur: kart.dataset.tur };
            kart.querySelectorAll("[data-ad]").forEach(g => {
                const tur = g.dataset.tur;
                islem[g.dataset.ad] = tur === "bool" ? g.checked
                    : tur === "sayi" ? (g.value === "" ? null : Number(g.value))
                    : tur === "liste" ? g.value.split("\n").map(s => s.trim()).filter(Boolean)
                    : g.value;
            });
            islemler.push(islem);
        });
        return { islemler, secimler };
    }

    async function kontrolEt(t, kartYeri) {
        const { islemler, secimler } = islemleriTopla(kartYeri, false);
        try {
            const cevap = await gonder("/Yonetim/YapayZeka/Kontrol", { islemler });
            // Sadece uygulanabilir kartlar yeniden kontrol edildi; cevap / sorgu kartları korunur
            const digerleri = t.cevap.kartlar.filter(k => !k.uygulanabilir);
            t.cevap.kartlar = [...digerleri, ...cevap.kartlar];
            t.secimler = Object.fromEntries(Object.values(secimler).map((s, i) => [digerleri.length + i, s]));
            delete t.cevap.uygulamaHatasi;
            sakla(); sohbetiCiz();
        } catch (hata) { alert(hata.message); }
    }

    async function onizle(kartYeri) {
        try {
            const cevap = await gonder("/Yonetim/YapayZeka/Onizle", { islemler: islemleriTopla(kartYeri, true).islemler });
            $("#yz-onizleme").src = cevap.adres;
            goster($("#yz-onizleme-karti"));
            $("#yz-onizleme-karti").scrollIntoView({ behavior: "smooth" });
        } catch (hata) { alert(hata.message); }
    }
    $("#yz-onizleme-kapat").addEventListener("click", () => goster($("#yz-onizleme-karti"), false));

    async function uygulaTiklandi(t, kartYeri, buton) {
        const islemler = islemleriTopla(kartYeri, true).islemler;
        if (islemler.length === 0) { alert("Uygulanacak işlem seçilmedi."); return; }
        buton.disabled = true;
        try {
            const cevap = await gonder("/Yonetim/YapayZeka/Uygula", { istek: t.istek, anladigim: t.cevap.anladigim, islemler, sure: t.cevap.sure });
            t.sonuc = "uygulandi"; t.kayitId = cevap.kayitId; t.uygulandi = cevap;
            sakla(); sohbetiCiz(); isit();
        } catch (hata) {
            alert(hata.message);
            buton.disabled = false;
        }
    }

    async function geriAl(t, buton) {
        if (!confirm("Bu değişiklik geri alınsın mı?")) return;
        buton.disabled = true;
        try {
            await gonder(`/Yonetim/YapayZeka/GeriAlHemen/${t.kayitId}`);
            t.sonuc = "geri_alindi";
            sakla(); sohbetiCiz(); isit();
        } catch (hata) { alert(hata.message); buton.disabled = false; }
    }

    function kodaGec(istek) {
        const kutu = $("#yz-kod-istek");
        if (kutu) { kutu.value = istek; setTimeout(() => kutu.focus(), 200); }
        bootstrap.Tab.getOrCreateInstance(document.querySelector('[data-bs-target="#yz-kod"]')).show();
    }

    sohbetiCiz();

    // =====================================================================
    // KOD MODU (sadece Admin ve uygulama kaynak koddan çalışıyorsa sayfada var)
    //   Adım adım: 1) Dosyaları bul → 2) Değişikliği hazırla → 3) Dene (kopyada derle) → 4) Uygula
    //   "Otomatik": 1-2-3'ü kendisi yapar; derleme hatası çıkarsa hataları modele gösterip en çok 3 kez düzeltir.
    // =====================================================================
    if (!$("#yz-kod-istek")) return;
    let kodIstek = "", kodAnladigim = "", kodSure = 0, dosyalar = [], degisiklikler = [], sonHatalar = [];

    function kodHata(yer, mesaj) { yer.replaceChildren(hataKutusu(mesaj)); goster(yer); }

    function dosyalariCiz() {
        $("#yz-kod-dosyalar").replaceChildren(...dosyalar.map(d => el("span", { class: "etiket" }, el("i", { class: "bi bi-file-earmark-code" }), d,
            el("button", { type: "button", class: "btn-close ms-1", style: "font-size:.6rem", "aria-label": "Çıkar", onclick: () => { dosyalar = dosyalar.filter(x => x !== d); dosyalariCiz(); } }))));
    }

    /** 1) Modelden değişecek dosyaları seçmesini ister. */
    async function dosyaSec() {
        kodIstek = $("#yz-kod-istek").value.trim();
        if (!kodIstek) { $("#yz-kod-istek").focus(); return false; }
        goster($("#yz-kod-oneri"), false); goster($("#yz-kod-bitti"), false);
        const dur = sayac($("#yz-kod-sayac"), "Dosyalar aranıyor");
        try {
            const cevap = await gonder("/Yonetim/YapayZeka/KodDosyaSec", { istek: kodIstek });
            dosyalar = cevap.dosyalar;
            kodSure = cevap.sure;
            $("#yz-kod-anladigim").textContent = cevap.anladigim ?? "";
            $("#yz-kod-tum-dosyalar").replaceChildren(...cevap.tumDosyalar.map(d => el("option", { value: d })));
            dosyalariCiz();
            goster($("#yz-kod-dosyalar-karti"));
            return true;
        } catch (hata) { kodHata($("#yz-kod-bitti"), hata.message); return false; }
        finally { dur(); }
    }
    $("#yz-kod-dosya-sec").addEventListener("click", async e => { e.currentTarget.disabled = true; await dosyaSec(); e.currentTarget.disabled = false; });

    $("#yz-kod-dosya-ekle-buton").addEventListener("click", () => {
        const d = $("#yz-kod-dosya-ekle").value.trim();
        if (d && !dosyalar.includes(d)) { dosyalar.push(d); dosyalariCiz(); }
        $("#yz-kod-dosya-ekle").value = "";
    });

    /** 2) Değişiklik önerisini ister. duzeltme = true ise önceki öneri ve derleme hataları da gönderilir. */
    async function oneriIste(duzeltme) {
        const dur = sayac($("#yz-kod-sayac"), duzeltme ? "Hatalar düzeltiliyor" : "Değişiklik yazılıyor");
        try {
            const govde = { istek: kodIstek, dosyalar };
            if (duzeltme) Object.assign(govde, { degisiklikler, oncekiHata: sonHatalar.join("\n") });
            const cevap = await gonder("/Yonetim/YapayZeka/KodOner", govde);
            kodAnladigim = cevap.anladigim ?? "";
            kodSure += cevap.sure;
            degisiklikler = cevap.degisiklikler;
            $("#yz-kod-oneri-anladigim").replaceChildren(el("b", {}, "Anladığım: "), kodAnladigim, el("div", { class: "text-muted" }, `${cevap.sure} sn`));
            farklariCiz();
            $("#yz-kod-deneme").replaceChildren();
            goster($("#yz-kod-uygula"), false); goster($("#yz-kod-duzelt"), false);
            goster($("#yz-kod-oneri"));
            return true;
        } catch (hata) { kodHata($("#yz-kod-bitti"), hata.message); return false; }
        finally { dur(); }
    }
    $("#yz-kod-oner").addEventListener("click", async e => { e.currentTarget.disabled = true; await oneriIste(false); e.currentTarget.disabled = false; });
    $("#yz-kod-duzelt").addEventListener("click", async e => { e.currentTarget.disabled = true; await oneriIste(true); e.currentTarget.disabled = false; });

    /** Her değişiklik: dosya adı, eski (kırmızı) ve yeni (yeşil) metin. */
    function farklariCiz() {
        $("#yz-kod-farklar").replaceChildren(...(degisiklikler.length === 0
            ? [el("div", { class: "alert alert-secondary small mb-0" }, "Model bir değişiklik önermedi. İsteği daha açık yazmayı ya da başka dosya eklemeyi dene.")]
            : degisiklikler.map(d => el("div", { class: `card ${d.hata ? "border-danger" : ""}` },
                el("div", { class: "card-header small d-flex gap-2 align-items-center" },
                    el("i", { class: "bi bi-file-earmark-code" }), el("b", {}, d.dosya), d.yeniDosya ? el("span", { class: "etiket" }, "yeni dosya") : null,
                    d.hata ? el("span", { class: "text-danger ms-auto" }, d.hata) : null),
                el("div", { class: "card-body p-0" },
                    d.yeniDosya ? null : el("pre", { class: "yz-fark yz-eski" }, d.eski),
                    el("pre", { class: "yz-fark yz-yeni" }, d.yeni))))));
    }

    /** 3) Değişiklikleri geçici kopyada derler. Başarılıysa true. */
    async function dene() {
        const dur = sayac($("#yz-kod-sayac"), "Geçici kopyada derleniyor");
        try {
            const cevap = await gonder("/Yonetim/YapayZeka/KodDene", { degisiklikler });
            degisiklikler = cevap.degisiklikler;   // "eski metin bulunamadı" gibi işaretlerle
            farklariCiz();
            sonHatalar = cevap.hatalar;
            $("#yz-kod-deneme").replaceChildren(cevap.basarili
                ? el("div", { class: "alert alert-success small mb-0" }, el("i", { class: "bi bi-check-circle me-1" }), `Derleme başarılı (${cevap.sure} sn). Gerçek dosyalar henüz değişmedi; farkı okuyup "Uygula"ya basabilirsin.`)
                : el("div", { class: "alert alert-danger small mb-0" }, el("b", {}, "Denemede hata çıktı (gerçek dosyalar değişmedi):"),
                    el("ul", { class: "mb-0 mt-1" }, cevap.hatalar.map(h => el("li", {}, h)))));
            goster($("#yz-kod-uygula"), cevap.basarili);
            goster($("#yz-kod-duzelt"), !cevap.basarili);
            return cevap.basarili;
        } catch (hata) { kodHata($("#yz-kod-deneme"), hata.message); return false; }
        finally { dur(); }
    }
    $("#yz-kod-dene").addEventListener("click", async e => { e.currentTarget.disabled = true; await dene(); e.currentTarget.disabled = false; });

    /** Otomatik: dosyaları bul → değişikliği yaz → dene; hata varsa en çok 3 kez düzelttir. Uygulamayı yine kullanıcı onaylar. */
    $("#yz-kod-otomatik")?.addEventListener("click", async e => {
        const buton = e.currentTarget;
        buton.disabled = true;
        const durum = $("#yz-kod-adim");
        const adim = yazi => { durum.textContent = yazi; };
        try {
            adim("1/3 Dosyalar aranıyor…");
            if (!await dosyaSec()) return;
            adim("2/3 Değişiklik yazılıyor…");
            if (!await oneriIste(false)) return;
            for (let deneme = 0; deneme <= 3; deneme++) {
                adim(deneme === 0 ? "3/3 Geçici kopyada derleniyor…" : `Düzeltme ${deneme}/3: derleniyor…`);
                if (await dene()) { adim("Hazır: farkı oku, uygunsa \"Uygula\"ya bas."); return; }
                if (deneme === 3) break;
                adim(`Düzeltme ${deneme + 1}/3: hatalar yapay zekâya gösteriliyor…`);
                if (!await oneriIste(true)) return;
            }
            adim("3 düzeltmeden sonra hâlâ hata var. İsteği küçültmeyi, dosya eklemeyi ya da büyük modeli seçmeyi dene.");
        } finally { buton.disabled = false; }
    });

    $("#yz-kod-uygula").addEventListener("click", async () => {
        if (!confirm("Değişiklikler gerçek kod dosyalarına yazılsın mı? (Eski halleri yedeklenir, geçmişten geri alınabilir.)")) return;
        try {
            const cevap = await gonder("/Yonetim/YapayZeka/KodUygula", { istek: kodIstek, anladigim: kodAnladigim, degisiklikler, sure: kodSure });
            goster($("#yz-kod-oneri"), false); goster($("#yz-kod-dosyalar-karti"), false);
            const bitti = $("#yz-kod-bitti");
            const geriAlButonu = el("button", { type: "button", class: "btn btn-sm btn-sade text-danger" }, el("i", { class: "bi bi-arrow-counterclockwise me-1" }), "Geri al");
            geriAlButonu.addEventListener("click", async () => {
                if (!confirm("Kod değişikliği geri alınsın mı?")) return;
                try { const g = await gonder(`/Yonetim/YapayZeka/GeriAlHemen/${cevap.kayitId}`); geriAlButonu.replaceWith(el("span", { class: "small" }, g.mesaj)); }
                catch (hata) { alert(hata.message); }
            });
            bitti.replaceChildren(
                el("div", { class: "fw-semibold mb-1" }, el("i", { class: "bi bi-check-circle me-1" }), "Dosyalar değiştirildi ve yedeklendi."),
                el("div", { class: "small yz-ozet mb-2" }, cevap.ozet),
                cevap.veritabaniYenilenecek ? el("div", { class: "small mb-2" }, el("i", { class: "bi bi-database-exclamation me-1" }), "Veritabanı yapısı değişti: uygulama açılırken veritabanı yedeklenir ve yeni alanlar / tablolar eklenir. Kayıtlı verileriniz korunur.") : null,
                el("div", { class: "d-flex gap-2" },
                    cevap.yenidenBaslatilabilir
                        ? el("button", { type: "button", class: "btn btn-sm btn-primary", onclick: yenidenBaslat }, el("i", { class: "bi bi-arrow-repeat me-1" }), "Şimdi yeniden başlat")
                        : el("span", { class: "small" }, "Değişikliğin görünmesi için uygulamayı kapatıp yeniden açın."),
                    geriAlButonu));
            goster(bitti);
        } catch (hata) { alert(hata.message); }
    });

    /** Uygulamayı yeniden başlatır ve açılana kadar bekleyip sayfayı yeniler. */
    async function yenidenBaslat() {
        try { await gonder("/Yonetim/YapayZeka/YenidenBaslat"); } catch (hata) { alert(hata.message); return; }
        const bitti = $("#yz-kod-bitti");
        bitti.replaceChildren(el("div", {}, el("span", { class: "spinner-border spinner-border-sm me-2" }), "Uygulama yeniden derlenip açılıyor (yarım dakika kadar)…"));
        await new Promise(r => setTimeout(r, 4000));
        for (let i = 0; i < 120; i++) {
            try { if ((await fetch("/health", { cache: "no-store" })).ok) { location.reload(); return; } } catch { /* henüz açılmadı */ }
            await new Promise(r => setTimeout(r, 2000));
        }
        bitti.textContent = "Uygulama açılmadı. BASLAT.bat penceresindeki hatayı okuyun; gerekirse GERI-AL.bat ile son değişikliği geri alın.";
    }
})();
