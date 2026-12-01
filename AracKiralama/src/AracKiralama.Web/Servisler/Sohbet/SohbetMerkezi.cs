// ============================================================================
// SOHBET MERKEZİ: "yeni bir şey var" haberini BELLEKTE tutar.
// Tarayıcı "bir şey değişti mi?" diye bekler (uzun bekleme, 25 sn); değişiklik yoksa VERİTABANINA HİÇ GİDİLMEZ.
// Neden: Neon'un ücretsiz hakkı ayda 100 CU-saat. Her yoklamada veritabanı sorulsaydı hak ~17 günde biterdi.
// Site tek sunucuda çalıştığı için bellek yeterli; sunucu yeniden başlarsa sürümler değişir ve herkes bir kez tazeler.
// ============================================================================
using System.Collections.Concurrent;

namespace AracKiralama.Servisler;

public class SohbetMerkezi
{
    /// <summary>Panelin tamamı için ortak kanal numarası (görüşme numaraları 1'den başlar).</summary>
    public const int Panel = 0;

    private sealed class Kanal
    {
        public long Surum;
        public TaskCompletionSource Haber = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public DateTime MusteriYaziyor, TemsilciYaziyor;
    }

    private readonly long _baslangic = DateTime.UtcNow.Ticks / TimeSpan.TicksPerMillisecond;
    private readonly ConcurrentDictionary<int, Kanal> _kanallar = new();
    private readonly ConcurrentDictionary<string, (int Id, string? KullaniciId)> _anahtarlar = new();

    private Kanal Al(int id) => _kanallar.GetOrAdd(id, _ => new Kanal { Surum = _baslangic });

    public long Surum(int id) => Interlocked.Read(ref Al(id).Surum);

    /// <summary>Görüşme değişti: hem o görüşmeyi hem paneli bekleyenlere haber ver.</summary>
    public void Degisti(int id, bool panelde = true)
    {
        Uyandir(Al(id));
        if (panelde && id != Panel) Uyandir(Al(Panel));
    }

    private static void Uyandir(Kanal kanal)
    {
        TaskCompletionSource eski;
        lock (kanal)
        {
            kanal.Surum++;
            eski = kanal.Haber;
            kanal.Haber = new(TaskCreationOptions.RunContinuationsAsynchronously);
        }
        eski.TrySetResult();
    }

    /// <summary>Bilinen sürümden yenisi olana ya da süre dolana kadar bekler. true = değişti.</summary>
    public async Task<bool> BekleAsync(int id, long bilinen, TimeSpan sure, CancellationToken iptal)
    {
        var kanal = Al(id);
        Task haber;
        lock (kanal)
        {
            if (kanal.Surum != bilinen) return true;
            haber = kanal.Haber.Task;
        }
        try { await haber.WaitAsync(sure, iptal); return true; }
        catch (TimeoutException) { return false; }
        catch (OperationCanceledException) { return false; }   // sayfa kapandı
    }

    // ---- "yazıyor…" göstergesi (veritabanına yazılmaz) ----
    public void Yaziyor(int id, bool temsilci)
    {
        var kanal = Al(id);
        var simdi = DateTime.UtcNow;
        var eski = temsilci ? kanal.TemsilciYaziyor : kanal.MusteriYaziyor;
        if (temsilci) kanal.TemsilciYaziyor = simdi; else kanal.MusteriYaziyor = simdi;
        if (simdi - eski > TimeSpan.FromSeconds(5)) Uyandir(kanal);   // yeni başladıysa karşı tarafa haber ver
    }

    public bool YaziyorMu(int id, bool temsilci)
    {
        var kanal = Al(id);
        return DateTime.UtcNow - (temsilci ? kanal.TemsilciYaziyor : kanal.MusteriYaziyor) < TimeSpan.FromSeconds(6);
    }

    public void YazmayiBirakti(int id, bool temsilci)
    {
        var kanal = Al(id);
        if (temsilci) kanal.TemsilciYaziyor = default; else kanal.MusteriYaziyor = default;
    }

    // ---- çerez anahtarı → görüşme (her yoklamada veritabanına sorulmasın) ----
    public (int Id, string? KullaniciId)? Hatirla(string ozet) => _anahtarlar.TryGetValue(ozet, out var v) ? v : null;
    public void Hatirlat(string ozet, int id, string? kullaniciId)
    {
        if (_anahtarlar.Count > 5000) _anahtarlar.Clear();
        _anahtarlar[ozet] = (id, kullaniciId);
    }
    public void Unut(string ozet) => _anahtarlar.TryRemove(ozet, out _);
}
