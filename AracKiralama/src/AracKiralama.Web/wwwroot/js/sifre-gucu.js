// =====================================================================
// ŞİFRE GÜCÜ — yazarken anında ölçer. Sunucudaki karşılığı: Yardimcilar/SifreGucu.cs (AYNI kural; asıl karar sunucuda).
//   <div data-sifre-gucu="#Sifre" data-kisisel="#Ad,#Soyad,#Eposta"> ... </div>
//   data-sifre-oner="#Sifre"  → (buton) tahmin edilemez bir şifre üretip kutuya yazar
// Şifre yeterince güçlü değilse form gönderilmez ve sebebi kutunun altında yazar.
// =====================================================================
(function () {
    const EN_AZ = 8, EN_FAZLA = 128, ORTA = 28, GUCLU = 45, COK_GUCLU = 65;
    const SIK = [
        "sifre", "parola", "password", "passw0rd", "qwerty", "qwertz", "asdfgh", "zxcvbn", "qazwsx", "letmein", "welcome", "login", "admin", "administrator",
        "yonetici", "user", "guest", "test", "deneme", "merhaba", "hosgeldin", "iloveyou", "seniseviyorum", "askim", "canim", "bebegim", "monkey", "dragon",
        "football", "futbol", "baseball", "master", "superman", "batman", "pokemon", "minecraft", "fortnite", "galatasaray", "fenerbahce", "besiktas", "trabzonspor",
        "cimbom", "kartal", "kanarya", "bursaspor", "turkiye", "turkey", "istanbul", "ankara", "izmir", "bursa", "antalya", "ataturk", "mustafakemal", "allah", "bismillah",
        "mehmet", "mustafa", "ahmet", "fatma", "ayse", "zeynep", "elif", "yusuf", "ibrahim", "emre", "burak", "murat", "hakan", "serkan", "deniz", "cansu", "merve",
        "rota", "automarket", "kiralama", "arackiralama", "rentacar", "araba", "mercedes", "ferrari", "porsche", "bugatti", "volkswagen", "audi", "renault",
        "google", "facebook", "instagram", "windows", "android", "iphone", "samsung", "computer", "bilgisayar", "internet", "secret", "gizli", "sunshine", "princess",
        "prenses", "shadow", "michael", "jordan", "killer", "freedom", "whatever", "starwars", "cheese", "summer", "winter", "spring", "autumn", "ocak", "subat", "temmuz",
        "agustos", "pazartesi", "cumartesi", "changeme", "abc", "abcd", "abcdef", "kedi", "kopek", "okul", "anne", "baba", "kardes", "hayat", "dunya"
    ];
    const KLAVYE = "qwertyuiopgu asdfghjklsi zxcvbnmoc 1234567890";
    const KENAR = new Set("0123456789.,;:!?-_+*/ #%&()'\"^");
    const KENAR_HAM = new Set([...KENAR, "@", "$"]);

    const harfler = s => [...s].map(c => { const i = "çğıöşüÇĞİÖŞÜI".indexOf(c); return i >= 0 ? "cgiosucgiosui"[i] : c.toLowerCase(); }).join("");
    const sadelestir = s => {
        const h = harfler(s);
        return /^\d+$/.test(h) ? h : [...h].map(c => { const i = "0134578@$".indexOf(c); return i >= 0 ? "oieastbas"[i] : c; }).join("");
    };
    const kirp = (s, kume) => { let a = 0, b = s.length; while (a < b && kume.has(s[a])) a++; while (b > a && kume.has(s[b - 1])) b--; return s.slice(a, b); };

    function bitOlc(sifre, sade) {
        let havuz = 0;
        if (/\p{Ll}/u.test(sifre)) havuz += 29;
        if (/\p{Lu}/u.test(sifre)) havuz += 29;
        if (/[0-9]/.test(sifre)) havuz += 10;
        if (/[^\p{L}\p{Nd}]/u.test(sifre)) havuz += 33;
        if (!havuz) havuz = 10;
        let uzunluk = 0;
        for (let i = 0; i < sade.length; i++) {
            let kolay = false;
            if (i > 0) {
                const fark = sade.charCodeAt(i) - sade.charCodeAt(i - 1), k = KLAVYE.indexOf(sade[i - 1]);
                kolay = Math.abs(fark) <= 1 || (k >= 0 && sade[i] !== " " && (KLAVYE[k + 1] === sade[i] || (k > 0 && KLAVYE[k - 1] === sade[i])));
            }
            uzunluk += kolay ? .25 : 1;
        }
        for (let p = 1; p <= sade.length / 2; p++)
            if (sade.length % p === 0 && sade.slice(0, p).repeat(sade.length / p) === sade) { uzunluk = Math.min(uzunluk, p + .5); break; }
        for (const kelime of SIK) if (kelime.length >= 4 && sade.includes(kelime)) uzunluk -= Math.max(0, kelime.length - 2) * .75;
        return Math.max(0, uzunluk) * Math.log2(havuz);
    }

    function olc(sifre, kisisel) {
        if (!sifre) return { seviye: 0, hata: "Şifre zorunludur." };
        if (sifre.length > EN_FAZLA) return { seviye: 1, hata: `Şifre en fazla ${EN_FAZLA} karakter olabilir.` };
        const sade = sadelestir(sifre), bit = bitOlc(sifre, sade);
        const seviye = bit < ORTA ? 1 : bit < GUCLU ? 2 : bit < COK_GUCLU ? 3 : 4;
        if (sifre.length < EN_AZ) return { seviye: 1, hata: `${EN_AZ - sifre.length} karakter daha yazın.` };
        const cekirdek = kirp(sade, KENAR), ham = kirp(harfler(sifre), KENAR_HAM);
        if (SIK.includes(cekirdek) || SIK.includes(ham) || (!cekirdek && sifre.length < 12)) return { seviye: 1, hata: "Bu şifre çok kolay tahmin edilir. Başka bir şifre seçin." };
        const parcalar = (kisisel || []).filter(Boolean).flatMap(k => harfler(k.split("@")[0]).split(/[ ._+-]+/)).filter(p => p.length >= 4 && !/^\d+$/.test(p));
        if (parcalar.some(p => sade.includes(p) || harfler(sifre).includes(p))) return { seviye: 1, hata: "Şifrenizde adınız, soyadınız ya da e-postanız geçmesin." };
        if (bit < GUCLU) return { seviye, hata: "Biraz daha: birkaç karakter ya da bir kelime daha ekleyin." };
        return { seviye, hata: null };
    }
    window.sifreOlc = olc;   // sınamak için

    document.querySelectorAll("[data-sifre-gucu]").forEach(gosterge => {
        const kutu = document.querySelector(gosterge.dataset.sifreGucu), yazi = gosterge.querySelector("small");
        if (!kutu || !yazi) return;
        const ilk = yazi.textContent, kisiselKutular = [...document.querySelectorAll(gosterge.dataset.kisisel || ":not(*)")];
        const degerlendir = () => olc(kutu.value, kisiselKutular.map(k => k.value));
        const ciz = () => {
            const s = degerlendir();
            gosterge.dataset.seviye = s.seviye;
            gosterge.classList.toggle("tamam", !!kutu.value && !s.hata);
            yazi.textContent = !kutu.value ? ilk : s.hata || (s.seviye >= 4 ? "Çok güçlü şifre ✓" : "Güçlü şifre ✓");
            if (kutu.value && !s.hata) { kutu.classList.remove("is-invalid"); kutu.removeAttribute("aria-invalid"); }
        };
        kutu.addEventListener("input", ciz);
        kisiselKutular.forEach(k => k.addEventListener("input", () => kutu.value && ciz()));
        if (kutu.value) ciz();
        // Yeterince güçlü değilse form gitmez (doğrulama kütüphanesinden ve "gönderiliyor" kilidinden önce)
        kutu.form?.addEventListener("submit", olay => {
            if (!kutu.value) return;   // boşsa "Şifre zorunludur" uyarısını normal doğrulama verir
            const s = degerlendir();
            if (!s.hata) return;
            olay.preventDefault();
            olay.stopImmediatePropagation();
            kutu.classList.add("is-invalid");
            kutu.setAttribute("aria-invalid", "true");
            ciz();
            kutu.focus();
            gosterge.classList.remove("sallan"); void gosterge.offsetWidth; gosterge.classList.add("sallan");
        }, true);
    });

    // ---- "Güçlü şifre öner": kolay karışan harfler yok (l, o, 0, 1), 4'erli üç grup = okunur ve uzun ----
    document.querySelectorAll("[data-sifre-oner]").forEach(buton => buton.addEventListener("click", () => {
        const kutu = document.querySelector(buton.dataset.sifreOner);
        const harfSeti = "abcdefghjkmnpqrstuvwxyzABCDEFGHJKMNPQRSTUVWXYZ23456789";
        let sifre;
        do {
            const sayilar = crypto.getRandomValues(new Uint32Array(15));
            sifre = [0, 1, 2].map(g => [0, 1, 2, 3, 4].map(i => harfSeti[sayilar[g * 5 + i] % harfSeti.length]).join("")).join("-");
        } while (olc(sifre).hata);
        kutu.value = sifre;
        kutu.dispatchEvent(new Event("input", { bubbles: true }));
        kutu.dispatchEvent(new Event("blur"));
        // Görünsün ki not alınabilsin / tarayıcı kaydedebilsin
        if (kutu.type === "password") kutu.parentElement.querySelector("[data-sifre-goster]")?.click();
        kutu.focus();
        kutu.select();
    }));
})();
