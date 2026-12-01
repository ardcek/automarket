// ============================================================================
// ŞİFRE GÜCÜ: "büyük harf + rakam + sembol ŞART" demeden güçlü şifre ister.
// ----------------------------------------------------------------------------
// Kural (NIST SP 800-63B yaklaşımı): zorunlu karakter türü yok; tahmin edilmesi zor olmalı.
//   1) En az 8, en fazla 128 karakter
//   2) Çok kullanılan bir şifre olmasın   ("sifre123", "galatasaray1905", "P@ssw0rd"...)
//   3) Kişinin adı, soyadı ya da e-postası geçmesin
//   4) Tahmin zorluğu yeterli olsun       (uzunluk × çeşitlilik; "aaaa", "1234", "qwerty" gibi diziler sayılmaz)
// Yani "uzun ve sade" da olur, "kısa ve karışık" da: "mor kaplumbağa yağmuru" ya da "Tz7!kQ2m".
//
// Aynı hesap tarayıcıda da yapılır (wwwroot/js/sifre-gucu.js → yazarken anında uyarı).
// İkisinin kelime listesi aynı olmalı: tests/.../SifreTestleri.cs bunu kontrol eder.
// Sunucu kuralı: Program.cs → AddPasswordValidator<SifreDenetimi>() (kayıt, şifre sıfırlama, şifre değiştirme, panel).
// ============================================================================
using AracKiralama.Modeller;
using Microsoft.AspNetCore.Identity;

namespace AracKiralama.Yardimcilar;

/// <summary>Seviye: 0 boş, 1 zayıf, 2 orta, 3 güçlü, 4 çok güçlü. Hata doluysa şifre kabul edilmez.</summary>
public record SifreSonucu(int Seviye, double Bit, string? Hata)
{
    public bool Uygun => Hata == null;
}

public static class SifreGucu
{
    public const int EnAz = 8, EnFazla = 128;
    public const double GucluBit = 45, CokGucluBit = 65, OrtaBit = 28;

    /// <summary>Sık kullanılan şifreler ve kelimeler (küçük harf, Türkçe karaktersiz). sifre-gucu.js'teki liste ile aynı.</summary>
    public static readonly string[] SikKullanilanlar =
    [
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

    private const string Klavye = "qwertyuiopgu asdfghjklsi zxcvbnmoc 1234567890";

    /// <param name="kisisel">Ad, soyad, e-posta gibi şifrede geçmemesi gereken bilgiler (null olabilir).</param>
    public static SifreSonucu Olc(string? sifre, params string?[] kisisel)
    {
        sifre ??= "";
        if (sifre.Length == 0) return new(0, 0, "Şifre zorunludur.");
        if (sifre.Length > EnFazla) return new(1, 0, $"Şifre en fazla {EnFazla} karakter olabilir.");

        var sade = Sadelestir(sifre);
        var bit = Bit(sifre, sade);
        var seviye = bit < OrtaBit ? 1 : bit < GucluBit ? 2 : bit < CokGucluBit ? 3 : 4;

        if (sifre.Length < EnAz) return new(1, bit, $"Şifre en az {EnAz} karakter olmalıdır.");
        // "sifre123", "P@ssw0rd!" → sonundaki ve başındaki rakam / işaretler atılınca bilinen bir kelime kalıyorsa
        var cekirdek = sade.Trim("0123456789.,;:!?-_+*/ #%&()'\"^".ToCharArray());
        var hamCekirdek = Harfler(sifre).Trim("0123456789.,;:!?-_+*/ #%&()'\"^@$".ToCharArray());
        if (SikKullanilanlar.Contains(cekirdek) || SikKullanilanlar.Contains(hamCekirdek) || cekirdek.Length == 0 && sifre.Length < 12)
            return new(1, bit, "Bu şifre çok kolay tahmin edilir. Başka bir şifre seçin.");
        foreach (var parca in KisiselParcalar(kisisel))
            if (sade.Contains(parca) || Harfler(sifre).Contains(parca)) return new(1, bit, "Şifrenizde adınız, soyadınız ya da e-postanız geçmesin.");
        if (bit < GucluBit) return new(seviye, bit, "Şifreyi biraz güçlendirin: birkaç karakter daha ekleyin ya da bir kelime daha yazın.");
        return new(seviye, bit, null);
    }

    /// <summary>Tahmin zorluğu (bit): etkili uzunluk × log2(kullanılan karakter havuzu).</summary>
    private static double Bit(string sifre, string sade)
    {
        var havuz = 0;
        if (sifre.Any(char.IsLower)) havuz += 29;
        if (sifre.Any(char.IsUpper)) havuz += 29;
        if (sifre.Any(char.IsAsciiDigit)) havuz += 10;
        if (sifre.Any(c => !char.IsLetterOrDigit(c))) havuz += 33;
        if (havuz == 0) havuz = 10;

        // Etkili uzunluk: tekrar eden ve sıralı giden karakterler (aaaa, 1234, qwer) çeyrek sayılır
        double uzunluk = 0;
        for (var i = 0; i < sade.Length; i++)
        {
            var kolay = false;
            if (i > 0)
            {
                var fark = sade[i] - sade[i - 1];
                var k1 = Klavye.IndexOf(sade[i - 1]);
                kolay = fark is 0 or 1 or -1 || (k1 >= 0 && sade[i] != ' ' && ((k1 + 1 < Klavye.Length && Klavye[k1 + 1] == sade[i]) || (k1 > 0 && Klavye[k1 - 1] == sade[i])));
            }
            uzunluk += kolay ? .25 : 1;
        }
        // Bütün şifre aynı parçanın tekrarıysa ("abcabcabc") tek parça sayılır
        for (var p = 1; p <= sade.Length / 2; p++)
            if (sade.Length % p == 0 && string.Concat(Enumerable.Repeat(sade[..p], sade.Length / p)) == sade) { uzunluk = Math.Min(uzunluk, p + .5); break; }
        // İçinde geçen bilinen kelime tek başına ~2 karakter kadar zorluk katar
        foreach (var kelime in SikKullanilanlar)
            if (kelime.Length >= 4 && sade.Contains(kelime)) uzunluk -= Math.Max(0, kelime.Length - 2) * .75;

        return Math.Max(0, uzunluk) * Math.Log2(havuz);
    }

    /// <summary>Küçük harf + Türkçe harfleri sadeleştir (ş→s, İ→i...).</summary>
    private static string Harfler(string s)
    {
        const string tr = "çğıöşüÇĞİÖŞÜI", en = "cgiosucgiosui";
        return string.Concat(s.Select(c => tr.IndexOf(c) is >= 0 and var i ? en[i] : char.ToLowerInvariant(c)));
    }

    /// <summary>Harfler() + "P@ssw0rd" → "password" (harf yerine yazılan rakam / işaretler).</summary>
    private static string Sadelestir(string s)
    {
        const string sahte = "0134578@$", gercek = "oieastbas";
        // Sadece rakamlardan oluşan şifrede (19051905) harfe çevirme yapılmaz
        var h = Harfler(s);
        return h.All(char.IsAsciiDigit) ? h : string.Concat(h.Select(c => sahte.IndexOf(c) is >= 0 and var i ? gercek[i] : c));
    }

    private static IEnumerable<string> KisiselParcalar(string?[] kisisel)
        => kisisel.Where(k => !string.IsNullOrWhiteSpace(k))
            .SelectMany(k => Harfler(k!.Contains('@') ? k[..k.IndexOf('@')] : k).Split([' ', '.', '_', '-', '+'], StringSplitOptions.RemoveEmptyEntries))
            .Where(p => p.Length >= 4 && !p.All(char.IsAsciiDigit)).Distinct();
}

/// <summary>ASP.NET Identity kuralı: şifre nerede belirlenirse belirlensin (kayıt, sıfırlama, panel) aynı kontrolden geçer.</summary>
public class SifreDenetimi : IPasswordValidator<Kullanici>
{
    public Task<IdentityResult> ValidateAsync(UserManager<Kullanici> yonetici, Kullanici kullanici, string? sifre)
    {
        var sonuc = SifreGucu.Olc(sifre, kullanici.Ad, kullanici.Soyad, kullanici.Email);
        return Task.FromResult(sonuc.Uygun ? IdentityResult.Success
            : IdentityResult.Failed(new IdentityError { Code = "PasswordZayif", Description = sonuc.Hata! }));
    }
}
