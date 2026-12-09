// ============================================================================
// YAPAY ZEKÂ SUNUCUSU: bilgisayardaki yapay zekâ motorunu (llama.cpp → llama-server.exe)
// açar, kapatır ve durumunu söyler. İnternet gerekmez; model dosyası bilgisayardadır.
//
// Klasör düzeni (AracKiralama/yapay-zeka/, HAZIRLA.ps1 ile bir kere indirilir):
//   motor/vulkan/llama-server.exe   → ekran kartı varsa onu kullanan motor (yoksa işlemciyle çalışır)
//   motor/cpu/llama-server.exe      → sadece işlemci (Vulkan motoru açılmazsa bu denenir)
//   modeller/*.gguf                 → model dosyaları (küçük ve orta boy)
//
// Ek klasörler: appsettings.json → YapayZeka:EkKlasorler ve her diskteki \YerelAsistan klasörü de taranır
// (orada daha büyük bir model ya da NVIDIA ekran kartı için CUDA motoru varsa o da kullanılır).
//
// Model seçimi: appsettings.json → YapayZeka:Model boşsa, bu bilgisayarın belleğine (RAM + ekran kartı)
// SIĞAN EN BÜYÜK model seçilir: 32 GB RAM + 8 GB ekran kartında 35B, 16 GB'ta 9B, 8 GB'ta 4B. Panelden de değiştirilebilir.
// Ekran kartına sığmayan "uzmanlar karışımı" (MoE, adında A3B gibi) modellerde uzman katmanlar RAM'de,
// geri kalanı ekran kartında çalışır (--n-cpu-moe): 22 GB'lık model 8 GB ekran kartıyla hızlı çalışır.
//
// Uygulama motoru kendi başlatır (Yapay Zekâ sayfası açılınca) ve uygulama kapanınca kapatır.
// Render gibi sunucularda motor dosyaları olmadığı için Durum = "Yok" olur; site etkilenmez.
// ============================================================================
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace AracKiralama.Servisler;

/// <summary>appsettings.json → "YapayZeka" bölümü.</summary>
public class YapayZekaAyarlari
{
    public string Klasor { get; set; } = "../../yapay-zeka";   // uygulama klasörüne göre
    public string? Adres { get; set; }                          // hazır çalışan bir sunucu (Ollama, LM Studio...) varsa adresi
    public string? Model { get; set; }                          // modeller klasöründeki dosya adı; boşsa otomatik
    public int Port { get; set; } = 8089;
    public int BaglamUzunlugu { get; set; } = 32768;            // modelin aynı anda okuyabileceği metin uzunluğu (token)
    public string? EkParametreler { get; set; }                 // llama-server'a eklenecek parametreler
    public List<string> EkKlasorler { get; set; } = new();      // başka motor / model klasörleri (her birinde motor/ ve modeller/)
    public bool DiskleriTara { get; set; } = true;              // her diskteki \YerelAsistan klasörüne de bakılsın mı
    public int? CpuMoeKatmani { get; set; }                     // MoE modelde kaç katmanın uzmanları RAM'de dursun (boşsa hesaplanır)
}

public enum SunucuDurumu
{
    Yok,        // motor ya da model dosyası yok (Render'da, ya da HAZIRLA.ps1 çalıştırılmamış)
    Kapali,     // dosyalar var, motor çalışmıyor
    Aciliyor,   // motor başlatıldı, model belleğe yükleniyor
    Hazir,      // soru sorulabilir
    Hata,       // açılamadı (Mesaj'da sebebi yazar)
}

public class YapayZekaSunucusu : IDisposable
{
    private readonly YapayZekaAyarlari _ayarlar;
    private readonly ILogger<YapayZekaSunucusu> _log;
    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(3) };
    private readonly SemaphoreSlim _kilit = new(1, 1);                 // aynı anda iki kez başlatılmasın
    private readonly ConcurrentQueue<string> _sonSatirlar = new();      // motorun son çıktıları (hata ayıklamak için)
    private Process? _surec;

    public YapayZekaSunucusu(IOptions<YapayZekaAyarlari> ayarlar, IWebHostEnvironment ortam, ILogger<YapayZekaSunucusu> log, IHostApplicationLifetime omur)
    {
        _ayarlar = ayarlar.Value;
        _log = log;
        Klasor = Path.GetFullPath(Path.Combine(ortam.ContentRootPath, _ayarlar.Klasor));
        omur.ApplicationStopping.Register(Durdur);   // uygulama kapanınca motor da kapanır
        Durum = Kurulu ? SunucuDurumu.Kapali : SunucuDurumu.Yok;
        Mesaj = Kurulu ? "Yapay zekâ kapalı. İlk soruda kendiliğinden açılır." : "Bu bilgisayarda yapay zekâ kurulu değil (yapay-zeka/BENI-OKU.md).";
    }

    public string Klasor { get; }
    /// <summary>
    /// Motorun durumu. Dosyalar sonradan gelirse kendiliğinden güncellenir: USB kurulumunda site açıldığında
    /// model daha kopyalanıyor olabilir ("Yok"); kopyalama bitince "Kapalı" olur ve sayfa motoru açar.
    /// </summary>
    public SunucuDurumu Durum
    {
        get
        {
            if (_durum == SunucuDurumu.Yok && Kurulu) (_durum, _mesaj) = (SunucuDurumu.Kapali, "Yapay zekâ kapalı. İlk soruda kendiliğinden açılır.");
            return _durum;
        }
        private set => _durum = value;
    }
    private SunucuDurumu _durum;

    public string Mesaj
    {
        get
        {
            // Kurulum modeli hâlâ kopyalıyorsa (dosya adı .kopyalaniyor) bunu söyle
            if (_durum == SunucuDurumu.Yok && KopyalananModelVar) return "Yapay zekâ modeli kuruluyor (kurulum penceresinde ilerlemeyi görebilirsiniz). Bitince asistan kendiliğinden açılır.";
            return _mesaj;
        }
        private set => _mesaj = value;
    }
    private string _mesaj = "";

    /// <summary>Kurulum programı bir modeli şu an kopyalıyor mu? (modeller\*.kopyalaniyor)</summary>
    private bool KopyalananModelVar => Klasorler().Any(k => Directory.Exists(Path.Combine(k, "modeller")) && Directory.EnumerateFiles(Path.Combine(k, "modeller"), "*.kopyalaniyor").Any());
    public string? ModelAdi { get; private set; }
    public string? Motor { get; private set; }   // "Ekran kartı (CUDA)", "Ekran kartı (Vulkan)", "İşlemci (CPU)", "Dış sunucu"

    /// <summary>Kurallar motora önceden okutuluyorsa (Isit) başladığı an; okunmuyorsa null. Sayfa "hazırlanıyor" der.</summary>
    public DateTime? IsinmaBasladi { get; set; }

    /// <summary>Ayarlarda bir adres yazılıysa (Ollama vb.) motor açılmaz, o adres kullanılır.</summary>
    public bool DisSunucu => !string.IsNullOrWhiteSpace(_ayarlar.Adres);
    public string Adres => DisSunucu ? _ayarlar.Adres!.TrimEnd('/') : $"http://127.0.0.1:{_ayarlar.Port}";

    /// <summary>Motor ve en az bir model dosyası var mı?</summary>
    public bool Kurulu => DisSunucu || (Motorlar().Count > 0 && Modeller().Count > 0);

    /// <summary>
    /// Modele uzun (tam) sistem mesajı mı gönderilsin? Sadece güçlü bir ekran kartıyla (en az 4 GB kendi belleği) çalışırken.
    /// İşlemci ya da dahili (paylaşımlı bellekli) ekran kartı uzun metni dakikalarca okur; o zaman kısa bağlam kullanılır
    /// (YapayZekaBaglami). Ölçüm (i7-12650H işlemci): 9B saniyede ~42, 4B ~81 token okur; RTX 4060'ta 9B ~1500.
    /// </summary>
    public bool TamBaglam => GucluEkranKarti && (Motor == null || !Motor.Contains("CPU"));

    /// <summary>En az 4 GB kendi belleği olan bir ekran kartı var mı? (dahili Intel / AMD kartlar sayılmaz)</summary>
    public static bool GucluEkranKarti => EkranKartiGb >= 4;

    /// <summary>Bilgisayarın toplam belleği (GB).</summary>
    public static double RamGb => Math.Round(GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024d / 1024 / 1024, 1);

    /// <summary>
    /// Ekran kartının kendi belleği (GB), her marka için: Windows kayıt defterindeki sürücü bilgisinden
    /// (HardwareInformation.qwMemorySize) ya da NVIDIA'da nvidia-smi'den; hangisi büyükse. Yoksa 0.
    /// Dahili kartlar (Intel UHD / Iris) bu değeri yazmaz ya da çok küçük yazar.
    /// </summary>
    public static double EkranKartiGb => _ekranKarti.Value;
    private static readonly Lazy<double> _ekranKarti = new(() => Math.Max(NvidiaGb, KayitDefterindenGb()));

    /// <summary>NVIDIA kartı varsa belleği (CUDA motoru sadece o zaman denenir).</summary>
    public static double NvidiaGb => _nvidia.Value;
    private static readonly Lazy<double> _nvidia = new(() =>
    {
        try
        {
            var bilgi = new ProcessStartInfo("nvidia-smi", "--query-gpu=memory.total --format=csv,noheader,nounits")
                { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
            using var surec = Process.Start(bilgi)!;
            var cikti = surec.StandardOutput.ReadToEnd();
            surec.WaitForExit(5000);
            return Math.Round(cikti.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(s => double.TryParse(s.Trim(), System.Globalization.CultureInfo.InvariantCulture, out var mb) ? mb : 0).DefaultIfEmpty(0).Max() / 1024, 1);
        }
        catch { return 0; }   // nvidia-smi yok = NVIDIA ekran kartı yok
    });

    private static double KayitDefterindenGb()
    {
        if (!OperatingSystem.IsWindows()) return 0;
        try
        {
            // Görüntü bağdaştırıcıları sınıfı: her kartın sürücü anahtarı 0000, 0001...
            using var sinif = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}");
            if (sinif == null) return 0;
            double enBuyuk = 0;
            foreach (var ad in sinif.GetSubKeyNames().Where(a => a.All(char.IsDigit)))
            {
                try
                {
                    using var kart = sinif.OpenSubKey(ad);
                    var deger = kart?.GetValue("HardwareInformation.qwMemorySize") ?? kart?.GetValue("HardwareInformation.MemorySize");
                    var bayt = deger switch { long l => l, int i => (uint)i, byte[] b when b.Length >= 4 => BitConverter.ToUInt32(b, 0), _ => 0L };
                    enBuyuk = Math.Max(enBuyuk, bayt / 1024d / 1024 / 1024);
                }
                catch { /* bu kartın anahtarı okunamadı */ }
            }
            return Math.Round(enBuyuk, 1);
        }
        catch { return 0; }
    }

    /// <summary>Taranan bütün klasörler: ana klasör, ayardaki ek klasörler ve disklerdeki \YerelAsistan klasörleri.</summary>
    public List<string> Klasorler()
    {
        var liste = new List<string> { Klasor };
        liste.AddRange(_ayarlar.EkKlasorler.Where(k => !string.IsNullOrWhiteSpace(k)));
        if (_ayarlar.DiskleriTara) try
        {
            foreach (var disk in DriveInfo.GetDrives().Where(d => d.DriveType == DriveType.Fixed && d.IsReady))
                liste.Add(Path.Combine(disk.RootDirectory.FullName, "YerelAsistan"));
        }
        catch { /* disk listesi okunamazsa sadece ayardakiler */ }
        return liste.Select(k => Path.GetFullPath(k)).Distinct(StringComparer.OrdinalIgnoreCase).Where(Directory.Exists).ToList();
    }

    /// <summary>Bütün klasörlerdeki .gguf model dosyaları, küçükten büyüğe (görüntü eki "mmproj" dosyaları hariç, aynı dosya bir kez).</summary>
    public List<FileInfo> Modeller() => Klasorler()
        .Select(k => new DirectoryInfo(Path.Combine(k, "modeller"))).Where(d => d.Exists)
        .SelectMany(d => d.GetFiles("*.gguf")).Where(f => !f.Name.StartsWith("mmproj", StringComparison.OrdinalIgnoreCase))
        .GroupBy(f => f.Name, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
        .OrderBy(f => f.Length).ToList();

    /// <summary>Kullanılabilecek motorlar, denenme sırasıyla: NVIDIA varsa CUDA, sonra Vulkan (her ekran kartı), en son işlemci.</summary>
    public List<(string Ad, string Yol)> Motorlar()
    {
        var liste = new List<(string, string)>();
        var siralar = NvidiaGb > 0
            ? new[] { ("cuda", "Ekran kartı (CUDA)"), ("vulkan", "Ekran kartı (Vulkan)"), ("cpu", "İşlemci (CPU)") }
            : new[] { ("vulkan", "Ekran kartı (Vulkan)"), ("cpu", "İşlemci (CPU)"), ("cuda", "Ekran kartı (CUDA)") };
        foreach (var (klasor, ad) in siralar)
            foreach (var kok in Klasorler())
            {
                var yol = Path.Combine(kok, "motor", klasor, "llama-server.exe");
                if (File.Exists(yol)) { liste.Add((ad, yol)); break; }
            }
        return liste;
    }

    /// <summary>"Uzmanlar karışımı" (MoE) model mi? Adında "A3B" gibi etkin parametre sayısı yazar (Qwen3.6-35B-A3B).</summary>
    public static bool MoeMi(FileInfo model) => System.Text.RegularExpressions.Regex.IsMatch(model.Name, @"-A\d+(\.\d+)?B", System.Text.RegularExpressions.RegexOptions.IgnoreCase);

    /// <summary>Model bu bilgisayarda çalışır mı? (dosya boyutu + çalışma payı, RAM ve ekran kartı belleğine sığmalı)</summary>
    public static bool Sigar(FileInfo model)
    {
        var gb = model.Length / 1024d / 1024 / 1024;
        var kullanilabilir = RamGb * 0.7 + EkranKartiGb * 0.9 - 1.5;
        return gb <= kullanilabilir && (gb < 10 || RamGb >= 24);   // büyük modeller için en az 24 GB RAM
    }

    /// <summary>
    /// Otomatik model: ayarda yazılıysa o; değilse bu bilgisayara sığan en büyük model (hiçbiri sığmazsa en küçük).
    /// Güçlü ekran kartı yoksa küçük model (4 GB'tan küçük dosya) tercih edilir: işlemcide 9B cevabı dakikalar sürer,
    /// 4B iki kat hızlıdır. Daha doğru cevap istenirse durum çubuğundan büyük model seçilip Başlat'a basılır.
    /// </summary>
    public FileInfo? OtomatikModel()
    {
        var modeller = Modeller();
        if (modeller.Count == 0) return null;
        var ayardaki = modeller.FirstOrDefault(m => m.Name.Equals(_ayarlar.Model, StringComparison.OrdinalIgnoreCase));
        if (ayardaki != null) return ayardaki;
        var siganlar = modeller.Where(Sigar).ToList();
        if (!GucluEkranKarti && siganlar.LastOrDefault(m => m.Length < 4L * 1024 * 1024 * 1024) is { } kucuk) return kucuk;
        return siganlar.LastOrDefault() ?? modeller[0];
    }

    /// <summary>Motorun son çıktı satırları (açılmazsa sebebini görmek için).</summary>
    public string SonCikti => string.Join("\n", _sonSatirlar);

    /// <summary>
    /// Motoru başlatır ve model yüklenene kadar bekler. Zaten açıksa hemen döner.
    /// modelAdi verilirse ve çalışan model farklıysa motor o modelle yeniden açılır.
    /// </summary>
    public async Task BaslatAsync(string? modelAdi = null)
    {
        await _kilit.WaitAsync();
        try
        {
            var istenen = modelAdi == null ? null : Modeller().FirstOrDefault(m => m.Name == modelAdi);
            if (Durum == SunucuDurumu.Hazir && (istenen == null || istenen.Name == ModelAdi) && await SaglikliMiAsync()) return;

            // Dış sunucu ya da önceki çalıştırmadan kalmış bir motor bu adreste zaten çalışıyor mu?
            if ((DisSunucu || _surec == null) && istenen == null && await SaglikliMiAsync())
            {
                ModelAdi = await CalisanModelAsync();
                Motor = DisSunucu ? "Dış sunucu" : "Önceden açılmış motor";
                if (!DisSunucu) KalmisMotorlariBagla();   // artık bu uygulamayla birlikte kapansın
                (Durum, Mesaj) = (SunucuDurumu.Hazir, "Hazır.");
                return;
            }
            if (DisSunucu)
            {
                (Durum, Mesaj) = (SunucuDurumu.Hata, $"{Adres} adresinde yapay zekâ sunucusu yanıt vermiyor. Ollama / LM Studio açık mı?");
                return;
            }

            var model = istenen ?? OtomatikModel();
            var motorlar = Motorlar();
            if (model == null || motorlar.Count == 0)
            {
                (Durum, Mesaj) = (SunucuDurumu.Yok, "Motor ya da model dosyası bulunamadı. yapay-zeka/HAZIRLA.ps1 ile indirin (BENI-OKU.md).");
                return;
            }

            DurdurIcerden();
            foreach (var (motorAdi, yol) in motorlar)
            {
                (Durum, Mesaj, Motor, ModelAdi) = (SunucuDurumu.Aciliyor, $"{model.Name} belleğe yükleniyor ({motorAdi})… İlk açılış 10-60 saniye sürebilir.", motorAdi, model.Name);
                if (await DeneAsync(yol, model.FullName))
                {
                    (Durum, Mesaj) = (SunucuDurumu.Hazir, "Hazır.");
                    _log.LogInformation("Yapay zekâ hazır: {Model} · {Motor}", model.Name, motorAdi);
                    return;
                }
                _log.LogWarning("Yapay zekâ motoru açılamadı ({Motor}). Son çıktı:\n{Cikti}", motorAdi, SonCikti);
                DurdurIcerden();
            }
            (Durum, Mesaj) = (SunucuDurumu.Hata, "Yapay zekâ motoru açılamadı. Son çıktı: " + string.Join(" ", _sonSatirlar.TakeLast(3)));
        }
        finally
        {
            _kilit.Release();
        }
    }

    /// <summary>Motoru verilen modelle açar, en çok 5 dakika hazır olmasını bekler.</summary>
    private async Task<bool> DeneAsync(string motorYolu, string modelYolu)
    {
        _sonSatirlar.Clear();
        var bilgi = new ProcessStartInfo(motorYolu)
        {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(motorYolu)!,
        };
        // llama-server parametreleri: model, bağlam uzunluğu, sadece bu bilgisayardan erişim, port, web arayüzü kapalı,
        // tek kullanıcı (--parallel 1: bütün bağlam tek sohbete; önceki sorunun baş kısmı önbellekte kalır)
        foreach (var p in new[] { "-m", modelYolu, "-c", _ayarlar.BaglamUzunlugu.ToString(), "--host", "127.0.0.1", "--port", _ayarlar.Port.ToString(), "--no-webui", "--parallel", "1" })
            bilgi.ArgumentList.Add(p);
        foreach (var p in ModelParametreleri(new FileInfo(modelYolu), motorYolu)) bilgi.ArgumentList.Add(p);
        foreach (var p in (_ayarlar.EkParametreler ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            bilgi.ArgumentList.Add(p);

        try
        {
            _surec = Process.Start(bilgi)!;
        }
        catch (Exception hata)
        {
            SatirEkle("Başlatılamadı: " + hata.Message);
            return false;
        }
        BirlikteKapat.Ekle(_surec);   // uygulama nasıl kapanırsa kapansın (pencere kapatma, çökme) motor da kapansın
        _surec.OutputDataReceived += (_, e) => SatirEkle(e.Data);
        _surec.ErrorDataReceived += (_, e) => SatirEkle(e.Data);
        _surec.BeginOutputReadLine();
        _surec.BeginErrorReadLine();

        var bitis = DateTime.Now.AddMinutes(5);
        while (DateTime.Now < bitis)
        {
            if (_surec.HasExited) return false;          // çöktü (örn. ekran kartı sürücüsü yok)
            if (await SaglikliMiAsync()) return true;     // /health → 200 {"status":"ok"}
            await Task.Delay(1000);
        }
        return false;
    }

    /// <summary>
    /// Modele ve motora göre hız ayarları (bu dizüstünde ölçülerek seçildi: RTX 4060 8 GB + 32 GB RAM).
    ///   • Ekran kartına sığan model: bütün katmanlar ekran kartında (-ngl 99).
    ///   • Sığmayan MoE model (35B-A3B): dikkat katmanları ekran kartında, uzman katmanların bir kısmı RAM'de (--n-cpu-moe N);
    ///     uzun metni 2048'lik parçalarla okumak (-b/-ub 2048) istem okumayı ~4 kat hızlandırır.
    ///   • İşlemci motoru: ayar gerekmez.
    /// </summary>
    private IEnumerable<string> ModelParametreleri(FileInfo model, string motorYolu)
    {
        if (motorYolu.Contains(Path.DirectorySeparatorChar + "cpu" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) yield break;
        var gb = model.Length / 1024d / 1024 / 1024;
        yield return "-ngl"; yield return "99";
        yield return "-fa"; yield return "on";
        if (MoeMi(model) && EkranKartiGb > 0 && gb > EkranKartiGb * 0.8)
        {
            // Kaç katmanın uzmanı RAM'de kalsın. llama-bench ile bu dizüstünde ölçüldü (RTX 4060 8 GB, 35B-A3B, 2048'lik parti):
            //   27 → kart taştı (istem 45 token/sn) · 30 → 460 · 33 → 950 · 34 → 850 · 36 → 810 token/sn; yazma hızı hep ~31 token/sn.
            // Kartta ~4,4 GB dikkat katmanlarına + önbelleğe kalır; geri kalanına sığan kadar uzman katmanı kartta durur.
            var katman = _ayarlar.CpuMoeKatmani ?? (int)Math.Clamp(Math.Round(40 - (EkranKartiGb - 4.4) * 40 / gb), 1, 40);
            yield return "--n-cpu-moe"; yield return katman.ToString();
            yield return "-b"; yield return "2048";
            yield return "-ub"; yield return "2048";
            yield return "--fit"; yield return "off";
        }
    }

    /// <summary>Motor soru almaya hazır mı? (llama-server: model yüklenirken 503, hazırken 200 döner)</summary>
    public async Task<bool> SaglikliMiAsync()
    {
        try
        {
            using var cevap = await _http.GetAsync(Adres + "/health");
            if (cevap.IsSuccessStatusCode) return true;
            // Ollama'da /health yok; /v1/models cevap veriyorsa hazırdır
            if (DisSunucu) { using var modeller = await _http.GetAsync(Adres + "/v1/models"); return modeller.IsSuccessStatusCode; }
            return false;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Çalışan sunucudaki modelin adı (/v1/models).</summary>
    private async Task<string?> CalisanModelAsync()
    {
        try
        {
            var json = JsonNode.Parse(await _http.GetStringAsync(Adres + "/v1/models"));
            return Path.GetFileName(json?["data"]?[0]?["id"]?.GetValue<string>());
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Motoru kapatır (panelden "Durdur" ya da uygulama kapanırken).</summary>
    public void Durdur()
    {
        DurdurIcerden();
        if (Kurulu) (Durum, Mesaj) = (SunucuDurumu.Kapali, "Yapay zekâ kapatıldı.");
    }

    /// <summary>Önceki bir çalıştırmadan kalan (bu klasördeki) motorları bu uygulamanın iş nesnesine bağlar.</summary>
    private void KalmisMotorlariBagla()
    {
        foreach (var surec in Process.GetProcessesByName("llama-server"))
        {
            try
            {
                if (surec.MainModule?.FileName?.StartsWith(Klasor, StringComparison.OrdinalIgnoreCase) == true) BirlikteKapat.Ekle(surec);
            }
            catch { /* başka kullanıcının süreci olabilir; dokunma */ }
        }
    }

    private void DurdurIcerden()
    {
        try
        {
            if (_surec is { HasExited: false })
            {
                _surec.Kill(entireProcessTree: true);
                _log.LogInformation("Yapay zekâ motoru kapatıldı.");
            }
        }
        catch (Exception hata)
        {
            _log.LogWarning("Yapay zekâ motoru kapatılamadı: {Hata}", hata.Message);
        }
        _surec?.Dispose();
        _surec = null;
    }

    private void SatirEkle(string? satir)
    {
        if (string.IsNullOrWhiteSpace(satir)) return;
        _sonSatirlar.Enqueue(satir);
        while (_sonSatirlar.Count > 40) _sonSatirlar.TryDequeue(out _);
    }

    public void Dispose()
    {
        DurdurIcerden();
        _http.Dispose();
    }
}

/// <summary>
/// Windows "iş nesnesi" (Job Object): içine konan süreçler, uygulama kapanınca (normal kapanma, pencereyi X ile
/// kapatma, çökme — hangisi olursa) Windows tarafından otomatik kapatılır. Böylece laboratuvarda pencere kapatılınca
/// yapay zekâ motoru arka planda belleği doldurmaya devam etmez. Windows dışında bir şey yapmaz.
/// </summary>
internal static class BirlikteKapat
{
    private const int GenisletilmisSinirBilgisi = 9;                // JobObjectExtendedLimitInformation
    private const uint IsKapanincaHepsiniKapat = 0x2000;            // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
    private static IntPtr _isNesnesi = IntPtr.Zero;
    private static readonly object _kilit = new();

    public static void Ekle(Process surec)
    {
        if (!OperatingSystem.IsWindows()) return;
        try
        {
            lock (_kilit)
            {
                if (_isNesnesi == IntPtr.Zero)
                {
                    _isNesnesi = CreateJobObject(IntPtr.Zero, null);
                    var bilgi = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION { BasicLimitInformation = { LimitFlags = IsKapanincaHepsiniKapat } };
                    var boyut = Marshal.SizeOf(bilgi);
                    var bellek = Marshal.AllocHGlobal(boyut);
                    try
                    {
                        Marshal.StructureToPtr(bilgi, bellek, false);
                        SetInformationJobObject(_isNesnesi, GenisletilmisSinirBilgisi, bellek, (uint)boyut);
                    }
                    finally { Marshal.FreeHGlobal(bellek); }
                }
                AssignProcessToJobObject(_isNesnesi, surec.Handle);
            }
        }
        catch { /* olmazsa uygulama kapanırken Durdur() yine motoru kapatmayı dener */ }
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr guvenlik, string? ad);
    [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr isNesnesi, int bilgiTuru, IntPtr bilgi, uint boyut);
    [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr isNesnesi, IntPtr surec);

    // Windows'un beklediği yapılar (alan adları Windows belgeleriyle aynı bırakıldı)
    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_BASIC_LIMIT_INFORMATION
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IO_COUNTERS
    {
        public ulong ReadOperationCount, WriteOperationCount, OtherOperationCount, ReadTransferCount, WriteTransferCount, OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
    {
        public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation;
        public IO_COUNTERS IoInfo;
        public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }
}
