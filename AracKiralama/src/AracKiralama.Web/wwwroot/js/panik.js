// =====================================================================
// PANİK MODU (sadece Süper Admin): ekrana bakan biri varsa panel bir anda sıradan bir Admin paneline döner.
//   Bilgisayar : Shift tuşuna arka arkaya iki kez basın (başka tuşa basmadan, yarım saniye içinde)
//   Telefon    : sol alttaki (menüdeki) yuvarlak harfe hızlıca üç kez dokunun
// Aynısını tekrar yapınca kaldığınız sayfaya geri dönersiniz.
// Nasıl çalışır: "panik" çerezi konur; sunucu (Yardimcilar/Altyapi.cs → SuperAdminAyniZamandaAdmin) bu çerezi görünce
// Süper Admin yetkisini o istek için düşürür → menüler, sayfalar, listeler tamamen Admin'inki olur. Çerez sadece yetki
// AZALTIR: Süper Admin olmayan biri çerezi koysa hiçbir şey değişmez. Ekranda anında olsun diye [data-super] öğeleri
// CSS ile o an gizlenir, ad ve rol yazısı değişir; Süper Admin'e özel bir sayfadaysanız panelin ana ekranına geçilir.
// =====================================================================
(function () {
    const kok = document.documentElement, govde = document.body;
    if (govde.dataset.panikIzin !== "1") return;   // Süper Admin değil
    const sakla = { al: k => { try { return sessionStorage.getItem(k); } catch { return null; } }, yaz: (k, v) => { try { v == null ? sessionStorage.removeItem(k) : sessionStorage.setItem(k, v); } catch { } } };
    const panikte = () => document.cookie.split("; ").includes("panik=1");

    function gir() {
        document.cookie = "panik=1; path=/; samesite=lax" + (location.protocol === "https:" ? "; secure" : "");
        sakla.yaz("panik-donus", location.pathname + location.search);
        kok.classList.add("panik");
        document.querySelectorAll("[data-panik-yazi]").forEach(e => { e.dataset.gercek = e.textContent; e.textContent = e.dataset.panikYazi; });
        document.querySelectorAll("[data-panik-title]").forEach(e => e.setAttribute("title", e.dataset.panikTitle));
        document.querySelectorAll(".modal.show").forEach(m => bootstrap.Modal.getInstance(m)?.hide());
        // Süper Admin'e özel sayfadaysak (ya da sayfa iki rol için çok farklıysa) Admin'in ana ekranına geç
        if (govde.dataset.superSayfa === "1") location.replace("/Yonetim");
    }
    function cik() {
        document.cookie = "panik=; path=/; max-age=0; samesite=lax";
        const donus = sakla.al("panik-donus");
        sakla.yaz("panik-donus", null);
        // Gizli öğeler sunucu tarafında hiç çizilmediği için sayfa tazelenir (yarım saniye); kaldığınız sayfaya dönülür
        location.replace(donus && donus.startsWith("/Yonetim") ? donus : location.href);
    }
    const degistir = () => panikte() ? cik() : gir();

    // Shift + Shift
    let son = -1e9, temiz = true;
    addEventListener("keydown", o => {
        if (o.key !== "Shift") { temiz = false; return; }
        if (o.repeat) return;
        const simdi = performance.now();
        if (temiz && simdi - son < 450) { son = -1e9; degistir(); return; }
        son = simdi; temiz = true;
    }, true);
    addEventListener("keyup", o => { if (o.key !== "Shift") temiz = false; }, true);

    // Telefon: sol alttaki yuvarlak harfe üç hızlı dokunuş
    let dokunuslar = [];
    document.querySelectorAll("[data-panik-dokun]").forEach(e => e.addEventListener("pointerup", () => {
        const simdi = performance.now();
        dokunuslar = dokunuslar.filter(t => simdi - t < 700).concat(simdi);
        if (dokunuslar.length >= 3) { dokunuslar = []; degistir(); }
    }));
})();
