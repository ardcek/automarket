// =====================================================================
// SİTE ASİSTANI / CANLI DESTEK penceresi (Views/Shared/_Asistan.cshtml)
//   [data-asistan-ac] olan her düğme pencereyi açar (sağ alttaki düğme, telefon menüsü...).
// Nasıl çalışır: mesaj POST edilir, asistanın cevabı aynı yanıtla gelir. Temsilci devreye girince /Sohbet/Bekle
//   ile yeni mesaj beklenir (25 sn'lik uzun bekleme: boşuna istek atılmaz). Sohbet başlamadan sunucuya istek gitmez.
// Güvenlik: gelen yazılar textContent ile basılır (HTML çalışmaz); düğmeler sadece site içi adrese ya da tel:'e gider.
// =====================================================================
(function () {
    const pencere = document.querySelector("[data-asistan]");
    if (!pencere) return;
    const $ = s => pencere.querySelector(s);
    const liste = $(".asistan-mesajlar"), oneriler = $(".asistan-oneriler"), form = $(".asistan-yaz"), kutu = $("textarea"), gonder = form.querySelector("button");
    const acButon = document.querySelector(".asistan-ac"), rozet = acButon.querySelector(".asistan-rozet");
    const baslik = $("[data-asistan-baslik]"), durumYazi = $("[data-asistan-durum]"), temsilciBtn = $("[data-asistan-temsilci]"), bitirBtn = $("[data-asistan-bitir]"), baglanti = $(".asistan-baglanti");
    const asistanAdi = pencere.dataset.ad, marka = pencere.dataset.marka;
    const sakin = matchMedia("(prefers-reduced-motion: reduce)").matches;
    const telefon = matchMedia("(max-width: 575.98px)");
    const sakla = { al: k => { try { return sessionStorage.getItem(k); } catch { return null; } }, yaz: (k, v) => { try { v == null ? sessionStorage.removeItem(k) : sessionStorage.setItem(k, v); } catch { } } };

    let acik = false, yuklendi = false, basladi = false, durum = null, surum = 0, son = 0, bekliyor = false, okunmamis = 0, sonGun = "", gonderiliyor = false, oncekiOdak = null;

    // ---------------------------------------------------------------- sunucu
    async function iste(yol, govde, yontem = "POST") {
        const c = await fetch("/Sohbet/" + yol, {
            method: yontem, credentials: "same-origin",
            headers: yontem === "POST" ? { "X-Sohbet": "1", "Content-Type": "application/json" } : {},
            body: govde ? JSON.stringify(govde) : undefined
        });
        if (c.status === 204) return null;
        const json = (c.headers.get("content-type") || "").includes("json") ? await c.json() : {};
        if (!c.ok) throw Object.assign(new Error(json.hata || "Şu anda bağlanılamadı."), { kod: c.status, anlasilir: !!json.hata });
        return json;
    }

    // ---------------------------------------------------------------- çizim
    function balon(m) {
        if (m.gun && m.gun !== sonGun) {
            sonGun = m.gun;
            if (liste.childElementCount) { const g = document.createElement("div"); g.className = "as-gun"; g.textContent = m.gun; liste.append(g); }
        }
        const d = document.createElement("div");
        d.className = "as-mesaj k-" + m.kim;
        if (m.kim === "sistem") { d.textContent = m.metin; liste.append(d); return d; }
        const govde = document.createElement("div");
        govde.className = "as-balon";
        // "• " satırları liste, diğerleri paragraf. Hepsi textContent: HTML çalışmaz.
        let ul = null;
        (m.metin || "").split("\n").forEach(satir => {
            if (satir.startsWith("• ")) {
                if (!ul) { ul = document.createElement("ul"); govde.append(ul); }
                const li = document.createElement("li"); li.textContent = satir.slice(2); ul.append(li);
            } else if (satir.trim()) { ul = null; const p = document.createElement("p"); p.textContent = satir; govde.append(p); }
        });
        if (m.kim !== "musteri") {
            const ad = document.createElement("span"); ad.className = "as-kim"; ad.textContent = m.kim === "temsilci" ? m.ad || "Temsilci" : asistanAdi; d.append(ad);
        }
        d.append(govde);
        const saat = document.createElement("time"); saat.textContent = m.saat || ""; d.append(saat);
        liste.append(d);
        return d;
    }

    function dugmeleriCiz(dizi) {
        oneriler.replaceChildren();
        (dizi || []).forEach(x => {
            const yerel = x.adres && (/^\/(?!\/)/.test(x.adres) || x.adres.startsWith("tel:"));
            if (x.adres && !yerel) return;
            const e = document.createElement(x.adres ? "a" : "button");
            e.className = "as-cip";
            e.textContent = x.yazi;
            if (x.adres) { e.href = x.adres; if (!x.adres.startsWith("tel:")) e.insertAdjacentHTML("beforeend", ' <i class="bi bi-arrow-up-right" aria-hidden="true"></i>'); }
            else { e.type = "button"; e.addEventListener("click", () => x.mesaj === "Temsilciye bağlanmak istiyorum" ? temsilciIste() : mesajGonder(x.mesaj)); }
            oneriler.append(e);
        });
    }

    const enAlta = (yumusak = true) => liste.scrollTo({ top: liste.scrollHeight, behavior: yumusak && !sakin ? "smooth" : "instant" });

    function yaziyorGoster(goster) {
        let y = liste.querySelector(".as-yaziyor");
        if (!goster) { y?.remove(); return; }
        if (!y) { y = document.createElement("div"); y.className = "as-mesaj k-asistan as-yaziyor"; y.innerHTML = '<div class="as-balon" aria-label="Yazıyor"><i></i><i></i><i></i></div>'; }
        liste.append(y);
        enAlta();
    }

    const bekle = ms => new Promise(r => setTimeout(r, ms));
    let sira = Promise.resolve();   // mesajlar karışmasın: gelenler sırayla çizilir
    const uygula = (veri, gecikmeli) => sira = sira.then(() => uygulaSimdi(veri, gecikmeli)).catch(() => { });

    async function uygulaSimdi(veri, gecikmeli) {
        if (!veri) return;
        basladi = true;
        sakla.yaz("sohbet", "1");
        surum = veri.surum;
        durum = veri.durum;
        sakla.yaz("sohbet-durum", durum);
        durumuYaz(veri);
        const yeniler = veri.mesajlar.filter(m => m.id > son);
        let sonDugmeler = null;
        for (const m of yeniler) {
            son = Math.max(son, m.id);
            liste.querySelector(".as-gecici")?.remove();   // kendi mesajımızın geçici hâli yerine gerçeği gelir
            if (gecikmeli && m.kim === "asistan" && !sakin) { yaziyorGoster(true); await bekle(Math.min(1100, 350 + m.metin.length * 4)); }
            yaziyorGoster(false);
            balon(m);
            if (m.kim !== "musteri") sonDugmeler = m.dugmeler || [];
            if (m.kim !== "musteri" && m.kim !== "sistem" && !acik && yuklendi) { okunmamis++; rozetCiz(); }
        }
        if (sonDugmeler) dugmeleriCiz(durum === "asistan" ? sonDugmeler : sonDugmeler.filter(x => x.adres));
        yaziyorGoster(veri.yaziyor);
        if (veri.yaziyor) setTimeout(() => yaziyorGoster(false), 6000);
        if (yeniler.length) enAlta(yuklendi);
        if (durum === "kapali") puanIste(veri.puan);
        if (durum === "bekliyor" || durum === "canli") dinle();
    }

    function durumuYaz(v) {
        const yazilar = { asistan: [asistanAdi, marka + " sanal asistanı"], bekliyor: ["Temsilci bekleniyor", "Sıradasınız, yazmaya devam edebilirsiniz"], canli: [v.temsilci || "Temsilci", "Canlı görüşme"], kapali: [asistanAdi, "Görüşme tamamlandı"] };
        [baslik.textContent, durumYazi.textContent] = yazilar[durum] || yazilar.asistan;
        pencere.dataset.durum = durum;
        temsilciBtn.hidden = durum === "bekliyor" || durum === "canli";
        bitirBtn.hidden = !(durum === "bekliyor" || durum === "canli");
        if (durum !== "kapali") liste.querySelector(".as-puan")?.remove();
    }

    function rozetCiz() {
        rozet.hidden = okunmamis === 0;
        rozet.textContent = okunmamis > 9 ? "9+" : okunmamis;
        document.title = document.title.replace(/^\(\d+\+?\) /, "");
        if (okunmamis) document.title = `(${okunmamis}) ` + document.title;
    }

    function puanIste(verilen) {
        if (liste.querySelector(".as-puan")) return;
        const k = document.createElement("div");
        k.className = "as-puan";
        if (verilen) { k.textContent = `Puanınız: ${"★".repeat(verilen)} Teşekkürler!`; liste.append(k); return; }
        const p = document.createElement("p"); p.textContent = "Görüşmeyi nasıl buldunuz?"; k.append(p);
        const grup = document.createElement("div"); grup.className = "as-yildizlar"; grup.setAttribute("role", "group"); grup.setAttribute("aria-label", "Puan verin");
        for (let i = 1; i <= 5; i++) {
            const b = document.createElement("button"); b.type = "button"; b.textContent = "★"; b.setAttribute("aria-label", i + " yıldız");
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
            // Sekme uzun süre arkada kaldıysa dinleme durur, sekmeye dönünce sürer
            if (document.hidden) {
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
        basladi = false; durum = null; son = 0; surum = 0; sonGun = "";
        sakla.yaz("sohbet", null); sakla.yaz("sohbet-durum", null);
        liste.replaceChildren();
        yuklendi = false;
        if (acik) yukle();
    }

    // ---------------------------------------------------------------- gönderme
    async function mesajGonder(metin) {
        metin = (metin || "").trim();
        if (!metin || gonderiliyor) return;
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
            gecici.classList.remove("as-gecici");
            gecici.classList.add("hatali");
            const b = document.createElement("button");
            b.type = "button"; b.className = "as-tekrar";
            b.textContent = (h.anlasilir ? h.message : "Gönderilemedi.") + " Tekrar dene";
            b.addEventListener("click", () => { gecici.remove(); mesajGonder(metin); });
            gecici.append(b);
            enAlta();
        } finally { gonderiliyor = false; gonder.disabled = !kutu.value.trim(); }
    }

    async function temsilciIste() {
        try { yaziyorGoster(true); const v = await iste(`Temsilci?son=${son}`); yaziyorGoster(false); await uygula(v, true); }
        catch (h) { yaziyorGoster(false); balon({ kim: "sistem", metin: h.anlasilir ? h.message : "Şu anda bağlanılamadı, lütfen tekrar deneyin." }); enAlta(); }
    }

    // ---------------------------------------------------------------- aç / kapat
    async function yukle() {
        if (yuklendi) return;
        yuklendi = true;
        liste.replaceChildren();
        yaziyorGoster(true);
        try {
            const v = await iste("Durum", null, "GET");
            yaziyorGoster(false);
            if (v.basladi) { yuklendi = false; await uygula(v); yuklendi = true; enAlta(false); }
            else {
                balon({ kim: "asistan", metin: v.karsilama });
                dugmeleriCiz(v.dugmeler);
                if (v.adSor) kutu.placeholder = "Adınızı ya da sorunuzu yazın…";
            }
        } catch {
            yaziyorGoster(false);
            yuklendi = false;
            balon({ kim: "sistem", metin: "Sunucuya bağlanılamadı." });
            dugmeleriCiz([{ yazi: "Tekrar dene", mesaj: "" }]);
            oneriler.firstChild?.addEventListener("click", yukle);
        }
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
        okunmamis = 0; rozetCiz();
        yukle().then(() => enAlta(false));
        if (!telefon.matches) kutu.focus({ preventScroll: true });   // telefonda klavye hemen açılmasın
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
            const e = [...pencere.querySelectorAll("button:not([disabled]):not([hidden]), a[href], textarea")].filter(x => x.offsetParent);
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
        enAlta(false);
    }
    gorunen?.addEventListener("resize", boyutla);
    gorunen?.addEventListener("scroll", () => acik && telefon.matches && pencere.style.setProperty("--gt", gorunen.offsetTop + "px"));

    // Başka sayfaya geçilse de temsilcinin cevabı kaçmasın: görüşme sürüyorsa arka planda dinle
    if (["bekliyor", "canli"].includes(sakla.al("sohbet-durum"))) iste("Durum", null, "GET").then(v => {
        if (!v.basladi) return sakla.yaz("sohbet-durum", null);
        uygula(v).then(() => { yuklendi = true; });
    }).catch(() => { });

    // Küçük davet (oturumda bir kez, ana sayfa ve araç sayfalarında)
    if (!sakla.al("ipucu") && !sakla.al("sohbet") && /^\/($|Araclar)/.test(location.pathname)) setTimeout(() => {
        if (acik || document.hidden) return;
        sakla.yaz("ipucu", "1");
        const i = document.createElement("button");
        i.type = "button"; i.className = "asistan-ipucu"; i.dataset.asistanAc = "";
        i.textContent = "Aklınıza takılan bir şey mi var? Sorun, hemen cevaplayayım.";
        document.body.append(i);
        setTimeout(() => i.remove(), 9000);
    }, 14000);
})();
