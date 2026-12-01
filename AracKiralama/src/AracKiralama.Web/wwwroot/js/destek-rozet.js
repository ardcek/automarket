// =====================================================================
// CANLI DESTEK ROZETİ — panelin her sayfasında: bekleyen görüşme sayısı, sesli uyarı, sekme başlığı.
// /Yonetim/Destek/Bekle değişiklik olana kadar bekler (25 sn); değişiklik yoksa veritabanına gidilmez.
// Canlı Destek sayfası (destek.js) "destek-degisti" olayını dinleyip listesini tazeler.
// =====================================================================
(function () {
    const menu = document.querySelector("[data-destek-rozet]"), zil = document.querySelector("[data-destek-zil]");
    if (!menu && !zil) return;
    const ilkBaslik = document.title;
    let surum = 0, bekleyen = null, ses = null, hata = 0;

    // Tarayıcılar sesi ilk tıklamadan sonra açar
    addEventListener("pointerdown", () => { try { ses ||= new AudioContext(); ses.resume?.(); } catch { } }, { once: true });
    function ding() {
        if (!ses || ses.state !== "running") return;
        [[880, 0], [1175, .16]].forEach(([frekans, gecikme]) => {
            const o = ses.createOscillator(), g = ses.createGain(), t = ses.currentTime + gecikme;
            o.frequency.value = frekans; o.connect(g); g.connect(ses.destination);
            g.gain.setValueAtTime(.0001, t); g.gain.exponentialRampToValueAtTime(.18, t + .02); g.gain.exponentialRampToValueAtTime(.0001, t + .35);
            o.start(t); o.stop(t + .4);
        });
    }
    function rozetYaz(eleman, sayi) {
        if (!eleman) return;
        let r = eleman.querySelector(".badge");
        if (!sayi) { r?.remove(); return; }
        if (!r) { r = document.createElement("span"); r.className = "badge rounded-pill text-bg-danger" + (eleman === zil ? " destek-zil-sayi" : ""); eleman.append(r); }
        r.className = r.className.replace("text-bg-warning", "text-bg-danger");
        r.textContent = sayi;
    }

    async function dongu() {
        for (;;) {
            try {
                const c = await fetch(`/Yonetim/Destek/Bekle?surum=${surum}`, { credentials: "same-origin", redirect: "error" });
                if (c.status === 401 || c.status === 403 || c.status === 404) return;   // oturum kapandı
                hata = 0;
                if (c.status === 200) {
                    const v = await c.json();
                    if (bekleyen !== null && v.bekleyen > bekleyen) ding();
                    surum = v.surum; bekleyen = v.bekleyen;
                    const toplam = v.bekleyen + v.benim;
                    rozetYaz(menu, v.bekleyen); rozetYaz(zil, toplam);
                    document.title = toplam ? `(${toplam}) ${ilkBaslik}` : ilkBaslik;
                    document.dispatchEvent(new CustomEvent("destek-degisti", { detail: v }));
                }
            } catch {
                if (++hata > 8) return;
                await new Promise(r => setTimeout(r, Math.min(30000, 2000 * 2 ** hata)));
            }
        }
    }
    setTimeout(dongu, 1200);
})();
