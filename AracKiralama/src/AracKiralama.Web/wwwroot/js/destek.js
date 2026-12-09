// =====================================================================
// CANLI DESTEK EKRANI (Areas/Yonetim/Views/Destek/Index.cshtml): gelen kutusu + yazışma + hazır yanıtlar
// Gelen yazılar textContent ile basılır (müşteri HTML yazsa da çalışmaz).
// =====================================================================
(function () {
    const kok = document.querySelector("[data-destek]");
    if (!kok) return;
    const $ = s => kok.querySelector(s);
    const belirtec = kok.querySelector("input[name=__RequestVerificationToken]").value;
    const yerTutucu = JSON.parse($("#destek-veri").textContent);
    const listeKutu = $("[data-liste]"), mesajlar = $("[data-mesajlar]"), kutu = $("[data-metin]"), not = $("[data-not]"), ustBilgi = $("[data-ust]"), bilgi = $("[data-bilgi]"), form = $("[data-form]"), uyari = $("[data-uyari]");
    let durumFiltre = "acik", acik = null, son = 0, surum = 0, isim = "", dinleyici = null, sonGun = "", sonYaziyor = 0, sonVeri = null;

    async function iste(yol, { yontem = "GET", govde, iptal } = {}) {
        const c = await fetch("/Yonetim/Destek/" + yol, {
            method: yontem, credentials: "same-origin", signal: iptal, redirect: "error",
            headers: yontem === "POST" ? { RequestVerificationToken: belirtec, "Content-Type": "application/json" } : {}, body: govde ? JSON.stringify(govde) : undefined
        });
        if (c.status === 204) return null;
        const j = (c.headers.get("content-type") || "").includes("json") ? await c.json() : {};
        if (!c.ok) throw Object.assign(new Error(j.hata || "İşlem yapılamadı."), { kod: c.status });
        return j;
    }
    const oge = (etiket, sinif, yazi) => { const e = document.createElement(etiket); if (sinif) e.className = sinif; if (yazi != null) e.textContent = yazi; return e; };
    const uyar = m => { uyari.textContent = m; uyari.hidden = !m; if (m) setTimeout(() => uyari.hidden = true, 6000); };
    const durumAdi = { bekliyor: "Bekliyor", canli: "Görüşülüyor", asistan: "Asistanla", kapali: "Kapandı" };
    // Bekleme süresi (dakika) okunur yazılsın: 45 dk · 3 sa · 6 gün
    const sureYazisi = dk => dk < 60 ? `${dk} dk` : dk < 1440 ? `${Math.floor(dk / 60)} sa` : `${Math.floor(dk / 1440)} gün`;

    // ---------------------------------------------------------------- gelen kutusu
    async function engellileriCiz() {
        try {
            const v = await iste("Yasaklar");
            listeKutu.replaceChildren(...v.map(y => {
                const s = oge("div", "destek-satir engel-satir" + (y.gecerli ? " bekliyor" : ""));
                s.append(oge("span", "avatar", y.ad[0]?.toLocaleUpperCase("tr")));
                const o = oge("span", "orta");
                const ust = oge("span", "ust"); ust.append(oge("b", "", y.ad), oge("time", "", y.tarih.slice(0, 5))); o.append(ust);
                if (y.sonMesaj) o.append(oge("span", "son", `"${y.sonMesaj}"`));
                o.append(oge("span", "son", `${y.sebep}${y.not ? " · " + y.not : ""}`), oge("span", "son", `${y.ip ? "IP " + y.ip + " · " : ""}Engelleyen: ${y.engelleyen}`));
                const alt = oge("span", "alt"); alt.append(oge("span", "etiket " + (y.gecerli ? "bekliyor" : ""), y.sure)); o.append(alt);
                const dugmeler = oge("span", "engel-dugmeler");
                if (y.gorusme) { const a = oge("button", "btn btn-sade btn-sm", "Yazışma"); a.type = "button"; a.addEventListener("click", () => gorusmeAc(y.gorusme)); dugmeler.append(a); }
                if (y.gecerli) { const k = oge("button", "btn btn-sade btn-sm", "Engeli kaldır"); k.type = "button"; k.addEventListener("click", () => engelKaldir(y.id)); dugmeler.append(k); }
                o.append(dugmeler); s.append(o);
                return s;
            }));
            if (!v.length) { const bos = oge("div", "destek-bos"); bos.append(oge("i", "bi bi-emoji-smile"), oge("p", "", "Engellenen kimse yok.")); listeKutu.append(bos); }
        } catch { }
    }
    async function engelKaldir(id) {
        if (!confirm("Engel kaldırılsın mı? Kişi yeniden yazabilecek.")) return;
        try { const v = await iste(`EngelKaldir?id=${id}`, { yontem: "POST" }); uyar(v.mesaj); if (acik) uygula(await iste(`Gorusme?id=${acik}&son=${son}`)); listeyiTazele(); } catch (h) { uyar(h.message); }
    }

    async function listeyiTazele() {
        if (durumFiltre === "engelli") return engellileriCiz();
        try {
            const v = await iste(`Liste?durum=${durumFiltre}&arama=${encodeURIComponent($("[data-ara]").value)}`);
            listeKutu.replaceChildren(...v.map(g => {
                const b = oge("button", "destek-satir" + (g.id === acik ? " secili" : "") + (g.durum === "bekliyor" ? " bekliyor" : ""));
                b.type = "button";
                b.append(oge("span", "avatar", g.ad[0]?.toLocaleUpperCase("tr")));
                const o = oge("span", "orta");
                const ust = oge("span", "ust"); ust.append(oge("b", "", g.ad)); if (g.uye) { const u = oge("i", "bi bi-patch-check-fill"); u.title = "Üye"; ust.append(u); } ust.append(oge("time", "", g.tarih));
                o.append(ust, oge("span", "son", g.son || g.konu || ""));
                const alt = oge("span", "alt");
                alt.append(oge("span", "etiket " + g.durum, g.durum === "bekliyor" ? (g.bekleme ? `${sureYazisi(g.bekleme)} bekliyor` : "Yeni · bekliyor") : g.durum === "canli" ? (g.benim ? "Sizde" : g.temsilci || "Görüşülüyor") : durumAdi[g.durum]));
                if (g.puan) alt.append(oge("span", "yildiz", "★ " + g.puan));
                o.append(alt); b.append(o);
                if (g.okunmamis) b.append(oge("span", "badge rounded-pill text-bg-danger", g.okunmamis));
                b.addEventListener("click", () => gorusmeAc(g.id));
                return b;
            }));
            if (!v.length) { const bos = oge("div", "destek-bos"); bos.append(oge("i", "bi bi-inbox"), oge("p", "", durumFiltre === "acik" ? "Bekleyen görüşme yok." : "Burada görüşme yok.")); listeKutu.append(bos); }
        } catch { }
    }
    document.addEventListener("destek-degisti", listeyiTazele);
    kok.querySelectorAll("[data-filtre]").forEach(b => b.addEventListener("click", () => {
        durumFiltre = b.dataset.filtre;
        kok.querySelectorAll("[data-filtre]").forEach(x => { x.classList.toggle("active", x === b); x.setAttribute("aria-pressed", x === b); });
        listeyiTazele();
    }));
    let araZaman; $("[data-ara]").addEventListener("input", () => { clearTimeout(araZaman); araZaman = setTimeout(listeyiTazele, 300); });

    // ---------------------------------------------------------------- görüşme
    function mesajCiz(m) {
        if (m.gun !== sonGun) { sonGun = m.gun; mesajlar.append(oge("div", "dm-gun", m.gun)); }
        const d = oge("div", "dm " + m.kim);
        if (m.kim === "sistem") { d.textContent = m.metin; mesajlar.append(d); return; }
        const b = oge("div", "dm-balon");
        if (m.kim === "not") b.append(oge("span", "dm-not", "İç not · " + (m.ad || "")));
        b.append(oge("div", "dm-metin", m.metin));
        if (m.dugmeler?.length) { const s = oge("div", "dm-dugmeler"); m.dugmeler.forEach(x => s.append(oge("span", "", x.yazi))); b.append(s); }
        d.append(b, oge("time", "", (m.kim === "temsilci" ? (m.ad || "") + " · " : m.kim === "asistan" ? "Asistan · " : "") + m.saat));
        mesajlar.append(d);
    }

    function uygula(v) {
        if (!v || v.id !== acik) return;
        surum = v.surum; isim = v.isim || "";
        const altta = mesajlar.scrollHeight - mesajlar.scrollTop - mesajlar.clientHeight < 120;
        const yeni = v.mesajlar.filter(m => m.id > son);
        yeni.forEach(m => { son = Math.max(son, m.id); mesajCiz(m); });
        mesajlar.querySelector(".dm-yaziyor")?.remove();
        if (v.yaziyor) { mesajlar.append(oge("div", "dm-yaziyor", `${v.isim || "Müşteri"} yazıyor…`)); setTimeout(() => mesajlar.querySelector(".dm-yaziyor")?.remove(), 6000); }
        if (altta || yeni.length) mesajlar.scrollTop = mesajlar.scrollHeight;

        $("[data-ad]").textContent = v.ad;
        $("[data-durum]").textContent = v.durum === "canli" ? (v.benim ? "Siz görüşüyorsunuz" : `${v.temsilci || "Bir temsilci"} görüşüyor`) : durumAdi[v.durum];
        ustBilgi.dataset.durum = v.durum;
        $("[data-ustlen]").hidden = v.durum === "kapali" || v.durum === "canli" || v.benim;
        $("[data-birak]").hidden = !v.benim || v.durum !== "canli";
        $("[data-kapat]").hidden = v.durum === "kapali";
        $("[data-engelle]").hidden = !!v.yasak;
        sonVeri = v;
        const baskasinda = v.durum === "canli" && !v.benim;
        kutu.placeholder = baskasinda && !not.checked ? "Bu görüşme başka bir temsilcide. Not ekleyebilirsiniz." : not.checked ? "İç not: müşteri GÖRMEZ…" : "Cevabınızı yazın… ( / ile hazır yanıt ara )";

        bilgi.replaceChildren();
        const satir = (ikon, yazi, adres) => { const s = oge("div", "db-satir"); s.append(oge("i", "bi " + ikon)); const e = oge(adres ? "a" : "span", "", yazi); if (adres) e.href = adres; s.append(e); bilgi.append(s); };
        if (v.uye) { satir("bi-person-badge", "Üye profili", `/Yonetim/Musteriler/Detay/${v.uye}`); if (v.eposta) satir("bi-envelope", v.eposta); if (v.telefon) satir("bi-telephone", v.telefon, "tel:" + v.telefon.replace(/\s/g, "")); satir("bi-check2-circle", `${v.kiralama} tamamlanan kiralama`); }
        else satir("bi-person", "Ziyaretçi (üye değil)");
        if (v.yasak) {
            const k = oge("div", "engel-kutu"); k.append(oge("b", "", "Engelli"), oge("span", "", v.yasak));
            const b = oge("button", "btn btn-sade btn-sm", "Engeli kaldır"); b.type = "button"; b.addEventListener("click", () => engelKaldir(v.yasakId)); k.append(b);
            bilgi.prepend(k);
        } else if (v.oncekiYasak) satir("bi-exclamation-triangle", `Daha önce ${v.oncekiYasak} kez engellendi`);
        if (v.ip) satir("bi-hdd-network", "IP " + v.ip);
        if (v.sayfa) satir("bi-link-45deg", v.sayfa, v.sayfa);
        satir("bi-clock", v.baslangic);
        if (v.puan) satir("bi-star-fill", `${v.puan}/5${v.puanNotu ? " · " + v.puanNotu : ""}`);
    }

    async function gorusmeAc(id) {
        acik = id; son = 0; surum = 0; sonGun = "";
        mesajlar.replaceChildren();
        kok.classList.add("gorusme-acik");
        listeKutu.querySelectorAll(".secili").forEach(e => e.classList.remove("secili"));
        dinleyici?.abort();
        dinleyici = new AbortController();
        const iptal = dinleyici.signal;
        try { uygula(await iste(`Gorusme?id=${id}`, { iptal })); } catch (h) { if (!iptal.aborted) uyar("Görüşme açılamadı."); return; }
        listeyiTazele();
        history.replaceState(null, "", "/Yonetim/Destek?id=" + id);
        if (matchMedia("(min-width: 992px)").matches) kutu.focus();
        let hata = 0;
        while (!iptal.aborted) {
            try { const v = await iste(`GorusmeBekle?id=${id}&surum=${surum}&son=${son}`, { iptal }); hata = 0; if (v) uygula(v); }
            catch { if (iptal.aborted) return; if (++hata > 8) { uyar("Bağlantı koptu. Sayfayı yenileyin."); return; } await new Promise(r => setTimeout(r, 1500 * hata)); }
        }
    }
    $("[data-geri]").addEventListener("click", () => { kok.classList.remove("gorusme-acik"); dinleyici?.abort(); acik = null; history.replaceState(null, "", "/Yonetim/Destek"); listeyiTazele(); });

    const islem = (secici, yol, soru) => $(secici).addEventListener("click", async () => {
        if (!acik || (soru && !confirm(soru))) return;
        try { await iste(`${yol}?id=${acik}`, { yontem: "POST" }); uygula(await iste(`Gorusme?id=${acik}&son=${son}`)); listeyiTazele(); } catch (h) { uyar(h.message); }
    });
    islem("[data-ustlen]", "Ustlen");
    islem("[data-birak]", "Birak", "Görüşme başka bir temsilcinin alması için bırakılsın mı?");
    islem("[data-kapat]", "Kapat", "Görüşme sonlandırılsın mı? Müşteri isterse yeni görüşme başlatabilir.");

    // ---------------------------------------------------------------- engelleme
    const engelForm = document.querySelector("[data-engel-form]"), engelPencere = new bootstrap.Modal("#engel-penceresi"), engelUyari = engelForm.querySelector("[data-engel-uyari]");
    $("[data-engelle]").addEventListener("click", () => {
        if (!acik || !sonVeri) return;
        engelForm.reset();
        engelForm.querySelector("[data-engel-ad]").textContent = sonVeri.ad;
        engelForm.querySelector("[data-engel-ip]").textContent = sonVeri.ip ? `(${sonVeri.ip})` : "";
        const ip = engelForm.elements.ip;
        ip.disabled = !sonVeri.ipEngellenebilir; ip.checked = sonVeri.ipEngellenebilir && !sonVeri.ipBenim;
        engelUyari.hidden = sonVeri.ipEngellenebilir && !sonVeri.ipBenim;
        engelUyari.textContent = !sonVeri.ipEngellenebilir ? "Bu IP adresi engellenemez (yerel / belirsiz adres). Kişinin hesabı ve tarayıcısı engellenecek." : "Bu kişi sizinle aynı internet bağlantısında görünüyor; IP engeli aynı ağdaki herkesi etkiler.";
        engelPencere.show();
    });
    engelForm.addEventListener("submit", async o => {
        o.preventDefault();
        const f = engelForm.elements, buton = engelForm.querySelector(".btn-danger");
        buton.disabled = true;
        try {
            const v = await iste(`Engelle?id=${acik}`, { yontem: "POST", govde: { sure: f.sure.value, sebep: f.sebep.value, not: f.not.value, ipDahil: f.ip.checked } });
            engelPencere.hide();
            uyar(v.mesaj);
            uygula(await iste(`Gorusme?id=${acik}&son=${son}`)); listeyiTazele();
        } catch (h) { engelUyari.textContent = h.message; engelUyari.hidden = false; } finally { buton.disabled = false; }
    });

    async function gonder(metin) {
        if (!metin.trim() || !acik) return false;
        try { uygula(await iste(`Mesaj?id=${acik}&son=${son}`, { yontem: "POST", govde: { metin, not: not.checked } })); if (not.checked) { not.checked = false; kok.classList.remove("not-yaziliyor"); } listeyiTazele(); return true; }
        catch (h) { uyar(h.message); return false; }
    }
    form.addEventListener("submit", async o => { o.preventDefault(); const m = kutu.value; kutu.value = ""; boy(); if (!await gonder(m)) kutu.value = m; kutu.focus(); });
    const boy = () => { kutu.style.height = "auto"; kutu.style.height = Math.min(160, kutu.scrollHeight) + "px"; };
    kutu.addEventListener("keydown", o => {
        if (o.key === "Enter" && !o.shiftKey && !o.isComposing) { o.preventDefault(); form.requestSubmit(); }
        if (o.key === "/" && !kutu.value) { o.preventDefault(); hazirAc(true); hazirAra.focus(); }
    });
    kutu.addEventListener("input", () => { boy(); if (acik && !not.checked && Date.now() - sonYaziyor > 4000) { sonYaziyor = Date.now(); iste(`Yaziyor?id=${acik}`, { yontem: "POST" }).catch(() => { }); } });
    not.addEventListener("change", () => { kok.classList.toggle("not-yaziliyor", not.checked); kutu.placeholder = not.checked ? "İç not: müşteri GÖRMEZ…" : "Cevabınızı yazın…"; kutu.focus(); });

    // ---------------------------------------------------------------- hazır yanıtlar
    const hazirAra = $("[data-hazir-ara]");
    const hazirAc = ac => kok.classList.toggle("hazir-acik", ac);
    kok.querySelectorAll("[data-hazir-ac]").forEach(b => b.addEventListener("click", () => hazirAc(!kok.classList.contains("hazir-acik"))));
    function doldur(metin) {
        let m = metin.replace(/\{(\w+)\}/g, (tam, ad) => ad === "isim" ? isim : yerTutucu[ad] ?? tam);
        if (!isim) m = m.replace(/\s+([,.!?])/g, "$1").replace(/Merhaba,/, "Merhabalar,").replace(/\s{2,}/g, " ").trim();   // ad bilinmiyorsa boşluk kalmasın
        return m;
    }
    kok.querySelectorAll("[data-hazir]").forEach(b => {
        b.querySelector("[data-yaz]").addEventListener("click", () => { kutu.value = doldur(b.dataset.hazir); boy(); hazirAc(false); kutu.focus(); });
        b.querySelector("[data-gonder]").addEventListener("click", async () => { if (!acik) return uyar("Önce bir görüşme seçin."); hazirAc(false); await gonder(doldur(b.dataset.hazir)); });
    });
    hazirAra.addEventListener("input", () => {
        const a = hazirAra.value.toLocaleLowerCase("tr");
        kok.querySelectorAll("[data-hazir]").forEach(b => b.hidden = !b.textContent.toLocaleLowerCase("tr").includes(a));
        kok.querySelectorAll("[data-hazir-grup]").forEach(g => g.hidden = ![...g.querySelectorAll("[data-hazir]")].some(b => !b.hidden));
    });
    hazirAra.addEventListener("keydown", o => {
        if (o.key === "Enter") { o.preventDefault(); kok.querySelector("[data-hazir]:not([hidden]) [data-yaz]")?.click(); }
        if (o.key === "Escape") { hazirAc(false); kutu.focus(); }
    });

    listeyiTazele();
    if (kok.dataset.acilacak) gorusmeAc(Number(kok.dataset.acilacak));
})();
