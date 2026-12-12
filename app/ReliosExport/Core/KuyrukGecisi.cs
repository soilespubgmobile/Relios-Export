using System.Text.Json.Serialization;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

/// <summary>
/// Yarım liste kendi ayarını ve v14 bilgisini bağımsız saklar. Açılışta profil v15'e geçebilir.
/// Liste geri yüklenirse iş yine eski ayarla yapılır. Kullanıcının sonraki seçimi geçişi iptal eder.
/// </summary>
public sealed partial class AppSettings
{
    /// <summary>Geri yüklenen eski yarım listenin hazır profili ve kaydının ayar sürümü.</summary>
    [JsonIgnore]
    public Dictionary<ExportProfileId, int> KuyrukGecisleri { get; } = [];

    [JsonPropertyName("kuyruk_gecisleri"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, int>? KuyrukGecisleriDosyada
    {
        get => KuyrukGecisleri.Count == 0 ? null : KuyrukGecisleri.ToDictionary(p => p.Key.ToString(), p => p.Value);
        set
        {
            // Tanınmayan profil adı ve geçersiz sürüm atlanır (elle bozulmuş dosya programı düşürmez).
            foreach (var (ad, surum) in value ?? [])
            {
                if (ProfilAdi(ad) is { } id)
                {
                    KuyrukGecisiniKaydet(id, surum);
                }
            }
        }
    }

    public void KuyrukGecisiniKaydet(ExportProfileId id, int surum)
    {
        if (surum == 14) KuyrukGecisleri[id] = 14;
    }

    public void KuyrukAyariniYukle(ExportProfile profil, ProfilAyarlari kayit)
    {
        OnAyariYukle(profil, kayit);
        if (profil.OzelId == null) KuyrukGecisiniKaydet(profil.Id, kayit.Surum);
    }

    // Ayarlar dosyası yazılamasa bile yarım listeden sürüm bilgisi kaybolmasın.
    public ProfilAyarlari KuyrukIcin(ExportProfile profil, ProfilAyarlari ayar)
    {
        if (profil.OzelId != null || KuyrukGecisleri.GetValueOrDefault(profil.Id) != 14) return ayar;
        var kopya = ayar.Kopya();
        kopya.Surum = 14;
        return kopya;
    }

    public bool KuyrukGecisleriniTamamla()
    {
        if (KuyrukGecisleri.Count == 0)
        {
            return false;
        }

        foreach (var (id, surum) in KuyrukGecisleri)
        {
            if (surum == 14 && Profiller.TryGetValue(id, out var a) && a is not null)
            {
                a.Surum = surum;
                Profiller[id] = Yukselt(id, a, onAyar: false);
            }
        }

        KuyrukGecisleri.Clear();
        return true;
    }
}
