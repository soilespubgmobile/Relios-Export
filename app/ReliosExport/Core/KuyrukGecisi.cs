using System.Text.Json.Serialization;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

/// <summary>
/// 0.24.0: eski bir sürümün yarım listesi (KuyrukKaydi; ör. 0.23.9'un x264 TikTok ayarıyla, ayar sürümü 14) geri yüklenince
/// liste kendi kaydedildiği ayarla biter: kayıt ön ayar gibi yüklenir (OnAyariYukle, onAyar: true), yeni sürümün ayar
/// geçişi ona uygulanmaz. Ama böylece etkin profil de kalıcı olarak o eski ayarda kalırdı (Codex, 11 Aralık). İşaret:
/// geri yüklenen kaydın sürümü (hazır profil başına; birden çok kayıtta en eskisi). Liste bitip program yeniden açıldığında
/// (bekleyen liste yokken) profil o sürümden yeniden yükseltilir: değiştirilmemiş blok yeni varsayılana geçer, kullanıcının
/// değiştirdiği kalır. İşaret ayrı alanda durur: <see cref="ProfilAyari(ExportProfileId)"/> her erişimde ayar geçişini
/// çalıştırdığı için profilin sürümünü geri çekmek, geri yüklenen işin kendisini yeni ayara çevirirdi. Eski sürümler bu
/// alanı bilmez, okurken atlar.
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

    /// <summary>
    /// Geri yüklenen yarım listenin hazır profilini işaretler: kaydın ayar sürümü bugünkünden eskiyse (1 ile
    /// <see cref="ProfilAyarlari.GuncelSurum"/> arası); profilde işaret varsa küçüğü kalır.
    /// </summary>
    public void KuyrukGecisiniKaydet(ExportProfileId id, int surum)
    {
        if (surum is < 1 or >= ProfilAyarlari.GuncelSurum)
        {
            return;
        }

        KuyrukGecisleri[id] = KuyrukGecisleri.TryGetValue(id, out var eski) ? Math.Min(eski, surum) : surum;
    }

    /// <summary>
    /// İşaretli profilleri kaydın sürümünden yeniden yükseltir (ayar geçişi, onAyar: false) ve işaretleri siler.
    /// Yalnızca bekleyen liste yokken çağrılır. Bir işaret vardıysa true (ayarlar kaydedilmeli).
    /// </summary>
    public bool KuyrukGecisleriniTamamla()
    {
        if (KuyrukGecisleri.Count == 0)
        {
            return false;
        }

        foreach (var (id, surum) in KuyrukGecisleri)
        {
            if (Profiller.TryGetValue(id, out var a) && a is not null)
            {
                a.Surum = surum;
                Profiller[id] = Yukselt(id, a, onAyar: false);
            }
        }

        KuyrukGecisleri.Clear();
        return true;
    }
}
