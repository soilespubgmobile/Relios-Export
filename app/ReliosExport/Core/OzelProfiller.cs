using System.IO;
using System.Text.Json.Serialization;
using ReliosExport.Core.Ayarlar;

namespace ReliosExport.Core;

public sealed class OzelProfil
{
    public string Ad { get; set; } = "";
    public ExportProfileId Temel { get; set; }
    public ProfilAyarlari Ayarlar { get; set; } = new();
    public KendiVarsayilan Fabrika { get; set; } = new();
    public KendiVarsayilan? Varsayilan { get; set; }
}

public sealed partial class AppSettings
{
    [JsonIgnore]
    public Dictionary<string, OzelProfil> OzelProfiller { get; } = [];

    // Ayarlar ve yarım kalan liste ayrı dosyalardır. Silme ile aynı kayıtta bu kimliği
    // saklamak, eski kuyruk okunursa kullanıcının sildiği sekmenin yeniden oluşmasını önler.
    [JsonPropertyName("silinen_kuyruk_profili"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SilinenKuyrukProfili { get; set; }

    [JsonPropertyName("ozel_profiller"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, OzelProfil>? OzelProfillerDosyada
    {
        get => OzelProfiller.Count == 0 ? null : OzelProfiller;
        set
        {
            // Okunamayan kayıt atlanır: kimlik, ayarlar ve fabrika ayarı olmalı, temel profil bu sürümün tanıdığı.
            // Bozuk kendi varsayılan (ayarsız) düşer: varsayılan fabrika ayarı olur. Ad ve dosya eki AppSettings.Oku'dan
            // sonra denetlenir (OzelProfilAdlariniDuzelt): ön ayarlar o sırada okunmuş olur.
            foreach (var (key, p) in value ?? [])
            {
                if (!Guid.TryParseExact(key, "N", out _) || p?.Fabrika?.Ayarlar is null || p.Ayarlar is null
                    || string.IsNullOrWhiteSpace(p.Ad) || !Enum.IsDefined(p.Temel))
                {
                    continue;
                }

                if (p.Varsayilan is { Ayarlar: null }) p.Varsayilan = null;
                OzelProfiller[key] = p;
            }
        }
    }

    public IEnumerable<ExportProfile> TumProfiller() => Profiles.All.Concat(OzelProfiller.Select(k => Tanim(k.Key, k.Value)));

    private static ExportProfile Tanim(string key, OzelProfil p) => new(p.Temel, p.Ad, DosyaEki(p.Ad)) { OzelId = key };

    /// <summary>Profilin çıktı adına eklenen dosya eki: "_" + ad (dosya adında olamayan karakterler "_", sondaki boşluk / nokta yok).</summary>
    internal static string DosyaEki(string ad) =>
        "_" + new string(ad.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray()).TrimEnd(' ', '.');

    /// <summary>
    /// Ad kişisel profil adı olabilir mi: 1–40 karakter, kontrol karakteri yok; başka bir profilin (hazır profiller dahil)
    /// adıyla da dosya ekiyle de aynı değil (Windows'ta büyük / küçük harf ayrımı yok). 0.23.8'e kadar yalnızca ad
    /// denetleniyordu: "A?" ile "A*" aynı eki ("_A_") alıp çıktıları aynı adla yarışıyordu. Uygunsa null, değilse neden.
    /// </summary>
    private string? ProfilAdiSorunu(string ad, string? kendiId)
    {
        if (ad.Length is < 1 or > 40 || ad.Any(char.IsControl)) return "Profil adını 1–40 karakter olarak yaz.";
        if (TumProfiller().Any(x => x.Kimlik != kendiId && string.Equals(x.DisplayName, ad, StringComparison.CurrentCultureIgnoreCase)))
            return "Bu adla bir profil var. Başka bir ad yaz.";
        var ek = DosyaEki(ad);
        if (TumProfiller().FirstOrDefault(x => x.Kimlik != kendiId && string.Equals(x.FileSuffix, ek, StringComparison.OrdinalIgnoreCase)) is { } cakisan)
            return $"Bu ad “{cakisan.DisplayName}” profiliyle aynı dosya adı ekini ({ek}) veriyor. Başka bir ad yaz.";
        return null;
    }

    private string ProfilAdiniDogrula(string ad, string? kendiId = null)
    {
        ad = ad.Trim();
        return ProfilAdiSorunu(ad, kendiId) is { } sorun ? throw new ArgumentException(sorun) : ad;
    }

    /// <summary>
    /// <paramref name="ad"/>'dan kişisel profil adı olabilecek ilk ad (<see cref="ProfilAdiSorunu"/>): uygunsa kendisi, değilse
    /// "Ad (2)", "Ad (3)" … (kontrol karakterleri çıkarılır, ad en çok 40 karakter).
    /// </summary>
    internal string BosProfilAdi(string ad, string? kendiId = null)
    {
        var temiz = new string(ad.Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (temiz.Length == 0) temiz = "Profil";
        if (temiz.Length > 40) temiz = temiz[..40].TrimEnd();
        for (var i = 1; i < 1000; i++)
        {
            var aday = i == 1 ? temiz : temiz[..Math.Min(34, temiz.Length)].TrimEnd() + $" ({i})";
            if (ProfilAdiSorunu(aday, kendiId) is null) return aday;
        }

        return "Profil " + Guid.NewGuid().ToString("N")[..8];
    }

    /// <summary>
    /// Ayar dosyası okunduktan sonra: adı ya da dosya eki başka bir profilinkiyle çakışan (0.23.8'e kadar "A?" / "A*" gibi
    /// adlarla oluşabiliyordu) ya da geçersiz adlı kişisel profil, sırayla ilk boş ada geçer ("Ad (2)"); ona bağlı ön ayarlar
    /// yeni adı alır. Profil ve ayarları korunur.
    /// </summary>
    internal void OzelProfilAdlariniDuzelt()
    {
        // Sırayla: her profil yalnızca kendinden öncekilerle (ve hazır profillerle) karşılaştırılır, önce gelen adını korur.
        var sirali = OzelProfiller.ToList();
        OzelProfiller.Clear();
        foreach (var (key, p) in sirali)
        {
            var eski = p.Ad;
            var ad = eski.Trim();
            if (ProfilAdiSorunu(ad, key) is not null)
            {
                // Adla bağlı (kimliksiz) ön ayar, ad öncekilerden birinde kaldıysa onundur.
                var adOncekinde = OzelProfiller.Values.Any(x => string.Equals(x.Ad, ad, StringComparison.CurrentCultureIgnoreCase));
                ad = BosProfilAdi(eski, key);
                foreach (var o in OnAyarlar.Where(o => o.OzelProfilId == key
                             || (!adOncekinde && o.OzelProfilId == null && o.OzelProfilAdi == eski && o.Profil == p.Temel)))
                {
                    o.OzelProfilId = key;
                    o.OzelProfilAdi = ad;
                }
            }

            p.Ad = ad;
            OzelProfiller[key] = p;
        }
    }

    public ExportProfile ProfilAdiniDegistir(ExportProfile profil, string ad)
    {
        if (profil.OzelId is not { } key || !OzelProfiller.TryGetValue(key, out var p))
            throw new ArgumentException("Yalnızca kişisel profilin adı değiştirilebilir.");
        ad = ProfilAdiniDogrula(ad, key);
        var eski = p.Ad;
        if (ad == eski) return profil;
        var onAyarlar = OnAyarlar.Where(o => o.OzelProfilId == key ||
            (o.OzelProfilId == null && o.OzelProfilAdi == eski && o.Profil == p.Temel)).ToList();
        p.Ad = ad;
        foreach (var o in onAyarlar) o.OzelProfilAdi = ad;
        if (KaydetmeyiDene()) return Tanim(key, p);
        p.Ad = eski;
        foreach (var o in onAyarlar) o.OzelProfilAdi = eski;
        throw new IOException("Ayarlar dosyasına yazılamadı. Profilin adı korunuyor.");
    }

    public ExportProfile ProfilEkle(string ad, ExportProfile temel)
    {
        ad = ProfilAdiniDogrula(ad);
        var key = Guid.NewGuid().ToString("N");
        var ilk = ProfilAyari(temel).Kopya();
        var p = new OzelProfil { Ad = ad, Temel = temel.Id, Ayarlar = ilk, Fabrika = new() { Ayarlar = ilk.Kopya(), Zaman = DateTimeOffset.Now } };
        OzelProfiller.Add(key, p);
        return Tanim(key, p);
    }

    public bool ProfiliSilmeyiDene(ExportProfile p, bool kuyrukta)
    {
        if (p.OzelId is not { } key || !OzelProfiller.Remove(key, out var silinen)) return false;
        // Eski ayar dosyalarındaki ön ayar da silinen profile bağlı kalır; aynı adla açılan yeni profile geçmez.
        var eskiOnAyarlar = OnAyarlar.Where(o => o.OzelProfilId == null && o.OzelProfilAdi == p.DisplayName && o.Profil == p.Id).ToList();
        foreach (var o in eskiOnAyarlar) o.OzelProfilId = key;
        var eskiPlatform = Platform;
        var eskiKuyrukProfili = SilinenKuyrukProfili;
        if (Platform == key) Platform = p.Id.ToString();
        if (kuyrukta) SilinenKuyrukProfili = key;
        if (KaydetmeyiDene()) return true;
        foreach (var o in eskiOnAyarlar) o.OzelProfilId = null;
        OzelProfiller.Add(key, silinen);
        Platform = eskiPlatform;
        SilinenKuyrukProfili = eskiKuyrukProfili;
        return false;
    }

    internal ProfilYedegi ProfilYedeginiAl(ExportProfile profil)
    {
        var p = OzelProfiller[profil.Kimlik];
        return new(1, p.Ad, p.Temel, p.Ayarlar, p.Fabrika, p.Varsayilan);
    }

    internal ExportProfile YedektenEkle(ProfilYedegi yedek, string ad)
    {
        ad = ProfilAdiniDogrula(ad);
        ProfilAyarlari Kopya(ProfilAyarlari a) => Yukselt(yedek.Temel, a.Kopya(), onAyar: true);
        KendiVarsayilan AyarKaydi(KendiVarsayilan k) => new() { Zaman = k.Zaman, Ayarlar = Kopya(k.Ayarlar) };
        var p = new OzelProfil
        {
            Ad = ad, Temel = yedek.Temel, Ayarlar = Kopya(yedek.Ayarlar), Fabrika = AyarKaydi(yedek.Fabrika),
            Varsayilan = yedek.Varsayilan == null ? null : AyarKaydi(yedek.Varsayilan)
        };
        var kimlik = Guid.NewGuid().ToString("N");
        OzelProfiller.Add(kimlik, p);
        if (KaydetmeyiDene()) return Tanim(kimlik, p);
        OzelProfiller.Remove(kimlik);
        throw new IOException("Ayarlar dosyasına yazılamadığı için profil eklenemedi.");
    }

    public ProfilAyarlari ProfilAyari(ExportProfile p) =>
        p.OzelId is { } key ? OzelProfiller[key].Ayarlar : ProfilAyari(p.Id);

    public void OnAyariYukle(ExportProfile p, ProfilAyarlari ayar)
    {
        if (p.OzelId is { } key) OzelProfiller[key].Ayarlar = Yukselt(p.Id, ayar.Kopya(), onAyar: true);
        else OnAyariYukle(p.Id, ayar.Kopya());
    }

    public KendiVarsayilan? FabrikaKaydi(ExportProfile p) =>
        p.OzelId is { } key ? OzelProfiller[key].Fabrika : FabrikaAyarlari.GetValueOrDefault(p.Id);

    public ProfilAyarlari Fabrika(ExportProfile p) =>
        p.OzelId is { } key ? OzelProfiller[key].Fabrika.Ayarlar.Kopya() : Fabrika(p.Id);

    public void FabrikaKaydet(ExportProfile p, KendiVarsayilan kayit)
    {
        if (p.OzelId is { } key) OzelProfiller[key].Fabrika = kayit;
        else FabrikaAyarlari[p.Id] = kayit;
    }

    public KendiVarsayilan? KendiVarsayilani(ExportProfile p) =>
        p.OzelId is { } key ? OzelProfiller[key].Varsayilan : KendiVarsayilani(p.Id);

    public ProfilAyarlari Varsayilan(ExportProfile p) => KendiVarsayilani(p)?.Ayarlar.Kopya() ?? Fabrika(p);

    public void KendiVarsayilaniKaydet(ExportProfile p, ProfilAyarlari a, DateTimeOffset zaman)
    {
        if (p.OzelId is { } key) OzelProfiller[key].Varsayilan = new() { Ayarlar = a.Kopya(), Zaman = zaman };
        else KendiVarsayilaniKaydet(p.Id, a, zaman);
    }

    public void KendiVarsayilaniSil(ExportProfile p)
    {
        if (p.OzelId is { } key) OzelProfiller[key].Varsayilan = null;
        else KendiVarsayilaniSil(p.Id);
    }
}
