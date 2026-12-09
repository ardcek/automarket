// ============================================================================
// YAPAY ZEKÂ SERVİSİ: bilgisayardaki modele soru sorar, cevabı alır.
// Motorla "OpenAI uyumlu" adresten konuşur: POST {adres}/v1/chat/completions
// (llama-server, Ollama ve LM Studio bu adresi destekler.)
//
// En önemli ayrıntı: cevabın biçimi bir JSON şemasıyla ZORLANIR (response_format).
// Motor, şemaya uymayan bir kelime üretemez; böylece küçük modeller bile her zaman
// okunabilir bir cevap verir. Şemalar: PanelIslemleri.Sema() ve KodModu.
//
// Hız: "cache_prompt" ile motor, önceki soruyla aynı olan baş kısmı (sistem mesajı) tekrar okumaz.
// IsitAsync, sayfa açılınca sistem mesajını önceden okutur; ilk soru da hızlı başlar.
// ============================================================================
using System.Diagnostics;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AracKiralama.Yardimcilar;

namespace AracKiralama.Servisler;

/// <summary>Modelin cevabı ve ölçümler.</summary>
public class YapayZekaCevabi
{
    public string Icerik { get; set; } = "";     // modelin yazdığı (şema verildiyse JSON)
    public double Sure { get; set; }             // saniye
    public int UretilenToken { get; set; }       // kaç parça (token) yazdı
    public double TokenHizi { get; set; }        // saniyede kaç token (yazma)
    public int IstemToken { get; set; }          // okuduğu metnin uzunluğu (token)
    public int OnbellektenToken { get; set; }    // bunun kaçını önbellekten aldı (yeniden okumadı)
    public double OkumaHizi { get; set; }        // saniyede kaç token okudu
}

public class YapayZekaServisi
{
    private readonly HttpClient _http;
    private readonly YapayZekaSunucusu _sunucu;
    private readonly ILogger<YapayZekaServisi>? _log;

    public YapayZekaServisi(HttpClient http, YapayZekaSunucusu sunucu, ILogger<YapayZekaServisi>? log = null)
    {
        _http = http;
        _sunucu = sunucu;
        _log = log;
    }

    /// <summary>
    /// Modele sorar.
    ///   sistem    : modelin rolü ve kurallar (her soruda başta gönderilir)
    ///   mesajlar  : sohbet (rol "user" = kullanıcı, "assistant" = modelin önceki cevabı)
    ///   sema      : cevabın uyması gereken JSON şeması (null ise serbest yazı)
    ///   enCokToken: cevabın en fazla uzunluğu
    /// </summary>
    public async Task<YapayZekaCevabi> SorAsync(string sistem, IEnumerable<(string Rol, string Icerik)> mesajlar, JsonNode? sema,
        int enCokToken, CancellationToken iptal, double sicaklik = 0.1)
    {
        // Motor kapalıysa önce aç (ilk soruda model belleğe yüklenir)
        if (_sunucu.Durum != SunucuDurumu.Hazir) await _sunucu.BaslatAsync();
        if (_sunucu.Durum != SunucuDurumu.Hazir) throw new IsKuraliHatasi(_sunucu.Mesaj);

        var istek = IstekOlustur(sistem, mesajlar, enCokToken, sicaklik);
        if (sema != null)
            istek["response_format"] = new JsonObject
            {
                ["type"] = "json_schema",
                ["json_schema"] = new JsonObject { ["name"] = "cevap", ["strict"] = true, ["schema"] = sema.DeepClone() },
            };

        var sayac = Stopwatch.StartNew();
        var json = await GonderAsync(istek, iptal);
        var secim = json["choices"]?[0];
        var icerik = secim?["message"]?["content"]?.GetValue<string>() ?? "";
        if (secim?["finish_reason"]?.GetValue<string>() == "length")
        {
            _log?.LogWarning("Yapay zekâ cevabı uzunluk sınırında kesildi ({Uzunluk} karakter). Başı: {Bas} … Sonu: {Son}", icerik.Length, Kisalt(icerik, 1500), icerik.Length > 600 ? icerik[^600..] : "");
            throw new IsKuraliHatasi("Yapay zekânın cevabı çok uzun olduğu için yarıda kesildi. İsteği daha küçük parçalara bölüp tekrar deneyin.");
        }

        var sonuc = new YapayZekaCevabi
        {
            Icerik = Temizle(icerik),
            Sure = Math.Round(sayac.Elapsed.TotalSeconds, 1),
            UretilenToken = json["usage"]?["completion_tokens"]?.GetValue<int>() ?? 0,
            IstemToken = json["usage"]?["prompt_tokens"]?.GetValue<int>() ?? 0,
        };
        var zaman = json["timings"];
        sonuc.TokenHizi = zaman?["predicted_per_second"] is JsonValue hiz ? Math.Round(hiz.GetValue<double>(), 1)
            : sonuc.Sure > 0 ? Math.Round(sonuc.UretilenToken / sonuc.Sure, 1) : 0;
        sonuc.OkumaHizi = zaman?["prompt_per_second"] is JsonValue okuma ? Math.Round(okuma.GetValue<double>(), 0) : 0;
        if (zaman?["cache_n"] is JsonValue onbellek) sonuc.OnbellektenToken = onbellek.GetValue<int>();
        return sonuc;
    }

    /// <summary>
    /// Sistem mesajını motora önceden okutur (1 token cevap ister). Sonraki gerçek soruda bu kısım
    /// önbellekten gelir; kullanıcı yazarken okuma işi biter. Hata olursa sessizce geçer.
    /// </summary>
    public async Task IsitAsync(string sistem, CancellationToken iptal)
    {
        if (_sunucu.Durum != SunucuDurumu.Hazir) return;
        try { await GonderAsync(IstekOlustur(sistem, [("user", "merhaba")], 1, 0), iptal); }
        catch (Exception hata) when (hata is HttpRequestException or TaskCanceledException or IsKuraliHatasi) { /* ısıtma şart değil */ }
    }

    private JsonObject IstekOlustur(string sistem, IEnumerable<(string Rol, string Icerik)> mesajlar, int enCokToken, double sicaklik)
    {
        var liste = new JsonArray { new JsonObject { ["role"] = "system", ["content"] = sistem } };
        foreach (var (rol, metin) in mesajlar) liste.Add(new JsonObject { ["role"] = rol, ["content"] = metin });
        return new JsonObject
        {
            ["model"] = _sunucu.ModelAdi ?? "yerel",
            ["messages"] = liste,
            ["temperature"] = sicaklik,     // düşük = daha tutarlı, daha az "yaratıcı" cevap
            ["top_p"] = 0.9,
            ["max_tokens"] = enCokToken,
            ["cache_prompt"] = true,        // önceki soruyla aynı baş kısmı yeniden okuma
            // Düşünen (thinking) modellerde düşünme bölümünü kapat: model şemadaki "dusunce" alanında kısa düşünür, cevap hızlı gelir
            ["chat_template_kwargs"] = new JsonObject { ["enable_thinking"] = false },
        };
    }

    private async Task<JsonNode> GonderAsync(JsonObject istek, CancellationToken iptal)
    {
        using var cevap = await _http.PostAsync(_sunucu.Adres + "/v1/chat/completions",
            new StringContent(istek.ToJsonString(), Encoding.UTF8, "application/json"), iptal);
        var govde = await cevap.Content.ReadAsStringAsync(iptal);
        if (!cevap.IsSuccessStatusCode)
        {
            // Bağlam taştıysa anlaşılır söyle
            if (govde.Contains("context", StringComparison.OrdinalIgnoreCase) && govde.Contains("exceed", StringComparison.OrdinalIgnoreCase))
                throw new IsKuraliHatasi("Konuşma çok uzadı (modelin okuyabileceği uzunluğu aştı). \"Yeni sohbet\"e basıp tekrar deneyin.");
            throw new IsKuraliHatasi($"Yapay zekâ hata verdi ({(int)cevap.StatusCode}): {Kisalt(govde, 300)}");
        }
        return JsonNode.Parse(govde)!;
    }

    /// <summary>Cevabı JSON olarak okur; bozuksa anlaşılır bir hata verir.</summary>
    public static JsonObject JsonOku(string icerik)
    {
        try
        {
            return JsonNode.Parse(icerik) as JsonObject ?? throw new System.Text.Json.JsonException();
        }
        catch (System.Text.Json.JsonException)
        {
            throw new IsKuraliHatasi("Yapay zekânın cevabı okunamadı (yarım kalmış olabilir). Lütfen isteği tekrar gönderin. Cevap: " + Kisalt(icerik, 200));
        }
    }

    /// <summary>Bazı modellerin eklediği düşünme bölümünü ve ``` işaretlerini atar.</summary>
    private static string Temizle(string metin)
    {
        metin = Regex.Replace(metin, "<think>.*?</think>", "", RegexOptions.Singleline).Trim();
        var kod = Regex.Match(metin, "^```(?:json)?\\s*(.*?)\\s*```$", RegexOptions.Singleline);
        return kod.Success ? kod.Groups[1].Value : metin;
    }

    private static string Kisalt(string metin, int uzunluk) => metin.Length <= uzunluk ? metin : metin[..uzunluk] + "…";
}
