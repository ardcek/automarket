// ============================================================================
// UÇTAN UCA TESTLER İÇİN ORTAK YARDIMCILAR: giriş, çerezler, güvenlik anahtarı, JSON gönderme.
// Uygulamanın adresi ADRES ortam değişkeninden (varsayılan http://localhost:5046).
// Giriş: EPOSTA / SIFRE ortam değişkenleri (varsayılan superadmin@rota.com / Rota123! — örnek verilerdeki Süper Admin).
// ============================================================================
export const B = process.env.ADRES ?? "http://localhost:5046";
const cerezler = new Map();

export async function istek(adres, s = {}) {
    const c = await fetch(B + adres, { redirect: "manual", ...s, headers: { ...(s.headers ?? {}), cookie: [...cerezler].map(([a, d]) => `${a}=${d}`).join("; ") } });
    for (const x of c.headers.getSetCookie()) { const [a, d] = x.split(";")[0].split("="); cerezler.set(a, d); }
    return c;
}

export const anahtarAl = html => html.match(/name="__RequestVerificationToken" type="hidden" value="([^"]+)"/)[1];

/** Giriş yapar, Yapay Zekâ sayfasını açar (motor açılmaya başlar) ve JSON gönderme fonksiyonu döndürür. */
export async function girisYap() {
    let html = await (await istek("/Hesap/Giris")).text();
    const giris = await istek("/Hesap/Giris", { method: "POST", body: new URLSearchParams({ Eposta: process.env.EPOSTA ?? "superadmin@rota.com", Sifre: process.env.SIFRE ?? "Rota123!", __RequestVerificationToken: anahtarAl(html) }) });
    if (giris.status !== 302) throw new Error("Giriş başarısız: " + giris.status);
    html = await (await istek("/Yonetim/YapayZeka")).text();
    if (!html.includes("yz-durum-karti")) throw new Error("Yapay Zekâ sayfası açılmadı (Süper Admin hesabı mı?)");
    const anahtar = anahtarAl(html);
    const post = async (adres, govde = {}) => {
        const c = await istek(adres, { method: "POST", headers: { "Content-Type": "application/json", RequestVerificationToken: anahtar }, body: JSON.stringify(govde) });
        return c.json();
    };
    return { post, anahtar };
}

/** Motor hazır olana kadar bekler (en çok 10 dakika). */
export async function motoruBekle() {
    let durum;
    for (let i = 0; i < 600; i++) {
        durum = await (await istek("/Yonetim/YapayZeka/Durum")).json();
        if (["Hazir", "Hata", "Yok"].includes(durum.durum)) break;
        await new Promise(r => setTimeout(r, 1000));
    }
    return durum;
}
