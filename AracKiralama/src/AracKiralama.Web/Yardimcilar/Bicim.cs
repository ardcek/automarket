// ============================================================================
// BİÇİM: para, tarih ve metinlerin ekranda nasıl görüneceği tek yerden yönetilir.
// View'larda kullanım: @Bicim.Para(arac.GunlukFiyat)  →  "1.250 ₺"
//                      @Bicim.Tarih(r.BaslangicTarihi) →  "09 Eki 2026"
//                      @durum.Ad()                     →  "Onay Bekliyor"
// ============================================================================
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Reflection;
using System.Text;
using Microsoft.AspNetCore.Html;

namespace AracKiralama.Yardimcilar;

public static class Bicim
{
    public static readonly CultureInfo Tr = new("tr-TR");

    public static string Para(decimal tutar) => tutar.ToString("N0", Tr) + " ₺";
    public static string Sayi(int sayi) => sayi.ToString("N0", Tr);
    public static string Yuzde(decimal oran) => "%" + (oran * 100).ToString("0", Tr);
    public static string Tarih(DateTime t) => t.ToString("dd MMM yyyy", Tr);
    public static string TarihSaat(DateTime t) => t.ToString("dd MMM yyyy HH:mm", Tr);
    public static string TarihSaat(DateTime? t) => t == null ? "-" : TarihSaat(t.Value);
    public static string Ay(DateTime t) => t.ToString("MMM yy", Tr);
    public static string GunAdi(DateTime t) => t.ToString("ddd", Tr);

    /// <summary>HTML tarih kutusunun (datetime-local) istediği biçim: 2026-10-09T10:00</summary>
    public static string Kutu(DateTime t) => t.ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);

    /// <summary>Enum'un [Display(Name="...")] ile yazılmış Türkçe adı. Kullanım: durum.Ad()</summary>
    public static string Ad(this Enum deger)
    {
        var alan = deger.GetType().GetField(deger.ToString());
        return alan?.GetCustomAttribute<DisplayAttribute>()?.Name ?? deger.ToString();
    }

    /// <summary>
    /// Admin panelinde yazılan düz metni HTML'e çevirir:
    /// boş satır = yeni paragraf, "- " = madde işareti, "## " = ara başlık.
    /// Yazılan her şey önce güvenli hale getirilir (HTML etiketi çalıştırılamaz).
    /// </summary>
    /// <summary>
    /// "Soru-cevap düzeni" açık sayfa (SSS): "## " ile başlayan satır soru, altındaki satırlar cevap.
    /// İlk sorudan önceki yazı giriş metni olarak döner. Cevaplar Paragraflar() ile çizilir.
    /// </summary>
    public static (string Giris, List<(string Soru, string Cevap)> Sorular) SoruCevaplar(string? metin)
    {
        var giris = new StringBuilder();
        var cevap = new StringBuilder();
        var sorular = new List<(string, string)>();
        string? soru = null;
        foreach (var satir in (metin ?? "").Replace("\r", "").Split('\n'))
        {
            if (satir.TrimStart().StartsWith("## "))
            {
                if (soru != null) sorular.Add((soru, cevap.ToString()));
                soru = satir.Trim()[3..].Trim();
                cevap.Clear();
            }
            else (soru == null ? giris : cevap).Append(satir).Append('\n');
        }
        if (soru != null) sorular.Add((soru, cevap.ToString()));
        return (giris.ToString(), sorular);
    }

    /// <summary>
    /// Desteklenen yazım: "## Başlık" · "- madde" · "| a | b |" tablo · "!! bilgi kutusu" · **kalın** · [yazı](/Sayfa/kvkk)
    /// Tabloda ikinci satır "| --- | --- |" ise ilk satır başlık olur.
    /// </summary>
    public static IHtmlContent Paragraflar(string? metin)
    {
        var html = new StringBuilder();
        var maddeler = false;
        var tablo = new List<string[]>();
        var basliklar = new HashSet<string>();

        void TabloyuBitir()
        {
            if (tablo.Count == 0) return;
            var baslikli = tablo.Count > 1 && tablo[1].All(h => h.Length >= 3 && h.All(c => c is '-' or ':'));
            html.Append("<div class=\"metin-tablo\" tabindex=\"0\" role=\"region\" aria-label=\"Tablo\"><table class=\"").Append(baslikli ? "basliklar" : "bilgi").Append("\">");
            var ilk = 0;
            if (baslikli)
            {
                html.Append("<thead><tr>");
                foreach (var h in tablo[0]) html.Append("<th scope=\"col\">").Append(SatirIci(h)).Append("</th>");
                html.Append("</tr></thead>");
                ilk = 2;
            }
            html.Append("<tbody>");
            foreach (var satir in tablo.Skip(ilk))
            {
                html.Append("<tr>");
                for (var i = 0; i < satir.Length; i++)
                {
                    // Telefonda satırlar kart olur: sütun adı hücrenin üstünde yazar (vitrin.css → .metin-tablo)
                    var etiket = baslikli && i < tablo[0].Length ? $" data-etiket=\"{Guvenli(tablo[0][i].Replace("**", ""))}\"" : "";
                    html.Append(baslikli || i > 0 ? $"<td{etiket}>" : "<th scope=\"row\">").Append(SatirIci(satir[i])).Append(baslikli || i > 0 ? "</td>" : "</th>");
                }
                html.Append("</tr>");
            }
            html.Append("</tbody></table></div>");
            tablo.Clear();
        }

        foreach (var hamSatir in (metin ?? "").Replace("\r", "").Split('\n'))
        {
            var satir = hamSatir.Trim();
            var maddeMi = satir.StartsWith("- ");
            if (maddeler && !maddeMi) { html.Append("</ul>"); maddeler = false; }
            if (satir.Length > 2 && satir[0] == '|' && satir[^1] == '|')
            {
                tablo.Add(satir[1..^1].Split('|').Select(h => h.Trim()).ToArray());
                continue;
            }
            TabloyuBitir();

            if (satir.Length == 0) continue;
            if (maddeMi)
            {
                if (!maddeler) { html.Append("<ul>"); maddeler = true; }
                html.Append("<li>").Append(SatirIci(satir[2..])).Append("</li>");
            }
            else if (satir.StartsWith("## "))
            {
                var capa = Capa(satir[3..]);
                for (var i = 2; !basliklar.Add(capa); i++) capa = $"{Capa(satir[3..])}-{i}";
                html.Append("<h2 class=\"h5 mt-4\" id=\"").Append(capa).Append("\">").Append(SatirIci(satir[3..])).Append("</h2>");
            }
            else if (satir.StartsWith("!! ")) html.Append("<div class=\"metin-kutu\"><i class=\"bi bi-info-circle\" aria-hidden=\"true\"></i><div>").Append(SatirIci(satir[3..])).Append("</div></div>");
            else html.Append("<p>").Append(SatirIci(satir)).Append("</p>");
        }
        if (maddeler) html.Append("</ul>");
        TabloyuBitir();
        return new HtmlString(html.ToString());
    }

    /// <summary>Sayfanın "## " başlıkları (uzun metinlerde "İçindekiler" için): (çapa, başlık).</summary>
    public static List<(string Capa, string Baslik)> Basliklar(string? metin)
    {
        var gorulen = new HashSet<string>();
        return (metin ?? "").Replace("\r", "").Split('\n').Select(s => s.Trim()).Where(s => s.StartsWith("## ")).Select(s =>
        {
            var capa = Capa(s[3..]);
            for (var i = 2; !gorulen.Add(capa); i++) capa = $"{Capa(s[3..])}-{i}";
            return (capa, s[3..].Trim());
        }).ToList();
    }

    /// <summary>"2. Hangi verinizi..." → "2-hangi-verinizi" (adres çubuğunda # sonrası).</summary>
    private static string Capa(string baslik)
    {
        const string tr = "çğıöşü", en = "cgiosu";
        var s = new StringBuilder();
        foreach (var c in baslik.Trim().ToLower(Tr))
        {
            var i = tr.IndexOf(c);
            var h = i >= 0 ? en[i] : c;
            if (char.IsAsciiLetterOrDigit(h)) s.Append(h);
            else if (s.Length > 0 && s[^1] != '-') s.Append('-');
        }
        return s.ToString().Trim('-') is { Length: > 0 } capa ? capa[..Math.Min(60, capa.Length)] : "bolum";
    }

    private static readonly System.Text.RegularExpressions.Regex Kalin = new(@"\*\*(.+?)\*\*");
    // Sadece site içi (/ ile başlayan) ve https / mailto / tel bağlantıları: "javascript:" gibi adresler bağlantı OLMAZ
    private static readonly System.Text.RegularExpressions.Regex Baglanti = new(@"\[([^\]]+)\]\((/(?!/)[^\s)]*|https://[^\s)]+|mailto:[^\s)]+|tel:[^\s)]+)\)");

    /// <summary>Satır içi biçim. Metin ÖNCE güvenli hâle getirilir, sonra kalın ve bağlantı eklenir.</summary>
    private static string SatirIci(string metin)
        => Baglanti.Replace(Kalin.Replace(Guvenli(metin), "<strong>$1</strong>"), "<a href=\"$2\">$1</a>");

    /// <summary>
    /// Metni HTML içine güvenle yazar: &lt; &gt; &amp; " karakterleri zararsız hale gelir,
    /// böylece admin metne &lt;script&gt; yazsa bile çalışmaz. Türkçe harflere dokunmaz.
    /// </summary>
    public static string Guvenli(string metin)
        => metin.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");

    /// <summary>"#2747d6" → "39, 71, 214" (CSS'te saydam renk üretmek için).</summary>
    public static string RgbDegeri(string hex)
    {
        hex = hex.TrimStart('#');
        if (hex.Length != 6) return "39, 71, 214";
        return $"{Convert.ToInt32(hex[..2], 16)}, {Convert.ToInt32(hex[2..4], 16)}, {Convert.ToInt32(hex[4..], 16)}";
    }
}
