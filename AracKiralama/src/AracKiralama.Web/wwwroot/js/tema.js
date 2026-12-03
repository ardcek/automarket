// TEMA: sayfa çizilmeden önce açık / koyu temayı uygular (<head> içinde, defer olmadan yüklenir).
// Öncelik: ziyaretçinin seçimi (localStorage) → admin'in varsayılan teması → cihazın ayarı
(function () {
    const kok = document.documentElement;
    let tema = null;
    try { tema = localStorage.getItem("tema"); } catch { /* gizli sekme */ }
    const varsayilan = kok.dataset.varsayilanTema;   // _Head.cshtml'de admin ayarından yazılır
    if (!tema && varsayilan !== "sistem") tema = varsayilan === "koyu" ? "dark" : "light";
    if (!tema) tema = matchMedia("(prefers-color-scheme: dark)").matches ? "dark" : "light";
    kok.setAttribute("data-bs-theme", tema);

    // Hareketli efektler (wwwroot/css/vitrin.css + js/efektler.js):
    //   "js"        → JavaScript çalışıyor (örn. üst menü en üstte saydam olabilir)
    //   "animasyon" → cihazda "hareketi azalt" kapalı; kaydırınca belirme, kayan şerit vb. açık
    kok.classList.add("js");
    if (!matchMedia("(prefers-reduced-motion: reduce)").matches) kok.classList.add("animasyon");
    // Site içinden (bir önceki sayfa da bu siteyse) gelindiyse geçiş efekti olacak: ilk çizim, ana içerik (#icerik-sonu)
    // okunana kadar bekletilir ki uçan araç fotoğrafı yeni sayfada yerini bulsun. Dışarıdan ilk girişte beklenmez (sayfa hızlı açılır).
    try {
        if (kok.hasAttribute("data-vitrin") && "onpagereveal" in window && document.referrer && new URL(document.referrer).origin === location.origin) {
            const bekle = document.createElement("link");
            bekle.rel = "expect"; bekle.href = "#icerik-sonu"; bekle.setAttribute("blocking", "render");
            document.head.appendChild(bekle);
        }
    } catch { /* eski tarayıcı: geçiş efekti zaten yok */ }
    // Sayfaya geçiş efektiyle gelindiyse (vitrin.css → @view-transition) ekrandakiler beklemeden görünsün (efektler.js)
    // Yönetim panelinde geçiş efekti yok; siteden panele giderken ve form gönderilince (POST) geçiş baştan atlanır,
    // yoksa tarayıcı geçişi yarıda bırakıp konsola zararsız ama gereksiz bir hata yazar.
    const sessizce = gecis => { if (gecis) [gecis.ready, gecis.finished, gecis.updateCallbackDone].forEach(p => p?.catch(() => { })); };
    let formGonderildi = false;
    addEventListener("submit", olay => { if (olay.target.method === "post") formGonderildi = true; });
    addEventListener("pageswap", olay => {
        sessizce(olay.viewTransition);
        let hedef = "";
        try { hedef = new URL(olay.activation?.entry?.url ?? "", location.href).pathname.toLowerCase(); } catch { }
        if (formGonderildi || hedef.startsWith("/yonetim")) olay.viewTransition?.skipTransition();
    });
    addEventListener("pagereveal", olay => {
        sessizce(olay.viewTransition);
        if (olay.viewTransition) kok.classList.add("gecisle-geldi");
    });
    // AÇILIŞ EKRANI (_Layout.cshtml → .yukleme-ekrani): siteye ilk girişte, ekranın üstündeki fotoğraflar ve yazı tipleri
    // inene kadar gösterilir; sonra her şey bir anda görünür. Sekme başına bir kez (sonraki sayfalar zaten önbellekte, hızlı).
    // En fazla 7 saniye bekler: yavaş bağlantıda kimse kilitli kalmaz.
    let ilkGiris = false;
    try { ilkGiris = kok.hasAttribute("data-vitrin") && !sessionStorage.getItem("acildi"); } catch { /* depolama kapalı: ekran gösterilmez */ }
    if (ilkGiris) {
        kok.classList.add("ilk-yukleme");
        let bitti = false;
        const bitir = () => {
            if (bitti) return;
            bitti = true;
            try { sessionStorage.setItem("acildi", "1"); } catch { }
            kok.style.setProperty("--yuk", 1);
            kok.classList.add("yuklendi");
            setTimeout(() => { kok.classList.remove("ilk-yukleme", "yuklendi"); document.querySelector(".yukleme-ekrani")?.remove(); }, 650);
        };
        // İlerleme çubuğu: ekranın üstünde görünen fotoğraflardan kaçı indi
        document.addEventListener("DOMContentLoaded", () => {
            const resimler = [...document.images].filter(r => r.loading !== "lazy");
            let inen = 0;
            const toplam = resimler.length + 2;   // + sayfa + yazı tipleri
            const ilerle = () => kok.style.setProperty("--yuk", Math.min(.95, ++inen / toplam));
            ilerle();
            resimler.forEach(r => r.complete ? ilerle() : ["load", "error"].forEach(o => r.addEventListener(o, ilerle, { once: true })));
            document.fonts?.ready.then(ilerle);
        });
        addEventListener("load", () => (document.fonts?.ready ?? Promise.resolve()).then(() => requestAnimationFrame(bitir)));
        setTimeout(bitir, 7000);
    }

    // Güvenlik ağı: efektler.js yüklenemezse gizli bekleyen bölümler sonsuza dek gizli kalmasın
    addEventListener("load", () => {
        if (document.body.classList.contains("vitrin") && !window.efektlerHazir) kok.classList.remove("animasyon", "js");
    });
})();
